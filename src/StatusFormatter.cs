using System;
using System.Globalization;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Formata o texto final enviado ao status do Discord combinando verso,
    /// visualizador de audio, contador de reproducoes e fuso horario dentro de 128 caracteres.
    /// </summary>
    public static class StatusFormatter
    {
        private static readonly string[] DiscordVizFrames = new[]
        {
            "ılıll ",
            "llılı ",
            "lılıl ",
            "ıllıı "
        };

        public static string FormatLocalTimeWithOffset(DateTimeOffset now)
        {
            TimeSpan off = now.Offset;
            string sign = off < TimeSpan.Zero ? "-" : "+";
            TimeSpan abs = off.Duration();
            string utcStr = abs.Minutes == 0
                ? string.Format("UTC{0}{1}", sign, abs.Hours)
                : string.Format("UTC{0}{1}:{2:00}", sign, abs.Hours, abs.Minutes);
            return string.Format("{0} {1}", now.ToString("HH:mm", CultureInfo.InvariantCulture), utcStr);
        }

        public static string FormatDiscordStatus(string rawText, int playCount, int vizStep, ThemeConfig cfg)
        {
            string baseText = (rawText ?? "").Trim();
            if (baseText.Length < 2)
            {
                baseText = (baseText + " ♪").Trim();
                if (baseText.Length < 2) baseText = baseText.PadRight(2, '♪');
            }

            if (cfg == null) return baseText.Length > 128 ? baseText.Substring(0, 128) : baseText;

            string prefix = cfg.VisualizerInStatus
                ? DiscordVizFrames[Math.Abs(vizStep) % DiscordVizFrames.Length]
                : "";
            string countPart = (cfg.PlayCounterInStatus && playCount > 0)
                ? string.Format(" [{0}x]", playCount)
                : "";
            string tzPart = cfg.TimezoneInStatus
                ? (" | " + FormatLocalTimeWithOffset(DateTimeOffset.Now))
                : "";

            string full = prefix + baseText + countPart + tzPart;
            if (full.Length <= 128) return full;

            string withoutTz = prefix + baseText + countPart;
            if (withoutTz.Length <= 128 && (128 - prefix.Length - countPart.Length - tzPart.Length) < 28)
            {
                return withoutTz;
            }

            string suffix = countPart + tzPart;
            int avail = 128 - prefix.Length - suffix.Length;
            if (avail < 12)
            {
                suffix = countPart;
                avail = 128 - prefix.Length - suffix.Length;
            }
            if (avail < 8)
            {
                suffix = "";
                avail = Math.Max(2, 128 - prefix.Length);
            }

            string clipped = baseText.Length > avail
                ? (avail > 3 ? baseText.Substring(0, avail - 3).TrimEnd() + "..." : baseText.Substring(0, avail))
                : baseText;
            return prefix + clipped + suffix;
        }
    }
}
