using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Gerencia spawn de processo desacoplado (--background), reabertura de console interativo,
    /// eventos de handoff/stop e captura de fechamento da janela do CMD (CTRL_CLOSE_EVENT).
    /// </summary>
    public static class BackgroundLauncher
    {
        public const string HandoffEventName = @"Local\EchoStatus_HandoffBg";
        public const string StopEventName = @"Local\EchoStatus_StopBg";

        private const uint DETACHED_PROCESS = 0x00000008;
        private const uint CREATE_NEW_CONSOLE = 0x00000010;
        private const uint CREATE_NEW_PROCESS_GROUP = 0x00000200;
        private const uint CREATE_BREAKAWAY_FROM_JOB = 0x01000000;

        private const int CTRL_C_EVENT = 0;
        private const int CTRL_BREAK_EVENT = 1;
        private const int CTRL_CLOSE_EVENT = 2;

        private delegate bool ConsoleCtrlHandlerDelegate(int ctrlType);
        private static ConsoleCtrlHandlerDelegate _ctrlHandlerRef;
        private static Func<bool> _onConsoleCloseToBackground;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessW(
            string lpApplicationName,
            StringBuilder lpCommandLine,
            IntPtr lpProcessAttributes,
            IntPtr lpThreadAttributes,
            bool bInheritHandles,
            uint dwCreationFlags,
            IntPtr lpEnvironment,
            string lpCurrentDirectory,
            ref STARTUPINFO lpStartupInfo,
            out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleCtrlHandler(ConsoleCtrlHandlerDelegate handler, bool add);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

        public static bool HasAttachedConsoleWindow()
        {
            try
            {
                return GetConsoleWindow() != IntPtr.Zero;
            }
            catch
            {
                return false;
            }
        }

        private const uint MB_YESNO = 0x00000004;
        private const uint MB_ICONWARNING = 0x00000030;
        private const uint MB_DEFBUTTON2 = 0x00000100;
        private const uint MB_SETFOREGROUND = 0x00010000;
        private const uint MB_TOPMOST = 0x00040000;
        private const int IDYES = 6;

        public static bool AskClearExistingStatusDialog(string statusPreview)
        {
            try
            {
                string preview = string.IsNullOrWhiteSpace(statusPreview)
                    ? "(status personalizado ativo)"
                    : "\"" + statusPreview.Trim() + "\"";
                string msg = string.Format(
                    "Você já tem um status ativo no Discord:\n\n{0}\n\nDeseja apagar esse status agora para iniciar as letras?\n(Sim = apaga o status e inicia | Não = mantém o status e fica pausado)",
                    preview);
                int res = MessageBoxW(
                    IntPtr.Zero,
                    msg,
                    "EchoStatus — Status já ativo",
                    MB_YESNO | MB_ICONWARNING | MB_DEFBUTTON2 | MB_SETFOREGROUND | MB_TOPMOST);
                return res == IDYES;
            }
            catch
            {
                return false;
            }
        }

        public static string GetExecutablePath()
        {
            var entry = Assembly.GetEntryAssembly();
            if (entry != null && !string.IsNullOrEmpty(entry.Location))
            {
                return entry.Location;
            }
            return Process.GetCurrentProcess().MainModule.FileName;
        }

        public static string BuildBackgroundArgs(string accountName)
        {
            if (!string.IsNullOrWhiteSpace(accountName) && accountName != "env" && accountName != "DISCORD_USER_TOKEN")
            {
                string safe = accountName.Replace("\"", "");
                return string.Format("--background --from-handoff --account \"{0}\"", safe);
            }
            return "--background --from-handoff";
        }

        public static string BuildForegroundArgs(string accountName)
        {
            if (!string.IsNullOrWhiteSpace(accountName) && accountName != "env" && accountName != "DISCORD_USER_TOKEN")
            {
                string safe = accountName.Replace("\"", "");
                return string.Format("--from-handoff --account \"{0}\"", safe);
            }
            return "--from-handoff";
        }

        public static bool SpawnDetachedBackground(string accountName, bool fromHandoff = true)
        {
            string exe = GetExecutablePath();
            string args = fromHandoff ? BuildBackgroundArgs(accountName) : BuildBackgroundNoHandoffArgs(accountName);
            return LaunchDetachedInternal(exe, args + " --detached", DETACHED_PROCESS | CREATE_NEW_PROCESS_GROUP);
        }

        private static string BuildBackgroundNoHandoffArgs(string accountName)
        {
            if (!string.IsNullOrWhiteSpace(accountName) && accountName != "env" && accountName != "DISCORD_USER_TOKEN")
            {
                string safe = accountName.Replace("\"", "");
                return string.Format("--background --account \"{0}\"", safe);
            }
            return "--background";
        }

        public static bool SpawnNewConsoleWindow(string args)
        {
            string exe = GetExecutablePath();
            string portableDir = Environment.GetEnvironmentVariable("PORTABLE_EXECUTABLE_DIR");
            if (!string.IsNullOrWhiteSpace(portableDir))
            {
                string candidate = Path.Combine(portableDir, "EchoStatusCMD.exe");
                if (File.Exists(candidate))
                {
                    exe = candidate;
                }
            }
            return LaunchDetachedInternal(exe, args, CREATE_NEW_CONSOLE | CREATE_NEW_PROCESS_GROUP);
        }

        private static bool LaunchDetachedInternal(string exePath, string args, uint baseFlags)
        {
            string cmd = string.IsNullOrWhiteSpace(args)
                ? string.Format("\"{0}\"", exePath)
                : string.Format("\"{0}\" {1}", exePath, args);

            // Tenta com breakaway do job do terminal primeiro para sobreviver ao fechamento do Windows Terminal
            if (TryCreateProcess(exePath, cmd, baseFlags | CREATE_BREAKAWAY_FROM_JOB))
            {
                return true;
            }
            return TryCreateProcess(exePath, cmd, baseFlags);
        }

        private static bool TryCreateProcess(string exePath, string commandLine, uint flags)
        {
            try
            {
                var si = new STARTUPINFO();
                si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
                PROCESS_INFORMATION pi;
                var sb = new StringBuilder(commandLine);
                string workDir = Path.GetDirectoryName(exePath);

                bool ok = CreateProcessW(
                    exePath,
                    sb,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    flags,
                    IntPtr.Zero,
                    workDir,
                    ref si,
                    out pi);

                if (ok)
                {
                    if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
                    if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public static void RegisterCloseHandler(Func<bool> onConsoleClose)
        {
            _onConsoleCloseToBackground = onConsoleClose;
            _ctrlHandlerRef = new ConsoleCtrlHandlerDelegate(HandleCtrlEvent);
            try
            {
                SetConsoleCtrlHandler(_ctrlHandlerRef, true);
            }
            catch
            {
            }
        }

        private static bool HandleCtrlEvent(int ctrlType)
        {
            if (ctrlType == CTRL_CLOSE_EVENT)
            {
                var cb = _onConsoleCloseToBackground;
                if (cb != null)
                {
                    try
                    {
                        cb();
                    }
                    catch
                    {
                    }
                }
                return false;
            }
            if (ctrlType == CTRL_C_EVENT || ctrlType == CTRL_BREAK_EVENT)
            {
                return false;
            }
            return false;
        }

        public static void SignalEvent(string eventName)
        {
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(eventName, out ev))
                {
                    using (ev)
                    {
                        ev.Set();
                    }
                }
            }
            catch
            {
            }
        }
    }
}
