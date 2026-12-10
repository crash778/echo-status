using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class WrappedTrackStat
    {
        public string TrackId { get; set; }
        public string TrackName { get; set; }
        public string ArtistName { get; set; }
        public int PlayCount { get; set; }
        public long ListenedMs { get; set; }
        public long LastPlayedMs { get; set; }
    }

    public sealed class WrappedArtistStat
    {
        public string ArtistName { get; set; }
        public int PlayCount { get; set; }
        public long ListenedMs { get; set; }
    }

    public sealed class WrappedGameStat
    {
        public string GameName { get; set; }
        public long PlayedMs { get; set; }
        public long LastPlayedMs { get; set; }
    }

    public sealed class WrappedSummary
    {
        public int TotalPlays { get; set; }
        public int TotalUniqueTracks { get; set; }
        public int TotalUniqueArtists { get; set; }
        public long TotalListeningMs { get; set; }
        public long TotalGameMs { get; set; }
        public List<WrappedTrackStat> TopTracks { get; set; }
        public List<WrappedArtistStat> TopArtists { get; set; }
        public List<WrappedGameStat> TopGames { get; set; }
    }

    /// <summary>
    /// Armazena quantas vezes cada musica foi ouvida em %APPDATA%\EchoStatus\playcounts.json
    /// e metricas detalhadas de tempo para o resumo Echo Wrapped em wrapped_stats.json.
    /// </summary>
    public static class PlayHistory
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        private static readonly object _lock = new object();
        private static Dictionary<string, int> _counts;
        private static Dictionary<string, WrappedTrackStat> _trackStats;
        private static Dictionary<string, WrappedGameStat> _gameStats;
        private static long _lastWrappedSaveMs;

        public static string HistoryFilePath
        {
            get { return Path.Combine(TokenVault.ConfigDir, "playcounts.json"); }
        }

        public static string WrappedFilePath
        {
            get { return Path.Combine(TokenVault.ConfigDir, "wrapped_stats.json"); }
        }

        public static void ResetCacheForTests()
        {
            lock (_lock)
            {
                _counts = null;
                _trackStats = null;
                _gameStats = null;
                _lastWrappedSaveMs = 0;
            }
        }

        public static int GetCount(string trackId)
        {
            if (string.IsNullOrWhiteSpace(trackId)) return 0;
            lock (_lock)
            {
                EnsureLoaded();
                int count;
                return _counts.TryGetValue(trackId, out count) ? count : 0;
            }
        }

        public static int RecordPlay(string trackId)
        {
            return RecordPlayWithMeta(trackId, "", "");
        }

        public static int RecordPlayWithMeta(string trackId, string trackName, string artistName)
        {
            if (string.IsNullOrWhiteSpace(trackId)) return 0;
            if (MediaSessionFilter.IsIgnoredStoredTrack(trackId, trackName, artistName)) return 0;
            lock (_lock)
            {
                EnsureLoaded();
                int current;
                _counts.TryGetValue(trackId, out current);
                current++;
                _counts[trackId] = current;

                WrappedTrackStat st = GetOrCreateTrackStatLocked(trackId, trackName, artistName);
                st.PlayCount = Math.Max(st.PlayCount + 1, current);
                st.LastPlayedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

                SaveInternal();
                SaveWrappedInternal(true);
                return current;
            }
        }

        public static void AddListeningTimeMs(string trackId, string trackName, string artistName, long deltaMs)
        {
            if (string.IsNullOrWhiteSpace(trackId) || deltaMs <= 0) return;
            if (MediaSessionFilter.IsIgnoredStoredTrack(trackId, trackName, artistName)) return;
            long clamped = Math.Max(0, Math.Min(10000L, deltaMs));
            if (clamped <= 0) return;

            lock (_lock)
            {
                EnsureLoaded();
                WrappedTrackStat st = GetOrCreateTrackStatLocked(trackId, trackName, artistName);
                st.ListenedMs += clamped;
                st.LastPlayedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                SaveWrappedInternal(false);
            }
        }

        public static void AddGameTimeMs(string gameName, long deltaMs)
        {
            if (string.IsNullOrWhiteSpace(gameName) || deltaMs <= 0) return;
            long clamped = Math.Max(0, Math.Min(10000L, deltaMs));
            if (clamped <= 0) return;

            string key = gameName.Trim();
            lock (_lock)
            {
                EnsureLoaded();
                WrappedGameStat gs;
                if (!_gameStats.TryGetValue(key, out gs))
                {
                    gs = new WrappedGameStat { GameName = key };
                    _gameStats[key] = gs;
                }
                gs.PlayedMs += clamped;
                gs.LastPlayedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                SaveWrappedInternal(false);
            }
        }

        public static Dictionary<string, int> GetAllCounts()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return new Dictionary<string, int>(_counts, StringComparer.OrdinalIgnoreCase);
            }
        }

        public static WrappedSummary GetWrappedSummary()
        {
            lock (_lock)
            {
                EnsureLoaded();
                var merged = new Dictionary<string, WrappedTrackStat>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in _trackStats)
                {
                    merged[kv.Key] = new WrappedTrackStat
                    {
                        TrackId = kv.Value.TrackId ?? kv.Key,
                        TrackName = kv.Value.TrackName ?? "",
                        ArtistName = kv.Value.ArtistName ?? "",
                        PlayCount = kv.Value.PlayCount,
                        ListenedMs = kv.Value.ListenedMs,
                        LastPlayedMs = kv.Value.LastPlayedMs
                    };
                }
                foreach (var kv in _counts)
                {
                    WrappedTrackStat st;
                    if (!merged.TryGetValue(kv.Key, out st))
                    {
                        string tName, aName;
                        ParseFallbackTrackId(kv.Key, out tName, out aName);
                        st = new WrappedTrackStat
                        {
                            TrackId = kv.Key,
                            TrackName = tName,
                            ArtistName = aName,
                            PlayCount = kv.Value,
                            ListenedMs = 0,
                            LastPlayedMs = 0
                        };
                        merged[kv.Key] = st;
                    }
                    else
                    {
                        if (kv.Value > st.PlayCount) st.PlayCount = kv.Value;
                        if (string.IsNullOrWhiteSpace(st.TrackName))
                        {
                            string tName, aName;
                            ParseFallbackTrackId(kv.Key, out tName, out aName);
                            st.TrackName = tName;
                            if (string.IsNullOrWhiteSpace(st.ArtistName)) st.ArtistName = aName;
                        }
                    }
                }

                int totalPlays = 0;
                long totalListeningMs = 0;
                var artistMap = new Dictionary<string, WrappedArtistStat>(StringComparer.OrdinalIgnoreCase);
                var trackList = new List<WrappedTrackStat>(merged.Count);
                foreach (WrappedTrackStat t in merged.Values)
                {
                    totalPlays += t.PlayCount;
                    totalListeningMs += t.ListenedMs;
                    trackList.Add(t);

                    string artistKey = !string.IsNullOrWhiteSpace(t.ArtistName) ? t.ArtistName.Trim() : "";
                    if (!string.IsNullOrEmpty(artistKey))
                    {
                        WrappedArtistStat art;
                        if (!artistMap.TryGetValue(artistKey, out art))
                        {
                            art = new WrappedArtistStat { ArtistName = artistKey };
                            artistMap[artistKey] = art;
                        }
                        art.PlayCount += t.PlayCount;
                        art.ListenedMs += t.ListenedMs;
                    }
                }

                trackList.Sort(delegate(WrappedTrackStat a, WrappedTrackStat b)
                {
                    int c = b.ListenedMs.CompareTo(a.ListenedMs);
                    return c != 0 ? c : b.PlayCount.CompareTo(a.PlayCount);
                });
                if (trackList.Count > 20) trackList.RemoveRange(20, trackList.Count - 20);

                var artistList = new List<WrappedArtistStat>(artistMap.Values);
                artistList.Sort(delegate(WrappedArtistStat a, WrappedArtistStat b)
                {
                    int c = b.ListenedMs.CompareTo(a.ListenedMs);
                    return c != 0 ? c : b.PlayCount.CompareTo(a.PlayCount);
                });
                if (artistList.Count > 15) artistList.RemoveRange(15, artistList.Count - 15);

                long totalGameMs = 0;
                var gameList = new List<WrappedGameStat>(_gameStats.Count);
                foreach (WrappedGameStat g in _gameStats.Values)
                {
                    totalGameMs += g.PlayedMs;
                    gameList.Add(new WrappedGameStat
                    {
                        GameName = g.GameName,
                        PlayedMs = g.PlayedMs,
                        LastPlayedMs = g.LastPlayedMs
                    });
                }
                gameList.Sort(delegate(WrappedGameStat a, WrappedGameStat b)
                {
                    return b.PlayedMs.CompareTo(a.PlayedMs);
                });
                if (gameList.Count > 15) gameList.RemoveRange(15, gameList.Count - 15);

                return new WrappedSummary
                {
                    TotalPlays = totalPlays,
                    TotalUniqueTracks = merged.Count,
                    TotalUniqueArtists = artistMap.Count,
                    TotalListeningMs = totalListeningMs,
                    TotalGameMs = totalGameMs,
                    TopTracks = trackList,
                    TopArtists = artistList,
                    TopGames = gameList
                };
            }
        }

        private static WrappedTrackStat GetOrCreateTrackStatLocked(string trackId, string trackName, string artistName)
        {
            WrappedTrackStat st;
            if (!_trackStats.TryGetValue(trackId, out st))
            {
                string fName, fArt;
                ParseFallbackTrackId(trackId, out fName, out fArt);
                st = new WrappedTrackStat
                {
                    TrackId = trackId,
                    TrackName = !string.IsNullOrWhiteSpace(trackName) ? trackName.Trim() : fName,
                    ArtistName = !string.IsNullOrWhiteSpace(artistName) ? artistName.Trim() : fArt
                };
                _trackStats[trackId] = st;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(trackName)) st.TrackName = trackName.Trim();
                if (!string.IsNullOrWhiteSpace(artistName)) st.ArtistName = artistName.Trim();
            }
            return st;
        }

        private static void ParseFallbackTrackId(string trackId, out string trackName, out string artistName)
        {
            MediaSessionFilter.HumanizeTrackId(trackId, out trackName, out artistName);
        }

        public static bool RemoveTrack(string trackId)
        {
            if (string.IsNullOrWhiteSpace(trackId)) return false;
            lock (_lock)
            {
                EnsureLoaded();
                bool removed = _counts.Remove(trackId);
                if (_trackStats.Remove(trackId)) removed = true;
                if (removed)
                {
                    SaveInternal();
                    SaveWrappedInternal(true);
                }
                return removed;
            }
        }

        public static int RemoveArtist(string artistName)
        {
            if (string.IsNullOrWhiteSpace(artistName)) return 0;
            string target = artistName.Trim();
            lock (_lock)
            {
                EnsureLoaded();
                var toRemove = new List<string>();
                foreach (var kv in _trackStats)
                {
                    string a = (kv.Value != null ? kv.Value.ArtistName : "") ?? "";
                    if (string.Equals(a.Trim(), target, StringComparison.OrdinalIgnoreCase))
                    {
                        toRemove.Add(kv.Key);
                    }
                }
                foreach (var kv in _counts)
                {
                    if (toRemove.Contains(kv.Key)) continue;
                    string fName, fArt;
                    ParseFallbackTrackId(kv.Key, out fName, out fArt);
                    if (string.Equals((fArt ?? "").Trim(), target, StringComparison.OrdinalIgnoreCase))
                    {
                        toRemove.Add(kv.Key);
                    }
                }
                if (toRemove.Count == 0) return 0;
                foreach (string k in toRemove)
                {
                    _counts.Remove(k);
                    _trackStats.Remove(k);
                }
                SaveInternal();
                SaveWrappedInternal(true);
                return toRemove.Count;
            }
        }

        public static int PurgeIgnoredNonMusic()
        {
            lock (_lock)
            {
                EnsureLoaded();
                return PurgeIgnoredNonMusicLocked(true);
            }
        }

        private static int PurgeIgnoredNonMusicLocked(bool saveIfChanged)
        {
            var toRemove = new List<string>();
            foreach (var kv in _counts)
            {
                WrappedTrackStat meta;
                _trackStats.TryGetValue(kv.Key, out meta);
                string tName = meta != null ? meta.TrackName : "";
                string aName = meta != null ? meta.ArtistName : "";
                long listened = meta != null ? meta.ListenedMs : 0;
                int plays = meta != null ? Math.Max(meta.PlayCount, kv.Value) : kv.Value;
                if (MediaSessionFilter.IsIgnoredStoredTrack(kv.Key, tName, aName, listened, plays))
                {
                    toRemove.Add(kv.Key);
                }
            }
            foreach (var kv in _trackStats)
            {
                if (MediaSessionFilter.IsIgnoredStoredTrack(kv.Key, kv.Value.TrackName, kv.Value.ArtistName, kv.Value.ListenedMs, kv.Value.PlayCount) &&
                    !toRemove.Contains(kv.Key))
                {
                    toRemove.Add(kv.Key);
                }
            }

            if (toRemove.Count == 0) return 0;
            foreach (string k in toRemove)
            {
                _counts.Remove(k);
                _trackStats.Remove(k);
            }
            if (saveIfChanged)
            {
                SaveInternal();
                SaveWrappedInternal(true);
            }
            return toRemove.Count;
        }

        private static void EnsureLoaded()
        {
            if (_counts == null)
            {
                _counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (File.Exists(HistoryFilePath))
                    {
                        string raw = File.ReadAllText(HistoryFilePath, Encoding.UTF8);
                        var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                        if (dict != null)
                        {
                            foreach (var kv in dict)
                            {
                                int val;
                                if (kv.Value != null && int.TryParse(kv.Value.ToString(), out val) && val > 0)
                                {
                                    _counts[kv.Key] = val;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            if (_trackStats == null || _gameStats == null)
            {
                _trackStats = new Dictionary<string, WrappedTrackStat>(StringComparer.OrdinalIgnoreCase);
                _gameStats = new Dictionary<string, WrappedGameStat>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (File.Exists(WrappedFilePath))
                    {
                        string raw = File.ReadAllText(WrappedFilePath, Encoding.UTF8);
                        var doc = Json.Deserialize<Dictionary<string, object>>(raw);
                        if (doc != null)
                        {
                            var tracksObj = doc.ContainsKey("tracks") ? doc["tracks"] as Dictionary<string, object> : null;
                            if (tracksObj != null)
                            {
                                foreach (var kv in tracksObj)
                                {
                                    var row = kv.Value as Dictionary<string, object>;
                                    if (row == null) continue;
                                    _trackStats[kv.Key] = new WrappedTrackStat
                                    {
                                        TrackId = kv.Key,
                                        TrackName = row.ContainsKey("trackName") ? Convert.ToString(row["trackName"]) : "",
                                        ArtistName = row.ContainsKey("artistName") ? Convert.ToString(row["artistName"]) : "",
                                        PlayCount = row.ContainsKey("playCount") ? SafeInt(row["playCount"]) : 0,
                                        ListenedMs = row.ContainsKey("listenedMs") ? SafeLong(row["listenedMs"]) : 0,
                                        LastPlayedMs = row.ContainsKey("lastPlayedMs") ? SafeLong(row["lastPlayedMs"]) : 0
                                    };
                                }
                            }
                            var gamesObj = doc.ContainsKey("games") ? doc["games"] as Dictionary<string, object> : null;
                            if (gamesObj != null)
                            {
                                foreach (var kv in gamesObj)
                                {
                                    var row = kv.Value as Dictionary<string, object>;
                                    if (row == null) continue;
                                    _gameStats[kv.Key] = new WrappedGameStat
                                    {
                                        GameName = kv.Key,
                                        PlayedMs = row.ContainsKey("playedMs") ? SafeLong(row["playedMs"]) : 0,
                                        LastPlayedMs = row.ContainsKey("lastPlayedMs") ? SafeLong(row["lastPlayedMs"]) : 0
                                    };
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            if (PurgeIgnoredNonMusicLocked(false) > 0)
            {
                SaveInternal();
                SaveWrappedInternal(true);
            }
        }

        private static int SafeInt(object v)
        {
            if (v == null) return 0;
            try { return Convert.ToInt32(v); } catch { return 0; }
        }

        private static long SafeLong(object v)
        {
            if (v == null) return 0;
            try { return Convert.ToInt64(v); } catch { return 0; }
        }

        private static void SaveInternal()
        {
            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                var plain = new Dictionary<string, object>();
                foreach (var kv in _counts)
                {
                    plain[kv.Key] = kv.Value;
                }
                File.WriteAllText(HistoryFilePath, Json.Serialize(plain), Encoding.UTF8);
            }
            catch { }
        }

        private static void SaveWrappedInternal(bool force)
        {
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!force && (nowMs - _lastWrappedSaveMs) < 15000) return;
            _lastWrappedSaveMs = nowMs;

            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                var tracksOut = new Dictionary<string, object>();
                foreach (var kv in _trackStats)
                {
                    tracksOut[kv.Key] = new Dictionary<string, object>
                    {
                        { "trackName", kv.Value.TrackName ?? "" },
                        { "artistName", kv.Value.ArtistName ?? "" },
                        { "playCount", kv.Value.PlayCount },
                        { "listenedMs", kv.Value.ListenedMs },
                        { "lastPlayedMs", kv.Value.LastPlayedMs }
                    };
                }
                var gamesOut = new Dictionary<string, object>();
                foreach (var kv in _gameStats)
                {
                    gamesOut[kv.Key] = new Dictionary<string, object>
                    {
                        { "playedMs", kv.Value.PlayedMs },
                        { "lastPlayedMs", kv.Value.LastPlayedMs }
                    };
                }
                File.WriteAllText(WrappedFilePath, Json.Serialize(new Dictionary<string, object>
                {
                    { "tracks", tracksOut },
                    { "games", gamesOut }
                }), Encoding.UTF8);
            }
            catch { }
        }
    }
}
