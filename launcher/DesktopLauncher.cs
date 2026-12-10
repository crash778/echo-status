using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EchoStatusLauncher
{
    /// <summary>
    /// Lancador nativo autocontido do EchoStatus Desktop (/target:winexe).
    /// - Se a pasta EchoStatusDesktop existir ao lado (caso do dev/PC local), abre na hora em 0ms.
    /// - Se for executado sozinho em outro PC (ex: Temp\scoped_dir ao enviar EchoStatus.exe para um amigo),
    ///   extrai automaticamente o pacote embutido UMA UNICA VEZ para %LocalAppData%\EchoStatus\EchoStatusDesktop\
    ///   para que todas as aberturas seguintes e o startup do Windows iniciem instantaneamente.
    /// </summary>
    internal static class LauncherProgram
    {
        private const string EmbeddedZipResource = "EchoStatusDesktop.zip";
        private const string EmbeddedVersionResource = "EchoStatusDesktop.version";
        private const string EmbeddedAppVersionResource = "EchoStatusDesktop.appversion";
        private const string PkgStampFile = ".echo_pkg_id";
        private const string AppVersionFile = ".echo_version";
        private const uint MB_ICONERROR = 0x00000010;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

        private static string QuoteArg(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return "\"\"";
            if (arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
            return "\"" + arg.Replace("\"", "\\\"") + "\"";
        }

        private static string TryExtractExePath(string rawCmd)
        {
            if (string.IsNullOrWhiteSpace(rawCmd)) return null;
            string s = rawCmd.Trim();
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                if (end > 1) s = s.Substring(1, end - 1);
            }
            else
            {
                int sp = s.IndexOf(" --", StringComparison.Ordinal);
                if (sp > 0) s = s.Substring(0, sp);
            }
            return File.Exists(s) ? s : null;
        }

        private static string ReadEmbeddedResourceText(Assembly asm, string resName)
        {
            try
            {
                using (Stream s = asm.GetManifestResourceStream(resName))
                {
                    if (s == null) return "";
                    using (var sr = new StreamReader(s, Encoding.UTF8))
                    {
                        return (sr.ReadToEnd() ?? "").Trim();
                    }
                }
            }
            catch
            {
                return "";
            }
        }

        private static int CompareSemVer(string a, string b)
        {
            int[] pa = ParseSemVerParts(a);
            int[] pb = ParseSemVerParts(b);
            for (int i = 0; i < 3; i++)
            {
                if (pa[i] > pb[i]) return 1;
                if (pa[i] < pb[i]) return -1;
            }
            return 0;
        }

        private static int[] ParseSemVerParts(string raw)
        {
            var res = new int[3];
            string clean = (raw ?? "").Trim().TrimStart('v', 'V');
            int cut = clean.IndexOfAny(new[] { '-', '+' });
            if (cut > 0) clean = clean.Substring(0, cut);
            string[] parts = clean.Split('.');
            for (int i = 0; i < 3 && i < parts.Length; i++)
            {
                int val;
                if (int.TryParse(parts[i], out val)) res[i] = val;
            }
            return res;
        }

        private static string GetLocalInstallRoot()
        {
            string overrideDir = Environment.GetEnvironmentVariable("ECHOSTATUS_LOCALAPPDATA_OVERRIDE");
            string rootBase = !string.IsNullOrWhiteSpace(overrideDir)
                ? overrideDir
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#if ECHO_DEV_BUILD
            return Path.Combine(rootBase, "EchoStatusDev");
#else
            return Path.Combine(rootBase, "EchoStatus");
#endif
        }

        private static bool HasEmbeddedBundle(Assembly asm)
        {
            return asm != null && asm.GetManifestResourceInfo(EmbeddedZipResource) != null;
        }

        private static void StopProcessesUnderFolder(string targetFolder)
        {
            if (string.IsNullOrWhiteSpace(targetFolder) || !Directory.Exists(targetFolder)) return;
            string fullPrefix = Path.GetFullPath(targetFolder).TrimEnd('\\', '/') + "\\";

            // 1. Primeiro pede encerramento limpo ao Electron (EchoStatus.exe) para limpar o status do Discord antes de sair
            try
            {
                foreach (Process p in Process.GetProcessesByName("EchoStatus"))
                {
                    try
                    {
                        string exe = p.MainModule != null ? p.MainModule.FileName : "";
                        if (!string.IsNullOrEmpty(exe) && exe.StartsWith(fullPrefix, StringComparison.OrdinalIgnoreCase))
                        {
                            if (p.CloseMainWindow())
                            {
                                p.WaitForExit(6500);
                            }
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }
            catch
            {
            }

            // 2. Só força encerramento se algum processo travado/órfão ainda estiver segurando a pasta
            foreach (string procName in new[] { "EchoStatus", "EchoStatusCMD", "EchoStatusBg" })
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(procName))
                    {
                        try
                        {
                            string exe = p.MainModule != null ? p.MainModule.FileName : "";
                            if (!string.IsNullOrEmpty(exe) && exe.StartsWith(fullPrefix, StringComparison.OrdinalIgnoreCase))
                            {
                                p.Kill();
                                p.WaitForExit(1500);
                            }
                        }
                        catch
                        {
                        }
                        finally
                        {
                            p.Dispose();
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private static void RegisterInstalledExe(string exePath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ECHOSTATUS_LOCALAPPDATA_OVERRIDE")))
                {
                    return;
                }
#if ECHO_DEV_BUILD
                string regSubKey = @"Software\EchoStatusDev";
#else
                string regSubKey = @"Software\EchoStatus";
#endif
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(regSubKey))
                {
                    if (key != null) key.SetValue("DesktopExePath", exePath, RegistryValueKind.String);
                }
            }
            catch
            {
            }
        }

        private static string ExtractEmbeddedBundleIfNeeded(Assembly asm, bool forceExtract)
        {
            string embeddedId = ReadEmbeddedResourceText(asm, EmbeddedVersionResource);
            string embeddedAppVer = ReadEmbeddedResourceText(asm, EmbeddedAppVersionResource);
            string installRoot = GetLocalInstallRoot();
            string destDir = Path.Combine(installRoot, "EchoStatusDesktop");
            string destExe = Path.Combine(destDir, "EchoStatus.exe");
            string cmdExe = Path.Combine(destDir, "resources", "EchoStatusCMD.exe");
            string stampPath = Path.Combine(destDir, PkgStampFile);
            string verPath = Path.Combine(destDir, AppVersionFile);

            if (!forceExtract && File.Exists(destExe) && File.Exists(cmdExe))
            {
                try
                {
                    if (!string.IsNullOrEmpty(embeddedAppVer) && File.Exists(verPath))
                    {
                        string installedVer = File.ReadAllText(verPath, Encoding.UTF8).Trim();
                        if (!string.IsNullOrEmpty(installedVer) && CompareSemVer(installedVer, embeddedAppVer) > 0)
                        {
                            // Auto-update ja instalou versao mais nova: nao rebaixar ao abrir loader antigo
                            RegisterInstalledExe(destExe);
                            return destExe;
                        }
                    }
                    if (string.IsNullOrEmpty(embeddedId)) return destExe;
                    if (File.Exists(stampPath) && string.Equals(File.ReadAllText(stampPath, Encoding.UTF8).Trim(), embeddedId, StringComparison.Ordinal))
                    {
                        RegisterInstalledExe(destExe);
                        return destExe;
                    }
                }
                catch
                {
                }
            }

            Directory.CreateDirectory(installRoot);
            string stagingDir = Path.Combine(installRoot, ".staging-" + Guid.NewGuid().ToString("N"));
            Form splash = null;
            ProgressBar bar = null;
            Label statusLbl = null;

            try
            {
                if (Environment.UserInteractive)
                {
                    Application.EnableVisualStyles();
#if ECHO_DEV_BUILD
                    string titleText = "EchoStatus Dev";
#else
                    string titleText = "EchoStatus Desktop";
#endif
                    splash = new Form
                    {
                        Text = titleText,
                        FormBorderStyle = FormBorderStyle.FixedDialog,
                        ControlBox = false,
                        StartPosition = FormStartPosition.CenterScreen,
                        Size = new Size(390, 122),
                        BackColor = Color.FromArgb(12, 14, 20),
                        ForeColor = Color.White,
                        ShowInTaskbar = true
                    };
                    var titleLbl = new Label
                    {
                        Text = titleText,
                        Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                        ForeColor = Color.White,
                        Location = new Point(16, 14),
                        AutoSize = true
                    };
                    statusLbl = new Label
                    {
                        Text = "Preparando aplicativo na primeira abertura...",
                        Font = new Font("Segoe UI", 9f),
                        ForeColor = Color.FromArgb(180, 188, 204),
                        Location = new Point(16, 40),
                        Size = new Size(344, 20)
                    };
                    bar = new ProgressBar
                    {
                        Style = ProgressBarStyle.Continuous,
                        Minimum = 0,
                        Maximum = 100,
                        Value = 5,
                        Location = new Point(16, 66),
                        Size = new Size(344, 14)
                    };
                    splash.Controls.Add(titleLbl);
                    splash.Controls.Add(statusLbl);
                    splash.Controls.Add(bar);
                    splash.Show();
                    Application.DoEvents();
                }

                Directory.CreateDirectory(stagingDir);
                string stagingFull = Path.GetFullPath(stagingDir);
                if (!stagingFull.EndsWith("\\", StringComparison.Ordinal)) stagingFull += "\\";

                using (Stream resStream = asm.GetManifestResourceStream(EmbeddedZipResource))
                using (var archive = new ZipArchive(resStream, ZipArchiveMode.Read))
                {
                    int total = Math.Max(1, archive.Entries.Count);
                    int done = 0;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string rel = (entry.FullName ?? "").Replace('/', '\\').TrimStart('\\');
                        if (string.IsNullOrEmpty(rel)) continue;
                        string outPath = Path.GetFullPath(Path.Combine(stagingDir, rel));
                        if (!outPath.StartsWith(stagingFull, StringComparison.OrdinalIgnoreCase)) continue;

                        if (rel.EndsWith("\\", StringComparison.Ordinal))
                        {
                            Directory.CreateDirectory(outPath);
                        }
                        else
                        {
                            string parent = Path.GetDirectoryName(outPath);
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                            using (Stream src = entry.Open())
                            using (var dst = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                src.CopyTo(dst);
                            }
                        }
                        done++;
                        if (splash != null && bar != null && (done % 4 == 0 || done == total))
                        {
                            bar.Value = Math.Min(95, 5 + (done * 90 / total));
                            Application.DoEvents();
                        }
                    }
                }

                if (!string.IsNullOrEmpty(embeddedId))
                {
                    File.WriteAllText(Path.Combine(stagingDir, PkgStampFile), embeddedId, Encoding.UTF8);
                }
                if (!string.IsNullOrEmpty(embeddedAppVer))
                {
                    File.WriteAllText(Path.Combine(stagingDir, AppVersionFile), embeddedAppVer, Encoding.UTF8);
                }

                StopProcessesUnderFolder(destDir);
                if (Directory.Exists(destDir))
                {
                    try { Directory.Delete(destDir, true); }
                    catch
                    {
                        string staleDir = Path.Combine(installRoot, ".old-" + Guid.NewGuid().ToString("N"));
                        Directory.Move(destDir, staleDir);
                    }
                }
                Directory.Move(stagingDir, destDir);

                if (splash != null && bar != null && statusLbl != null)
                {
                    bar.Value = 100;
                    statusLbl.Text = "Iniciando EchoStatus Desktop...";
                    Application.DoEvents();
                }

                RegisterInstalledExe(destExe);
                return destExe;
            }
            finally
            {
                if (splash != null)
                {
                    try { splash.Close(); splash.Dispose(); } catch { }
                }
                if (Directory.Exists(stagingDir))
                {
                    try { Directory.Delete(stagingDir, true); } catch { }
                }
            }
        }

        private static string ResolveDesktopExe(string baseDir, bool forceExtract)
        {
            bool hasOverride = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ECHOSTATUS_LOCALAPPDATA_OVERRIDE"));

            if (!forceExtract && !hasOverride)
            {
#if ECHO_DEV_BUILD
                string localDevUnpacked = Path.Combine(baseDir, "EchoStatusDevDesktop", "EchoStatus.exe");
                if (File.Exists(localDevUnpacked)) return localDevUnpacked;
#else
                // 1. Pasta EchoStatusDesktop ao lado do launcher (padrao em dist\)
                string localUnpacked = Path.Combine(baseDir, "EchoStatusDesktop", "EchoStatus.exe");
                if (File.Exists(localUnpacked)) return localUnpacked;

                // 2. Pasta win-unpacked direta (ao testar do repositorio)
                string siblingUnpacked = Path.Combine(baseDir, "win-unpacked", "EchoStatus.exe");
                if (File.Exists(siblingUnpacked)) return siblingUnpacked;
                try
                {
                    string devBuild = Path.GetFullPath(Path.Combine(baseDir, "..", "desktop", "release-portable", "win-unpacked", "EchoStatus.exe"));
                    if (File.Exists(devBuild)) return devBuild;
                }
                catch
                {
                }
#endif
            }

            // 3. Pacote embutido dentro do proprio EchoStatus.exe (arquivo unico para envio!)
            Assembly asm = Assembly.GetExecutingAssembly();
            if (HasEmbeddedBundle(asm))
            {
                return ExtractEmbeddedBundleIfNeeded(asm, forceExtract);
            }

            // 4. Fallbacks no Registro / %LocalAppData%
            try
            {
#if ECHO_DEV_BUILD
                string regSubKey = @"Software\EchoStatusDev";
#else
                string regSubKey = @"Software\EchoStatus";
#endif
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(regSubKey, false))
                {
                    if (key != null)
                    {
                        string regPath = key.GetValue("DesktopExePath") as string;
                        if (!string.IsNullOrWhiteSpace(regPath) && File.Exists(regPath))
                        {
                            return regPath;
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (runKey != null)
                    {
                        string runVal = runKey.GetValue("EchoStatus") as string;
                        string candidate = TryExtractExePath(runVal);
                        if (!string.IsNullOrEmpty(candidate) && candidate.IndexOf("EchoStatusDesktop", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return candidate;
                        }
                    }
                }
            }
            catch
            {
            }

            string appDataExe = Path.Combine(GetLocalInstallRoot(), "EchoStatusDesktop", "EchoStatus.exe");
            if (File.Exists(appDataExe)) return appDataExe;

            return null;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            bool extractOnly = false;
            bool forceExtract = false;
            bool noLaunch = false;
            var forwardArgs = new StringBuilder();
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--extract-only", StringComparison.OrdinalIgnoreCase))
                    {
                        extractOnly = true;
                        continue;
                    }
                    if (string.Equals(args[i], "--force-extract", StringComparison.OrdinalIgnoreCase))
                    {
                        forceExtract = true;
                        continue;
                    }
                    if (string.Equals(args[i], "--no-launch", StringComparison.OrdinalIgnoreCase))
                    {
                        noLaunch = true;
                        continue;
                    }
                    if (forwardArgs.Length > 0) forwardArgs.Append(' ');
                    forwardArgs.Append(QuoteArg(args[i]));
                }
            }

            string selfExe = Assembly.GetExecutingAssembly().Location;
            string baseDir = Path.GetDirectoryName(selfExe) ?? ".";
            string targetExe = null;
            try
            {
                targetExe = ResolveDesktopExe(baseDir, forceExtract);
            }
            catch (Exception ex)
            {
                MessageBoxW(IntPtr.Zero, "Falha ao preparar EchoStatus Desktop: " + ex.Message, "EchoStatus Desktop", MB_ICONERROR);
                return 1;
            }

            if (string.IsNullOrEmpty(targetExe))
            {
                MessageBoxW(
                    IntPtr.Zero,
                    "A pasta EchoStatusDesktop nao foi encontrada ao lado deste executavel:\n"
                    + baseDir
                    + "\n\nBaixe ou gere o EchoStatus.exe completo (com pacote embutido) ou mantenha a pasta EchoStatusDesktop ao lado.",
                    "EchoStatus Desktop",
                    MB_ICONERROR);
                return 1;
            }

            if (extractOnly || noLaunch)
            {
                Console.WriteLine("EXTRACTED=" + targetExe);
                return 0;
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = targetExe,
                    Arguments = forwardArgs.ToString(),
                    WorkingDirectory = Path.GetDirectoryName(targetExe),
                    UseShellExecute = false
                };
                if (!forceExtract)
                {
                    psi.EnvironmentVariables["ECHOSTATUS_LOADER_EXE"] = selfExe;
                }
                Process.Start(psi);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBoxW(IntPtr.Zero, "Erro abrindo EchoStatus Desktop: " + ex.Message, "EchoStatus Desktop", MB_ICONERROR);
                return 1;
            }
        }
    }
}
