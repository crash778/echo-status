using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public struct RgbColor
    {
        public byte R;
        public byte G;
        public byte B;

        public RgbColor(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }

        public string ToHex()
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", R, G, B);
        }

        public int ToColorRef()
        {
            return (B << 16) | (G << 8) | R;
        }

        public RgbColor ContrastText()
        {
            double luma = (0.299 * R + 0.587 * G + 0.114 * B) / 255.0;
            return luma > 0.55 ? new RgbColor(18, 18, 22) : new RgbColor(245, 247, 250);
        }
    }

    public sealed class ThemeConfig
    {
        public string PresetName { get; set; }
        public string AccentHex { get; set; }
        public string SecondaryHex { get; set; }
        public string BackgroundHex { get; set; }
        public string TextHex { get; set; }
        public string CaptionHex { get; set; }
        public bool RgbMode { get; set; }
        public int RgbSpeed { get; set; }
        public bool StealthMode { get; set; }
        public int AutoPauseMinutes { get; set; }
        public bool PlayCounterInStatus { get; set; }
        public bool TimezoneInStatus { get; set; }
        public bool VisualizerInStatus { get; set; }
        public bool AutoTranslateLyrics { get; set; }
        public bool AutoTranslateChineseOnly { get; set; }
        public bool AutoTranslateChat { get; set; }
        public string ChatTranslateLang { get; set; }
        public bool EcoMode { get; set; }
        public int LyricOffsetMs { get; set; }
        public bool AutoMuteInCall { get; set; }
        public bool AutoPauseStatusInCall { get; set; }
        public int CallDuckPercent { get; set; }
    }

    /// <summary>
    /// Gerencia cores HEX (#RRGGBB), presets visuais, fundo do CMD, barra da janela e modo RGB arco-iris,
    /// persistindo em %APPDATA%\discord-lyrics-status\theme.json.
    /// </summary>
    public static class ThemeManager
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static readonly object _lock = new object();
        private static ThemeConfig _current = CreatePreset("discord");

        public static string ThemeFile
        {
            get { return Path.Combine(TokenVault.ConfigDir, "theme.json"); }
        }

        public static ThemeConfig Current
        {
            get
            {
                lock (_lock)
                {
                    return Clone(_current);
                }
            }
        }

        public static void Load()
        {
            lock (_lock)
            {
                _current = CreatePreset("discord");
                try
                {
                    if (!File.Exists(ThemeFile)) return;
                    string raw = File.ReadAllText(ThemeFile, Encoding.UTF8);
                    var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                    if (dict == null) return;

                    ApplyIfValid(dict, "PresetName", delegate(string v) { _current.PresetName = v; });
                    ApplyHexIfValid(dict, "AccentHex", delegate(string v) { _current.AccentHex = v; });
                    ApplyHexIfValid(dict, "SecondaryHex", delegate(string v) { _current.SecondaryHex = v; });
                    ApplyHexIfValid(dict, "BackgroundHex", delegate(string v) { _current.BackgroundHex = v; });
                    ApplyHexIfValid(dict, "TextHex", delegate(string v) { _current.TextHex = v; });
                    ApplyHexIfValid(dict, "CaptionHex", delegate(string v) { _current.CaptionHex = v; });

                    object rgbObj;
                    if (dict.TryGetValue("RgbMode", out rgbObj) && rgbObj != null)
                    {
                        bool b;
                        if (bool.TryParse(rgbObj.ToString(), out b)) _current.RgbMode = b;
                    }
                    object spdObj;
                    if (dict.TryGetValue("RgbSpeed", out spdObj) && spdObj != null)
                    {
                        int spd;
                        if (int.TryParse(spdObj.ToString(), out spd)) _current.RgbSpeed = Math.Max(1, Math.Min(10, spd));
                    }
                    object stObj;
                    if (dict.TryGetValue("StealthMode", out stObj) && stObj != null)
                    {
                        bool st;
                        if (bool.TryParse(stObj.ToString(), out st)) _current.StealthMode = st;
                    }
                    object apObj;
                    if (dict.TryGetValue("AutoPauseMinutes", out apObj) && apObj != null)
                    {
                        int ap;
                        if (int.TryParse(apObj.ToString(), out ap)) _current.AutoPauseMinutes = Math.Max(0, Math.Min(1440, ap));
                    }
                    ApplyBoolIfValid(dict, "PlayCounterInStatus", delegate(bool v) { _current.PlayCounterInStatus = v; });
                    ApplyBoolIfValid(dict, "TimezoneInStatus", delegate(bool v) { _current.TimezoneInStatus = v; });
                    ApplyBoolIfValid(dict, "VisualizerInStatus", delegate(bool v) { _current.VisualizerInStatus = v; });
                    ApplyBoolIfValid(dict, "AutoTranslateLyrics", delegate(bool v) { _current.AutoTranslateLyrics = v; });
                    ApplyBoolIfValid(dict, "AutoTranslateChineseOnly", delegate(bool v) { _current.AutoTranslateChineseOnly = v; });
                    ApplyBoolIfValid(dict, "AutoTranslateChat", delegate(bool v) { _current.AutoTranslateChat = v; });
                    ApplyIfValid(dict, "ChatTranslateLang", delegate(string v)
                    {
                        string l = v.Trim().ToLowerInvariant();
                        _current.ChatTranslateLang = l == "en" ? "en" : "pt";
                    });
                    ApplyBoolIfValid(dict, "EcoMode", delegate(bool v) { _current.EcoMode = v; });
                    object loObj;
                    if (dict.TryGetValue("LyricOffsetMs", out loObj) && loObj != null)
                    {
                        int lo;
                        if (int.TryParse(loObj.ToString(), out lo))
                        {
                            _current.LyricOffsetMs = Math.Max(-10000, Math.Min(10000, lo));
                        }
                    }
                    ApplyBoolIfValid(dict, "AutoMuteInCall", delegate(bool v) { _current.AutoMuteInCall = v; });
                    ApplyBoolIfValid(dict, "AutoPauseStatusInCall", delegate(bool v) { _current.AutoPauseStatusInCall = v; });
                    object cdObj;
                    if (dict.TryGetValue("CallDuckPercent", out cdObj) && cdObj != null)
                    {
                        int cd;
                        if (int.TryParse(cdObj.ToString(), out cd))
                        {
                            _current.CallDuckPercent = Math.Max(0, Math.Min(50, cd));
                        }
                    }
                }
                catch
                {
                }
            }
        }

        public static void Save(ThemeConfig cfg)
        {
            if (cfg == null) return;
            lock (_lock)
            {
                _current = Clone(cfg);
                try
                {
                    if (!Directory.Exists(TokenVault.ConfigDir))
                    {
                        Directory.CreateDirectory(TokenVault.ConfigDir);
                    }
                    var dict = new Dictionary<string, object>
                    {
                        { "PresetName", _current.PresetName ?? "Custom" },
                        { "AccentHex", _current.AccentHex },
                        { "SecondaryHex", _current.SecondaryHex },
                        { "BackgroundHex", _current.BackgroundHex },
                        { "TextHex", _current.TextHex },
                        { "CaptionHex", _current.CaptionHex },
                        { "RgbMode", _current.RgbMode },
                        { "RgbSpeed", _current.RgbSpeed },
                        { "StealthMode", _current.StealthMode },
                        { "AutoPauseMinutes", _current.AutoPauseMinutes },
                        { "PlayCounterInStatus", _current.PlayCounterInStatus },
                        { "TimezoneInStatus", _current.TimezoneInStatus },
                        { "VisualizerInStatus", _current.VisualizerInStatus },
                        { "AutoTranslateLyrics", _current.AutoTranslateLyrics },
                        { "AutoTranslateChineseOnly", _current.AutoTranslateChineseOnly },
                        { "AutoTranslateChat", _current.AutoTranslateChat },
                        { "ChatTranslateLang", string.IsNullOrEmpty(_current.ChatTranslateLang) ? "pt" : _current.ChatTranslateLang },
                        { "EcoMode", _current.EcoMode },
                        { "LyricOffsetMs", _current.LyricOffsetMs },
                        { "AutoMuteInCall", _current.AutoMuteInCall },
                        { "AutoPauseStatusInCall", _current.AutoPauseStatusInCall },
                        { "CallDuckPercent", _current.CallDuckPercent }
                    };
                    File.WriteAllText(ThemeFile, Json.Serialize(dict), Encoding.UTF8);
                }
                catch
                {
                }
            }
        }

        public static void UpdateAndSave(Action<ThemeConfig> mutator)
        {
            if (mutator == null) return;
            ThemeConfig copy = Current;
            mutator(copy);
            Save(copy);
        }

        public static ThemeConfig CreatePreset(string key)
        {
            string k = (key ?? "").Trim().ToLowerInvariant();
            ThemeConfig cfg;
            if (k == "spotify")
            {
                cfg = new ThemeConfig
                {
                    PresetName = "Spotify Neon",
                    AccentHex = "#1DB954",
                    SecondaryHex = "#1ED760",
                    BackgroundHex = "#121212",
                    TextHex = "#FFFFFF",
                    CaptionHex = "#181818",
                    RgbMode = false,
                    RgbSpeed = 4
                };
            }
            else if (k == "cyberpunk")
            {
                cfg = new ThemeConfig
                {
                    PresetName = "Cyberpunk",
                    AccentHex = "#FF2E93",
                    SecondaryHex = "#00F5D4",
                    BackgroundHex = "#0D0221",
                    TextHex = "#F4F1FF",
                    CaptionHex = "#1D0745",
                    RgbMode = false,
                    RgbSpeed = 4
                };
            }
            else if (k == "rgb")
            {
                cfg = new ThemeConfig
                {
                    PresetName = "Gamer RGB (Arco-iris)",
                    AccentHex = "#00E5FF",
                    SecondaryHex = "#FF4DFF",
                    BackgroundHex = "#0B0D14",
                    TextHex = "#F5F7FA",
                    CaptionHex = "#161B2E",
                    RgbMode = true,
                    RgbSpeed = 5
                };
            }
            else if (k == "obsidian" || k == "padrao" || k == "brunnoclear")
            {
                cfg = new ThemeConfig
                {
                    PresetName = "Obsidian Dark",
                    AccentHex = "#FFFFFF",
                    SecondaryHex = "#22C55E",
                    BackgroundHex = "#000000",
                    TextHex = "#FAFAFA",
                    CaptionHex = "#0A0A0A",
                    RgbMode = false,
                    RgbSpeed = 4
                };
            }
            else if (k == "crimson")
            {
                cfg = new ThemeConfig
                {
                    PresetName = "Crimson Dark",
                    AccentHex = "#FF3B5C",
                    SecondaryHex = "#FF9E00",
                    BackgroundHex = "#140A0E",
                    TextHex = "#FFF5F7",
                    CaptionHex = "#2A0E17",
                    RgbMode = false,
                    RgbSpeed = 4
                };
            }
            else
            {
                cfg = new ThemeConfig
                {
                    PresetName = "Discord Dark",
                    AccentHex = "#5865F2",
                    SecondaryHex = "#00D4AA",
                    BackgroundHex = "#1E1F22",
                    TextHex = "#F2F3F5",
                    CaptionHex = "#2B2D31",
                    RgbMode = false,
                    RgbSpeed = 4
                };
            }

            cfg.PlayCounterInStatus = true;
            cfg.TimezoneInStatus = true;
            cfg.VisualizerInStatus = true;
            cfg.AutoTranslateChineseOnly = true;
            cfg.AutoTranslateChat = true;
            cfg.ChatTranslateLang = "pt";
            cfg.AutoMuteInCall = true;
            cfg.AutoPauseStatusInCall = false;
            cfg.CallDuckPercent = 0;
            return cfg;
        }

        public static bool TryParseHex(string input, out string normalizedHex, out RgbColor color)
        {
            normalizedHex = null;
            color = default(RgbColor);
            if (string.IsNullOrWhiteSpace(input)) return false;

            string s = input.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 3)
            {
                s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            }
            if (s.Length != 6) return false;

            uint val;
            if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
            {
                return false;
            }

            byte r = (byte)((val >> 16) & 0xFF);
            byte g = (byte)((val >> 8) & 0xFF);
            byte b = (byte)(val & 0xFF);
            color = new RgbColor(r, g, b);
            normalizedHex = color.ToHex();
            return true;
        }

        public static RgbColor ParseHexOrDefault(string hex, RgbColor fallback)
        {
            string norm;
            RgbColor c;
            return TryParseHex(hex, out norm, out c) ? c : fallback;
        }

        public static RgbColor FromHsv(double hueDegrees, double saturation, double value)
        {
            double h = ((hueDegrees % 360.0) + 360.0) % 360.0;
            double c = value * saturation;
            double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
            double m = value - c;

            double r1 = 0, g1 = 0, b1 = 0;
            if (h < 60) { r1 = c; g1 = x; }
            else if (h < 120) { r1 = x; g1 = c; }
            else if (h < 180) { g1 = c; b1 = x; }
            else if (h < 240) { g1 = x; b1 = c; }
            else if (h < 300) { r1 = x; b1 = c; }
            else { r1 = c; b1 = x; }

            return new RgbColor(
                (byte)Math.Round((r1 + m) * 255.0),
                (byte)Math.Round((g1 + m) * 255.0),
                (byte)Math.Round((b1 + m) * 255.0));
        }

        public static RgbColor GetEffectiveAccent(double rgbPhaseDeg)
        {
            var cfg = Current;
            if (cfg.RgbMode)
            {
                return FromHsv(rgbPhaseDeg, 0.88, 1.0);
            }
            return ParseHexOrDefault(cfg.AccentHex, new RgbColor(88, 101, 242));
        }

        public static RgbColor GetEffectiveSecondary(double rgbPhaseDeg)
        {
            var cfg = Current;
            if (cfg.RgbMode)
            {
                return FromHsv(rgbPhaseDeg + 75.0, 0.85, 1.0);
            }
            return ParseHexOrDefault(cfg.SecondaryHex, new RgbColor(0, 212, 170));
        }

        public static RgbColor GetEffectiveCaption(double rgbPhaseDeg)
        {
            var cfg = Current;
            if (cfg.RgbMode)
            {
                // Mantem a barra superior vibrante e legivel no modo RGB
                return FromHsv(rgbPhaseDeg, 0.72, 0.55);
            }
            return ParseHexOrDefault(cfg.CaptionHex, new RgbColor(43, 45, 49));
        }

        public static RgbColor GetEffectiveBackground()
        {
            return ParseHexOrDefault(Current.BackgroundHex, new RgbColor(30, 31, 34));
        }

        public static RgbColor GetEffectiveText()
        {
            return ParseHexOrDefault(Current.TextHex, new RgbColor(242, 243, 245));
        }

        public static void CopyNonColorPreferences(ThemeConfig from, ThemeConfig to)
        {
            if (from == null || to == null) return;
            to.StealthMode = from.StealthMode;
            to.AutoPauseMinutes = from.AutoPauseMinutes;
            to.PlayCounterInStatus = from.PlayCounterInStatus;
            to.TimezoneInStatus = from.TimezoneInStatus;
            to.VisualizerInStatus = from.VisualizerInStatus;
            to.AutoTranslateLyrics = from.AutoTranslateLyrics;
            to.AutoTranslateChineseOnly = from.AutoTranslateChineseOnly;
            to.AutoTranslateChat = from.AutoTranslateChat;
            to.ChatTranslateLang = string.IsNullOrEmpty(from.ChatTranslateLang) ? "pt" : from.ChatTranslateLang;
            to.EcoMode = from.EcoMode;
            to.LyricOffsetMs = from.LyricOffsetMs;
            to.AutoMuteInCall = from.AutoMuteInCall;
            to.AutoPauseStatusInCall = from.AutoPauseStatusInCall;
            to.CallDuckPercent = from.CallDuckPercent;
        }

        private static ThemeConfig Clone(ThemeConfig c)
        {
            return new ThemeConfig
            {
                PresetName = c.PresetName,
                AccentHex = c.AccentHex,
                SecondaryHex = c.SecondaryHex,
                BackgroundHex = c.BackgroundHex,
                TextHex = c.TextHex,
                CaptionHex = c.CaptionHex,
                RgbMode = c.RgbMode,
                RgbSpeed = c.RgbSpeed,
                StealthMode = c.StealthMode,
                AutoPauseMinutes = c.AutoPauseMinutes,
                PlayCounterInStatus = c.PlayCounterInStatus,
                TimezoneInStatus = c.TimezoneInStatus,
                VisualizerInStatus = c.VisualizerInStatus,
                AutoTranslateLyrics = c.AutoTranslateLyrics,
                AutoTranslateChineseOnly = c.AutoTranslateChineseOnly,
                AutoTranslateChat = c.AutoTranslateChat,
                ChatTranslateLang = string.IsNullOrEmpty(c.ChatTranslateLang) ? "pt" : c.ChatTranslateLang,
                EcoMode = c.EcoMode,
                LyricOffsetMs = c.LyricOffsetMs,
                AutoMuteInCall = c.AutoMuteInCall,
                AutoPauseStatusInCall = c.AutoPauseStatusInCall,
                CallDuckPercent = c.CallDuckPercent
            };
        }

        private static void ApplyBoolIfValid(Dictionary<string, object> dict, string key, Action<bool> setter)
        {
            object v;
            bool b;
            if (dict.TryGetValue(key, out v) && v != null && bool.TryParse(v.ToString(), out b))
            {
                setter(b);
            }
        }

        private static void ApplyIfValid(Dictionary<string, object> dict, string key, Action<string> setter)
        {
            object v;
            if (dict.TryGetValue(key, out v) && v != null && !string.IsNullOrWhiteSpace(v.ToString()))
            {
                setter(v.ToString().Trim());
            }
        }

        private static void ApplyHexIfValid(Dictionary<string, object> dict, string key, Action<string> setter)
        {
            object v;
            string norm;
            RgbColor c;
            if (dict.TryGetValue(key, out v) && v != null && TryParseHex(v.ToString(), out norm, out c))
            {
                setter(norm);
            }
        }
    }
}
