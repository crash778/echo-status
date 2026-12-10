using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Gerencia a inicializacao automatica do EchoStatus Desktop com o Windows (HKCU Run).
    /// </summary>
    public static class StartupManager
    {
        private const string DefaultRunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
#if ECHO_DEV_BUILD
        private const string DesktopPrefSubKey = @"Software\EchoStatusDev";
        private const string DesktopPrefValue = "DesktopExePath";
        private const string ValueName = "EchoStatusDev";
#else
        private const string DesktopPrefSubKey = @"Software\EchoStatus";
        private const string DesktopPrefValue = "DesktopExePath";
        private const string ValueName = "EchoStatus";
#endif

        private static string _testStoreFile;
        private static string _desktopExeOverride;
        private static bool _desktopExeForcedForTest;
        private static readonly object _migrationLock = new object();
        private static bool _migrationChecked;

        internal static void OverrideStoreFileForTests(string filePath)
        {
            _testStoreFile = string.IsNullOrWhiteSpace(filePath) ? null : filePath;
        }

        internal static void OverrideDesktopExecutableForTests(string exePath)
        {
            _desktopExeOverride = string.IsNullOrWhiteSpace(exePath) ? null : exePath;
            _desktopExeForcedForTest = !string.IsNullOrWhiteSpace(exePath);
        }

        private static bool IsTempDirectoryPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return true;
            try
            {
                string full = Path.GetFullPath(path);
                string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\', '/');
                return full.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsValidDesktopExeCandidate(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || IsTempDirectoryPath(path)) return false;
            try
            {
                if (!File.Exists(path)) return false;
                string name = Path.GetFileName(path);
                return string.Equals(name, "EchoStatus.exe", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static void RegisterDesktopExecutable(string exePath)
        {
            if (IsTempDirectoryPath(exePath)) return;
            try
            {
                string full = Path.GetFullPath(exePath);
                if (!File.Exists(full)) return;
                _desktopExeOverride = full;
                if (_testStoreFile != null) return;
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(DesktopPrefSubKey))
                {
                    if (key != null)
                    {
                        key.SetValue(DesktopPrefValue, full, RegistryValueKind.String);
                    }
                }
            }
            catch
            {
            }
        }

        public static string FindDesktopExecutablePath()
        {
            if (_desktopExeForcedForTest && !string.IsNullOrEmpty(_desktopExeOverride) && File.Exists(_desktopExeOverride))
            {
                return _desktopExeOverride;
            }
            if (!string.IsNullOrEmpty(_desktopExeOverride) && IsValidDesktopExeCandidate(_desktopExeOverride))
            {
                return _desktopExeOverride;
            }
            if (_testStoreFile != null) return null;

            try
            {
                string exe = BackgroundLauncher.GetExecutablePath();
                if (!string.IsNullOrEmpty(exe))
                {
                    string dir = Path.GetDirectoryName(exe);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        // Caso 1: EchoStatusCMD.exe rodando dentro de ...\EchoStatusDesktop\resources\
                        DirectoryInfo parent = Directory.GetParent(dir);
                        if (parent != null)
                        {
                            string upDesktop = Path.Combine(parent.FullName, "EchoStatus.exe");
                            if (IsValidDesktopExeCandidate(upDesktop)) return upDesktop;
                        }

                        // Caso 2: rodando em dist\EchoStatusCMD.exe ao lado de dist\EchoStatusDesktop\
                        string distDesktop = Path.Combine(dir, "EchoStatusDesktop", "EchoStatus.exe");
                        if (IsValidDesktopExeCandidate(distDesktop)) return distDesktop;

                        // Caso 3: stub em dist\EchoStatus.exe ao lado
                        string sameDirDesktop = Path.Combine(dir, "EchoStatus.exe");
                        if (!string.Equals(exe, sameDirDesktop, StringComparison.OrdinalIgnoreCase)
                            && IsValidDesktopExeCandidate(sameDirDesktop))
                        {
                            return sameDirDesktop;
                        }

                        // Caso 4: dev build desktop\release-portable\win-unpacked\EchoStatus.exe
                        if (parent != null)
                        {
                            string devDesktop = Path.Combine(parent.FullName, "desktop", "release-portable", "win-unpacked", "EchoStatus.exe");
                            if (IsValidDesktopExeCandidate(devDesktop)) return devDesktop;
                        }
                    }
                }

                string portableDir = Environment.GetEnvironmentVariable("PORTABLE_EXECUTABLE_DIR");
                if (!string.IsNullOrWhiteSpace(portableDir))
                {
                    string pUnpacked = Path.Combine(portableDir, "EchoStatusDesktop", "EchoStatus.exe");
                    if (IsValidDesktopExeCandidate(pUnpacked)) return pUnpacked;
                    string pDirect = Path.Combine(portableDir, "EchoStatus.exe");
                    if (IsValidDesktopExeCandidate(pDirect)) return pDirect;
                }

                using (RegistryKey prefKey = Registry.CurrentUser.OpenSubKey(DesktopPrefSubKey, false))
                {
                    if (prefKey != null)
                    {
                        string saved = prefKey.GetValue(DesktopPrefValue) as string;
                        if (IsValidDesktopExeCandidate(saved)) return saved;
                    }
                }

                string localAppDesktop = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "EchoStatus",
                    "Desktop",
                    "EchoStatus.exe");
                if (IsValidDesktopExeCandidate(localAppDesktop)) return localAppDesktop;
            }
            catch
            {
            }

            return null;
        }

        public static string BuildStartupCommand()
        {
            string desktopExe = FindDesktopExecutablePath();
            if (!string.IsNullOrEmpty(desktopExe))
            {
                return string.Format("\"{0}\" --startup", desktopExe);
            }

            string exe = BackgroundLauncher.GetExecutablePath();
            if (_testStoreFile == null && !string.IsNullOrEmpty(exe))
            {
                string portableDir = Environment.GetEnvironmentVariable("PORTABLE_EXECUTABLE_DIR");
                if (!string.IsNullOrWhiteSpace(portableDir))
                {
                    string portableBg = Path.Combine(portableDir, "EchoStatusBg.exe");
                    string portableCmd = Path.Combine(portableDir, "EchoStatusCMD.exe");
                    if (File.Exists(portableBg) && File.Exists(portableCmd))
                    {
                        return string.Format("\"{0}\" --background", portableBg);
                    }
                }

                string dir = Path.GetDirectoryName(exe);
                if (!string.IsNullOrEmpty(dir))
                {
                    string bgExe = Path.Combine(dir, "EchoStatusBg.exe");
                    if (File.Exists(bgExe))
                    {
                        string tempRoot = Path.GetTempPath().TrimEnd('\\', '/');
                        if (dir.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            string runtimeDir = EnsurePermanentRuntimeCopy(dir, exe, bgExe);
                            if (!string.IsNullOrEmpty(runtimeDir))
                            {
                                return string.Format("\"{0}\" --background", Path.Combine(runtimeDir, "EchoStatusBg.exe"));
                            }
                        }
                        return string.Format("\"{0}\" --background", bgExe);
                    }
                }
            }
            return string.Format("\"{0}\" --background", exe);
        }

        public static bool MigrateLegacyBackgroundStartupIfNeeded()
        {
            lock (_migrationLock)
            {
                if (_testStoreFile == null && _migrationChecked) return false;
                _migrationChecked = true;
            }

            string desktopExe = FindDesktopExecutablePath();
            if (string.IsNullOrEmpty(desktopExe)) return false;

            try
            {
                if (_testStoreFile != null)
                {
                    if (!File.Exists(_testStoreFile)) return false;
                    string txt = File.ReadAllText(_testStoreFile, Encoding.UTF8).Trim();
                    bool isLegacy = txt.IndexOf("EchoStatusBg.exe", StringComparison.OrdinalIgnoreCase) >= 0
                        || txt.IndexOf("EchoStatusCMD.exe", StringComparison.OrdinalIgnoreCase) >= 0
                        || txt.IndexOf("--background", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isLegacy) return false;
                    File.WriteAllText(_testStoreFile, BuildStartupCommand(), Encoding.UTF8);
                    return true;
                }

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(DefaultRunSubKey))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    if (val == null) return false;
                    string s = val.ToString().Trim();
                    bool isLegacy = s.IndexOf("EchoStatusBg.exe", StringComparison.OrdinalIgnoreCase) >= 0
                        || s.IndexOf("EchoStatusCMD.exe", StringComparison.OrdinalIgnoreCase) >= 0
                        || s.IndexOf("--background", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isLegacy) return false;
                    key.SetValue(ValueName, BuildStartupCommand(), RegistryValueKind.String);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string EnsurePermanentRuntimeCopy(string sourceDir, string cmdExePath, string bgExePath)
        {
            try
            {
                string runtimeDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "EchoStatus",
                    "Runtime");
                Directory.CreateDirectory(runtimeDir);
                string dstCmd = Path.Combine(runtimeDir, Path.GetFileName(cmdExePath));
                string dstBg = Path.Combine(runtimeDir, "EchoStatusBg.exe");
                File.Copy(cmdExePath, dstCmd, true);
                File.Copy(bgExePath, dstBg, true);
                return runtimeDir;
            }
            catch
            {
                return null;
            }
        }

        private static bool MatchesStartupEntry(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            return raw.IndexOf("--startup", StringComparison.OrdinalIgnoreCase) >= 0
                || raw.IndexOf("--background", StringComparison.OrdinalIgnoreCase) >= 0
                || (raw.IndexOf("EchoStatus", StringComparison.OrdinalIgnoreCase) >= 0
                    && raw.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                if (_testStoreFile != null)
                {
                    if (!File.Exists(_testStoreFile)) return false;
                    return MatchesStartupEntry(File.ReadAllText(_testStoreFile, Encoding.UTF8).Trim());
                }

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(DefaultRunSubKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    if (val == null) return false;
                    return MatchesStartupEntry(val.ToString().Trim());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetStartupEnabled(bool enable, out string error)
        {
            error = null;
            try
            {
                if (_testStoreFile != null)
                {
                    if (enable)
                    {
                        File.WriteAllText(_testStoreFile, BuildStartupCommand(), Encoding.UTF8);
                    }
                    else if (File.Exists(_testStoreFile))
                    {
                        File.Delete(_testStoreFile);
                    }
                    return true;
                }

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(DefaultRunSubKey))
                {
                    if (key == null)
                    {
                        error = "Nao foi possivel abrir a chave de inicializacao do Windows.";
                        return false;
                    }
                    if (enable)
                    {
                        key.SetValue(ValueName, BuildStartupCommand(), RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                ErrorLogger.LogError("StartupManager", "Erro ao alterar inicializacao com o Windows", ex);
                return false;
            }
        }
    }
}
