using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class CustomLyricEntry
    {
        public string TrackId { get; set; }
        public string TrackName { get; set; }
        public string ArtistName { get; set; }
        public string Source { get; set; }
        public bool IsSynced { get; set; }
        public string RawText { get; set; }
        public string UpdatedAt { get; set; }
    }

    /// <summary>
    /// Salva letras personalizadas ou escolhidas pelo usuario por faixa em
    /// %APPDATA%\EchoStatus\custom_lyrics.json para musicas sem letra automatica.
    /// </summary>
    public static class CustomLyricsStore
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        private static readonly object _lock = new object();

        public static string CustomLyricsFilePath
        {
            get { return Path.Combine(TokenVault.ConfigDir, "custom_lyrics.json"); }
        }

        public static CustomLyricEntry Get(string trackId)
        {
            string key = NormalizeKey(trackId);
            if (string.IsNullOrEmpty(key)) return null;

            lock (_lock)
            {
                var map = LoadMapInternal();
                CustomLyricEntry entry;
                return map.TryGetValue(key, out entry) ? Clone(entry) : null;
            }
        }

        public static bool HasCustom(string trackId)
        {
            return Get(trackId) != null;
        }

        public static bool SaveFromRawText(
            string trackId,
            string trackName,
            string artistName,
            long durationMs,
            string source,
            string rawText,
            out bool isSynced,
            out int lineCount)
        {
            isSynced = false;
            lineCount = 0;
            if (string.IsNullOrWhiteSpace(trackId) || string.IsNullOrWhiteSpace(rawText))
            {
                return false;
            }

            List<LyricLine> parsed = LyricsClient.ParseLrc(rawText);
            isSynced = parsed.Count > 0;
            if (!isSynced)
            {
                parsed = LyricsClient.EstimateTimedLyricsFromPlain(rawText, durationMs);
            }
            if (parsed.Count == 0)
            {
                return false;
            }

            lineCount = parsed.Count;
            Save(trackId, trackName, artistName, source, isSynced, rawText);
            return true;
        }

        public static void Save(string trackId, string trackName, string artistName, string source, bool isSynced, string rawText)
        {
            string key = NormalizeKey(trackId);
            if (string.IsNullOrEmpty(key) || string.IsNullOrWhiteSpace(rawText)) return;

            lock (_lock)
            {
                var map = LoadMapInternal();
                map[key] = new CustomLyricEntry
                {
                    TrackId = trackId.Trim(),
                    TrackName = (trackName ?? "").Trim(),
                    ArtistName = (artistName ?? "").Trim(),
                    Source = string.IsNullOrWhiteSpace(source) ? "Personalizada" : source.Trim(),
                    IsSynced = isSynced,
                    RawText = rawText.Trim(),
                    UpdatedAt = DateTime.UtcNow.ToString("o")
                };
                SaveMapInternal(map);
            }
        }

        public static bool Remove(string trackId)
        {
            string key = NormalizeKey(trackId);
            if (string.IsNullOrEmpty(key)) return false;

            lock (_lock)
            {
                var map = LoadMapInternal();
                if (!map.Remove(key)) return false;
                SaveMapInternal(map);
                return true;
            }
        }

        private static string NormalizeKey(string trackId)
        {
            return string.IsNullOrWhiteSpace(trackId) ? "" : trackId.Trim().ToLowerInvariant();
        }

        private static Dictionary<string, CustomLyricEntry> LoadMapInternal()
        {
            var map = new Dictionary<string, CustomLyricEntry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(CustomLyricsFilePath)) return map;
                string raw = File.ReadAllText(CustomLyricsFilePath, Encoding.UTF8);
                var parsed = Json.Deserialize<Dictionary<string, object>>(raw);
                if (parsed == null) return map;
                foreach (var kv in parsed)
                {
                    var d = kv.Value as Dictionary<string, object>;
                    if (d == null) continue;
                    map[kv.Key] = new CustomLyricEntry
                    {
                        TrackId = GetStr(d, "TrackId"),
                        TrackName = GetStr(d, "TrackName"),
                        ArtistName = GetStr(d, "ArtistName"),
                        Source = GetStr(d, "Source"),
                        IsSynced = GetBool(d, "IsSynced"),
                        RawText = GetStr(d, "RawText"),
                        UpdatedAt = GetStr(d, "UpdatedAt")
                    };
                }
            }
            catch
            {
            }
            return map;
        }

        private static void SaveMapInternal(Dictionary<string, CustomLyricEntry> map)
        {
            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                File.WriteAllText(CustomLyricsFilePath, Json.Serialize(map), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static CustomLyricEntry Clone(CustomLyricEntry e)
        {
            return new CustomLyricEntry
            {
                TrackId = e.TrackId,
                TrackName = e.TrackName,
                ArtistName = e.ArtistName,
                Source = e.Source,
                IsSynced = e.IsSynced,
                RawText = e.RawText,
                UpdatedAt = e.UpdatedAt
            };
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v != null ? v.ToString() : "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            object v;
            bool b;
            return d != null && d.TryGetValue(key, out v) && v != null && bool.TryParse(v.ToString(), out b) && b;
        }
    }
}
