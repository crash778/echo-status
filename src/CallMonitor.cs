using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class CallMonitorTarget
    {
        public string UserId { get; set; }
        public string Label { get; set; }
        public long AddedAtMs { get; set; }
    }

    public sealed class CallMonitorEvent
    {
        public string Id { get; set; }
        public string Source { get; set; }
        public string UserId { get; set; }
        public string DisplayName { get; set; }
        public string EventType { get; set; }
        public string GuildName { get; set; }
        public string ChannelName { get; set; }
        public long TimestampMs { get; set; }
    }

    public sealed class CallMonitorSession
    {
        public string Key { get; set; }
        public string Source { get; set; }
        public string UserId { get; set; }
        public string DisplayName { get; set; }
        public string GuildId { get; set; }
        public string GuildName { get; set; }
        public string ChannelId { get; set; }
        public string ChannelName { get; set; }
        public bool SelfMute { get; set; }
        public bool SelfDeaf { get; set; }
        public bool SelfVideo { get; set; }
        public bool SelfStream { get; set; }
        public long StartedAtMs { get; set; }
    }

    /// <summary>
    /// Monitor de Calls em tempo real para salas EchoStatus e servidores Discord via Gateway WebSocket.
    /// Somente leitura de VOICE_STATE_UPDATE, sem envio de mensagens ou automacoes.
    /// </summary>
    public sealed class CallMonitor : IDisposable
    {
        private const string DefaultGatewayUrl = "wss://gateway.discord.gg/?v=9&encoding=json";
        private static readonly Regex SnowflakeRegex = new Regex(@"^\d{15,22}$", RegexOptions.Compiled);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16777216 };

        private readonly string _gatewayUrl;
        private readonly object _lock = new object();
        private readonly List<CallMonitorTarget> _targets = new List<CallMonitorTarget>();
        private readonly List<CallMonitorEvent> _events = new List<CallMonitorEvent>();
        private readonly Dictionary<string, CallMonitorSession> _sessions = new Dictionary<string, CallMonitorSession>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _guildNames = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _channelNames = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _userNames = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool[]> _roomPeerStates = new Dictionary<string, bool[]>(StringComparer.Ordinal);
        private string _lastRoomCode = "";

        private CancellationTokenSource _gwCts;
        private ClientWebSocket _ws;
        private bool _discordEnabled;
        private bool _discordConnected;
        private string _discordStatus = "Desconectado";
        private bool _watchAllGuildUsers = true;
        private string _lastConfigDirLoaded;

        public CallMonitor(string gatewayUrlOverride = null)
        {
            _gatewayUrl = string.IsNullOrWhiteSpace(gatewayUrlOverride)
                ? DefaultGatewayUrl
                : gatewayUrlOverride.Trim();
            EnsureLoadedLocked();
        }

        private static string StorePath
        {
            get { return Path.Combine(TokenVault.ConfigDir, "call_monitor.json"); }
        }

        public void Dispose()
        {
            StopDiscordGateway();
        }

        private void EnsureLoadedLocked()
        {
            string p = StorePath;
            if (string.Equals(_lastConfigDirLoaded, p, StringComparison.OrdinalIgnoreCase)) return;
            _lastConfigDirLoaded = p;
            _targets.Clear();
            _events.Clear();
            try
            {
                if (!File.Exists(p)) return;
                var root = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(p, Encoding.UTF8));
                if (root == null) return;
                if (root.ContainsKey("watchAll")) _watchAllGuildUsers = Convert.ToBoolean(root["watchAll"]);
                if (root.ContainsKey("targets") && root["targets"] is System.Collections.IList)
                {
                    foreach (object o in (System.Collections.IList)root["targets"])
                    {
                        var d = o as Dictionary<string, object>;
                        if (d == null) continue;
                        string uid = GetStr(d, "userId");
                        if (!SnowflakeRegex.IsMatch(uid)) continue;
                        _targets.Add(new CallMonitorTarget
                        {
                            UserId = uid,
                            Label = GetStr(d, "label", uid),
                            AddedAtMs = GetLong(d, "addedAtMs")
                        });
                    }
                }
                if (root.ContainsKey("events") && root["events"] is System.Collections.IList)
                {
                    foreach (object o in (System.Collections.IList)root["events"])
                    {
                        var d = o as Dictionary<string, object>;
                        if (d == null) continue;
                        _events.Add(new CallMonitorEvent
                        {
                            Id = GetStr(d, "id"),
                            Source = GetStr(d, "source", "Discord"),
                            UserId = GetStr(d, "userId"),
                            DisplayName = GetStr(d, "displayName"),
                            EventType = GetStr(d, "eventType"),
                            GuildName = GetStr(d, "guildName"),
                            ChannelName = GetStr(d, "channelName"),
                            TimestampMs = GetLong(d, "timestampMs")
                        });
                    }
                }
            }
            catch
            {
            }
        }

        private void PersistLocked()
        {
            try
            {
                string p = StorePath;
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                var tList = new List<Dictionary<string, object>>();
                foreach (var t in _targets)
                {
                    tList.Add(new Dictionary<string, object>
                    {
                        { "userId", t.UserId },
                        { "label", t.Label ?? t.UserId },
                        { "addedAtMs", t.AddedAtMs }
                    });
                }
                var eList = new List<Dictionary<string, object>>();
                for (int i = 0; i < Math.Min(120, _events.Count); i++)
                {
                    var ev = _events[i];
                    eList.Add(new Dictionary<string, object>
                    {
                        { "id", ev.Id },
                        { "source", ev.Source },
                        { "userId", ev.UserId },
                        { "displayName", ev.DisplayName },
                        { "eventType", ev.EventType },
                        { "guildName", ev.GuildName },
                        { "channelName", ev.ChannelName },
                        { "timestampMs", ev.TimestampMs }
                    });
                }
                File.WriteAllText(p, Json.Serialize(new Dictionary<string, object>
                {
                    { "watchAll", _watchAllGuildUsers },
                    { "targets", tList },
                    { "events", eList }
                }), Encoding.UTF8);
            }
            catch
            {
            }
        }

        public Dictionary<string, object> GetSnapshot()
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                var targetList = new List<Dictionary<string, object>>();
                foreach (var t in _targets)
                {
                    targetList.Add(new Dictionary<string, object>
                    {
                        { "userId", t.UserId },
                        { "label", t.Label ?? t.UserId },
                        { "addedAtMs", t.AddedAtMs }
                    });
                }
                var sessList = new List<Dictionary<string, object>>();
                foreach (var s in _sessions.Values)
                {
                    sessList.Add(new Dictionary<string, object>
                    {
                        { "key", s.Key },
                        { "source", s.Source },
                        { "userId", s.UserId },
                        { "displayName", s.DisplayName },
                        { "guildId", s.GuildId ?? "" },
                        { "guildName", s.GuildName ?? "" },
                        { "channelId", s.ChannelId ?? "" },
                        { "channelName", s.ChannelName ?? "" },
                        { "selfMute", s.SelfMute },
                        { "selfDeaf", s.SelfDeaf },
                        { "selfVideo", s.SelfVideo },
                        { "selfStream", s.SelfStream },
                        { "startedAtMs", s.StartedAtMs }
                    });
                }
                var evList = new List<Dictionary<string, object>>();
                foreach (var ev in _events)
                {
                    evList.Add(new Dictionary<string, object>
                    {
                        { "id", ev.Id },
                        { "source", ev.Source },
                        { "userId", ev.UserId },
                        { "displayName", ev.DisplayName },
                        { "eventType", ev.EventType },
                        { "guildName", ev.GuildName },
                        { "channelName", ev.ChannelName },
                        { "timestampMs", ev.TimestampMs }
                    });
                }
                return new Dictionary<string, object>
                {
                    { "ok", true },
                    { "discordRunning", _discordEnabled },
                    { "discordConnected", _discordConnected },
                    { "discordStatus", _discordStatus },
                    { "watchAll", _watchAllGuildUsers },
                    { "targets", targetList },
                    { "activeSessions", sessList },
                    { "events", evList }
                };
            }
        }

        public void AddTarget(string userId, string label = "")
        {
            string uid = (userId ?? "").Trim();
            if (!SnowflakeRegex.IsMatch(uid)) throw new InvalidOperationException("Informe um User ID do Discord valido.");
            lock (_lock)
            {
                EnsureLoadedLocked();
                var existing = _targets.Find(delegate(CallMonitorTarget t) { return t.UserId == uid; });
                if (existing != null)
                {
                    if (!string.IsNullOrWhiteSpace(label)) existing.Label = label.Trim();
                }
                else
                {
                    _targets.Add(new CallMonitorTarget
                    {
                        UserId = uid,
                        Label = string.IsNullOrWhiteSpace(label) ? uid : label.Trim(),
                        AddedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                    });
                }
                PersistLocked();
            }
        }

        public bool RemoveTarget(string userId)
        {
            string uid = (userId ?? "").Trim();
            lock (_lock)
            {
                EnsureLoadedLocked();
                int removed = _targets.RemoveAll(delegate(CallMonitorTarget t) { return t.UserId == uid; });
                if (removed > 0) PersistLocked();
                return removed > 0;
            }
        }

        public void SetWatchAll(bool watchAll)
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                _watchAllGuildUsers = watchAll;
                PersistLocked();
            }
        }

        public void ClearHistory()
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                _events.Clear();
                PersistLocked();
            }
        }

        public void IngestEchoStatusRoomSnapshot(ChatRoomSnapshot snap)
        {
            if (snap == null) return;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string roomLabel = "Sala #" + (snap.RoomCode ?? "geral").ToUpperInvariant();

            lock (_lock)
            {
                EnsureLoadedLocked();
                if (!string.Equals(_lastRoomCode, snap.RoomCode ?? "", StringComparison.Ordinal))
                {
                    _lastRoomCode = snap.RoomCode ?? "";
                    _roomPeerStates.Clear();
                    var keysToRemove = new List<string>();
                    foreach (var kv in _sessions)
                    {
                        if (kv.Key.StartsWith("echo:", StringComparison.Ordinal)) keysToRemove.Add(kv.Key);
                    }
                    foreach (string k in keysToRemove) _sessions.Remove(k);
                }

                var seenIds = new HashSet<string>(StringComparer.Ordinal);
                if (snap.Peers != null)
                {
                    foreach (var p in snap.Peers)
                    {
                        if (p == null || string.IsNullOrEmpty(p.SenderId)) continue;
                        seenIds.Add(p.SenderId);
                        string sessKey = "echo:" + p.SenderId;
                        string disp = !string.IsNullOrWhiteSpace(p.ForcedNickname) ? p.ForcedNickname : (!string.IsNullOrWhiteSpace(p.DisplayName) ? p.DisplayName : p.SenderId);
                        bool inCall = p.InVoiceCall && p.IsOnline;
                        bool muted = p.VoiceMuted;
                        bool sharing = p.IsSharingScreen && p.IsOnline;

                        bool[] prev;
                        bool hadPrev = _roomPeerStates.TryGetValue(p.SenderId, out prev);
                        if (!hadPrev) prev = new[] { false, false, false };

                        if (inCall && !prev[0]) AddEventLocked("EchoStatus", p.SenderId, disp, "join", "EchoStatus", roomLabel, now);
                        else if (!inCall && prev[0]) AddEventLocked("EchoStatus", p.SenderId, disp, "leave", "EchoStatus", roomLabel, now);

                        if (inCall && muted != prev[1] && prev[0]) AddEventLocked("EchoStatus", p.SenderId, disp, muted ? "mute" : "unmute", "EchoStatus", roomLabel, now);
                        if (sharing != prev[2]) AddEventLocked("EchoStatus", p.SenderId, disp, sharing ? "screen_on" : "screen_off", "EchoStatus", roomLabel, now);

                        _roomPeerStates[p.SenderId] = new[] { inCall, muted, sharing };

                        if (inCall || sharing)
                        {
                            CallMonitorSession existing;
                            long started = _sessions.TryGetValue(sessKey, out existing) ? existing.StartedAtMs : now;
                            _sessions[sessKey] = new CallMonitorSession
                            {
                                Key = sessKey,
                                Source = "EchoStatus",
                                UserId = p.SenderId,
                                DisplayName = disp,
                                GuildId = snap.RoomCode ?? "geral",
                                GuildName = "EchoStatus",
                                ChannelId = snap.RoomCode ?? "geral",
                                ChannelName = roomLabel,
                                SelfMute = muted,
                                SelfStream = sharing,
                                StartedAtMs = started
                            };
                        }
                        else
                        {
                            _sessions.Remove(sessKey);
                        }
                    }
                }
            }
        }

        public void StartDiscordGateway(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Nenhuma conta Discord ativa para monitorar servidores.");
            StopDiscordGateway();

            CancellationToken ct;
            lock (_lock)
            {
                _discordEnabled = true;
                _discordConnected = false;
                _discordStatus = "Conectando ao Discord Gateway...";
                _gwCts = new CancellationTokenSource();
                ct = _gwCts.Token;
            }
            Task ignored = Task.Run(delegate { return RunGatewayLoopAsync(token, ct); });
        }

        public void StopDiscordGateway()
        {
            CancellationTokenSource cts;
            ClientWebSocket ws;
            lock (_lock)
            {
                _discordEnabled = false;
                _discordConnected = false;
                _discordStatus = "Desconectado";
                cts = _gwCts;
                ws = _ws;
                _gwCts = null;
                _ws = null;

                var toDel = new List<string>();
                foreach (var kv in _sessions)
                {
                    if (kv.Key.StartsWith("dc:", StringComparison.Ordinal)) toDel.Add(kv.Key);
                }
                foreach (string k in toDel) _sessions.Remove(k);
            }
            if (cts != null) { try { cts.Cancel(); } catch { } try { cts.Dispose(); } catch { } }
            if (ws != null) { try { ws.Abort(); } catch { } try { ws.Dispose(); } catch { } }
        }

        private async Task RunGatewayLoopAsync(string token, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                using (var ws = new ClientWebSocket())
                {
                    lock (_lock) { _ws = ws; }
                    CancellationTokenSource hbCts = null;
                    try
                    {
                        await ws.ConnectAsync(new Uri(_gatewayUrl), ct);
                        var recvBuf = new byte[65536];
                        int? lastSeq = null;

                        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                        {
                            var ms = new MemoryStream();
                            WebSocketReceiveResult res;
                            do
                            {
                                res = await ws.ReceiveAsync(new ArraySegment<byte>(recvBuf), ct);
                                if (res.MessageType == WebSocketMessageType.Close) break;
                                ms.Write(recvBuf, 0, res.Count);
                            } while (!res.EndOfMessage);

                            if (res.MessageType == WebSocketMessageType.Close) break;
                            string jsonText = Encoding.UTF8.GetString(ms.ToArray());
                            var payload = Json.Deserialize<Dictionary<string, object>>(jsonText);
                            if (payload == null) continue;

                            if (payload.ContainsKey("s") && payload["s"] != null)
                            {
                                try { lastSeq = Convert.ToInt32(payload["s"]); } catch { }
                            }

                            int op = payload.ContainsKey("op") && payload["op"] != null ? Convert.ToInt32(payload["op"]) : -1;
                            if (op == 10)
                            {
                                var d = payload.ContainsKey("d") ? payload["d"] as Dictionary<string, object> : null;
                                int intervalMs = d != null && d.ContainsKey("heartbeat_interval")
                                    ? Math.Max(5000, Convert.ToInt32(d["heartbeat_interval"]))
                                    : 41250;

                                if (hbCts != null) { try { hbCts.Cancel(); hbCts.Dispose(); } catch { } }
                                hbCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                                CancellationToken hbCt = hbCts.Token;
                                Task ignoredHb = Task.Run(async delegate
                                {
                                    while (!hbCt.IsCancellationRequested && ws.State == WebSocketState.Open)
                                    {
                                        try
                                        {
                                            await Task.Delay(intervalMs, hbCt);
                                            byte[] hbBytes = Encoding.UTF8.GetBytes(Json.Serialize(new Dictionary<string, object>
                                            {
                                                { "op", 1 },
                                                { "d", lastSeq }
                                            }));
                                            await ws.SendAsync(new ArraySegment<byte>(hbBytes), WebSocketMessageType.Text, true, hbCt);
                                        }
                                        catch { break; }
                                    }
                                });

                                // IDENTIFY somente leitura (intents 129 = GUILDS | GUILD_VOICE_STATES)
                                byte[] identifyBytes = Encoding.UTF8.GetBytes(Json.Serialize(new Dictionary<string, object>
                                {
                                    { "op", 2 },
                                    { "d", new Dictionary<string, object>
                                        {
                                            { "token", token },
                                            { "intents", 129 },
                                            { "properties", new Dictionary<string, object>
                                                {
                                                    { "$os", "windows" },
                                                    { "$browser", "Chrome" },
                                                    { "$device", "" }
                                                }
                                            }
                                        }
                                    }
                                }));
                                await ws.SendAsync(new ArraySegment<byte>(identifyBytes), WebSocketMessageType.Text, true, ct);
                            }
                            else if (op == 0)
                            {
                                string evt = GetStr(payload, "t");
                                var d = payload.ContainsKey("d") ? payload["d"] as Dictionary<string, object> : null;
                                if (evt == "READY" && d != null)
                                {
                                    HandleReadyPayload(d);
                                }
                                else if (evt == "GUILD_CREATE" && d != null)
                                {
                                    HandleGuildCreatePayload(d);
                                }
                                else if (evt == "VOICE_STATE_UPDATE" && d != null)
                                {
                                    HandleVoiceStateUpdatePayload(d);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!ct.IsCancellationRequested)
                        {
                            lock (_lock)
                            {
                                _discordConnected = false;
                                _discordStatus = "Reconectando (" + ex.Message + ")...";
                            }
                        }
                    }
                    finally
                    {
                        if (hbCts != null) { try { hbCts.Cancel(); hbCts.Dispose(); } catch { } }
                    }
                }

                if (ct.IsCancellationRequested) break;
                try { await Task.Delay(3500, ct); } catch { break; }
            }
        }

        private void HandleReadyPayload(Dictionary<string, object> d)
        {
            lock (_lock)
            {
                _discordConnected = true;
                _discordStatus = "Conectado ao Gateway";
                if (d.ContainsKey("guilds") && d["guilds"] is System.Collections.IList)
                {
                    foreach (object gObj in (System.Collections.IList)d["guilds"])
                    {
                        var g = gObj as Dictionary<string, object>;
                        if (g != null) IndexGuildMetaLocked(g);
                    }
                }
            }
        }

        private void HandleGuildCreatePayload(Dictionary<string, object> g)
        {
            lock (_lock)
            {
                IndexGuildMetaLocked(g);
            }
        }

        private void IndexGuildMetaLocked(Dictionary<string, object> g)
        {
            string gid = GetStr(g, "id");
            string gname = GetStr(g, "name");
            if (!string.IsNullOrEmpty(gid) && !string.IsNullOrEmpty(gname))
            {
                _guildNames[gid] = gname;
            }
            if (g.ContainsKey("channels") && g["channels"] is System.Collections.IList)
            {
                foreach (object cObj in (System.Collections.IList)g["channels"])
                {
                    var c = cObj as Dictionary<string, object>;
                    if (c == null) continue;
                    string cid = GetStr(c, "id");
                    string cname = GetStr(c, "name");
                    if (!string.IsNullOrEmpty(cid) && !string.IsNullOrEmpty(cname)) _channelNames[cid] = cname;
                }
            }
            if (g.ContainsKey("voice_states") && g["voice_states"] is System.Collections.IList)
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                foreach (object vObj in (System.Collections.IList)g["voice_states"])
                {
                    var vs = vObj as Dictionary<string, object>;
                    if (vs == null) continue;
                    string uid = GetStr(vs, "user_id");
                    string cid = GetStr(vs, "channel_id");
                    if (string.IsNullOrEmpty(uid) || string.IsNullOrEmpty(cid)) continue;
                    if (!ShouldMonitorUserLocked(uid)) continue;
                    string disp = ResolveUserDisplayLocked(vs, uid);
                    string cname = _channelNames.ContainsKey(cid) ? _channelNames[cid] : ("Call " + cid);
                    _sessions["dc:" + uid] = new CallMonitorSession
                    {
                        Key = "dc:" + uid,
                        Source = "Discord",
                        UserId = uid,
                        DisplayName = disp,
                        GuildId = gid,
                        GuildName = gname,
                        ChannelId = cid,
                        ChannelName = cname,
                        SelfMute = GetBool(vs, "self_mute") || GetBool(vs, "mute"),
                        SelfDeaf = GetBool(vs, "self_deaf") || GetBool(vs, "deaf"),
                        SelfVideo = GetBool(vs, "self_video"),
                        SelfStream = GetBool(vs, "self_stream"),
                        StartedAtMs = now
                    };
                }
            }
        }

        private void HandleVoiceStateUpdatePayload(Dictionary<string, object> vs)
        {
            string uid = GetStr(vs, "user_id");
            if (string.IsNullOrEmpty(uid)) return;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            lock (_lock)
            {
                EnsureLoadedLocked();
                if (!ShouldMonitorUserLocked(uid)) return;

                string gid = GetStr(vs, "guild_id");
                string cid = GetStr(vs, "channel_id");
                string gname = !string.IsNullOrEmpty(gid) && _guildNames.ContainsKey(gid) ? _guildNames[gid] : (!string.IsNullOrEmpty(gid) ? gid : "DM / Chamada");
                string cname = !string.IsNullOrEmpty(cid) && _channelNames.ContainsKey(cid) ? _channelNames[cid] : (!string.IsNullOrEmpty(cid) ? cid : "");
                string disp = ResolveUserDisplayLocked(vs, uid);

                bool newMute = GetBool(vs, "self_mute") || GetBool(vs, "mute");
                bool newDeaf = GetBool(vs, "self_deaf") || GetBool(vs, "deaf");
                bool newVideo = GetBool(vs, "self_video");
                bool newStream = GetBool(vs, "self_stream");

                string skey = "dc:" + uid;
                CallMonitorSession prev;
                _sessions.TryGetValue(skey, out prev);

                if (prev == null && !string.IsNullOrEmpty(cid))
                {
                    AddEventLocked("Discord", uid, disp, "join", gname, cname, now);
                }
                else if (prev != null && string.IsNullOrEmpty(cid))
                {
                    AddEventLocked("Discord", uid, disp, "leave", prev.GuildName, prev.ChannelName, now);
                    _sessions.Remove(skey);
                    PersistLocked();
                    return;
                }
                else if (prev != null && !string.IsNullOrEmpty(cid))
                {
                    if (!string.Equals(prev.ChannelId, cid, StringComparison.Ordinal))
                    {
                        AddEventLocked("Discord", uid, disp, "move", gname, cname, now);
                    }
                    if (newVideo != prev.SelfVideo) AddEventLocked("Discord", uid, disp, newVideo ? "camera_on" : "camera_off", gname, cname, now);
                    if (newStream != prev.SelfStream) AddEventLocked("Discord", uid, disp, newStream ? "screen_on" : "screen_off", gname, cname, now);
                    if (newMute != prev.SelfMute) AddEventLocked("Discord", uid, disp, newMute ? "mute" : "unmute", gname, cname, now);
                    if (newDeaf != prev.SelfDeaf) AddEventLocked("Discord", uid, disp, newDeaf ? "deaf" : "undeaf", gname, cname, now);
                }

                if (!string.IsNullOrEmpty(cid))
                {
                    _sessions[skey] = new CallMonitorSession
                    {
                        Key = skey,
                        Source = "Discord",
                        UserId = uid,
                        DisplayName = disp,
                        GuildId = gid,
                        GuildName = gname,
                        ChannelId = cid,
                        ChannelName = cname,
                        SelfMute = newMute,
                        SelfDeaf = newDeaf,
                        SelfVideo = newVideo,
                        SelfStream = newStream,
                        StartedAtMs = prev != null ? prev.StartedAtMs : now
                    };
                }
                PersistLocked();
            }
        }

        private bool ShouldMonitorUserLocked(string uid)
        {
            if (_watchAllGuildUsers || _targets.Count == 0) return true;
            return _targets.Exists(delegate(CallMonitorTarget t) { return t.UserId == uid; });
        }

        private string ResolveUserDisplayLocked(Dictionary<string, object> vs, string uid)
        {
            var target = _targets.Find(delegate(CallMonitorTarget t) { return t.UserId == uid; });
            if (vs.ContainsKey("member") && vs["member"] is Dictionary<string, object>)
            {
                var m = (Dictionary<string, object>)vs["member"];
                if (m.ContainsKey("user") && m["user"] is Dictionary<string, object>)
                {
                    var u = (Dictionary<string, object>)m["user"];
                    string g = GetStr(u, "global_name", GetStr(u, "username"));
                    if (!string.IsNullOrEmpty(g)) _userNames[uid] = g;
                }
                string nick = GetStr(m, "nick");
                if (!string.IsNullOrEmpty(nick)) _userNames[uid] = nick;
            }
            if (target != null && !string.IsNullOrWhiteSpace(target.Label) && target.Label != uid) return target.Label;
            return _userNames.ContainsKey(uid) ? _userNames[uid] : uid;
        }

        private void AddEventLocked(string source, string userId, string displayName, string evtType, string guildName, string channelName, long tsMs)
        {
            _events.Insert(0, new CallMonitorEvent
            {
                Id = "ce_" + tsMs + "_" + Guid.NewGuid().ToString("N").Substring(0, 5),
                Source = source,
                UserId = userId,
                DisplayName = displayName ?? userId,
                EventType = evtType,
                GuildName = guildName ?? "",
                ChannelName = channelName ?? "",
                TimestampMs = tsMs
            });
            while (_events.Count > 250) _events.RemoveAt(_events.Count - 1);
        }

        private static string GetStr(Dictionary<string, object> d, string key, string fallback = "")
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            string s = Convert.ToString(d[key]);
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try { return Convert.ToInt64(d[key], CultureInfo.InvariantCulture); } catch { return 0; }
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return false;
            try { return Convert.ToBoolean(d[key]); } catch { return false; }
        }
    }
}
