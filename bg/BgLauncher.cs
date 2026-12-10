using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace EchoStatusBg
{
    /// <summary>
    /// Lancador nativo GUI (/target:winexe) que inicia EchoStatus.exe --background --detached
    /// sem abrir janela preta do CMD ou Windows Terminal no boot do Windows.
    /// </summary>
    internal static class BgProgram
    {
        private const uint DETACHED_PROCESS = 0x00000008;
        private const uint CREATE_NEW_PROCESS_GROUP = 0x00000200;
        private const uint CREATE_BREAKAWAY_FROM_JOB = 0x01000000;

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

        [STAThread]
        private static int Main(string[] args)
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string targetExe = Path.Combine(dir, "EchoStatusCMD.exe");
            if (!File.Exists(targetExe))
            {
                targetExe = Path.Combine(dir, "EchoStatus.exe");
            }
            if (!File.Exists(targetExe)) return 1;

            var argSb = new StringBuilder("--background --detached");
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.IsNullOrWhiteSpace(a)) continue;
                    if (string.Equals(a, "--background", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "--detached", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    argSb.Append(" \"").Append(a.Replace("\"", "")).Append('"');
                }
            }

            string cmd = string.Format("\"{0}\" {1}", targetExe, argSb.ToString());
            uint baseFlags = DETACHED_PROCESS | CREATE_NEW_PROCESS_GROUP;
            if (!TryStart(targetExe, cmd, dir, baseFlags | CREATE_BREAKAWAY_FROM_JOB))
            {
                TryStart(targetExe, cmd, dir, baseFlags);
            }
            return 0;
        }

        private static bool TryStart(string exe, string cmd, string workDir, uint flags)
        {
            try
            {
                var si = new STARTUPINFO();
                si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
                PROCESS_INFORMATION pi;
                var sb = new StringBuilder(cmd);
                if (CreateProcessW(exe, sb, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, workDir, ref si, out pi))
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
    }
}
