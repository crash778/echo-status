using System;
using System.IO;
using System.Text;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Grava erros de rede, midia e autenticacao em %APPDATA%\EchoStatus\errors.log
    /// para diagnostico sem poluir o painel e sem registrar tokens.
    /// </summary>
    public static class ErrorLogger
    {
        private const long MaxLogBytes = 512 * 1024;
        private static readonly object _logLock = new object();

        public static string LogFilePath
        {
            get { return Path.Combine(TokenVault.ConfigDir, "errors.log"); }
        }

        public static void LogError(string source, string message, Exception ex)
        {
            try
            {
                lock (_logLock)
                {
                    if (!Directory.Exists(TokenVault.ConfigDir))
                    {
                        Directory.CreateDirectory(TokenVault.ConfigDir);
                    }

                    string path = LogFilePath;
                    if (File.Exists(path) && new FileInfo(path).Length > MaxLogBytes)
                    {
                        string oldPath = path + ".old";
                        if (File.Exists(oldPath)) File.Delete(oldPath);
                        File.Move(path, oldPath);
                    }

                    var sb = new StringBuilder();
                    sb.AppendFormat("[{0}] [{1}] {2}",
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                        source ?? "App",
                        SecretSanitizer.Redact(message ?? ""));
                    if (ex != null)
                    {
                        sb.AppendFormat(" | {0}: {1}", ex.GetType().Name, SecretSanitizer.Redact(ex.Message));
                    }
                    sb.AppendLine();

                    File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
                    TokenVault.HardenFileAcl(path);
                }
            }
            catch
            {
            }
        }
    }
}
