using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Gerencia configuracao opcional de foto de fundo para o Windows Terminal
    /// (o CMD classico conhost.exe nao suporta imagem de fundo, apenas cor solida).
    /// </summary>
    public static class BackgroundImageHelper
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OPENFILENAME
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public string lpstrFilter;
            public string lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public string lpstrFile;
            public int nMaxFile;
            public string lpstrFileTitle;
            public int nMaxFileTitle;
            public string lpstrInitialDir;
            public string lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            public string lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public string lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int FlagsEx;
        }

        [DllImport("comdlg32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetOpenFileNameW(ref OPENFILENAME ofn);

        public static string FindWindowsTerminalSettingsPath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localAppData)) return null;

            string[] candidates = new[]
            {
                Path.Combine(localAppData, @"Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json"),
                Path.Combine(localAppData, @"Packages\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\LocalState\settings.json"),
                Path.Combine(localAppData, @"Microsoft\Windows Terminal\settings.json")
            };

            foreach (string path in candidates)
            {
                try
                {
                    if (File.Exists(path)) return path;
                }
                catch
                {
                }
            }
            return null;
        }

        public static string PickImageFileWithDialog()
        {
            try
            {
                if (Console.IsInputRedirected || Console.IsOutputRedirected) return null;
                var ofn = new OPENFILENAME();
                ofn.lStructSize = Marshal.SizeOf(typeof(OPENFILENAME));
                ofn.lpstrFilter = "Imagens (*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif)\0*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif\0Todos os arquivos (*.*)\0*.*\0\0";
                ofn.lpstrFile = new string('\0', 1024);
                ofn.nMaxFile = 1024;
                ofn.lpstrTitle = "Selecione uma foto para o fundo do Windows Terminal";
                ofn.Flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008; // EXPLORER | FILEMUSTEXIST | PATHMUSTEXIST | NOCHANGEDIR

                if (GetOpenFileNameW(ref ofn))
                {
                    return (ofn.lpstrFile ?? "").TrimEnd('\0');
                }
            }
            catch
            {
            }
            return null;
        }

        public static string ApplyBackgroundImage(string settingsPath, string imagePath, double opacity)
        {
            if (string.IsNullOrWhiteSpace(settingsPath) || !File.Exists(settingsPath))
            {
                throw new FileNotFoundException("settings.json do Windows Terminal nao encontrado.");
            }
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            {
                throw new FileNotFoundException("Arquivo de imagem nao encontrado: " + imagePath);
            }

            double clampedOpacity = Math.Max(0.05, Math.Min(1.0, opacity));
            string raw = File.ReadAllText(settingsPath, Encoding.UTF8);
            string cleanJson = StripJsonCommentsAndTrailingCommas(raw);
            var root = Json.Deserialize<Dictionary<string, object>>(cleanJson);
            if (root == null) throw new InvalidOperationException("Nao foi possivel ler settings.json.");

            string backupPath = settingsPath + ".dls-backup.json";
            if (!File.Exists(backupPath))
            {
                File.WriteAllText(backupPath, raw, Encoding.UTF8);
            }

            Dictionary<string, object> profiles = GetOrCreateDict(root, "profiles");
            Dictionary<string, object> defaults = GetOrCreateDict(profiles, "defaults");

            defaults["backgroundImage"] = Path.GetFullPath(imagePath);
            defaults["backgroundImageOpacity"] = Math.Round(clampedOpacity, 2);
            defaults["backgroundImageStretchMode"] = "uniformToFill";

            File.WriteAllText(settingsPath, FormatJsonPretty(Json.Serialize(root)), Encoding.UTF8);
            return backupPath;
        }

        public static bool RemoveBackgroundImage(string settingsPath)
        {
            if (string.IsNullOrWhiteSpace(settingsPath) || !File.Exists(settingsPath))
            {
                return false;
            }

            string raw = File.ReadAllText(settingsPath, Encoding.UTF8);
            string cleanJson = StripJsonCommentsAndTrailingCommas(raw);
            var root = Json.Deserialize<Dictionary<string, object>>(cleanJson);
            if (root == null) return false;

            object profObj;
            if (!root.TryGetValue("profiles", out profObj)) return false;
            var profiles = profObj as Dictionary<string, object>;
            if (profiles == null) return false;

            object defObj;
            if (!profiles.TryGetValue("defaults", out defObj)) return false;
            var defaults = defObj as Dictionary<string, object>;
            if (defaults == null) return false;

            bool changed = false;
            changed |= defaults.Remove("backgroundImage");
            changed |= defaults.Remove("backgroundImageOpacity");
            changed |= defaults.Remove("backgroundImageStretchMode");

            if (changed)
            {
                File.WriteAllText(settingsPath, FormatJsonPretty(Json.Serialize(root)), Encoding.UTF8);
            }
            return changed;
        }

        public static string StripJsonCommentsAndTrailingCommas(string input)
        {
            if (string.IsNullOrEmpty(input)) return "{}";
            var noComments = new StringBuilder(input.Length);
            bool inStr = false;
            bool esc = false;
            int i = 0;

            while (i < input.Length)
            {
                char c = input[i];
                char next = i + 1 < input.Length ? input[i + 1] : '\0';

                if (inStr)
                {
                    noComments.Append(c);
                    if (esc)
                    {
                        esc = false;
                    }
                    else if (c == '\\')
                    {
                        esc = true;
                    }
                    else if (c == '"')
                    {
                        inStr = false;
                    }
                    i++;
                    continue;
                }

                if (c == '"')
                {
                    inStr = true;
                    noComments.Append(c);
                    i++;
                    continue;
                }

                if (c == '/' && next == '/')
                {
                    i += 2;
                    while (i < input.Length && input[i] != '\n') i++;
                    continue;
                }

                if (c == '/' && next == '*')
                {
                    i += 2;
                    while (i + 1 < input.Length && !(input[i] == '*' && input[i + 1] == '/')) i++;
                    i += 2;
                    continue;
                }

                noComments.Append(c);
                i++;
            }

            string s = noComments.ToString();
            var result = new StringBuilder(s.Length);
            inStr = false;
            esc = false;
            for (int j = 0; j < s.Length; j++)
            {
                char c = s[j];
                if (inStr)
                {
                    result.Append(c);
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"')
                {
                    inStr = true;
                    result.Append(c);
                    continue;
                }
                if (c == ',')
                {
                    int k = j + 1;
                    while (k < s.Length && char.IsWhiteSpace(s[k])) k++;
                    if (k < s.Length && (s[k] == '}' || s[k] == ']'))
                    {
                        continue;
                    }
                }
                result.Append(c);
            }

            return result.ToString();
        }

        private static Dictionary<string, object> GetOrCreateDict(Dictionary<string, object> parent, string key)
        {
            object obj;
            if (parent.TryGetValue(key, out obj))
            {
                var d = obj as Dictionary<string, object>;
                if (d != null) return d;
            }
            var created = new Dictionary<string, object>();
            parent[key] = created;
            return created;
        }

        private static string FormatJsonPretty(string compact)
        {
            var sb = new StringBuilder(compact.Length * 2);
            int indent = 0;
            bool inStr = false;
            bool esc = false;

            foreach (char c in compact)
            {
                if (inStr)
                {
                    sb.Append(c);
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"')
                {
                    inStr = true;
                    sb.Append(c);
                }
                else if (c == '{' || c == '[')
                {
                    sb.Append(c);
                    sb.AppendLine();
                    indent++;
                    sb.Append(new string(' ', indent * 2));
                }
                else if (c == '}' || c == ']')
                {
                    sb.AppendLine();
                    indent = Math.Max(0, indent - 1);
                    sb.Append(new string(' ', indent * 2));
                    sb.Append(c);
                }
                else if (c == ',')
                {
                    sb.Append(c);
                    sb.AppendLine();
                    sb.Append(new string(' ', indent * 2));
                }
                else if (c == ':')
                {
                    sb.Append(": ");
                }
                else if (!char.IsWhiteSpace(c))
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
