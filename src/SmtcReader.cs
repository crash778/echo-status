using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;

namespace DiscordLyricsStatus
{
    public sealed class TrackInfo
    {
        public bool IsPlaying { get; set; }
        public string TrackId { get; set; }
        public string TrackName { get; set; }
        public string ArtistName { get; set; }
        public string AlbumName { get; set; }
        public long ProgressMs { get; set; }
        public long DurationMs { get; set; }
        public string SourceApp { get; set; }
    }

    /// <summary>
    /// Leitor nativo do Windows SMTC (System Media Transport Controls) via WinRT em memoria,
    /// sem precisar executar processos powershell.exe a cada segundo.
    /// </summary>
    public static class SmtcReader
    {
        private static GlobalSystemMediaTransportControlsSessionManager _manager;
        private static readonly Regex SpaceRegex = new Regex(@"\s+", RegexOptions.Compiled);

        private static Task<T> AwaitWinRt<T>(IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = delegate(IAsyncOperation<T> info, AsyncStatus status)
            {
                if (status == AsyncStatus.Completed)
                {
                    try
                    {
                        tcs.TrySetResult(info.GetResults());
                    }
                    catch (Exception ex)
                    {
                        tcs.TrySetException(ex);
                    }
                }
                else if (status == AsyncStatus.Canceled)
                {
                    tcs.TrySetCanceled();
                }
                else
                {
                    tcs.TrySetException(info.ErrorCode ?? new Exception("Erro WinRT SMTC: " + status));
                }
            };
            return tcs.Task;
        }

        private static async Task<GlobalSystemMediaTransportControlsSessionManager> GetManagerAsync()
        {
            if (_manager == null)
            {
                _manager = await AwaitWinRt(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            }
            return _manager;
        }

        public static string MakeTrackId(string title, string artist)
        {
            string raw = string.Format("{0}::{1}", title ?? "", artist ?? "").ToLowerInvariant();
            return SpaceRegex.Replace(raw, "-");
        }

        private static int SessionPriority(GlobalSystemMediaTransportControlsSession s, GlobalSystemMediaTransportControlsSession current)
        {
            if (s == null) return 0;
            string appId = s.SourceAppUserModelId ?? "";
            bool isPlaying = false;
            try
            {
                var pb = s.GetPlaybackInfo();
                isPlaying = pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
            catch
            {
            }

            int score = isPlaying ? 100 : 0;
            if (appId.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0) score += 50;
            else if (MediaSessionFilter.IsDedicatedMusicPlayer(appId)) score += 35;
            else if (!MediaSessionFilter.IsBrowserApp(appId)) score += 15;
            if (current != null && string.Equals(s.SourceAppUserModelId, current.SourceAppUserModelId, StringComparison.OrdinalIgnoreCase))
            {
                score += 5;
            }
            return score;
        }

        private static GlobalSystemMediaTransportControlsSession GetPreferredSession(
            GlobalSystemMediaTransportControlsSessionManager mgr)
        {
            if (mgr == null) return null;
            GlobalSystemMediaTransportControlsSession current = null;
            try { current = mgr.GetCurrentSession(); } catch { }
            var sessions = mgr.GetSessions();
            GlobalSystemMediaTransportControlsSession best = null;
            int bestScore = int.MinValue;
            if (sessions != null)
            {
                foreach (var s in sessions)
                {
                    if (s == null) continue;
                    int sc = SessionPriority(s, current);
                    if (sc > bestScore)
                    {
                        bestScore = sc;
                        best = s;
                    }
                }
            }
            return best ?? current;
        }

        public static async Task<TrackInfo> GetCurrentTrackAsync()
        {
            GlobalSystemMediaTransportControlsSessionManager mgr = await GetManagerAsync();
            if (mgr == null) return null;

            GlobalSystemMediaTransportControlsSession current = null;
            try { current = mgr.GetCurrentSession(); } catch { }

            var candidates = new List<GlobalSystemMediaTransportControlsSession>();
            var sessions = mgr.GetSessions();
            if (sessions != null)
            {
                foreach (var s in sessions)
                {
                    if (s != null) candidates.Add(s);
                }
            }
            if (candidates.Count == 0 && current != null)
            {
                candidates.Add(current);
            }
            if (candidates.Count == 0) return null;

            candidates.Sort(delegate(GlobalSystemMediaTransportControlsSession a, GlobalSystemMediaTransportControlsSession b)
            {
                return SessionPriority(b, current).CompareTo(SessionPriority(a, current));
            });

            foreach (var selected in candidates)
            {
                GlobalSystemMediaTransportControlsSessionMediaProperties props;
                try
                {
                    props = await AwaitWinRt(selected.TryGetMediaPropertiesAsync());
                }
                catch
                {
                    continue;
                }

                if (props == null || string.IsNullOrWhiteSpace(props.Title))
                {
                    continue;
                }

                string appId = selected.SourceAppUserModelId ?? "";
                string title = props.Title ?? "";
                string artist = props.Artist ?? "";
                string album = props.AlbumTitle ?? "";
                bool isVideo = false;
                try
                {
                    if (props.PlaybackType.HasValue && props.PlaybackType.Value == MediaPlaybackType.Video)
                    {
                        isVideo = true;
                    }
                }
                catch
                {
                }

                var pb = selected.GetPlaybackInfo();
                var tl = selected.GetTimelineProperties();

                bool isPlaying = pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                long posMs = tl != null ? (long)tl.Position.TotalMilliseconds : 0;
                long durMs = tl != null ? (long)tl.EndTime.TotalMilliseconds : 0;

                if (MediaSessionFilter.IsIgnoredNonMusic(appId, title, artist, album, isVideo, durMs))
                {
                    continue;
                }

                long ageMs = 0;
                if (tl != null && tl.LastUpdatedTime > DateTimeOffset.MinValue.AddYears(10))
                {
                    long lastUpdatedMs = tl.LastUpdatedTime.ToUnixTimeMilliseconds();
                    if (lastUpdatedMs > 0)
                    {
                        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        ageMs = Math.Max(0, nowMs - lastUpdatedMs);
                    }
                }

                long rawProgress = isPlaying ? posMs + ageMs : posMs;
                long progressMs = durMs > 0
                    ? Math.Min(Math.Max(0, rawProgress), durMs)
                    : Math.Max(0, rawProgress);

                return new TrackInfo
                {
                    IsPlaying = isPlaying,
                    TrackId = MakeTrackId(title, artist),
                    TrackName = title,
                    ArtistName = artist,
                    AlbumName = album,
                    ProgressMs = progressMs,
                    DurationMs = durMs,
                    SourceApp = appId
                };
            }

            return null;
        }

        public static async Task<bool> SendCommandAsync(string command)
        {
            string cmd = (command ?? "").Trim().ToLowerInvariant();
            if (cmd != "prev" && cmd != "playpause" && cmd != "next") return false;
            try
            {
                GlobalSystemMediaTransportControlsSessionManager mgr = await GetManagerAsync();
                GlobalSystemMediaTransportControlsSession session = GetPreferredSession(mgr);
                if (session == null) return false;

                if (cmd == "prev")
                {
                    return await AwaitWinRt(session.TrySkipPreviousAsync());
                }
                if (cmd == "next")
                {
                    return await AwaitWinRt(session.TrySkipNextAsync());
                }
                return await AwaitWinRt(session.TryTogglePlayPauseAsync());
            }
            catch
            {
                return false;
            }
        }
    }
}
