using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class ChatMessage
    {
        public string Id { get; set; }
        public string SenderId { get; set; }
        public string DisplayName { get; set; }
        public string Handle { get; set; }
        public string AvatarUrl { get; set; }
        public string AccentColor { get; set; }
        public string PlayingTrack { get; set; }
        public string Text { get; set; }
        public string TranslatedText { get; set; }
        public string SourceLang { get; set; }
        public string TranslatedLang { get; set; }
        public string MsgKind { get; set; }
        public string SenderRole { get; set; }
        public string MediaData { get; set; }
        public int MediaDurationMs { get; set; }
        public string MediaLabel { get; set; }
        public long SentAtMs { get; set; }
        public bool IsSelf { get; set; }
    }

    public sealed class ChatSettings
    {
        public string ClientId { get; set; }
        public string RoomCode { get; set; }
        public string RoomPassword { get; set; }
        public string RelayBaseUrl { get; set; }
        public string Nickname { get; set; }
        public bool ShareNowPlaying { get; set; }
    }

    public sealed class ChatRoomSnapshot
    {
        public bool Connected { get; set; }
        public string Status { get; set; }
        public string RoomCode { get; set; }
        public bool HasPassword { get; set; }
        public string RelayBaseUrl { get; set; }
        public string Nickname { get; set; }
        public bool ShareNowPlaying { get; set; }
        public string ClientId { get; set; }
        public string MyRole { get; set; }
        public bool MyIsRootOwner { get; set; }
        public bool MyIsDev { get; set; }
        public bool RoomLocked { get; set; }
        public int SlowModeSec { get; set; }
        public long MyMutedUntilMs { get; set; }
        public bool MyBanned { get; set; }
        public int UnreadCount { get; set; }
        public string LastPreview { get; set; }
        public long AuditRetentionDays { get; set; }
        public ChatAnnouncement Announcement { get; set; }
        public List<ChatMessage> Messages { get; set; }
        public List<ChatPeerInfo> Peers { get; set; }
        public List<ChatAuditEntry> AuditLog { get; set; }
    }

    public sealed class ChatCommandResult
    {
        public bool Handled { get; set; }
        public bool ClearLocalOnly { get; set; }
        public string Notice { get; set; }
    }

    /// <summary>
    /// Cliente de chat multi-usuario em tempo real compartilhado entre Desktop e CMD.
    /// Usa relay HTTPS JSON streaming (padrao ntfy.sh ou URL customizada) com derivacao de
    /// topico por SHA-256 e criptografia autenticada AES-256-CBC + HMAC-SHA256 ponta-a-ponta por sala.
    /// </summary>
    public sealed class ChatClient : IDisposable
    {
        public const string DefaultRelayUrl = "https://ntfy.sh";
        public const string DefaultRoomCode = "geral";
        private const int MaxMessages = 150;
        private const int MaxSeenIds = 600;
        private const int MaxReadIds = 250;

        private static readonly Regex SafeRoomRegex = new Regex(@"[^a-z0-9_-]", RegexOptions.Compiled);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };

        private readonly object _lock = new object();
        private readonly HttpClient _postHttp;
        private readonly HttpClient _streamHttp;
        private readonly string _configPathOverride;

        private ChatSettings _settings;
        private ChatRoomAdminState _adminState;
        private readonly List<ChatMessage> _messages = new List<ChatMessage>();
        private readonly HashSet<string> _seenIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _seenOrder = new Queue<string>();
        private readonly HashSet<string> _readIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _readOrder = new Queue<string>();
        private readonly Dictionary<string, ChatPeerInfo> _peers = new Dictionary<string, ChatPeerInfo>(StringComparer.Ordinal);
        private readonly Queue<ChatRtcSignal> _rtcSignals = new Queue<ChatRtcSignal>();
        private HashSet<string> _globalDevIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _remoteRootOwnerIds = new HashSet<string>(StringComparer.Ordinal);

        private CancellationTokenSource _runCts;
        private Task _streamTask;
        private TranslatorClient _translator;
        private bool? _ownerOverrideForTests;
        private bool _sharingScreen;
        private string _shareTitle = "";
        private bool _inVoiceCall;
        private bool _voiceMuted;
        private long _lastSlowSentMs = 0;
        private string _lastEventId = "";
        private string _status = "Desconectado";
        private bool _connected = false;
        private int _unreadCount = 0;
        private string _lastPreview = "";
        private bool _started = false;
        private bool _disposed = false;
        private long _serverClockDeltaMs = 0;
        private bool _hasServerClockDelta = false;
        private long _streamConnectedServerMs = 0;

        public event Action<ChatMessage> MessageReceived;
        public event Action StateChanged;
        public event Action PresenceRequested;
        private long _lastSyncSentMs = 0;

        public ChatClient(string configPathOverride = null)
        {
            _configPathOverride = configPathOverride;
            _postHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            _postHttp.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "EchoStatusChat/2.0");

            _streamHttp = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            _streamHttp.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "EchoStatusChat/2.0");

            _settings = LoadSettings();
            lock (_lock)
            {
                LoadReadIdsLocked();
                LoadAdminStateForRoomLocked();
            }
        }

        public void SetOwnerOverrideForTests(bool? isOwner)
        {
            lock (_lock)
            {
                _ownerOverrideForTests = isOwner;
                LoadAdminStateForRoomLocked();
            }
        }

        private bool IsLocalOwner()
        {
            return _ownerOverrideForTests.HasValue ? _ownerOverrideForTests.Value : AuthGate.IsCurrentUserOwner();
        }

        private string AdminStorePath
        {
            get { return ChatAdmin.AdminStorePath(_configPathOverride); }
        }

        private void LoadAdminStateForRoomLocked()
        {
            _globalDevIds = ChatAdmin.LoadGlobalDevIds(AdminStorePath);
            _adminState = ChatAdmin.LoadRoomState(_settings.RoomCode, AdminStorePath);
            if (_adminState.DevIds == null) _adminState.DevIds = new HashSet<string>(StringComparer.Ordinal);
            if (IsLocalOwner() && !string.IsNullOrEmpty(_settings.ClientId))
            {
                _adminState.Roles[_settings.ClientId] = ChatAdmin.RoleDono;
                _adminState.DevIds.Add(_settings.ClientId);
                _globalDevIds.Add(_settings.ClientId);
                ChatAdmin.SaveRoomState(_adminState, AdminStorePath);
                ChatAdmin.SaveGlobalDevIds(_globalDevIds, AdminStorePath);
            }
        }

        private bool EffectiveIsRootOwnerLocked(string senderId)
        {
            if (string.IsNullOrEmpty(senderId)) return false;
            if (string.Equals(senderId, _settings.ClientId, StringComparison.Ordinal))
            {
                return IsLocalOwner();
            }
            return _remoteRootOwnerIds.Contains(senderId);
        }

        private bool EffectiveIsDevLocked(string senderId)
        {
            if (string.IsNullOrEmpty(senderId)) return false;
            if (EffectiveIsRootOwnerLocked(senderId)) return true;
            if (_adminState != null && _adminState.DevIds != null && _adminState.DevIds.Contains(senderId)) return true;
            return _globalDevIds.Contains(senderId);
        }

        private string EffectiveRoleLocked(string senderId)
        {
            if (string.IsNullOrEmpty(senderId)) return "";
            if (string.Equals(senderId, _settings.ClientId, StringComparison.Ordinal) && IsLocalOwner())
            {
                return ChatAdmin.RoleDono;
            }
            string role;
            return _adminState != null && _adminState.Roles.TryGetValue(senderId, out role) ? ChatAdmin.NormalizeRole(role) : "";
        }

        private long GetEffectiveMutedUntilLocked(string senderId, long nowMs)
        {
            if (_adminState == null || string.IsNullOrEmpty(senderId)) return 0;
            long until;
            if (_adminState.MutedUntil.TryGetValue(senderId, out until))
            {
                if (until == long.MaxValue || until > nowMs) return until;
                _adminState.MutedUntil.Remove(senderId);
                ChatAdmin.SaveRoomState(_adminState, AdminStorePath);
            }
            return 0;
        }

        public void SetTranslator(TranslatorClient translator)
        {
            _translator = translator;
        }

        private string SettingsFilePath
        {
            get
            {
                return !string.IsNullOrEmpty(_configPathOverride)
                    ? _configPathOverride
                    : Path.Combine(TokenVault.ConfigDir, "chat_config.json");
            }
        }

        public static string NormalizeRoomCode(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s.StartsWith("#")) s = s.Substring(1).Trim();
            s = SafeRoomRegex.Replace(s, "-").Trim('-');
            if (s.Length > 40) s = s.Substring(0, 40).Trim('-');
            return string.IsNullOrEmpty(s) ? DefaultRoomCode : s;
        }

        public static string NormalizeRelayUrl(string raw)
        {
            string s = (raw ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(s)) return DefaultRelayUrl;
            Uri parsed;
            if (!Uri.TryCreate(s, UriKind.Absolute, out parsed)
                || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            {
                return DefaultRelayUrl;
            }
            return parsed.AbsoluteUri.TrimEnd('/');
        }

        public static string ComputeTopicId(string roomCode, string password)
        {
            string norm = NormalizeRoomCode(roomCode);
            string material = string.Format("echostatus-topic-v1:{0}:{1}", norm, password ?? "");
            byte[] hash = Sha256Bytes(material);
            var sb = new StringBuilder(34);
            sb.Append("echostat-");
            for (int i = 0; i < 12; i++)
            {
                sb.Append(hash[i].ToString("x2"));
            }
            return sb.ToString();
        }

        public static string EncryptPacket(string plaintextJson, string roomCode, string password)
        {
            byte[] aesKey;
            byte[] hmacKey;
            DeriveRoomKeys(roomCode, password, out aesKey, out hmacKey);

            byte[] plainBytes = Encoding.UTF8.GetBytes(plaintextJson ?? "{}");
            byte[] iv;
            byte[] cipherBytes;
            using (var aes = new AesCryptoServiceProvider())
            {
                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = aesKey;
                aes.GenerateIV();
                iv = aes.IV;
                using (ICryptoTransform enc = aes.CreateEncryptor())
                {
                    cipherBytes = enc.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
                }
            }

            byte[] macBytes = ComputeMac(hmacKey, iv, cipherBytes);
            return Json.Serialize(new Dictionary<string, object>
            {
                { "v", 1 },
                { "iv", Convert.ToBase64String(iv) },
                { "ct", Convert.ToBase64String(cipherBytes) },
                { "mac", Convert.ToBase64String(macBytes) }
            });
        }

        public static bool TryDecryptPacket(string wireJson, string roomCode, string password, out string plaintextJson)
        {
            plaintextJson = null;
            if (string.IsNullOrWhiteSpace(wireJson)) return false;

            try
            {
                var dict = Json.Deserialize<Dictionary<string, object>>(wireJson);
                if (dict == null || !dict.ContainsKey("v") || Convert.ToInt32(dict["v"]) != 1) return false;
                if (!dict.ContainsKey("iv") || !dict.ContainsKey("ct") || !dict.ContainsKey("mac")) return false;

                byte[] iv = Convert.FromBase64String(Convert.ToString(dict["iv"]));
                byte[] ct = Convert.FromBase64String(Convert.ToString(dict["ct"]));
                byte[] mac = Convert.FromBase64String(Convert.ToString(dict["mac"]));
                if (iv.Length != 16 || ct.Length == 0 || mac.Length != 32) return false;

                byte[] aesKey;
                byte[] hmacKey;
                DeriveRoomKeys(roomCode, password, out aesKey, out hmacKey);

                byte[] expectedMac = ComputeMac(hmacKey, iv, ct);
                if (!FixedTimeEquals(mac, expectedMac)) return false;

                using (var aes = new AesCryptoServiceProvider())
                {
                    aes.KeySize = 256;
                    aes.BlockSize = 128;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = aesKey;
                    aes.IV = iv;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                    {
                        byte[] plain = dec.TransformFinalBlock(ct, 0, ct.Length);
                        plaintextJson = Encoding.UTF8.GetString(plain);
                        return !string.IsNullOrEmpty(plaintextJson);
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        public void Start()
        {
            lock (_lock)
            {
                if (_disposed || _started) return;
                _started = true;
                RestartStreamLocked();
            }
        }

        public void Stop()
        {
            CancellationTokenSource cts = null;
            Task task = null;
            lock (_lock)
            {
                _started = false;
                _connected = false;
                _status = "Desconectado";
                cts = _runCts;
                task = _streamTask;
                _runCts = null;
                _streamTask = null;
            }
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                try { cts.Dispose(); } catch { }
            }
            if (task != null)
            {
                try { Task.WhenAny(task, Task.Delay(500)).Wait(600); } catch { }
            }
            RaiseStateChanged();
        }

        public ChatSettings GetSettingsSnapshot()
        {
            lock (_lock)
            {
                return CloneSettings(_settings);
            }
        }

        public ChatRoomSnapshot GetSnapshot(bool markRead = false)
        {
            lock (_lock)
            {
                if (markRead)
                {
                    MarkCurrentMessagesReadLocked();
                }
                ThemeConfig themeCfg = ThemeManager.Current;
                bool translateActive = themeCfg.AutoTranslateChat;
                string activeTargetLang = string.Equals(themeCfg.ChatTranslateLang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "pt";
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (_adminState == null) LoadAdminStateForRoomLocked();

                var copy = new List<ChatMessage>(_messages.Count);
                foreach (ChatMessage m in _messages)
                {
                    bool showTr = translateActive
                        && !string.IsNullOrEmpty(m.TranslatedText)
                        && string.Equals(m.TranslatedLang, activeTargetLang, StringComparison.OrdinalIgnoreCase);

                    string forcedNick = null;
                    if (_adminState != null && !string.IsNullOrEmpty(m.SenderId))
                    {
                        _adminState.Nicknames.TryGetValue(m.SenderId, out forcedNick);
                    }
                    string liveRole = EffectiveRoleLocked(m.SenderId);

                    copy.Add(new ChatMessage
                    {
                        Id = m.Id,
                        SenderId = m.SenderId,
                        DisplayName = !string.IsNullOrEmpty(forcedNick) ? forcedNick : m.DisplayName,
                        Handle = m.Handle,
                        AvatarUrl = m.AvatarUrl,
                        AccentColor = m.AccentColor,
                        PlayingTrack = m.PlayingTrack,
                        Text = m.Text,
                        TranslatedText = showTr ? m.TranslatedText : "",
                        SourceLang = showTr ? (m.SourceLang ?? "") : "",
                        TranslatedLang = showTr ? (m.TranslatedLang ?? "") : "",
                        MsgKind = m.MsgKind ?? "chat",
                        SenderRole = !string.IsNullOrEmpty(liveRole) ? liveRole : (m.SenderRole ?? ""),
                        MediaData = m.MediaData ?? "",
                        MediaDurationMs = m.MediaDurationMs,
                        MediaLabel = m.MediaLabel ?? "",
                        SentAtMs = m.SentAtMs,
                        IsSelf = m.IsSelf
                    });
                }

                var peersCopy = new List<ChatPeerInfo>(_peers.Count);
                foreach (ChatPeerInfo p in _peers.Values)
                {
                    string forcedNick = null;
                    if (_adminState != null) _adminState.Nicknames.TryGetValue(p.SenderId, out forcedNick);
                    long mutedUntil = GetEffectiveMutedUntilLocked(p.SenderId, nowMs);
                    bool isBanned = _adminState != null && _adminState.BannedIds.Contains(p.SenderId);
                    bool peerOnline = (nowMs - p.LastSeenMs) < 90000;
                    peersCopy.Add(new ChatPeerInfo
                    {
                        SenderId = p.SenderId,
                        DisplayName = p.DisplayName,
                        ForcedNickname = forcedNick ?? "",
                        Handle = p.Handle,
                        AvatarUrl = p.AvatarUrl,
                        AccentColor = p.AccentColor,
                        Role = EffectiveRoleLocked(p.SenderId),
                        IsDev = EffectiveIsDevLocked(p.SenderId),
                        IsRootOwner = EffectiveIsRootOwnerLocked(p.SenderId),
                        PlayingTrack = p.PlayingTrack,
                        PlayingGame = p.PlayingGame ?? "",
                        IsSelf = p.IsSelf,
                        IsOnline = peerOnline,
                        IsMuted = mutedUntil > 0,
                        MutedUntilMs = mutedUntil,
                        IsBanned = isBanned,
                        IsSharingScreen = p.IsSharingScreen && peerOnline,
                        ShareTitle = p.ShareTitle ?? "",
                        InVoiceCall = p.InVoiceCall && peerOnline,
                        VoiceMuted = p.VoiceMuted,
                        LastSeenMs = p.LastSeenMs
                    });
                }
                peersCopy.Sort(delegate(ChatPeerInfo a, ChatPeerInfo b)
                {
                    int rc = ChatAdmin.GetRoleRank(b.Role).CompareTo(ChatAdmin.GetRoleRank(a.Role));
                    if (rc != 0) return rc;
                    if (a.IsSelf != b.IsSelf) return a.IsSelf ? -1 : 1;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                });

                if (_adminState != null)
                {
                    ChatAdmin.PruneExpiredAuditEntries(_adminState, nowMs);
                }
                var auditCopy = new List<ChatAuditEntry>();
                if (_adminState != null && _adminState.AuditLog != null)
                {
                    for (int i = _adminState.AuditLog.Count - 1; i >= 0; i--)
                    {
                        ChatAuditEntry e = _adminState.AuditLog[i];
                        auditCopy.Add(new ChatAuditEntry
                        {
                            Id = e.Id,
                            TimestampMs = e.TimestampMs,
                            ActorId = e.ActorId,
                            ActorName = e.ActorName,
                            ActorRole = e.ActorRole,
                            Action = e.Action,
                            TargetId = e.TargetId,
                            TargetName = e.TargetName,
                            Value = e.Value,
                            Reason = e.Reason
                        });
                    }
                }

                string myRole = EffectiveRoleLocked(_settings.ClientId);
                bool myIsRootOwner = EffectiveIsRootOwnerLocked(_settings.ClientId);
                bool myIsDev = EffectiveIsDevLocked(_settings.ClientId);
                long myMutedUntil = GetEffectiveMutedUntilLocked(_settings.ClientId, nowMs);
                bool myBanned = _adminState != null && _adminState.BannedIds.Contains(_settings.ClientId);
                ChatAnnouncement annCopy = (_adminState != null && _adminState.Announcement != null)
                    ? new ChatAnnouncement
                    {
                        Id = _adminState.Announcement.Id ?? "",
                        Text = _adminState.Announcement.Text ?? "",
                        AuthorName = _adminState.Announcement.AuthorName ?? "",
                        AuthorRole = _adminState.Announcement.AuthorRole ?? "",
                        SentAtMs = _adminState.Announcement.SentAtMs,
                        Active = _adminState.Announcement.Active && !string.IsNullOrWhiteSpace(_adminState.Announcement.Text)
                    }
                    : new ChatAnnouncement();

                return new ChatRoomSnapshot
                {
                    Connected = _connected,
                    Status = _status,
                    RoomCode = _settings.RoomCode,
                    HasPassword = !string.IsNullOrEmpty(_settings.RoomPassword),
                    RelayBaseUrl = _settings.RelayBaseUrl,
                    Nickname = _settings.Nickname ?? "",
                    ShareNowPlaying = _settings.ShareNowPlaying,
                    ClientId = _settings.ClientId,
                    MyRole = myRole,
                    MyIsRootOwner = myIsRootOwner,
                    MyIsDev = myIsDev,
                    RoomLocked = _adminState != null && _adminState.RoomLocked,
                    SlowModeSec = _adminState != null ? _adminState.SlowModeSec : 0,
                    MyMutedUntilMs = myMutedUntil,
                    MyBanned = myBanned,
                    UnreadCount = _unreadCount,
                    LastPreview = _lastPreview ?? "",
                    AuditRetentionDays = ChatAdmin.AuditRetentionDays,
                    Announcement = annCopy,
                    Messages = copy,
                    Peers = peersCopy,
                    AuditLog = auditCopy
                };
            }
        }

        private bool RecordReadIdLocked(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (!_readIds.Add(id)) return false;
            _readOrder.Enqueue(id);
            while (_readOrder.Count > MaxReadIds)
            {
                string oldest = _readOrder.Dequeue();
                _readIds.Remove(oldest);
            }
            return true;
        }

        private bool MarkCurrentMessagesReadLocked()
        {
            bool changed = false;
            bool needSave = false;
            foreach (ChatMessage m in _messages)
            {
                if (RecordReadIdLocked(m.Id))
                {
                    needSave = true;
                }
            }
            if (_unreadCount != 0)
            {
                _unreadCount = 0;
                changed = true;
            }
            if (needSave)
            {
                SaveSettingsLocked();
            }
            return changed;
        }

        public void MarkRead()
        {
            bool changed = false;
            lock (_lock)
            {
                changed = MarkCurrentMessagesReadLocked();
            }
            if (changed) RaiseStateChanged();
        }

        public void UpdatePreferences(
            bool hasRoom, string roomCode,
            bool hasPassword, string roomPassword,
            bool hasRelay, string relayBaseUrl,
            bool hasNickname, string nickname,
            bool? shareNowPlaying)
        {
            bool reconnectNeeded = false;
            lock (_lock)
            {
                string nextRoom = hasRoom ? NormalizeRoomCode(roomCode) : _settings.RoomCode;
                string nextPass = hasPassword ? ClampStr(roomPassword, 64) : _settings.RoomPassword;
                string nextRelay = hasRelay ? NormalizeRelayUrl(relayBaseUrl) : _settings.RelayBaseUrl;

                reconnectNeeded =
                    !string.Equals(nextRoom, _settings.RoomCode, StringComparison.Ordinal)
                    || !string.Equals(nextPass ?? "", _settings.RoomPassword ?? "", StringComparison.Ordinal)
                    || !string.Equals(nextRelay, _settings.RelayBaseUrl, StringComparison.OrdinalIgnoreCase);

                _settings.RoomCode = nextRoom;
                _settings.RoomPassword = nextPass;
                _settings.RelayBaseUrl = nextRelay;
                if (hasNickname) _settings.Nickname = ClampStr((nickname ?? "").Trim(), 40);
                if (shareNowPlaying.HasValue) _settings.ShareNowPlaying = shareNowPlaying.Value;

                SaveSettingsLocked();

                if (reconnectNeeded)
                {
                    _messages.Clear();
                    _seenIds.Clear();
                    _seenOrder.Clear();
                    _peers.Clear();
                    _rtcSignals.Clear();
                    _lastEventId = "";
                    _unreadCount = 0;
                    _lastPreview = "";
                    _connected = false;
                    _status = "Conectando na sala...";
                    LoadAdminStateForRoomLocked();
                    if (_started && !_disposed)
                    {
                        RestartStreamLocked();
                    }
                }
            }
            RaiseStateChanged();
        }

        private void CheckSendAllowedLocked(out ChatSettings cfg, out string myRole, out string forcedNick)
        {
            cfg = CloneSettings(_settings);
            if (_adminState == null) LoadAdminStateForRoomLocked();
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (_adminState.BannedIds.Contains(cfg.ClientId))
            {
                throw new InvalidOperationException("Voce foi banido desta sala pelo Dono.");
            }
            long kickedUntil;
            if (_adminState.KickedUntil.TryGetValue(cfg.ClientId, out kickedUntil) && kickedUntil > nowMs)
            {
                throw new InvalidOperationException("Voce foi expulso da sala. Aguarde antes de enviar mensagens.");
            }
            long mutedUntil = GetEffectiveMutedUntilLocked(cfg.ClientId, nowMs);
            if (mutedUntil > 0)
            {
                throw new InvalidOperationException(mutedUntil == long.MaxValue
                    ? "Voce esta silenciado nesta sala pela moderacao."
                    : string.Format("Voce esta silenciado por mais {0}s.", Math.Max(1, (mutedUntil - nowMs) / 1000)));
            }
            myRole = EffectiveRoleLocked(cfg.ClientId);
            if (_adminState.RoomLocked && ChatAdmin.GetRoleRank(myRole) == 0)
            {
                throw new InvalidOperationException("A sala esta trancada pela administracao.");
            }
            if (_adminState.SlowModeSec > 0 && ChatAdmin.GetRoleRank(myRole) == 0 && _lastSlowSentMs > 0)
            {
                long elapsedSec = (nowMs - _lastSlowSentMs) / 1000;
                if (elapsedSec < _adminState.SlowModeSec)
                {
                    throw new InvalidOperationException(string.Format("Modo lento ativo: aguarde {0}s.", _adminState.SlowModeSec - elapsedSec));
                }
            }
            _adminState.Nicknames.TryGetValue(cfg.ClientId, out forcedNick);
            _lastSlowSentMs = nowMs;
        }

        private ChatMessage BuildOutgoingBase(
            ChatSettings cfg,
            string forcedNick,
            string myRole,
            string displayName,
            string handle,
            string avatarUrl,
            string accentColor,
            string playingTrack)
        {
            string finalName = !string.IsNullOrWhiteSpace(forcedNick)
                ? forcedNick.Trim()
                : (!string.IsNullOrWhiteSpace(cfg.Nickname)
                    ? cfg.Nickname.Trim()
                    : (!string.IsNullOrWhiteSpace(displayName) ? displayName.Trim() : "EchoUser"));
            if (finalName.Length > 40) finalName = finalName.Substring(0, 40);

            string cleanHandle = (handle ?? "").Trim().TrimStart('@');
            if (cleanHandle.Length > 32) cleanHandle = cleanHandle.Substring(0, 32);

            string cleanAvatar = (avatarUrl ?? "").Trim();
            if (!(cleanAvatar.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && cleanAvatar.Length <= 240))
            {
                cleanAvatar = "";
            }
            string cleanTrack = cfg.ShareNowPlaying ? ClampStr((playingTrack ?? "").Trim(), 90) : "";

            return new ChatMessage
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 14),
                SenderId = cfg.ClientId,
                DisplayName = finalName,
                Handle = cleanHandle,
                AvatarUrl = cleanAvatar,
                AccentColor = string.IsNullOrWhiteSpace(accentColor) ? "#1DB954" : accentColor.Trim(),
                PlayingTrack = cleanTrack,
                SenderRole = myRole,
                SentAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IsSelf = true
            };
        }

        public async Task<ChatMessage> SendMessageAsync(
            string text,
            string displayName,
            string handle,
            string avatarUrl,
            string accentColor,
            string playingTrack)
        {
            string cleanText = (text ?? "").Trim();
            if (cleanText.Length > 800) cleanText = cleanText.Substring(0, 800);
            if (string.IsNullOrWhiteSpace(cleanText))
            {
                throw new InvalidOperationException("Digite uma mensagem antes de enviar.");
            }

            ChatSettings cfg;
            string myRole;
            string forcedNick;
            lock (_lock)
            {
                CheckSendAllowedLocked(out cfg, out myRole, out forcedNick);
            }

            ChatMessage msg = BuildOutgoingBase(cfg, forcedNick, myRole, displayName, handle, avatarUrl, accentColor, playingTrack);
            msg.Text = cleanText;
            msg.MsgKind = "chat";

            string innerJson = Json.Serialize(new Dictionary<string, object>
            {
                { "k", "msg" },
                { "id", msg.Id },
                { "sid", msg.SenderId },
                { "name", msg.DisplayName },
                { "handle", msg.Handle },
                { "av", msg.AvatarUrl },
                { "color", msg.AccentColor },
                { "track", msg.PlayingTrack },
                { "role", myRole },
                { "text", msg.Text },
                { "ts", msg.SentAtMs }
            });

            await PostEncryptedPacketAsync(cfg, innerJson);
            lock (_lock)
            {
                UpsertPeerLocked(msg.SenderId, msg.DisplayName, msg.Handle, msg.AvatarUrl, msg.AccentColor, msg.PlayingTrack, myRole, _sharingScreen, _shareTitle, msg.SentAtMs, _inVoiceCall, _voiceMuted);
            }
            IngestMessage(msg, true);
            return msg;
        }

        public async Task<ChatMessage> SendVoiceMessageAsync(
            string mediaDataUrl,
            int durationMs,
            string displayName,
            string handle,
            string avatarUrl,
            string accentColor,
            string playingTrack)
        {
            string cleanMedia = (mediaDataUrl ?? "").Trim();
            if (!cleanMedia.StartsWith("data:audio/", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Formato de audio invalido.");
            }
            if (cleanMedia.Length > 1800000)
            {
                throw new InvalidOperationException("Audio muito grande (limite ~1.8 MB). Tente gravar um clipe mais curto.");
            }

            int dur = Math.Max(200, Math.Min(120000, durationMs));
            int sec = Math.Max(1, (int)Math.Round(dur / 1000.0));
            string label = string.Format("Audio {0}:{1:00}", sec / 60, sec % 60);

            ChatSettings cfg;
            string myRole;
            string forcedNick;
            lock (_lock)
            {
                CheckSendAllowedLocked(out cfg, out myRole, out forcedNick);
            }

            ChatMessage msg = BuildOutgoingBase(cfg, forcedNick, myRole, displayName, handle, avatarUrl, accentColor, playingTrack);
            msg.MsgKind = "voice";
            msg.MediaData = cleanMedia;
            msg.MediaDurationMs = dur;
            msg.MediaLabel = label;
            msg.Text = "[" + label + "]";

            string innerJson = Json.Serialize(new Dictionary<string, object>
            {
                { "k", "voice" },
                { "id", msg.Id },
                { "sid", msg.SenderId },
                { "name", msg.DisplayName },
                { "handle", msg.Handle },
                { "av", msg.AvatarUrl },
                { "color", msg.AccentColor },
                { "track", msg.PlayingTrack },
                { "role", myRole },
                { "media", cleanMedia },
                { "dur", dur },
                { "label", label },
                { "ts", msg.SentAtMs }
            });

            await PostEncryptedPacketAsync(cfg, innerJson);
            lock (_lock)
            {
                UpsertPeerLocked(msg.SenderId, msg.DisplayName, msg.Handle, msg.AvatarUrl, msg.AccentColor, msg.PlayingTrack, myRole, _sharingScreen, _shareTitle, msg.SentAtMs, _inVoiceCall, _voiceMuted);
            }
            IngestMessage(msg, true);
            return msg;
        }

        public async Task<ChatMessage> SendSoundboardAsync(
            string soundId,
            string label,
            string customAudioData,
            string displayName,
            string handle,
            string avatarUrl,
            string accentColor,
            string playingTrack)
        {
            string cleanSfx = ClampStr((soundId ?? "").Trim(), 40);
            string cleanLabel = ClampStr((label ?? cleanSfx).Trim(), 48);
            string cleanCustom = (customAudioData ?? "").Trim();
            if (!string.IsNullOrEmpty(cleanCustom) && (!cleanCustom.StartsWith("data:audio/", StringComparison.OrdinalIgnoreCase) || cleanCustom.Length > 420000))
            {
                cleanCustom = "";
            }
            if (string.IsNullOrEmpty(cleanSfx))
            {
                throw new InvalidOperationException("Efeito sonoro invalido.");
            }

            ChatSettings cfg;
            string myRole;
            string forcedNick;
            lock (_lock)
            {
                CheckSendAllowedLocked(out cfg, out myRole, out forcedNick);
            }

            ChatMessage msg = BuildOutgoingBase(cfg, forcedNick, myRole, displayName, handle, avatarUrl, accentColor, playingTrack);
            msg.MsgKind = "sfx";
            msg.MediaLabel = cleanLabel;
            msg.MediaData = !string.IsNullOrEmpty(cleanCustom) ? cleanCustom : cleanSfx;
            msg.Text = string.Format("Tocou som: {0}", cleanLabel);

            var sfxDict = new Dictionary<string, object>
            {
                { "k", "sfx" },
                { "id", msg.Id },
                { "sid", msg.SenderId },
                { "name", msg.DisplayName },
                { "handle", msg.Handle },
                { "av", msg.AvatarUrl },
                { "color", msg.AccentColor },
                { "track", msg.PlayingTrack },
                { "role", myRole },
                { "sfx", cleanSfx },
                { "label", cleanLabel },
                { "ts", msg.SentAtMs }
            };
            if (!string.IsNullOrEmpty(cleanCustom)) sfxDict["media"] = cleanCustom;

            await PostEncryptedPacketAsync(cfg, Json.Serialize(sfxDict));
            IngestMessage(msg, true);
            return msg;
        }

        public ChatPeerInfo FindPeer(string idOrQuery)
        {
            string q = (idOrQuery ?? "").Trim().TrimStart('@');
            if (string.IsNullOrEmpty(q)) return null;
            lock (_lock)
            {
                ChatPeerInfo exact;
                if (_peers.TryGetValue(q, out exact)) return exact;
                foreach (ChatPeerInfo p in _peers.Values)
                {
                    if (string.Equals(p.Handle, q, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(p.DisplayName, q, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(p.ForcedNickname, q, StringComparison.OrdinalIgnoreCase))
                    {
                        return p;
                    }
                }
                foreach (ChatPeerInfo p in _peers.Values)
                {
                    if ((!string.IsNullOrEmpty(p.Handle) && p.Handle.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                        || (!string.IsNullOrEmpty(p.DisplayName) && p.DisplayName.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                        || (!string.IsNullOrEmpty(p.ForcedNickname) && p.ForcedNickname.StartsWith(q, StringComparison.OrdinalIgnoreCase)))
                    {
                        return p;
                    }
                }
            }
            return null;
        }

        public void ClearLocalMessages()
        {
            lock (_lock)
            {
                _messages.Clear();
                _unreadCount = 0;
                _lastPreview = "";
            }
            RaiseStateChanged();
        }

        public async Task<ChatCommandResult> ExecuteSlashCommandAsync(string rawCommand, string actorDisplayName)
        {
            string trimmed = (rawCommand ?? "").Trim();
            if (!trimmed.StartsWith("/"))
            {
                return new ChatCommandResult { Handled = false, Notice = "" };
            }

            string body = trimmed.Substring(1).Trim();
            if (string.IsNullOrEmpty(body))
            {
                return new ChatCommandResult { Handled = true, Notice = "Digite /ajuda para ver os comandos disponiveis." };
            }

            int sp = body.IndexOf(' ');
            string cmd = (sp >= 0 ? body.Substring(0, sp) : body).Trim().ToLowerInvariant();
            string rest = sp >= 0 ? body.Substring(sp + 1).Trim() : "";

            switch (cmd)
            {
                case "ajuda":
                case "help":
                case "comandos":
                    return new ChatCommandResult
                    {
                        Handled = true,
                        Notice = "Comandos: /clear (limpa chat), /anuncio <texto|off> (Staff+), /kick <@user> [motivo] (ADM+), /mute <@user> [min|perm], /unmute <@user>, /warn <@user> <motivo>, /nick <@user> <apelido>, /lock, /unlock, /slowmode <seg>, /ban <@user>, /unban <@user>, /cargo <@user> <staff|adm|dono|remover>, /dev <@user> <on|off>."
                    };
                case "clear":
                case "limpar":
                case "limparchat":
                {
                    bool forceLocal = string.Equals(rest, "local", StringComparison.OrdinalIgnoreCase);
                    bool canGlobalClear;
                    lock (_lock)
                    {
                        if (_adminState == null) LoadAdminStateForRoomLocked();
                        string myRole = EffectiveRoleLocked(_settings.ClientId);
                        canGlobalClear = ChatAdmin.HasPermission(myRole, ChatPermission.ClearChat);
                    }
                    if (!forceLocal && canGlobalClear)
                    {
                        await SendModerationActionAsync("clear", "", "", "", actorDisplayName);
                        return new ChatCommandResult { Handled = true, ClearLocalOnly = false, Notice = "Chat limpo para toda a sala." };
                    }
                    ClearLocalMessages();
                    return new ChatCommandResult { Handled = true, ClearLocalOnly = true, Notice = "Chat limpo na sua tela." };
                }
                case "anuncio":
                case "anúncio":
                case "announce":
                {
                    bool turnOff = string.IsNullOrWhiteSpace(rest)
                        || string.Equals(rest, "off", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(rest, "limpar", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(rest, "clear", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(rest, "remover", StringComparison.OrdinalIgnoreCase);
                    await SendModerationActionAsync("announce", "", turnOff ? "off" : rest, "", actorDisplayName);
                    return new ChatCommandResult
                    {
                        Handled = true,
                        Notice = turnOff ? "Anuncio removido do topo do EchoStatus." : "Anuncio publicado no topo do EchoStatus!"
                    };
                }
                case "lock":
                case "trancar":
                    await SendModerationActionAsync("lock", "", "true", "", actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = "Sala trancada." };
                case "unlock":
                case "destrancar":
                    await SendModerationActionAsync("unlock", "", "false", "", actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = "Sala destrancada." };
                case "slow":
                case "slowmode":
                case "modolento":
                {
                    int sec = 0;
                    if (!string.IsNullOrWhiteSpace(rest)) int.TryParse(rest.Split(' ')[0], out sec);
                    await SendModerationActionAsync("slowmode", "", sec.ToString(System.Globalization.CultureInfo.InvariantCulture), "", actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = sec > 0 ? ("Modo lento em " + sec + "s.") : "Modo lento desativado." };
                }
                case "kick":
                case "ban":
                case "banir":
                case "unban":
                case "desbanir":
                case "unmute":
                {
                    string targetToken, tail;
                    SplitFirstArg(rest, out targetToken, out tail);
                    if (string.IsNullOrEmpty(targetToken)) throw new InvalidOperationException("Informe o usuario: /" + cmd + " @usuario");
                    await SendModerationActionAsync(cmd, targetToken, "", tail, actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = "Comando /" + cmd + " executado em " + targetToken + "." };
                }
                case "warn":
                case "advertir":
                {
                    string targetToken, tail;
                    SplitFirstArg(rest, out targetToken, out tail);
                    if (string.IsNullOrEmpty(targetToken)) throw new InvalidOperationException("Uso: /warn @usuario motivo");
                    await SendModerationActionAsync("warn", targetToken, "", tail, actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = "Advertencia enviada para " + targetToken + "." };
                }
                case "nick":
                case "nickname":
                case "apelido":
                {
                    string targetToken, tail;
                    SplitFirstArg(rest, out targetToken, out tail);
                    if (string.IsNullOrEmpty(targetToken)) throw new InvalidOperationException("Uso: /nick @usuario NovoApelido");
                    await SendModerationActionAsync("nick", targetToken, tail, "", actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = "Apelido atualizado." };
                }
                case "mute":
                {
                    string targetToken, tail;
                    SplitFirstArg(rest, out targetToken, out tail);
                    if (string.IsNullOrEmpty(targetToken)) throw new InvalidOperationException("Uso: /mute @usuario [minutos|perm]");
                    string durToken, reasonTail;
                    SplitFirstArg(tail, out durToken, out reasonTail);
                    if (string.IsNullOrEmpty(durToken)) durToken = "10";
                    await SendModerationActionAsync("mute", targetToken, durToken, reasonTail, actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = "Mute aplicado em " + targetToken + "." };
                }
                case "cargo":
                case "role":
                {
                    string targetToken, roleToken;
                    SplitFirstArg(rest, out targetToken, out roleToken);
                    if (string.IsNullOrEmpty(targetToken)) throw new InvalidOperationException("Uso: /cargo @usuario <staff|adm|dono|remover>");
                    string mapped = string.Equals(roleToken, "remover", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(roleToken, "membro", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(roleToken, "none", StringComparison.OrdinalIgnoreCase)
                        ? ""
                        : roleToken;
                    await SendModerationActionAsync("role", targetToken, mapped, "", actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = "Cargo atualizado para " + targetToken + "." };
                }
                case "dev":
                case "set-dev":
                {
                    string targetToken, modeToken;
                    SplitFirstArg(rest, out targetToken, out modeToken);
                    if (string.IsNullOrEmpty(targetToken)) throw new InvalidOperationException("Uso: /dev @usuario <on|off>");
                    string val = (string.Equals(modeToken, "off", StringComparison.OrdinalIgnoreCase)
                        || modeToken == "0"
                        || string.Equals(modeToken, "remove", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(modeToken, "remover", StringComparison.OrdinalIgnoreCase))
                        ? "0"
                        : "1";
                    await SendModerationActionAsync("set-dev", targetToken, val, "", actorDisplayName);
                    return new ChatCommandResult { Handled = true, Notice = "Cargo DEV atualizado." };
                }
                default:
                    throw new InvalidOperationException("Comando desconhecido: /" + cmd + ". Use /ajuda para listar.");
            }
        }

        private static void SplitFirstArg(string input, out string first, out string rest)
        {
            string s = (input ?? "").Trim();
            first = "";
            rest = "";
            if (string.IsNullOrEmpty(s)) return;
            if (s[0] == '"')
            {
                int close = s.IndexOf('"', 1);
                if (close > 1)
                {
                    first = s.Substring(1, close - 1).Trim();
                    rest = s.Substring(close + 1).Trim();
                    return;
                }
            }
            int sp = s.IndexOf(' ');
            if (sp < 0)
            {
                first = s;
                return;
            }
            first = s.Substring(0, sp).Trim();
            rest = s.Substring(sp + 1).Trim();
        }

        public List<ChatRtcSignal> DrainRtcSignals()
        {
            lock (_lock)
            {
                var list = new List<ChatRtcSignal>(_rtcSignals.Count);
                while (_rtcSignals.Count > 0)
                {
                    list.Add(_rtcSignals.Dequeue());
                }
                return list;
            }
        }

        public async Task SendPresenceAsync(
            string displayName,
            string handle,
            string avatarUrl,
            string accentColor,
            string playingTrack,
            bool sharingScreen,
            string shareTitle,
            bool? inVoiceCall = null,
            bool? voiceMuted = null,
            string playingGame = "")
        {
            ChatSettings cfg;
            string myRole;
            bool ownerClaim = IsLocalOwner();
            bool curInVoice;
            bool curVoiceMuted;
            lock (_lock)
            {
                _sharingScreen = sharingScreen;
                _shareTitle = ClampStr((shareTitle ?? "").Trim(), 80);
                if (inVoiceCall.HasValue) _inVoiceCall = inVoiceCall.Value;
                if (voiceMuted.HasValue) _voiceMuted = voiceMuted.Value;
                curInVoice = _inVoiceCall;
                curVoiceMuted = _voiceMuted;
                cfg = CloneSettings(_settings);
                if (_adminState == null) LoadAdminStateForRoomLocked();
                myRole = EffectiveRoleLocked(cfg.ClientId);
            }

            string finalName = !string.IsNullOrWhiteSpace(cfg.Nickname)
                ? cfg.Nickname.Trim()
                : (!string.IsNullOrWhiteSpace(displayName) ? displayName.Trim() : "EchoUser");
            string cleanHandle = (handle ?? "").Trim().TrimStart('@');
            string cleanAvatar = (avatarUrl ?? "").Trim();
            if (!(cleanAvatar.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && cleanAvatar.Length <= 240)) cleanAvatar = "";
            string cleanTrack = cfg.ShareNowPlaying ? ClampStr((playingTrack ?? "").Trim(), 90) : "";
            string cleanGame = ClampStr((playingGame ?? "").Trim(), 70);

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            lock (_lock)
            {
                UpsertPeerLocked(cfg.ClientId, finalName, cleanHandle, cleanAvatar, accentColor, cleanTrack, myRole, sharingScreen, _shareTitle, nowMs, curInVoice, curVoiceMuted, cleanGame);
            }

            string innerJson = Json.Serialize(new Dictionary<string, object>
            {
                { "k", "hello" },
                { "id", Guid.NewGuid().ToString("N").Substring(0, 12) },
                { "sid", cfg.ClientId },
                { "name", ClampStr(finalName, 40) },
                { "handle", ClampStr(cleanHandle, 32) },
                { "av", cleanAvatar },
                { "color", string.IsNullOrWhiteSpace(accentColor) ? "#1DB954" : accentColor.Trim() },
                { "track", cleanTrack },
                { "game", cleanGame },
                { "role", myRole },
                { "ownerClaim", ownerClaim },
                { "sharing", sharingScreen },
                { "shareTitle", _shareTitle },
                { "voice", curInVoice },
                { "vmute", curVoiceMuted },
                { "ts", nowMs }
            });

            try
            {
                await PostEncryptedPacketAsync(cfg, innerJson);
            }
            catch
            {
            }
            RaiseStateChanged();
        }

        public async Task SendRtcSignalAsync(string toSenderId, string signalType, string payloadJson)
        {
            ChatSettings cfg;
            lock (_lock)
            {
                cfg = CloneSettings(_settings);
            }
            string innerJson = Json.Serialize(new Dictionary<string, object>
            {
                { "k", "rtc" },
                { "id", Guid.NewGuid().ToString("N").Substring(0, 14) },
                { "sid", cfg.ClientId },
                { "to", (toSenderId ?? "").Trim() },
                { "st", (signalType ?? "").Trim() },
                { "p", payloadJson ?? "" },
                { "ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
            });
            await PostEncryptedPacketAsync(cfg, innerJson);
        }

        public async Task SendModerationActionAsync(
            string action,
            string targetSenderIdOrName,
            string value,
            string reason,
            string actorDisplayName)
        {
            string act = (action ?? "").Trim().ToLowerInvariant();
            ChatPermission perm = ParseActionPermission(act);

            ChatSettings cfg;
            string actorRole;
            string targetId = (targetSenderIdOrName ?? "").Trim();
            ChatPeerInfo resolvedPeer = FindPeer(targetId);
            if (resolvedPeer != null) targetId = resolvedPeer.SenderId;

            lock (_lock)
            {
                cfg = CloneSettings(_settings);
                if (_adminState == null) LoadAdminStateForRoomLocked();
                actorRole = EffectiveRoleLocked(cfg.ClientId);
                string targetRole = EffectiveRoleLocked(targetId);

                if (perm == ChatPermission.ManageDev)
                {
                    if (!IsLocalOwner())
                    {
                        throw new InvalidOperationException(ChatAdmin.PermissionErrorText(actorRole, perm));
                    }
                    if (string.IsNullOrEmpty(targetId))
                    {
                        throw new InvalidOperationException("Usuario alvo nao encontrado nesta sala.");
                    }
                }
                else
                {
                    if (!ChatAdmin.HasPermission(actorRole, perm))
                    {
                        throw new InvalidOperationException(ChatAdmin.PermissionErrorText(actorRole, perm));
                    }
                    if (NeedsTarget(act) && string.IsNullOrEmpty(targetId))
                    {
                        throw new InvalidOperationException("Usuario alvo nao encontrado nesta sala.");
                    }
                    if (NeedsTarget(act) && !ChatAdmin.CanActOnTarget(actorRole, targetRole, perm))
                    {
                        throw new InvalidOperationException("Voce nao pode moderar alguem com cargo igual ou superior ao seu.");
                    }
                }
                if (act == "role")
                {
                    string normNewRole = ChatAdmin.NormalizeRole(value);
                    string rawVal = (value ?? "").Trim().ToLowerInvariant();
                    if (string.IsNullOrEmpty(normNewRole) && rawVal != "" && rawVal != "none" && rawVal != "remover" && rawVal != "membro")
                    {
                        throw new InvalidOperationException("Cargo invalido. Use apenas: dono, adm, staff ou remover.");
                    }
                }
            }

            string cleanActor = !string.IsNullOrWhiteSpace(cfg.Nickname)
                ? cfg.Nickname.Trim()
                : (!string.IsNullOrWhiteSpace(actorDisplayName) ? actorDisplayName.Trim() : "Admin");

            var modPacket = new Dictionary<string, object>
            {
                { "k", "mod" },
                { "id", Guid.NewGuid().ToString("N").Substring(0, 14) },
                { "sid", cfg.ClientId },
                { "actorName", ClampStr(cleanActor, 40) },
                { "role", actorRole },
                { "ownerClaim", IsLocalOwner() },
                { "act", act },
                { "target", targetId },
                { "targetName", resolvedPeer != null ? resolvedPeer.DisplayName : targetId },
                { "val", act == "announce" || act == "anuncio" || act == "anúncio" ? ClampStr(value ?? "", 220) : ClampStr(value ?? "", 64) },
                { "reason", ClampStr(reason ?? "", 140) },
                { "ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
            };

            string wirePacket = Json.Serialize(modPacket);
            await PostEncryptedPacketAsync(cfg, wirePacket);

            // Aplica localmente imediatamente com dedup por modId
            ApplyModerationPacket(modPacket, true);
        }

        public static string CompressPacketIfLarge(string innerJson)
        {
            string raw = innerJson ?? "{}";
            if (raw.Length <= 1000) return raw;
            try
            {
                byte[] input = Encoding.UTF8.GetBytes(raw);
                byte[] gzBytes;
                using (var ms = new MemoryStream())
                {
                    using (var gz = new GZipStream(ms, CompressionMode.Compress, true))
                    {
                        gz.Write(input, 0, input.Length);
                    }
                    gzBytes = ms.ToArray();
                }
                string wrapped = Json.Serialize(new Dictionary<string, object>
                {
                    { "z", Convert.ToBase64String(gzBytes) }
                });
                return wrapped.Length < raw.Length ? wrapped : raw;
            }
            catch
            {
                return raw;
            }
        }

        public static Dictionary<string, object> DeserializePacketPayload(string plainJson)
        {
            var body = Json.Deserialize<Dictionary<string, object>>(plainJson);
            if (body != null && body.Count == 1 && body.ContainsKey("z"))
            {
                string b64 = Convert.ToString(body["z"]) ?? "";
                if (!string.IsNullOrEmpty(b64))
                {
                    byte[] gzBytes = Convert.FromBase64String(b64);
                    using (var src = new MemoryStream(gzBytes))
                    using (var gz = new GZipStream(src, CompressionMode.Decompress))
                    using (var outMs = new MemoryStream())
                    {
                        byte[] buf = new byte[4096];
                        int total = 0;
                        int read;
                        while ((read = gz.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += read;
                            if (total > 2600000) return null;
                            outMs.Write(buf, 0, read);
                        }
                        string unpacked = Encoding.UTF8.GetString(outMs.ToArray());
                        return Json.Deserialize<Dictionary<string, object>>(unpacked);
                    }
                }
            }
            return body;
        }

        private async Task PostEncryptedPacketAsync(ChatSettings cfg, string innerJson)
        {
            string compactPayload = CompressPacketIfLarge(innerJson);
            string wirePacket = EncryptPacket(compactPayload, cfg.RoomCode, cfg.RoomPassword);
            string topic = ComputeTopicId(cfg.RoomCode, cfg.RoomPassword);
            string postUrl = cfg.RelayBaseUrl + "/" + Uri.EscapeDataString(topic);

            using (var req = new HttpRequestMessage(HttpMethod.Post, postUrl))
            {
                if (Encoding.UTF8.GetByteCount(wirePacket) > 3800)
                {
                    req.Headers.TryAddWithoutValidation("X-Filename", "echo.enc");
                }
                req.Content = new StringContent(wirePacket, Encoding.UTF8, "text/plain");
                HttpResponseMessage res = await _postHttp.SendAsync(req);
                if (!res.IsSuccessStatusCode)
                {
                    throw new HttpRequestException("Relay HTTP " + (int)res.StatusCode);
                }
            }
        }

        private void RestartStreamLocked()
        {
            if (_runCts != null)
            {
                try { _runCts.Cancel(); } catch { }
                try { _runCts.Dispose(); } catch { }
            }
            _runCts = new CancellationTokenSource();
            CancellationToken ct = _runCts.Token;
            ChatSettings snapshot = CloneSettings(_settings);
            _streamTask = Task.Run(delegate { return RunStreamLoopAsync(snapshot, ct); });
        }

        private async Task RunStreamLoopAsync(ChatSettings cfg, CancellationToken ct)
        {
            string topic = ComputeTopicId(cfg.RoomCode, cfg.RoomPassword);
            int backoffMs = 1500;

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    string since;
                    lock (_lock)
                    {
                        since = string.IsNullOrEmpty(_lastEventId) ? "all" : _lastEventId;
                        if (!_connected) _status = "Conectando...";
                    }
                    RaiseStateChanged();

                    string streamUrl = string.Format(
                        "{0}/{1}/json?since={2}",
                        cfg.RelayBaseUrl,
                        Uri.EscapeDataString(topic),
                        Uri.EscapeDataString(since));

                    using (HttpResponseMessage res = await _streamHttp.GetAsync(streamUrl, HttpCompletionOption.ResponseHeadersRead, ct))
                    {
                        res.EnsureSuccessStatusCode();
                        backoffMs = 1500;
                        long localConnectMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        if (res.Headers.Date.HasValue)
                        {
                            long srvMs = res.Headers.Date.Value.ToUnixTimeMilliseconds();
                            _serverClockDeltaMs = srvMs - localConnectMs;
                            _hasServerClockDelta = true;
                            _streamConnectedServerMs = srvMs;
                        }
                        else
                        {
                            _streamConnectedServerMs = 0;
                        }
                        lock (_lock)
                        {
                            _connected = true;
                            _status = "Conectado";
                        }
                        RaiseStateChanged();
                        long lastPresenceMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        RaisePresenceRequested();

                        using (Stream stream = await res.Content.ReadAsStreamAsync())
                        using (ct.Register(delegate { try { stream.Dispose(); } catch { } }))
                        using (var reader = new StreamReader(stream, Encoding.UTF8))
                        {
                            while (!ct.IsCancellationRequested)
                            {
                                string line = await reader.ReadLineAsync();
                                if (line == null) break;
                                if (string.IsNullOrWhiteSpace(line)) continue;
                                long nowBeat = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                                bool fastBeat;
                                lock (_lock) { fastBeat = _sharingScreen || _inVoiceCall; }
                                if (nowBeat - lastPresenceMs >= (fastBeat ? 12000 : 25000))
                                {
                                    lastPresenceMs = nowBeat;
                                    RaisePresenceRequested();
                                }
                                await ProcessRelayLineAsync(line, cfg);
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    lock (_lock)
                    {
                        _connected = false;
                        _status = "Reconectando...";
                    }
                    RaiseStateChanged();
                }

                if (ct.IsCancellationRequested) break;
                try
                {
                    await Task.Delay(backoffMs, ct);
                }
                catch
                {
                    break;
                }
                backoffMs = Math.Min(15000, backoffMs * 2);
            }
        }

        private async Task ProcessRelayLineAsync(string line, ChatSettings cfg)
        {
            Dictionary<string, object> ev;
            try
            {
                ev = Json.Deserialize<Dictionary<string, object>>(line);
            }
            catch
            {
                return;
            }
            if (ev == null) return;

            string evId = GetStr(ev, "id");
            if (!string.IsNullOrEmpty(evId))
            {
                lock (_lock)
                {
                    _lastEventId = evId;
                }
            }

            string evType = GetStr(ev, "event");
            if (!string.Equals(evType, "message", StringComparison.OrdinalIgnoreCase)) return;

            string encryptedWire = GetStr(ev, "message");
            string plainJson;
            if (!TryDecryptPacket(encryptedWire, cfg.RoomCode, cfg.RoomPassword, out plainJson))
            {
                string attUrl = ExtractSafeAttachmentUrl(ev, cfg.RelayBaseUrl);
                if (string.IsNullOrEmpty(attUrl)) return;
                try
                {
                    string attBody = await _postHttp.GetStringAsync(attUrl);
                    if (string.IsNullOrEmpty(attBody) || attBody.Length > 2600000) return;
                    if (!TryDecryptPacket(attBody, cfg.RoomCode, cfg.RoomPassword, out plainJson)) return;
                }
                catch
                {
                    return;
                }
            }

            Dictionary<string, object> body;
            try
            {
                body = DeserializePacketPayload(plainJson);
            }
            catch
            {
                return;
            }
            if (body == null) return;

            string msgId = GetStr(body, "id");
            if (string.IsNullOrEmpty(msgId)) msgId = evId;
            string senderId = GetStr(body, "sid");
            string kind = GetStr(body, "k").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(kind)) kind = "msg";

            long tsMs = 0;
            if (body.ContainsKey("ts"))
            {
                try { tsMs = Convert.ToInt64(body["ts"]); } catch { }
            }
            if (tsMs <= 0 && ev.ContainsKey("time"))
            {
                try { tsMs = Convert.ToInt64(ev["time"]) * 1000L; } catch { }
            }
            if (tsMs <= 0) tsMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            if (kind == "hello")
            {
                if (string.IsNullOrEmpty(senderId)) return;
                bool shouldSync = false;
                lock (_lock)
                {
                    if (!string.IsNullOrEmpty(msgId) && !_seenIds.Add("h:" + msgId)) return;
                    if (_adminState == null) LoadAdminStateForRoomLocked();
                    bool ownerClaim = GetBool(body, "ownerClaim");
                    bool trustedOwner = ownerClaim && (!IsLocalOwner() || string.Equals(senderId, cfg.ClientId, StringComparison.Ordinal));
                    if (trustedOwner)
                    {
                        _remoteRootOwnerIds.Add(senderId);
                        if (string.IsNullOrEmpty(EffectiveRoleLocked(senderId)))
                        {
                            _adminState.Roles[senderId] = ChatAdmin.RoleDono;
                            ChatAdmin.SaveRoomState(_adminState, AdminStorePath);
                        }
                    }
                    string role = !string.IsNullOrEmpty(EffectiveRoleLocked(senderId))
                        ? EffectiveRoleLocked(senderId)
                        : ChatAdmin.NormalizeRole(GetStr(body, "role"));
                    bool sharing = GetBool(body, "sharing") && (nowMs - tsMs) < 90000;
                    bool inVoice = GetBool(body, "voice") && (nowMs - tsMs) < 90000;
                    bool vMuted = GetBool(body, "vmute");
                    UpsertPeerLocked(
                        senderId,
                        ClampStr(GetStr(body, "name"), 40),
                        ClampStr(GetStr(body, "handle"), 32),
                        ClampStr(GetStr(body, "av"), 240),
                        ClampStr(GetStr(body, "color"), 16),
                        ClampStr(GetStr(body, "track"), 90),
                        role,
                        sharing,
                        ClampStr(GetStr(body, "shareTitle"), 80),
                        tsMs,
                        inVoice,
                        vMuted,
                        ClampStr(GetStr(body, "game"), 70));

                    string myRole = EffectiveRoleLocked(cfg.ClientId);
                    if (!string.Equals(senderId, cfg.ClientId, StringComparison.Ordinal)
                        && myRole == ChatAdmin.RoleDono
                        && (nowMs - tsMs) < 90000
                        && (nowMs - _lastSyncSentMs) >= 2500)
                    {
                        _lastSyncSentMs = nowMs;
                        shouldSync = true;
                    }
                }
                RaiseStateChanged();
                if (shouldSync)
                {
                    await SendAdminSyncAsync(cfg);
                }
                return;
            }

            if (kind == "sync")
            {
                if (!string.IsNullOrEmpty(msgId))
                {
                    lock (_lock)
                    {
                        if (!_seenIds.Add("s:" + msgId)) return;
                    }
                }
                ApplyAdminSyncPacket(body, senderId);
                return;
            }

            if (kind == "mod")
            {
                if (!string.IsNullOrEmpty(msgId))
                {
                    lock (_lock)
                    {
                        if (!_seenIds.Add("m:" + msgId)) return;
                    }
                }
                ApplyModerationPacket(body, false);
                return;
            }

            if (kind == "rtc")
            {
                long evTimeMs = 0;
                if (ev.ContainsKey("time"))
                {
                    try { evTimeMs = Convert.ToInt64(ev["time"]) * 1000L; } catch { }
                }
                if (evTimeMs > 0 && _hasServerClockDelta)
                {
                    long srvNow = nowMs + _serverClockDeltaMs;
                    if ((srvNow - evTimeMs) > 180000) return;
                    if (_streamConnectedServerMs > 0 && evTimeMs < (_streamConnectedServerMs - 20000)) return;
                }
                else
                {
                    if (Math.Abs(nowMs - tsMs) > 300000) return;
                }
                if (string.Equals(senderId, cfg.ClientId, StringComparison.Ordinal)) return;
                string toId = GetStr(body, "to");
                if (!string.IsNullOrEmpty(toId) && !string.Equals(toId, cfg.ClientId, StringComparison.Ordinal)) return;
                lock (_lock)
                {
                    if (!string.IsNullOrEmpty(msgId) && !_seenIds.Add("r:" + msgId)) return;
                    if (_rtcSignals.Count > 120) _rtcSignals.Dequeue();
                    _rtcSignals.Enqueue(new ChatRtcSignal
                    {
                        Id = msgId,
                        FromSenderId = senderId,
                        ToSenderId = toId,
                        SignalType = GetStr(body, "st"),
                        PayloadJson = GetStr(body, "p"),
                        SentAtMs = tsMs
                    });
                }
                return;
            }

            if (kind == "voice" || kind == "sfx")
            {
                bool isBannedMediaSender = false;
                string mPeerRole = "";
                string mForcedNick = null;
                lock (_lock)
                {
                    if (_adminState == null) LoadAdminStateForRoomLocked();
                    isBannedMediaSender = !string.IsNullOrEmpty(senderId) && _adminState.BannedIds.Contains(senderId);
                    mPeerRole = EffectiveRoleLocked(senderId);
                    if (string.IsNullOrEmpty(mPeerRole)) mPeerRole = ChatAdmin.NormalizeRole(GetStr(body, "role"));
                    if (!string.IsNullOrEmpty(senderId)) _adminState.Nicknames.TryGetValue(senderId, out mForcedNick);
                }
                if (isBannedMediaSender) return;

                string dispName = !string.IsNullOrEmpty(mForcedNick) ? mForcedNick : ClampStr(GetStr(body, "name"), 40);
                if (string.IsNullOrWhiteSpace(dispName)) dispName = "EchoUser";
                string av = ClampStr(GetStr(body, "av"), 240);
                string col = ClampStr(GetStr(body, "color"), 16);
                if (string.IsNullOrWhiteSpace(col)) col = "#1DB954";

                if (kind == "voice")
                {
                    string media = GetStr(body, "media");
                    if (!media.StartsWith("data:audio/", StringComparison.OrdinalIgnoreCase) || media.Length > 1900000) return;
                    int dur = 0;
                    if (body.ContainsKey("dur")) { try { dur = Convert.ToInt32(body["dur"]); } catch { } }
                    string lbl = ClampStr(GetStr(body, "label"), 48);
                    if (string.IsNullOrEmpty(lbl)) lbl = "Audio";
                    IngestMessage(new ChatMessage
                    {
                        Id = msgId,
                        SenderId = senderId,
                        DisplayName = dispName,
                        Handle = ClampStr(GetStr(body, "handle"), 32),
                        AvatarUrl = av,
                        AccentColor = col,
                        PlayingTrack = ClampStr(GetStr(body, "track"), 90),
                        Text = "[" + lbl + "]",
                        MsgKind = "voice",
                        SenderRole = mPeerRole,
                        MediaData = media,
                        MediaDurationMs = Math.Max(200, dur),
                        MediaLabel = lbl,
                        SentAtMs = tsMs,
                        IsSelf = string.Equals(senderId, cfg.ClientId, StringComparison.Ordinal)
                    }, false);
                }
                else
                {
                    string sfxId = ClampStr(GetStr(body, "sfx"), 40);
                    string sfxLabel = ClampStr(GetStr(body, "label"), 48);
                    string customMedia = GetStr(body, "media");
                    if (!string.IsNullOrEmpty(customMedia) && (!customMedia.StartsWith("data:audio/", StringComparison.OrdinalIgnoreCase) || customMedia.Length > 420000))
                    {
                        customMedia = "";
                    }
                    if (string.IsNullOrEmpty(sfxId)) return;
                    IngestMessage(new ChatMessage
                    {
                        Id = msgId,
                        SenderId = senderId,
                        DisplayName = dispName,
                        Handle = ClampStr(GetStr(body, "handle"), 32),
                        AvatarUrl = av,
                        AccentColor = col,
                        PlayingTrack = ClampStr(GetStr(body, "track"), 90),
                        Text = string.Format("Tocou som: {0}", string.IsNullOrEmpty(sfxLabel) ? sfxId : sfxLabel),
                        MsgKind = "sfx",
                        SenderRole = mPeerRole,
                        MediaData = !string.IsNullOrEmpty(customMedia) ? customMedia : sfxId,
                        MediaLabel = string.IsNullOrEmpty(sfxLabel) ? sfxId : sfxLabel,
                        SentAtMs = tsMs,
                        IsSelf = string.Equals(senderId, cfg.ClientId, StringComparison.Ordinal)
                    }, false);
                }
                return;
            }

            string text = GetStr(body, "text");
            if (string.IsNullOrWhiteSpace(text)) return;

            bool isBannedSender = false;
            string peerRole = "";
            string forcedNick = null;
            lock (_lock)
            {
                if (_adminState == null) LoadAdminStateForRoomLocked();
                isBannedSender = !string.IsNullOrEmpty(senderId) && _adminState.BannedIds.Contains(senderId);
                peerRole = EffectiveRoleLocked(senderId);
                if (string.IsNullOrEmpty(peerRole)) peerRole = ChatAdmin.NormalizeRole(GetStr(body, "role"));
                if (!string.IsNullOrEmpty(senderId)) _adminState.Nicknames.TryGetValue(senderId, out forcedNick);
                if (!string.IsNullOrEmpty(senderId))
                {
                    bool prevShare = _peers.ContainsKey(senderId) && _peers[senderId].IsSharingScreen;
                    string prevTitle = _peers.ContainsKey(senderId) ? _peers[senderId].ShareTitle : "";
                    bool prevVoice = _peers.ContainsKey(senderId) && _peers[senderId].InVoiceCall;
                    bool prevVmute = _peers.ContainsKey(senderId) && _peers[senderId].VoiceMuted;
                    UpsertPeerLocked(
                        senderId,
                        ClampStr(GetStr(body, "name"), 40),
                        ClampStr(GetStr(body, "handle"), 32),
                        ClampStr(GetStr(body, "av"), 240),
                        ClampStr(GetStr(body, "color"), 16),
                        ClampStr(GetStr(body, "track"), 90),
                        peerRole,
                        prevShare,
                        prevTitle,
                        tsMs,
                        prevVoice,
                        prevVmute);
                }
            }
            if (isBannedSender) return;

            var msg = new ChatMessage
            {
                Id = msgId,
                SenderId = senderId,
                DisplayName = !string.IsNullOrEmpty(forcedNick) ? forcedNick : ClampStr(GetStr(body, "name"), 40),
                Handle = ClampStr(GetStr(body, "handle"), 32),
                AvatarUrl = ClampStr(GetStr(body, "av"), 240),
                AccentColor = ClampStr(GetStr(body, "color"), 16),
                PlayingTrack = ClampStr(GetStr(body, "track"), 90),
                Text = ClampStr(text, 800),
                MsgKind = "chat",
                SenderRole = peerRole,
                SentAtMs = tsMs,
                IsSelf = string.Equals(senderId, cfg.ClientId, StringComparison.Ordinal)
            };
            if (string.IsNullOrWhiteSpace(msg.DisplayName)) msg.DisplayName = "EchoUser";
            if (string.IsNullOrWhiteSpace(msg.AccentColor)) msg.AccentColor = "#1DB954";

            ThemeConfig themeCfg = ThemeManager.Current;
            if (themeCfg.AutoTranslateChat && !msg.IsSelf && _translator != null)
            {
                string targetLang = string.Equals(themeCfg.ChatTranslateLang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "pt";
                await TranslateMessageObjectAsync(msg, targetLang);
            }

            IngestMessage(msg, false);
        }

        public async Task RetranslateExistingAsync()
        {
            ThemeConfig themeCfg = ThemeManager.Current;
            if (!themeCfg.AutoTranslateChat || _translator == null)
            {
                RaiseStateChanged();
                return;
            }
            string targetLang = string.Equals(themeCfg.ChatTranslateLang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "pt";

            List<ChatMessage> targets = new List<ChatMessage>();
            lock (_lock)
            {
                foreach (ChatMessage m in _messages)
                {
                    if (!m.IsSelf && !string.Equals(m.TranslatedLang, targetLang, StringComparison.OrdinalIgnoreCase))
                    {
                        targets.Add(m);
                    }
                }
            }
            if (targets.Count == 0)
            {
                RaiseStateChanged();
                return;
            }

            bool anyUpdated = false;
            foreach (ChatMessage m in targets)
            {
                if (await TranslateMessageObjectAsync(m, targetLang))
                {
                    anyUpdated = true;
                }
            }
            if (anyUpdated)
            {
                RaiseStateChanged();
            }
        }

        private async Task<bool> TranslateMessageObjectAsync(ChatMessage msg, string targetLang)
        {
            if (msg == null || _translator == null || string.IsNullOrWhiteSpace(msg.Text)) return false;
            try
            {
                ChatTextTranslation tr = await _translator.TranslateTextAsync(msg.Text, targetLang);
                if (tr != null && (!string.IsNullOrEmpty(tr.DetectedSourceLang) || tr.WasTranslated))
                {
                    lock (_lock)
                    {
                        msg.TranslatedLang = targetLang;
                        msg.SourceLang = tr.DetectedSourceLang ?? "";
                        msg.TranslatedText = tr.WasTranslated ? (tr.TranslatedText ?? "") : "";
                    }
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private void IngestMessage(ChatMessage msg, bool fromLocalSend)
        {
            if (msg == null || string.IsNullOrEmpty(msg.Id)) return;

            bool isNew = false;
            lock (_lock)
            {
                if (_seenIds.Add(msg.Id))
                {
                    isNew = true;
                    _seenOrder.Enqueue(msg.Id);
                    while (_seenOrder.Count > MaxSeenIds)
                    {
                        string old = _seenOrder.Dequeue();
                        _seenIds.Remove(old);
                    }
                    _messages.Add(msg);
                    if (_messages.Count > MaxMessages)
                    {
                        _messages.RemoveRange(0, _messages.Count - MaxMessages);
                    }
                    // Mantem no maximo 20 clipes de audio em RAM para nunca acumular memoria
                    int mediaCount = 0;
                    for (int i = _messages.Count - 1; i >= 0; i--)
                    {
                        if (!string.IsNullOrEmpty(_messages[i].MediaData) && _messages[i].MediaData.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                        {
                            mediaCount++;
                            if (mediaCount > 20) _messages[i].MediaData = "";
                        }
                    }
                    if (!msg.IsSelf && !fromLocalSend && !string.Equals(msg.MsgKind, "mod", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!_readIds.Contains(msg.Id))
                        {
                            _unreadCount++;
                        }
                    }
                    _lastPreview = string.Format("{0}: {1}", msg.DisplayName, msg.Text);
                }
            }

            if (isNew)
            {
                Action<ChatMessage> handler = MessageReceived;
                if (handler != null)
                {
                    try { handler(msg); } catch { }
                }
                RaiseStateChanged();
            }
        }

        private void RaisePresenceRequested()
        {
            Action handler = PresenceRequested;
            if (handler != null)
            {
                try { handler(); } catch { }
            }
        }

        private void RaiseStateChanged()
        {
            Action handler = StateChanged;
            if (handler != null)
            {
                try { handler(); } catch { }
            }
        }

        private void UpsertPeerLocked(
            string senderId,
            string displayName,
            string handle,
            string avatarUrl,
            string accentColor,
            string playingTrack,
            string role,
            bool sharingScreen,
            string shareTitle,
            long tsMs,
            bool inVoiceCall = false,
            bool voiceMuted = false,
            string playingGame = "")
        {
            if (string.IsNullOrEmpty(senderId)) return;
            ChatPeerInfo p;
            if (!_peers.TryGetValue(senderId, out p))
            {
                p = new ChatPeerInfo { SenderId = senderId };
                _peers[senderId] = p;
            }
            if (!string.IsNullOrWhiteSpace(displayName)) p.DisplayName = displayName;
            if (string.IsNullOrWhiteSpace(p.DisplayName)) p.DisplayName = "EchoUser";
            if (!string.IsNullOrEmpty(handle)) p.Handle = handle;
            if (!string.IsNullOrEmpty(avatarUrl)) p.AvatarUrl = avatarUrl;
            if (!string.IsNullOrWhiteSpace(accentColor)) p.AccentColor = accentColor;
            if (string.IsNullOrWhiteSpace(p.AccentColor)) p.AccentColor = "#1DB954";
            p.PlayingTrack = playingTrack ?? "";
            p.PlayingGame = playingGame ?? "";
            if (!string.IsNullOrEmpty(role)) p.Role = ChatAdmin.NormalizeRole(role);
            p.IsSelf = string.Equals(senderId, _settings.ClientId, StringComparison.Ordinal);
            if (tsMs >= p.LastSeenMs)
            {
                p.LastSeenMs = tsMs;
                p.IsSharingScreen = sharingScreen;
                p.ShareTitle = shareTitle ?? "";
                p.InVoiceCall = inVoiceCall;
                p.VoiceMuted = voiceMuted;
            }
        }

        private static string ExtractSafeAttachmentUrl(Dictionary<string, object> ev, string relayBaseUrl)
        {
            if (ev == null || !ev.ContainsKey("attachment")) return null;
            var att = ev["attachment"] as Dictionary<string, object>;
            if (att == null) return null;
            string url = GetStr(att, "url").Trim();
            Uri attUri;
            Uri relayUri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out attUri) || !Uri.TryCreate(relayBaseUrl, UriKind.Absolute, out relayUri))
            {
                return null;
            }
            if (attUri.Scheme != Uri.UriSchemeHttp && attUri.Scheme != Uri.UriSchemeHttps) return null;
            bool sameHost = string.Equals(attUri.Host, relayUri.Host, StringComparison.OrdinalIgnoreCase);
            bool isNtfy = attUri.Host.EndsWith(".ntfy.sh", StringComparison.OrdinalIgnoreCase)
                || string.Equals(attUri.Host, "ntfy.sh", StringComparison.OrdinalIgnoreCase);
            return (sameHost || isNtfy) ? url : null;
        }

        private static ChatPermission ParseActionPermission(string act)
        {
            switch (act)
            {
                case "mute":
                case "unmute":
                    return ChatPermission.Mute;
                case "nick":
                case "nickname":
                case "apelido":
                    return ChatPermission.SetNickname;
                case "delete":
                case "del":
                case "apagar":
                    return ChatPermission.DeleteMessage;
                case "warn":
                case "advertir":
                    return ChatPermission.Warn;
                case "kick":
                    return ChatPermission.Kick;
                case "clear":
                case "limpar":
                case "limparchat":
                    return ChatPermission.ClearChat;
                case "lock":
                case "trancar":
                case "unlock":
                case "destrancar":
                    return ChatPermission.LockRoom;
                case "slow":
                case "slowmode":
                case "modolento":
                    return ChatPermission.SlowMode;
                case "announce":
                case "anuncio":
                case "anúncio":
                    return ChatPermission.Announce;
                case "ban":
                case "banir":
                case "unban":
                case "desbanir":
                    return ChatPermission.Ban;
                case "role":
                case "cargo":
                case "auditclear":
                    return ChatPermission.AssignRole;
                case "set-dev":
                case "dev":
                    return ChatPermission.ManageDev;
                default:
                    throw new ArgumentException("Acao de moderacao desconhecida: " + act);
            }
        }

        private static bool NeedsTarget(string act)
        {
            switch (act)
            {
                case "clear":
                case "limpar":
                case "limparchat":
                case "lock":
                case "trancar":
                case "unlock":
                case "destrancar":
                case "slow":
                case "slowmode":
                case "modolento":
                case "announce":
                case "anuncio":
                case "anúncio":
                case "auditclear":
                    return false;
                default:
                    return true;
            }
        }

        private async Task SendAdminSyncAsync(ChatSettings cfg)
        {
            Dictionary<string, object> syncPacket;
            lock (_lock)
            {
                if (_adminState == null) LoadAdminStateForRoomLocked();
                var rolesCopy = new Dictionary<string, string>(_adminState.Roles, StringComparer.Ordinal);
                var mutedCopy = new Dictionary<string, long>(_adminState.MutedUntil, StringComparer.Ordinal);
                var nicksCopy = new Dictionary<string, string>(_adminState.Nicknames, StringComparer.Ordinal);
                var bannedCopy = new List<string>(_adminState.BannedIds);
                var devCopy = new List<string>(_adminState.DevIds ?? new HashSet<string>(StringComparer.Ordinal));
                var annSync = _adminState.Announcement != null && _adminState.Announcement.Active
                    ? new Dictionary<string, object>
                    {
                        { "id", _adminState.Announcement.Id ?? "" },
                        { "text", _adminState.Announcement.Text ?? "" },
                        { "authorName", _adminState.Announcement.AuthorName ?? "" },
                        { "authorRole", _adminState.Announcement.AuthorRole ?? "" },
                        { "sentAtMs", _adminState.Announcement.SentAtMs },
                        { "active", _adminState.Announcement.Active }
                    }
                    : null;
                syncPacket = new Dictionary<string, object>
                {
                    { "k", "sync" },
                    { "id", Guid.NewGuid().ToString("N").Substring(0, 14) },
                    { "sid", cfg.ClientId },
                    { "ownerClaim", IsLocalOwner() },
                    { "roomLocked", _adminState.RoomLocked },
                    { "slowModeSec", _adminState.SlowModeSec },
                    { "roles", rolesCopy },
                    { "muted", mutedCopy },
                    { "nicknames", nicksCopy },
                    { "banned", bannedCopy },
                    { "devIds", devCopy },
                    { "announcement", annSync },
                    { "ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
                };
            }
            try
            {
                await PostEncryptedPacketAsync(cfg, Json.Serialize(syncPacket));
            }
            catch
            {
            }
        }

        private void ApplyAdminSyncPacket(Dictionary<string, object> body, string senderId)
        {
            if (body == null || string.IsNullOrEmpty(senderId)) return;
            lock (_lock)
            {
                if (_adminState == null) LoadAdminStateForRoomLocked();
                bool ownerClaim = GetBool(body, "ownerClaim");
                bool trustedOwner = ownerClaim && (!IsLocalOwner() || string.Equals(senderId, _settings.ClientId, StringComparison.Ordinal));
                if (trustedOwner)
                {
                    _remoteRootOwnerIds.Add(senderId);
                    _adminState.Roles[senderId] = ChatAdmin.RoleDono;
                }
                if (EffectiveRoleLocked(senderId) != ChatAdmin.RoleDono) return;

                if (body.ContainsKey("roomLocked"))
                {
                    try { _adminState.RoomLocked = Convert.ToBoolean(body["roomLocked"]); } catch { }
                }
                if (body.ContainsKey("slowModeSec"))
                {
                    try { _adminState.SlowModeSec = Math.Max(0, Math.Min(300, Convert.ToInt32(body["slowModeSec"]))); } catch { }
                }
                if (body.ContainsKey("roles") && body["roles"] is Dictionary<string, object>)
                {
                    foreach (var kv in (Dictionary<string, object>)body["roles"])
                    {
                        string nr = ChatAdmin.NormalizeRole(Convert.ToString(kv.Value));
                        if (!string.IsNullOrEmpty(nr)) _adminState.Roles[kv.Key] = nr;
                    }
                }
                if (body.ContainsKey("nicknames") && body["nicknames"] is Dictionary<string, object>)
                {
                    foreach (var kv in (Dictionary<string, object>)body["nicknames"])
                    {
                        string nick = ClampStr(Convert.ToString(kv.Value), 40);
                        if (!string.IsNullOrEmpty(nick)) _adminState.Nicknames[kv.Key] = nick;
                    }
                }
                if (body.ContainsKey("muted") && body["muted"] is Dictionary<string, object>)
                {
                    foreach (var kv in (Dictionary<string, object>)body["muted"])
                    {
                        try
                        {
                            long until = Convert.ToInt64(kv.Value);
                            if (until > 0) _adminState.MutedUntil[kv.Key] = until;
                        }
                        catch { }
                    }
                }
                if (body.ContainsKey("banned") && body["banned"] is System.Collections.ArrayList)
                {
                    foreach (object item in (System.Collections.ArrayList)body["banned"])
                    {
                        string bid = Convert.ToString(item);
                        if (!string.IsNullOrWhiteSpace(bid)) _adminState.BannedIds.Add(bid);
                    }
                }
                if (trustedOwner && body.ContainsKey("devIds") && body["devIds"] is System.Collections.ArrayList)
                {
                    if (_adminState.DevIds == null) _adminState.DevIds = new HashSet<string>(StringComparer.Ordinal);
                    _adminState.DevIds.Clear();
                    _globalDevIds.Clear();
                    foreach (object item in (System.Collections.ArrayList)body["devIds"])
                    {
                        string did = Convert.ToString(item);
                        if (!string.IsNullOrWhiteSpace(did))
                        {
                            _adminState.DevIds.Add(did.Trim());
                            _globalDevIds.Add(did.Trim());
                        }
                    }
                    if (IsLocalOwner() && !string.IsNullOrEmpty(_settings.ClientId))
                    {
                        _adminState.DevIds.Add(_settings.ClientId);
                        _globalDevIds.Add(_settings.ClientId);
                    }
                    ChatAdmin.SaveGlobalDevIds(_globalDevIds, AdminStorePath);
                }
                if (body.ContainsKey("announcement") && body["announcement"] is Dictionary<string, object>)
                {
                    var ad = (Dictionary<string, object>)body["announcement"];
                    _adminState.Announcement = new ChatAnnouncement
                    {
                        Id = ad.ContainsKey("id") ? Convert.ToString(ad["id"]) ?? "" : "",
                        Text = ad.ContainsKey("text") ? ClampStr(Convert.ToString(ad["text"]) ?? "", 220) : "",
                        AuthorName = ad.ContainsKey("authorName") ? ClampStr(Convert.ToString(ad["authorName"]) ?? "", 40) : "",
                        AuthorRole = ad.ContainsKey("authorRole") ? ChatAdmin.NormalizeRole(Convert.ToString(ad["authorRole"])) : "",
                        SentAtMs = ad.ContainsKey("sentAtMs") ? Convert.ToInt64(ad["sentAtMs"]) : 0L,
                        Active = ad.ContainsKey("active") && Convert.ToBoolean(ad["active"])
                    };
                }
                else if (body.ContainsKey("announcement") && body["announcement"] == null)
                {
                    _adminState.Announcement = new ChatAnnouncement { Active = false };
                }
                ChatAdmin.SaveRoomState(_adminState, AdminStorePath);
            }
            RaiseStateChanged();
        }

        private void ApplyModerationPacket(Dictionary<string, object> body, bool fromLocalSend)
        {
            if (body == null) return;
            string modId = GetStr(body, "id");
            string actorId = GetStr(body, "sid");
            string actorName = ClampStr(GetStr(body, "actorName"), 40);
            if (string.IsNullOrWhiteSpace(actorName)) actorName = "Admin";
            string act = GetStr(body, "act").Trim().ToLowerInvariant();
            string target = GetStr(body, "target").Trim();
            string targetName = ClampStr(GetStr(body, "targetName"), 40);
            if (string.IsNullOrWhiteSpace(targetName)) targetName = target;
            string val = act == "announce" || act == "anuncio" || act == "anúncio"
                ? ClampStr(GetStr(body, "val").Trim(), 220)
                : GetStr(body, "val").Trim();
            string reason = ClampStr(GetStr(body, "reason"), 140);

            long tsMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (body.ContainsKey("ts"))
            {
                try { tsMs = Convert.ToInt64(body["ts"]); } catch { }
            }

            ChatPermission perm;
            try { perm = ParseActionPermission(act); } catch { return; }

            string noticeText = null;
            string actorRole = "";
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(modId) && !_seenIds.Add("mod_applied:" + modId))
                {
                    return;
                }
                if (_adminState == null) LoadAdminStateForRoomLocked();
                bool ownerClaim = GetBool(body, "ownerClaim");
                bool trustedRoot = fromLocalSend
                    ? IsLocalOwner()
                    : (ownerClaim && (!IsLocalOwner() || string.Equals(actorId, _settings.ClientId, StringComparison.Ordinal)));
                if (trustedRoot && !string.IsNullOrEmpty(actorId))
                {
                    _remoteRootOwnerIds.Add(actorId);
                    if (string.IsNullOrEmpty(EffectiveRoleLocked(actorId)))
                    {
                        _adminState.Roles[actorId] = ChatAdmin.RoleDono;
                    }
                }
                actorRole = EffectiveRoleLocked(actorId);
                string targetRole = EffectiveRoleLocked(target);

                if (perm == ChatPermission.ManageDev)
                {
                    if (!trustedRoot || string.IsNullOrEmpty(target)) return;
                }
                else if (!fromLocalSend)
                {
                    if (!ChatAdmin.HasPermission(actorRole, perm)) return;
                    if (NeedsTarget(act) && !ChatAdmin.CanActOnTarget(actorRole, targetRole, perm)) return;
                }

                switch (act)
                {
                    case "mute":
                    {
                        int mins = 10;
                        if (string.Equals(val, "perm", StringComparison.OrdinalIgnoreCase) || val == "0" || val == "-1")
                        {
                            _adminState.MutedUntil[target] = long.MaxValue;
                            noticeText = string.Format("{0} silenciou {1} (permanente).", actorName, targetName);
                        }
                        else
                        {
                            if (!int.TryParse(val, out mins) || mins < 1) mins = 10;
                            if (mins > 43200) mins = 43200;
                            _adminState.MutedUntil[target] = tsMs + (mins * 60000L);
                            noticeText = string.Format("{0} silenciou {1} por {2} min.", actorName, targetName, mins);
                        }
                        break;
                    }
                    case "unmute":
                        _adminState.MutedUntil.Remove(target);
                        noticeText = string.Format("{0} removeu o silenciamento de {1}.", actorName, targetName);
                        break;
                    case "nick":
                    case "nickname":
                    case "apelido":
                    {
                        string cleanNick = ClampStr(val, 40);
                        if (string.IsNullOrWhiteSpace(cleanNick))
                        {
                            _adminState.Nicknames.Remove(target);
                            noticeText = string.Format("{0} restaurou o apelido de {1}.", actorName, targetName);
                        }
                        else
                        {
                            _adminState.Nicknames[target] = cleanNick;
                            noticeText = string.Format("{0} alterou o apelido de {1} para \"{2}\".", actorName, targetName, cleanNick);
                        }
                        break;
                    }
                    case "delete":
                    case "del":
                    case "apagar":
                    {
                        string delId = !string.IsNullOrEmpty(val) ? val : target;
                        int removed = _messages.RemoveAll(delegate(ChatMessage m) { return string.Equals(m.Id, delId, StringComparison.Ordinal); });
                        if (removed > 0)
                        {
                            noticeText = string.Format("{0} apagou uma mensagem da sala.", actorName);
                        }
                        break;
                    }
                    case "warn":
                    case "advertir":
                        noticeText = string.IsNullOrWhiteSpace(reason)
                            ? string.Format("[AVISO] {0} advertiu {1}.", actorName, targetName)
                            : string.Format("[AVISO] {0} advertiu {1}: {2}", actorName, targetName, reason);
                        break;
                    case "kick":
                        _adminState.KickedUntil[target] = tsMs + 60000L;
                        noticeText = string.IsNullOrWhiteSpace(reason)
                            ? string.Format("{0} expulsou {1} da sala (60s).", actorName, targetName)
                            : string.Format("{0} expulsou {1} da sala (60s): {2}", actorName, targetName, reason);
                        break;
                    case "clear":
                    case "limpar":
                    case "limparchat":
                        _messages.Clear();
                        noticeText = string.Format("Chat limpo por {0}.", actorName);
                        break;
                    case "lock":
                    case "trancar":
                    {
                        bool nextLocked = string.IsNullOrWhiteSpace(val)
                            ? !_adminState.RoomLocked
                            : (val == "1" || string.Equals(val, "true", StringComparison.OrdinalIgnoreCase));
                        _adminState.RoomLocked = nextLocked;
                        noticeText = nextLocked
                            ? string.Format("Sala trancada por {0} (apenas Staff/ADM/Dono falam).", actorName)
                            : string.Format("Sala destrancada por {0}.", actorName);
                        break;
                    }
                    case "unlock":
                    case "destrancar":
                        _adminState.RoomLocked = false;
                        noticeText = string.Format("Sala destrancada por {0}.", actorName);
                        break;
                    case "slow":
                    case "slowmode":
                    case "modolento":
                    {
                        int sec = 0;
                        int.TryParse(val, out sec);
                        sec = Math.Max(0, Math.Min(300, sec));
                        _adminState.SlowModeSec = sec;
                        noticeText = sec > 0
                            ? string.Format("Modo lento definido para {0}s por {1}.", sec, actorName)
                            : string.Format("Modo lento desativado por {0}.", actorName);
                        break;
                    }
                    case "announce":
                    case "anuncio":
                    case "anúncio":
                    {
                        bool turnOff = string.IsNullOrWhiteSpace(val)
                            || string.Equals(val, "off", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(val, "limpar", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(val, "clear", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(val, "remover", StringComparison.OrdinalIgnoreCase);
                        if (turnOff)
                        {
                            _adminState.Announcement = new ChatAnnouncement { Active = false };
                            noticeText = string.Format("{0} removeu o anuncio fixado.", actorName);
                        }
                        else
                        {
                            string cleanAnn = ClampStr(val, 220);
                            _adminState.Announcement = new ChatAnnouncement
                            {
                                Id = modId,
                                Text = cleanAnn,
                                AuthorName = actorName,
                                AuthorRole = actorRole,
                                SentAtMs = tsMs,
                                Active = true
                            };
                            noticeText = string.Format("[ANUNCIO] {0}: {1}", actorName, cleanAnn);
                        }
                        break;
                    }
                    case "ban":
                    case "banir":
                        _adminState.BannedIds.Add(target);
                        noticeText = string.IsNullOrWhiteSpace(reason)
                            ? string.Format("[BAN] {0} baniu {1} permanentemente da sala.", actorName, targetName)
                            : string.Format("[BAN] {0} baniu {1}: {2}", actorName, targetName, reason);
                        break;
                    case "unban":
                    case "desbanir":
                        _adminState.BannedIds.Remove(target);
                        noticeText = string.Format("{0} desbaniu {1}.", actorName, targetName);
                        break;
                    case "role":
                    case "cargo":
                    {
                        string newRole = ChatAdmin.NormalizeRole(val);
                        if (string.IsNullOrEmpty(newRole))
                        {
                            _adminState.Roles.Remove(target);
                            noticeText = string.Format("{0} removeu o cargo administrativo de {1}.", actorName, targetName);
                        }
                        else
                        {
                            _adminState.Roles[target] = newRole;
                            noticeText = string.Format("{0} promoveu {1} para o cargo {2}.", actorName, targetName, newRole.ToUpperInvariant());
                        }
                        break;
                    }
                    case "set-dev":
                    case "dev":
                    {
                        if (_adminState.DevIds == null) _adminState.DevIds = new HashSet<string>(StringComparer.Ordinal);
                        bool grantDev = !(val == "0" || string.Equals(val, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(val, "remove", StringComparison.OrdinalIgnoreCase) || string.Equals(val, "remover", StringComparison.OrdinalIgnoreCase));
                        if (grantDev)
                        {
                            _adminState.DevIds.Add(target);
                            _globalDevIds.Add(target);
                            noticeText = string.Format("[DEV] {0} concedeu o cargo exclusivo DEV para {1}.", actorName, targetName);
                        }
                        else
                        {
                            _adminState.DevIds.Remove(target);
                            _globalDevIds.Remove(target);
                            noticeText = string.Format("[DEV] {0} removeu o cargo exclusivo DEV de {1}.", actorName, targetName);
                        }
                        ChatAdmin.SaveGlobalDevIds(_globalDevIds, AdminStorePath);
                        break;
                    }
                    case "auditclear":
                        if (_adminState.AuditLog != null) _adminState.AuditLog.Clear();
                        noticeText = string.Format("{0} limpou o historico de auditoria da sala.", actorName);
                        break;
                }
                if (act != "auditclear")
                {
                    ChatAdmin.RecordAuditEntry(_adminState, new ChatAuditEntry
                    {
                        Id = modId,
                        TimestampMs = tsMs,
                        ActorId = actorId,
                        ActorName = actorName,
                        ActorRole = actorRole,
                        Action = act,
                        TargetId = target,
                        TargetName = targetName,
                        Value = val,
                        Reason = reason
                    });
                }
                ChatAdmin.SaveRoomState(_adminState, AdminStorePath);
            }

            if (!string.IsNullOrEmpty(noticeText))
            {
                IngestMessage(new ChatMessage
                {
                    Id = "notice:" + modId,
                    SenderId = actorId,
                    DisplayName = actorName,
                    AccentColor = "#1DB954",
                    Text = noticeText,
                    MsgKind = "mod",
                    SenderRole = actorRole,
                    SentAtMs = tsMs,
                    IsSelf = fromLocalSend
                }, true);
            }
            else
            {
                RaiseStateChanged();
            }
        }

        private ChatSettings LoadSettings()
        {
            var def = new ChatSettings
            {
                ClientId = Guid.NewGuid().ToString("N").Substring(0, 16),
                RoomCode = DefaultRoomCode,
                RoomPassword = "",
                RelayBaseUrl = DefaultRelayUrl,
                Nickname = "",
                ShareNowPlaying = true
            };

            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string raw = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                    var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                    if (dict != null)
                    {
                        string cid = GetStr(dict, "clientId");
                        if (!string.IsNullOrWhiteSpace(cid)) def.ClientId = ClampStr(cid, 32);
                        if (dict.ContainsKey("roomCode")) def.RoomCode = NormalizeRoomCode(GetStr(dict, "roomCode"));
                        if (dict.ContainsKey("roomPassword")) def.RoomPassword = ClampStr(GetStr(dict, "roomPassword"), 64);
                        if (dict.ContainsKey("relayBaseUrl")) def.RelayBaseUrl = NormalizeRelayUrl(GetStr(dict, "relayBaseUrl"));
                        if (dict.ContainsKey("nickname")) def.Nickname = ClampStr(GetStr(dict, "nickname"), 40);
                        if (dict.ContainsKey("shareNowPlaying"))
                        {
                            try { def.ShareNowPlaying = Convert.ToBoolean(dict["shareNowPlaying"]); } catch { }
                        }
                    }
                }
            }
            catch
            {
            }
            return def;
        }

        private void LoadReadIdsLocked()
        {
            try
            {
                if (!File.Exists(SettingsFilePath)) return;
                string raw = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                if (dict == null || !dict.ContainsKey("readMsgIds")) return;
                var list = dict["readMsgIds"] as System.Collections.IEnumerable;
                if (list == null) return;
                foreach (object item in list)
                {
                    string id = Convert.ToString(item);
                    RecordReadIdLocked(id);
                }
            }
            catch
            {
            }
        }

        private void SaveSettingsLocked()
        {
            try
            {
                string dir = Path.GetDirectoryName(SettingsFilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var payload = new Dictionary<string, object>
                {
                    { "clientId", _settings.ClientId },
                    { "roomCode", _settings.RoomCode },
                    { "roomPassword", _settings.RoomPassword ?? "" },
                    { "relayBaseUrl", _settings.RelayBaseUrl },
                    { "nickname", _settings.Nickname ?? "" },
                    { "shareNowPlaying", _settings.ShareNowPlaying },
                    { "readMsgIds", _readOrder.ToArray() }
                };
                File.WriteAllText(SettingsFilePath, Json.Serialize(payload), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static ChatSettings CloneSettings(ChatSettings s)
        {
            return new ChatSettings
            {
                ClientId = s.ClientId,
                RoomCode = s.RoomCode,
                RoomPassword = s.RoomPassword,
                RelayBaseUrl = s.RelayBaseUrl,
                Nickname = s.Nickname,
                ShareNowPlaying = s.ShareNowPlaying
            };
        }

        private static void DeriveRoomKeys(string roomCode, string password, out byte[] aesKey, out byte[] hmacKey)
        {
            string norm = NormalizeRoomCode(roomCode);
            aesKey = Sha256Bytes(string.Format("echostatus-aes-v1:{0}:{1}", norm, password ?? ""));
            hmacKey = Sha256Bytes(string.Format("echostatus-mac-v1:{0}:{1}", norm, password ?? ""));
        }

        private static byte[] Sha256Bytes(string text)
        {
            using (var sha = SHA256.Create())
            {
                return sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
            }
        }

        private static byte[] ComputeMac(byte[] hmacKey, byte[] iv, byte[] cipherText)
        {
            using (var hmac = new HMACSHA256(hmacKey))
            {
                byte[] combined = new byte[iv.Length + cipherText.Length];
                Buffer.BlockCopy(iv, 0, combined, 0, iv.Length);
                Buffer.BlockCopy(cipherText, 0, combined, iv.Length, cipherText.Length);
                return hmac.ComputeHash(combined);
            }
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= (a[i] ^ b[i]);
            return diff == 0;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return Convert.ToString(d[key]) ?? "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return false;
            try { return Convert.ToBoolean(d[key]); } catch { return false; }
        }

        private static string ClampStr(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= maxLen ? s : s.Substring(0, maxLen);
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
            }
            Stop();
            try { _postHttp.Dispose(); } catch { }
            try { _streamHttp.Dispose(); } catch { }
        }
    }
}
