using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Filtra sessoes de video e navegadores (TikTok, YouTube, Reels, Streams) para nao
    /// poluirem o status do Discord nem os contadores de musicas mais tocadas.
    /// </summary>
    public static class MediaSessionFilter
    {
        private static readonly Regex LeadingCountRegex = new Regex(@"^\(\d+\)\s*", RegexOptions.Compiled);
        private static readonly Regex SpaceRegex = new Regex(@"\s+", RegexOptions.Compiled);

        private static readonly string[] MusicAppTokens = new[]
        {
            "spotify",
            "applemusic",
            "apple.music",
            "itunes",
            "tidal",
            "deezer",
            "amazonmusic",
            "soundcloud",
            "musicbee",
            "foobar",
            "aimp",
            "winamp",
            "ytmusic",
            "youtube music",
            "youtubemusic",
        };

        private static readonly string[] BrowserAppTokens = new[]
        {
            "chrome",
            "msedge",
            "opera",
            "gx",
            "firefox",
            "308046b0af4a39cb",
            "6f193ccc56814779",
            "brave",
            "vivaldi",
            "arc.exe",
            "chromium",
            "waterfox",
            "librewolf",
            "thorium",
            "zen",
            "comet",
            "yandex",
            "floorp",
            "youtube",
            "twitch",
            "kick",
            "tiktok",
        };

        private static readonly string[] NonMusicKeywords = new[]
        {
            "tiktok",
            "make your day",
            "make-your-day",
            "this account is private",
            "this-account-is-private",
            "follow this account",
            "follow-this-account",
            "watch more videos",
            "#fyp",
            "#foryou",
            " - youtube",
            "youtube.com",
            "youtu.be",
            "#shorts",
            "kwai",
            "instagram",
            "twitch.tv",
            "netflix",
            "crunchyroll",
            "prime video",
        };

        private static readonly string[] StoredJunkKeywords = new[]
        {
            "tiktok",
            "make-your-day",
            "make your day",
            "this-account-is-private",
            "this account is private",
            "follow-this-account",
            "follow this account",
            "watch-more-videos",
            "-youtube::",
            "---youtube::",
            "youtube.com",
            "youtu.be",
            "shorts::",
            "instagram-reels",
            "kwai::",
        };

        public static bool IsDedicatedMusicPlayer(string sourceApp)
        {
            if (string.IsNullOrWhiteSpace(sourceApp)) return false;
            string low = sourceApp.Trim().ToLowerInvariant();
            foreach (string tok in MusicAppTokens)
            {
                if (low.Contains(tok)) return true;
            }
            return false;
        }

        public static bool IsBrowserApp(string sourceApp)
        {
            if (string.IsNullOrWhiteSpace(sourceApp)) return false;
            if (IsDedicatedMusicPlayer(sourceApp)) return false;
            string low = sourceApp.Trim().ToLowerInvariant();
            foreach (string tok in BrowserAppTokens)
            {
                if (low.Contains(tok)) return true;
            }
            return false;
        }

        public static bool IsBrowserMusicServiceMetadata(string album, string sourceApp)
        {
            string alb = (album ?? "").Trim().ToLowerInvariant();
            string app = (sourceApp ?? "").Trim().ToLowerInvariant();
            if (alb == "youtube music" || alb == "spotify" || alb == "soundcloud" ||
                alb == "deezer" || alb == "tidal" || alb == "apple music")
            {
                return true;
            }
            if (app.Contains("cinhimbnkkaeohfgghhklpknlkffjgod")) // YouTube Music Chrome PWA
            {
                return true;
            }
            return false;
        }

        public static bool IsIgnoredNonMusic(
            string sourceApp,
            string title,
            string artist,
            string album,
            bool isVideoPlaybackType,
            long durationMs = 0)
        {
            if (string.IsNullOrWhiteSpace(title)) return true;
            if (isVideoPlaybackType) return true;

            string appLow = (sourceApp ?? "").Trim().ToLowerInvariant();
            if (appLow.Contains("tiktok")) return true;

            string tClean = LeadingCountRegex.Replace(title.Trim(), "").Trim();
            string tLow = tClean.ToLowerInvariant();
            string aLow = (artist ?? "").Trim().ToLowerInvariant();
            string albLow = (album ?? "").Trim().ToLowerInvariant();

            if (aLow == "tiktok" || aLow == "instagram" || aLow == "kwai" ||
                aLow == "youtube" || aLow == "twitch" || aLow == "kick")
            {
                return true;
            }

            string combined = string.Concat(tLow, " ", aLow, " ", albLow);
            foreach (string kw in NonMusicKeywords)
            {
                if (combined.Contains(kw)) return true;
            }

            bool isMusicPlayer = IsDedicatedMusicPlayer(sourceApp) || IsBrowserMusicServiceMetadata(album, sourceApp);
            if (!isMusicPlayer && durationMs > 12L * 60L * 1000L)
            {
                return true;
            }

            if (IsBrowserApp(sourceApp) && !IsBrowserMusicServiceMetadata(album, sourceApp))
            {
                return true;
            }

            if (!isMusicPlayer && string.IsNullOrWhiteSpace(album) && LooksLikeYouTubeVideoTitle(tLow, aLow))
            {
                return true;
            }

            return false;
        }

        private static bool LooksLikeYouTubeVideoTitle(string nameLow, string artLow)
        {
            if (string.IsNullOrWhiteSpace(nameLow)) return false;
            if (nameLow.Contains("fears to fathom") ||
                nameLow.Contains("xitou") ||
                nameLow.Contains("gameplay") ||
                nameLow.Contains("reacting") ||
                nameLow.Contains("por uma an") ||
                nameLow.Contains("r$ "))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(artLow) &&
                (artLow.EndsWith(" games", StringComparison.Ordinal) || artLow.EndsWith("fps", StringComparison.Ordinal)) &&
                (nameLow.Contains("!") || nameLow.Contains("?") || nameLow.Contains("r$")))
            {
                return true;
            }

            if (nameLow.Contains("??") && (nameLow.Split(' ').Length >= 6))
            {
                return true;
            }

            return false;
        }

        public static bool IsIgnoredStoredTrack(
            string trackId,
            string trackName,
            string artistName,
            long listenedMs = 0,
            int playCount = 0)
        {
            string idLow = (trackId ?? "").Trim().ToLowerInvariant();
            string nameLow = (trackName ?? "").Trim().ToLowerInvariant();
            string artLow = (artistName ?? "").Trim().ToLowerInvariant();

            if (artLow == "tiktok" || artLow == "youtube" || artLow == "instagram" || artLow == "kwai")
            {
                return true;
            }

            string combined = string.Concat(idLow, " ", nameLow, " ", artLow);
            foreach (string kw in StoredJunkKeywords)
            {
                if (combined.Contains(kw)) return true;
            }

            if (idLow.Contains("(1)tiktok") || idLow.Contains("(2)tiktok") || idLow.Contains("(3)tiktok"))
            {
                return true;
            }

            if (LooksLikeYouTubeVideoTitle(nameLow, artLow) || LooksLikeYouTubeVideoTitle(idLow, artLow))
            {
                return true;
            }

            if (listenedMs >= 12L * 60L * 1000L && playCount <= 2)
            {
                return true;
            }

            return false;
        }

        public static void HumanizeTrackId(string trackId, out string trackName, out string artistName)
        {
            trackName = trackId ?? "";
            artistName = "";
            if (string.IsNullOrWhiteSpace(trackId)) return;

            int sep = trackId.IndexOf("::", StringComparison.Ordinal);
            if (sep >= 0)
            {
                string left = trackId.Substring(0, sep);
                string right = sep + 2 < trackId.Length ? trackId.Substring(sep + 2) : "";
                trackName = HumanizeSlug(left);
                artistName = HumanizeSlug(right);
                if (string.IsNullOrEmpty(trackName)) trackName = trackId;
                return;
            }

            string[] parts = trackId.Split(new[] { " - ", " — ", "|" }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                trackName = parts[0].Trim();
                artistName = parts[1].Trim();
            }
        }

        private static string HumanizeSlug(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = LeadingCountRegex.Replace(raw.Trim(), "").Trim();
            if (!s.Contains(" ") && (s.Contains("-") || s == s.ToLowerInvariant()))
            {
                s = s.Replace("---", " - ").Replace("-", " ");
                s = SpaceRegex.Replace(s, " ").Trim();
                s = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());
            }
            return s;
        }
    }
}
