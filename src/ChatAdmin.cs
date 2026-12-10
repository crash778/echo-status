using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public enum ChatPermission
    {
        Mute,
        SetNickname,
        DeleteMessage,
        Warn,
        Kick,
        ClearChat,
        LockRoom,
        SlowMode,
        Announce,
        Ban,
        AssignRole,
        ManageDev
    }

    public sealed class ChatAnnouncement
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public string AuthorName { get; set; }
        public string AuthorRole { get; set; }
        public long SentAtMs { get; set; }
        public bool Active { get; set; }
    }

    public sealed class ChatPeerInfo
    {
        public string SenderId { get; set; }
        public string DisplayName { get; set; }
        public string ForcedNickname { get; set; }
        public string Handle { get; set; }
        public string AvatarUrl { get; set; }
        public string AccentColor { get; set; }
        public string Role { get; set; }
        public bool IsDev { get; set; }
        public bool IsRootOwner { get; set; }
        public string PlayingTrack { get; set; }
        public string PlayingGame { get; set; }
        public bool IsSelf { get; set; }
        public bool IsOnline { get; set; }
        public bool IsMuted { get; set; }
        public long MutedUntilMs { get; set; }
        public bool IsBanned { get; set; }
        public bool IsSharingScreen { get; set; }
        public string ShareTitle { get; set; }
        public bool InVoiceCall { get; set; }
        public bool VoiceMuted { get; set; }
        public long LastSeenMs { get; set; }
    }

    public sealed class ChatRtcSignal
    {
        public string Id { get; set; }
        public string FromSenderId { get; set; }
        public string ToSenderId { get; set; }
        public string SignalType { get; set; }
        public string PayloadJson { get; set; }
        public long SentAtMs { get; set; }
    }

    public sealed class ChatAuditEntry
    {
        public string Id { get; set; }
        public long TimestampMs { get; set; }
        public string ActorId { get; set; }
        public string ActorName { get; set; }
        public string ActorRole { get; set; }
        public string Action { get; set; }
        public string TargetId { get; set; }
        public string TargetName { get; set; }
        public string Value { get; set; }
        public string Reason { get; set; }
    }

    public sealed class ChatRoomAdminState
    {
        public string RoomCode { get; set; }
        public bool RoomLocked { get; set; }
        public int SlowModeSec { get; set; }
        public long LastAuditPruneMs { get; set; }
        public Dictionary<string, string> Roles { get; set; }
        public Dictionary<string, long> MutedUntil { get; set; }
        public Dictionary<string, string> Nicknames { get; set; }
        public HashSet<string> BannedIds { get; set; }
        public HashSet<string> DevIds { get; set; }
        public Dictionary<string, long> KickedUntil { get; set; }
        public ChatAnnouncement Announcement { get; set; }
        public List<ChatAuditEntry> AuditLog { get; set; }
    }

    /// <summary>
    /// Controle de cargos e permissoes de moderacao do Chat da Comunidade:
    /// exatamente 3 cargos administrativos (dono, adm, staff) mais usuario comum.
    /// - staff : mute/unmute, trocar apelido, apagar mensagem, advertir (sem kick/ban/cargos)
    /// - adm   : poderes do staff + kick, limpar chat, trancar sala, modo lento (sem ban/cargos)
    /// - dono  : acesso total incluindo banir/desbanir e atribuir/remover cargos
    /// </summary>
    public static class ChatAdmin
    {
        public const string RoleNone = "";
        public const string RoleStaff = "staff";
        public const string RoleAdm = "adm";
        public const string RoleDono = "dono";
        public const long AuditRetentionDays = 30L;
        public const long AuditRetentionMs = AuditRetentionDays * 24L * 60L * 60L * 1000L;
        private const int MaxAuditEntries = 200;

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        private static readonly object _storeLock = new object();

        public static string AdminStorePath(string configOverride = null)
        {
            if (!string.IsNullOrEmpty(configOverride))
            {
                return Path.Combine(Path.GetDirectoryName(configOverride) ?? ".", "chat_admin.json");
            }
            return Path.Combine(TokenVault.ConfigDir, "chat_admin.json");
        }

        public static string NormalizeRole(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "dono" || s == "owner") return RoleDono;
            if (s == "adm" || s == "admin" || s == "administrador") return RoleAdm;
            if (s == "staff" || s == "mod") return RoleStaff;
            return RoleNone;
        }

        public static int GetRoleRank(string role)
        {
            string norm = NormalizeRole(role);
            if (norm == RoleDono) return 3;
            if (norm == RoleAdm) return 2;
            if (norm == RoleStaff) return 1;
            return 0;
        }

        public static bool HasPermission(string actorRole, ChatPermission perm)
        {
            int rank = GetRoleRank(actorRole);
            switch (perm)
            {
                case ChatPermission.Mute:
                case ChatPermission.SetNickname:
                case ChatPermission.DeleteMessage:
                case ChatPermission.Warn:
                case ChatPermission.Announce:
                    return rank >= 1; // Staff, ADM, Dono
                case ChatPermission.Kick:
                case ChatPermission.ClearChat:
                case ChatPermission.LockRoom:
                case ChatPermission.SlowMode:
                    return rank >= 2; // ADM, Dono
                case ChatPermission.Ban:
                case ChatPermission.AssignRole:
                    return rank >= 3; // Somente Dono
                case ChatPermission.ManageDev:
                    return false; // Cargo DEV exclusivo do Criador Original (Root Owner)
                default:
                    return false;
            }
        }

        public static bool CanActOnTarget(string actorRole, string targetRole, ChatPermission perm)
        {
            if (!HasPermission(actorRole, perm)) return false;
            int actorRank = GetRoleRank(actorRole);
            int targetRank = GetRoleRank(targetRole);

            if (perm == ChatPermission.ManageDev)
            {
                return false;
            }
            if (perm == ChatPermission.AssignRole)
            {
                return actorRank >= 3;
            }

            if (actorRank >= 3)
            {
                // Dono manda em tudo, exceto auto-banimento nao faz sentido mas nunca fica bloqueado abaixo
                return true;
            }
            return actorRank > targetRank;
        }

        public static string PermissionErrorText(string actorRole, ChatPermission perm)
        {
            string norm = NormalizeRole(actorRole);
            if (perm == ChatPermission.ManageDev)
            {
                return "Exclusivo do criador original (Root): nem Dono nem ADM pode alterar o cargo DEV.";
            }
            if (perm == ChatPermission.AssignRole)
            {
                return "Apenas o cargo DONO pode atribuir ou remover cargos.";
            }
            if (perm == ChatPermission.Ban)
            {
                return string.IsNullOrEmpty(norm)
                    ? "Voce nao tem permissao para banir."
                    : "Apenas o DONO pode banir usuarios (cargo ADM e Staff nao possuem ban).";
            }
            if (perm == ChatPermission.Kick || perm == ChatPermission.ClearChat || perm == ChatPermission.LockRoom || perm == ChatPermission.SlowMode)
            {
                return norm == RoleStaff
                    ? "Cargo STAFF nao possui essa permissao avancada (necessario ADM ou Dono)."
                    : "Permissao insuficiente para essa acao (necessario ADM ou Dono).";
            }
            return "Permissao insuficiente: necessario cargo Staff, ADM ou Dono.";
        }

        public static ChatRoomAdminState LoadRoomState(string roomCode, string adminStoreFile)
        {
            string normRoom = ChatClient.NormalizeRoomCode(roomCode);
            var st = NewEmptyRoom(normRoom);

            lock (_storeLock)
            {
                try
                {
                    if (!File.Exists(adminStoreFile)) return st;
                    string raw = File.ReadAllText(adminStoreFile, Encoding.UTF8);
                    var all = Json.Deserialize<Dictionary<string, object>>(raw);
                    if (all == null || !all.ContainsKey(normRoom)) return st;
                    var roomDict = all[normRoom] as Dictionary<string, object>;
                    if (roomDict == null) return st;

                    if (roomDict.ContainsKey("roomLocked"))
                    {
                        try { st.RoomLocked = Convert.ToBoolean(roomDict["roomLocked"]); } catch { }
                    }
                    if (roomDict.ContainsKey("slowModeSec"))
                    {
                        try { st.SlowModeSec = Math.Max(0, Math.Min(300, Convert.ToInt32(roomDict["slowModeSec"]))); } catch { }
                    }
                    if (roomDict.ContainsKey("roles"))
                    {
                        var rMap = roomDict["roles"] as Dictionary<string, object>;
                        if (rMap != null)
                        {
                            foreach (var kv in rMap)
                            {
                                string nr = NormalizeRole(Convert.ToString(kv.Value));
                                if (!string.IsNullOrEmpty(nr)) st.Roles[kv.Key] = nr;
                            }
                        }
                    }
                    if (roomDict.ContainsKey("muted"))
                    {
                        var mMap = roomDict["muted"] as Dictionary<string, object>;
                        if (mMap != null)
                        {
                            foreach (var kv in mMap)
                            {
                                try { st.MutedUntil[kv.Key] = Convert.ToInt64(kv.Value); } catch { }
                            }
                        }
                    }
                    if (roomDict.ContainsKey("nicknames"))
                    {
                        var nMap = roomDict["nicknames"] as Dictionary<string, object>;
                        if (nMap != null)
                        {
                            foreach (var kv in nMap)
                            {
                                string nv = Convert.ToString(kv.Value) ?? "";
                                if (!string.IsNullOrWhiteSpace(nv)) st.Nicknames[kv.Key] = nv.Trim();
                            }
                        }
                    }
                    if (roomDict.ContainsKey("banned"))
                    {
                        var bList = roomDict["banned"] as System.Collections.ArrayList;
                        if (bList != null)
                        {
                            foreach (object item in bList)
                            {
                                string sid = Convert.ToString(item);
                                if (!string.IsNullOrWhiteSpace(sid)) st.BannedIds.Add(sid.Trim());
                            }
                        }
                    }
                    if (roomDict.ContainsKey("devIds"))
                    {
                        var dList = roomDict["devIds"] as System.Collections.ArrayList;
                        if (dList != null)
                        {
                            foreach (object item in dList)
                            {
                                string did = Convert.ToString(item);
                                if (!string.IsNullOrWhiteSpace(did)) st.DevIds.Add(did.Trim());
                            }
                        }
                    }
                    if (roomDict.ContainsKey("lastAuditPruneMs"))
                    {
                        try { st.LastAuditPruneMs = Convert.ToInt64(roomDict["lastAuditPruneMs"]); } catch { }
                    }
                    if (roomDict.ContainsKey("announcement") && roomDict["announcement"] is Dictionary<string, object>)
                    {
                        var ad = (Dictionary<string, object>)roomDict["announcement"];
                        st.Announcement = new ChatAnnouncement
                        {
                            Id = ad.ContainsKey("id") ? Convert.ToString(ad["id"]) ?? "" : "",
                            Text = ad.ContainsKey("text") ? Convert.ToString(ad["text"]) ?? "" : "",
                            AuthorName = ad.ContainsKey("authorName") ? Convert.ToString(ad["authorName"]) ?? "" : "",
                            AuthorRole = ad.ContainsKey("authorRole") ? NormalizeRole(Convert.ToString(ad["authorRole"])) : "",
                            SentAtMs = ad.ContainsKey("sentAtMs") ? Convert.ToInt64(ad["sentAtMs"]) : 0L,
                            Active = ad.ContainsKey("active") && Convert.ToBoolean(ad["active"])
                        };
                    }
                    if (roomDict.ContainsKey("auditLog"))
                    {
                        var aList = roomDict["auditLog"] as System.Collections.ArrayList;
                        if (aList != null)
                        {
                            foreach (object item in aList)
                            {
                                var ed = item as Dictionary<string, object>;
                                if (ed == null) continue;
                                var entry = new ChatAuditEntry
                                {
                                    Id = ed.ContainsKey("id") ? Convert.ToString(ed["id"]) ?? "" : "",
                                    TimestampMs = ed.ContainsKey("ts") ? Convert.ToInt64(ed["ts"]) : 0L,
                                    ActorId = ed.ContainsKey("actorId") ? Convert.ToString(ed["actorId"]) ?? "" : "",
                                    ActorName = ed.ContainsKey("actorName") ? Convert.ToString(ed["actorName"]) ?? "" : "",
                                    ActorRole = ed.ContainsKey("actorRole") ? NormalizeRole(Convert.ToString(ed["actorRole"])) : "",
                                    Action = ed.ContainsKey("action") ? Convert.ToString(ed["action"]) ?? "" : "",
                                    TargetId = ed.ContainsKey("targetId") ? Convert.ToString(ed["targetId"]) ?? "" : "",
                                    TargetName = ed.ContainsKey("targetName") ? Convert.ToString(ed["targetName"]) ?? "" : "",
                                    Value = ed.ContainsKey("value") ? Convert.ToString(ed["value"]) ?? "" : "",
                                    Reason = ed.ContainsKey("reason") ? Convert.ToString(ed["reason"]) ?? "" : ""
                                };
                                st.AuditLog.Add(entry);
                            }
                        }
                    }
                    PruneExpiredAuditEntries(st);
                }
                catch
                {
                }
            }
            return st;
        }

        public static void PruneExpiredAuditEntries(ChatRoomAdminState st, long nowMs = 0)
        {
            if (st == null || st.AuditLog == null) return;
            long now = nowMs > 0 ? nowMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long cutoff = now - AuditRetentionMs;
            st.AuditLog.RemoveAll(delegate(ChatAuditEntry e)
            {
                return e == null || e.TimestampMs <= 0 || e.TimestampMs < cutoff;
            });
            if (st.AuditLog.Count > MaxAuditEntries)
            {
                st.AuditLog.RemoveRange(0, st.AuditLog.Count - MaxAuditEntries);
            }
            st.LastAuditPruneMs = now;
        }

        public static void RecordAuditEntry(ChatRoomAdminState st, ChatAuditEntry entry)
        {
            if (st == null || entry == null) return;
            if (st.AuditLog == null) st.AuditLog = new List<ChatAuditEntry>();
            if (!string.IsNullOrEmpty(entry.Id))
            {
                for (int i = 0; i < st.AuditLog.Count; i++)
                {
                    if (string.Equals(st.AuditLog[i].Id, entry.Id, StringComparison.Ordinal)) return;
                }
            }
            st.AuditLog.Add(entry);
            PruneExpiredAuditEntries(st);
        }

        public static void SaveRoomState(ChatRoomAdminState st, string adminStoreFile)
        {
            if (st == null) return;
            PruneExpiredAuditEntries(st);
            string normRoom = ChatClient.NormalizeRoomCode(st.RoomCode);

            lock (_storeLock)
            {
                try
                {
                    Dictionary<string, object> all = null;
                    if (File.Exists(adminStoreFile))
                    {
                        try
                        {
                            string existing = File.ReadAllText(adminStoreFile, Encoding.UTF8);
                            all = Json.Deserialize<Dictionary<string, object>>(existing);
                        }
                        catch
                        {
                        }
                    }
                    if (all == null) all = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

                    var mutedOut = new Dictionary<string, object>();
                    foreach (var kv in st.MutedUntil) mutedOut[kv.Key] = kv.Value;

                    var bannedArr = new List<string>(st.BannedIds);
                    var devArr = new List<string>(st.DevIds ?? new HashSet<string>(StringComparer.Ordinal));
                    var auditOut = new List<Dictionary<string, object>>();
                    if (st.AuditLog != null)
                    {
                        foreach (ChatAuditEntry e in st.AuditLog)
                        {
                            auditOut.Add(new Dictionary<string, object>
                            {
                                { "id", e.Id ?? "" },
                                { "ts", e.TimestampMs },
                                { "actorId", e.ActorId ?? "" },
                                { "actorName", e.ActorName ?? "" },
                                { "actorRole", e.ActorRole ?? "" },
                                { "action", e.Action ?? "" },
                                { "targetId", e.TargetId ?? "" },
                                { "targetName", e.TargetName ?? "" },
                                { "value", e.Value ?? "" },
                                { "reason", e.Reason ?? "" }
                            });
                        }
                    }

                    var annDict = st.Announcement != null
                        ? new Dictionary<string, object>
                        {
                            { "id", st.Announcement.Id ?? "" },
                            { "text", st.Announcement.Text ?? "" },
                            { "authorName", st.Announcement.AuthorName ?? "" },
                            { "authorRole", st.Announcement.AuthorRole ?? "" },
                            { "sentAtMs", st.Announcement.SentAtMs },
                            { "active", st.Announcement.Active }
                        }
                        : null;

                    all[normRoom] = new Dictionary<string, object>
                    {
                        { "roomLocked", st.RoomLocked },
                        { "slowModeSec", st.SlowModeSec },
                        { "lastAuditPruneMs", st.LastAuditPruneMs },
                        { "roles", st.Roles },
                        { "muted", mutedOut },
                        { "nicknames", st.Nicknames },
                        { "banned", bannedArr },
                        { "devIds", devArr },
                        { "announcement", annDict },
                        { "auditLog", auditOut }
                    };

                    string dir = Path.GetDirectoryName(adminStoreFile);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(adminStoreFile, Json.Serialize(all), Encoding.UTF8);
                }
                catch
                {
                }
            }
        }

        public static ChatRoomAdminState NewEmptyRoom(string normRoom)
        {
            return new ChatRoomAdminState
            {
                RoomCode = normRoom,
                RoomLocked = false,
                SlowModeSec = 0,
                LastAuditPruneMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Roles = new Dictionary<string, string>(StringComparer.Ordinal),
                MutedUntil = new Dictionary<string, long>(StringComparer.Ordinal),
                Nicknames = new Dictionary<string, string>(StringComparer.Ordinal),
                BannedIds = new HashSet<string>(StringComparer.Ordinal),
                DevIds = new HashSet<string>(StringComparer.Ordinal),
                KickedUntil = new Dictionary<string, long>(StringComparer.Ordinal),
                Announcement = new ChatAnnouncement(),
                AuditLog = new List<ChatAuditEntry>()
            };
        }

        public static string DevGrantsStorePath(string adminStoreFile)
        {
            string dir = !string.IsNullOrEmpty(adminStoreFile)
                ? (Path.GetDirectoryName(adminStoreFile) ?? ".")
                : TokenVault.ConfigDir;
            return Path.Combine(dir, "dev_grants.json");
        }

        public static HashSet<string> LoadGlobalDevIds(string adminStoreFile)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            string path = DevGrantsStorePath(adminStoreFile);
            lock (_storeLock)
            {
                try
                {
                    if (!File.Exists(path)) return set;
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                    if (dict != null && dict.ContainsKey("devIds") && dict["devIds"] is System.Collections.ArrayList)
                    {
                        foreach (object item in (System.Collections.ArrayList)dict["devIds"])
                        {
                            string did = Convert.ToString(item);
                            if (!string.IsNullOrWhiteSpace(did)) set.Add(did.Trim());
                        }
                    }
                }
                catch
                {
                }
            }
            return set;
        }

        public static void SaveGlobalDevIds(HashSet<string> devIds, string adminStoreFile)
        {
            string path = DevGrantsStorePath(adminStoreFile);
            lock (_storeLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    var arr = devIds != null ? new List<string>(devIds) : new List<string>();
                    File.WriteAllText(
                        path,
                        Json.Serialize(new Dictionary<string, object> { { "devIds", arr } }),
                        Encoding.UTF8);
                }
                catch
                {
                }
            }
        }
    }
}
