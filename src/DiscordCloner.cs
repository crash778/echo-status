using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class DiscordGuildItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string IconUrl { get; set; }
        public bool Owner { get; set; }
        public bool CanManage { get; set; }
        public int MemberCount { get; set; }
    }

    public sealed class CloneServerOptions
    {
        public string SourceGuildId { get; set; }
        public string TargetGuildId { get; set; }
        public bool CloneBasics { get; set; }
        public bool CloneRoles { get; set; }
        public bool CloneChannels { get; set; }
        public bool CloneEmojis { get; set; }
        public bool CloneStickers { get; set; }
    }

    public sealed class CloneServerStatus
    {
        public bool Running { get; set; }
        public bool Finished { get; set; }
        public bool Cancelled { get; set; }
        public string Phase { get; set; }
        public int Step { get; set; }
        public int TotalSteps { get; set; }
        public string Message { get; set; }
        public string SourceGuildName { get; set; }
        public string SourceGuildIcon { get; set; }
        public string TargetGuildName { get; set; }
        public string TargetGuildIcon { get; set; }
        public int RolesCreated { get; set; }
        public int CategoriesCreated { get; set; }
        public int ChannelsCreated { get; set; }
        public int EmojisCreated { get; set; }
        public int StickersCreated { get; set; }
        public int Errors { get; set; }
        public string ErrorMessage { get; set; }
    }

    public sealed class InspectedUserProfile
    {
        public string Id { get; set; }
        public string Username { get; set; }
        public string GlobalName { get; set; }
        public string AvatarUrl { get; set; }
        public string BannerUrl { get; set; }
        public string BannerColor { get; set; }
        public int? AccentColorInt { get; set; }
        public string Bio { get; set; }
        public string Pronouns { get; set; }
        public List<string> Badges { get; set; }
        public bool FullProfileLoaded { get; set; }
    }

    public sealed class CloneProfileRequest
    {
        public string UserId { get; set; }
        public string Target { get; set; }
        public bool CloneDisplayName { get; set; }
        public bool CloneAvatar { get; set; }
        public bool CloneBanner { get; set; }
        public bool CloneBannerColor { get; set; }
        public bool CloneBio { get; set; }
    }

    public sealed class ClearDmRequest
    {
        public string TargetId { get; set; }
        public long AfterUtcMs { get; set; }
        public long BeforeUtcMs { get; set; }
        public string TimeFilterLabel { get; set; }
        public int DelayMs { get; set; }
        public bool BackupBeforeDelete { get; set; }
    }

    public sealed class ClearDmHistoryItem
    {
        public string Id { get; set; }
        public string TargetId { get; set; }
        public string TargetUserId { get; set; }
        public string ChannelId { get; set; }
        public string TargetUsername { get; set; }
        public string TargetAvatarUrl { get; set; }
        public int DeletedCount { get; set; }
        public int ScannedCount { get; set; }
        public string TimeFilterLabel { get; set; }
        public int DurationSec { get; set; }
        public bool HadBackup { get; set; }
        public long FinishedAtMs { get; set; }
    }

    public sealed class ClearDmStatus
    {
        public bool Running { get; set; }
        public bool Finished { get; set; }
        public bool Cancelled { get; set; }
        public string Phase { get; set; }
        public string TargetId { get; set; }
        public string ChannelId { get; set; }
        public string TargetUserId { get; set; }
        public string TargetUsername { get; set; }
        public string TargetAvatarUrl { get; set; }
        public int ScannedCount { get; set; }
        public int FoundCount { get; set; }
        public int DeletedCount { get; set; }
        public int FailedCount { get; set; }
        public int TotalToDelete { get; set; }
        public int DelayMs { get; set; }
        public string TimeFilterLabel { get; set; }
        public int ElapsedSec { get; set; }
        public string BackupTxtPath { get; set; }
        public string BackupFolderPath { get; set; }
        public string Message { get; set; }
        public string ErrorMessage { get; set; }
        public List<ClearDmHistoryItem> History { get; set; }
    }

    public sealed class LeaveGuildsRequest
    {
        public List<string> GuildIds { get; set; }
        public int DelayMs { get; set; }
    }

    public sealed class LeaveGuildsStatus
    {
        public bool Running { get; set; }
        public bool Finished { get; set; }
        public bool Cancelled { get; set; }
        public string Phase { get; set; }
        public int Total { get; set; }
        public int LeftCount { get; set; }
        public int SkippedCount { get; set; }
        public int FailedCount { get; set; }
        public string CurrentGuildName { get; set; }
        public int DelayMs { get; set; }
        public string Message { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// Ferramentas de clonagem e extracao para Discord (baseadas no BrunnoClear-V2):
    /// Clonar Servidor, Clonar Perfil sem @username, Extrator de Icones/Emojis e Backup de Canal.
    /// </summary>
    public sealed class DiscordCloner : IDisposable
    {
        private const string DefaultApiBase = "https://discord.com/api/v9";
        private static readonly Regex SnowflakeRegex = new Regex(@"^\d{15,22}$", RegexOptions.Compiled);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16777216 };

        private readonly HttpClient _http;
        private readonly string _apiBase;
        private readonly string _cdnBase;
        private readonly object _statusLock = new object();
        private CancellationTokenSource _cloneCts;
        private CloneServerStatus _status = new CloneServerStatus
        {
            Phase = "idle",
            TotalSteps = 12,
            Message = ""
        };
        private readonly object _clearLock = new object();
        private CancellationTokenSource _clearCts;
        private long _clearStartedMs;
        private readonly List<ClearDmHistoryItem> _clearHistory = new List<ClearDmHistoryItem>();
        private ClearDmStatus _clearStatus = new ClearDmStatus
        {
            Phase = "idle",
            DelayMs = 700,
            TimeFilterLabel = "Todo o historico",
            Message = "",
            History = new List<ClearDmHistoryItem>()
        };
        private readonly object _leaveLock = new object();
        private CancellationTokenSource _leaveCts;
        private LeaveGuildsStatus _leaveStatus = new LeaveGuildsStatus
        {
            Phase = "idle",
            DelayMs = 900,
            Message = ""
        };

        public DiscordCloner(HttpClient http, string apiBaseOverride = null, string cdnBaseOverride = null)
        {
            _http = http ?? new HttpClient();
            _apiBase = string.IsNullOrWhiteSpace(apiBaseOverride)
                ? DefaultApiBase
                : apiBaseOverride.Trim().TrimEnd('/');
            _cdnBase = string.IsNullOrWhiteSpace(cdnBaseOverride)
                ? "https://cdn.discordapp.com"
                : cdnBaseOverride.Trim().TrimEnd('/');
        }

        public void Dispose()
        {
            CancelClone();
            CancelClearDm();
            CancelLeaveGuilds();
        }

        public CloneServerStatus GetCloneStatus()
        {
            lock (_statusLock)
            {
                return new CloneServerStatus
                {
                    Running = _status.Running,
                    Finished = _status.Finished,
                    Cancelled = _status.Cancelled,
                    Phase = _status.Phase ?? "idle",
                    Step = _status.Step,
                    TotalSteps = _status.TotalSteps,
                    Message = _status.Message ?? "",
                    SourceGuildName = _status.SourceGuildName ?? "",
                    SourceGuildIcon = _status.SourceGuildIcon ?? "",
                    TargetGuildName = _status.TargetGuildName ?? "",
                    TargetGuildIcon = _status.TargetGuildIcon ?? "",
                    RolesCreated = _status.RolesCreated,
                    CategoriesCreated = _status.CategoriesCreated,
                    ChannelsCreated = _status.ChannelsCreated,
                    EmojisCreated = _status.EmojisCreated,
                    StickersCreated = _status.StickersCreated,
                    Errors = _status.Errors,
                    ErrorMessage = _status.ErrorMessage ?? ""
                };
            }
        }

        public bool CancelClone()
        {
            lock (_statusLock)
            {
                if (_cloneCts != null && !_cloneCts.IsCancellationRequested)
                {
                    _cloneCts.Cancel();
                    _status.Cancelled = true;
                    _status.Message = "Cancelamento solicitado...";
                    return true;
                }
                return false;
            }
        }

        private async Task<Tuple<HttpStatusCode, string>> SendApiAsync(
            string method,
            string relativePath,
            string token,
            object jsonBody = null,
            CancellationToken ct = default(CancellationToken))
        {
            string url = _apiBase + relativePath;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                using (var req = new HttpRequestMessage(new HttpMethod(method), url))
                {
                    DiscordStatusClient.ApplyDiscordHeaders(req, token);
                    if (jsonBody != null)
                    {
                        req.Content = new StringContent(Json.Serialize(jsonBody), Encoding.UTF8, "application/json");
                    }
                    using (HttpResponseMessage res = await _http.SendAsync(req, ct))
                    {
                        string raw = await res.Content.ReadAsStringAsync();
                        if ((int)res.StatusCode == 429)
                        {
                            int waitMs = ParseRetryAfterMs(raw);
                            await Task.Delay(waitMs, ct);
                            continue;
                        }
                        return Tuple.Create(res.StatusCode, raw);
                    }
                }
            }
            return Tuple.Create((HttpStatusCode)429, "{\"message\":\"Rate limit excedido\"}");
        }

        private async Task<Tuple<HttpStatusCode, string>> SendMultipartStickerAsync(
            string targetGuildId,
            string token,
            string name,
            string tags,
            string description,
            byte[] fileBytes,
            string ext,
            CancellationToken ct)
        {
            string url = _apiBase + "/guilds/" + targetGuildId + "/stickers";
            string cleanExt = (ext ?? "png").TrimStart('.').ToLowerInvariant();
            string mime = cleanExt == "gif" ? "image/gif"
                : (cleanExt == "apng" ? "image/apng" : "image/png");

            for (int attempt = 0; attempt < 3; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                using (var req = new HttpRequestMessage(HttpMethod.Post, url))
                using (var form = new MultipartFormDataContent())
                {
                    DiscordStatusClient.ApplyDiscordHeaders(req, token);
                    form.Add(new StringContent(name ?? "sticker"), "name");
                    form.Add(new StringContent(string.IsNullOrEmpty(tags) ? "sticker" : tags), "tags");
                    form.Add(new StringContent(description ?? ""), "description");
                    var fileContent = new ByteArrayContent(fileBytes);
                    fileContent.Headers.TryAddWithoutValidation("Content-Type", mime);
                    form.Add(fileContent, "file", "sticker." + cleanExt);
                    req.Content = form;

                    using (HttpResponseMessage res = await _http.SendAsync(req, ct))
                    {
                        string raw = await res.Content.ReadAsStringAsync();
                        if ((int)res.StatusCode == 429)
                        {
                            await Task.Delay(ParseRetryAfterMs(raw), ct);
                            continue;
                        }
                        return Tuple.Create(res.StatusCode, raw);
                    }
                }
            }
            return Tuple.Create((HttpStatusCode)429, "");
        }

        private async Task<string> DownloadImageAsDataUriAsync(string url, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(url)) return "";
            try
            {
                using (HttpResponseMessage res = await _http.GetAsync(url, ct))
                {
                    if (!res.IsSuccessStatusCode) return "";
                    byte[] bytes = await res.Content.ReadAsByteArrayAsync();
                    if (bytes == null || bytes.Length == 0 || bytes.Length > 8 * 1024 * 1024) return "";
                    string ctHeader = res.Content.Headers.ContentType != null
                        ? (res.Content.Headers.ContentType.MediaType ?? "")
                        : "";
                    string mime = "image/png";
                    if (ctHeader.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    {
                        mime = ctHeader;
                    }
                    else if (url.IndexOf(".gif", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        mime = "image/gif";
                    }
                    else if (url.IndexOf(".jpg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             url.IndexOf(".jpeg", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        mime = "image/jpeg";
                    }
                    return "data:" + mime + ";base64," + Convert.ToBase64String(bytes);
                }
            }
            catch
            {
                return "";
            }
        }

        public async Task<List<DiscordGuildItem>> ListGuildsAsync(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            var res = await SendApiAsync("GET", "/users/@me/guilds?with_counts=true", token);
            if ((int)res.Item1 < 200 || (int)res.Item1 >= 300)
            {
                throw new InvalidOperationException("Falha ao listar servidores (" + (int)res.Item1 + "): " + ExtractMsg(res.Item2));
            }
            var arr = Json.Deserialize<object[]>(res.Item2) ?? new object[0];
            var list = new List<DiscordGuildItem>();
            foreach (object obj in arr)
            {
                var d = obj as Dictionary<string, object>;
                if (d == null) continue;
                string id = GetStr(d, "id");
                string name = GetStr(d, "name");
                string icon = GetStr(d, "icon");
                bool owner = GetBool(d, "owner");
                long perms = GetLong(d, "permissions");
                bool canManage = owner || (perms & 0x8L) != 0 || (perms & 0x20L) != 0;
                list.Add(new DiscordGuildItem
                {
                    Id = id,
                    Name = name,
                    IconUrl = !string.IsNullOrEmpty(icon)
                        ? string.Format("{0}/icons/{1}/{2}.{3}?size=128", _cdnBase, id, icon, icon.StartsWith("a_") ? "gif" : "png")
                        : "",
                    Owner = owner,
                    CanManage = canManage,
                    MemberCount = GetInt(d, "approximate_member_count")
                });
            }
            list.Sort(delegate(DiscordGuildItem a, DiscordGuildItem b)
            {
                int cmp = b.CanManage.CompareTo(a.CanManage);
                if (cmp != 0) return cmp;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public async Task<DiscordGuildItem> CreateGuildAsync(string token, string name)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            string cleanName = (name ?? "").Trim();
            if (cleanName.Length < 2) cleanName = "Servidor EchoStatus";
            if (cleanName.Length > 100) cleanName = cleanName.Substring(0, 100);

            var res = await SendApiAsync("POST", "/guilds", token, new Dictionary<string, object>
            {
                { "name", cleanName }
            });
            if ((int)res.Item1 < 200 || (int)res.Item1 >= 300)
            {
                throw new InvalidOperationException("Erro criando servidor (" + (int)res.Item1 + "): " + ExtractMsg(res.Item2));
            }
            var d = Json.Deserialize<Dictionary<string, object>>(res.Item2) ?? new Dictionary<string, object>();
            return new DiscordGuildItem
            {
                Id = GetStr(d, "id"),
                Name = GetStr(d, "name"),
                Owner = true,
                CanManage = true
            };
        }

        public CloneServerStatus StartCloneServer(string token, CloneServerOptions opts)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            if (opts == null || !SnowflakeRegex.IsMatch((opts.SourceGuildId ?? "").Trim()) ||
                !SnowflakeRegex.IsMatch((opts.TargetGuildId ?? "").Trim()))
            {
                throw new InvalidOperationException("Informe IDs validos para os servidores de origem e destino.");
            }
            if (string.Equals(opts.SourceGuildId.Trim(), opts.TargetGuildId.Trim(), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Origem e destino nao podem ser o mesmo servidor.");
            }

            CancellationToken ct;
            lock (_statusLock)
            {
                if (_status.Running)
                {
                    throw new InvalidOperationException("Ja existe uma clonagem em andamento.");
                }
                _cloneCts = new CancellationTokenSource();
                ct = _cloneCts.Token;
                _status = new CloneServerStatus
                {
                    Running = true,
                    Finished = false,
                    Cancelled = false,
                    Phase = "running",
                    Step = 1,
                    TotalSteps = 12,
                    Message = "Iniciando clonagem...",
                    SourceGuildName = opts.SourceGuildId.Trim(),
                    TargetGuildName = opts.TargetGuildId.Trim()
                };
            }

            Task.Run(delegate { return RunCloneServerAsync(token, opts, ct); });
            return GetCloneStatus();
        }

        private void UpdateCloneStep(int step, string msg, Action<CloneServerStatus> extra = null)
        {
            lock (_statusLock)
            {
                _status.Step = step;
                _status.Message = msg;
                if (extra != null) extra(_status);
            }
        }

        private async Task RunCloneServerAsync(string token, CloneServerOptions opts, CancellationToken ct)
        {
            string srcId = opts.SourceGuildId.Trim();
            string dstId = opts.TargetGuildId.Trim();
            try
            {
                UpdateCloneStep(1, "Carregando estrutura dos servidores...");
                var srcRes = await SendApiAsync("GET", "/guilds/" + srcId, token, null, ct);
                var dstRes = await SendApiAsync("GET", "/guilds/" + dstId, token, null, ct);
                if ((int)srcRes.Item1 < 200 || (int)srcRes.Item1 >= 300)
                {
                    throw new InvalidOperationException("Servidor de origem inacessivel: " + ExtractMsg(srcRes.Item2));
                }
                if ((int)dstRes.Item1 < 200 || (int)dstRes.Item1 >= 300)
                {
                    throw new InvalidOperationException("Servidor de destino inacessivel: " + ExtractMsg(dstRes.Item2));
                }

                var srcGuild = Json.Deserialize<Dictionary<string, object>>(srcRes.Item2) ?? new Dictionary<string, object>();
                var dstGuild = Json.Deserialize<Dictionary<string, object>>(dstRes.Item2) ?? new Dictionary<string, object>();

                string srcName = GetStr(srcGuild, "name");
                string srcIconHash = GetStr(srcGuild, "icon");
                string srcIconUrl = !string.IsNullOrEmpty(srcIconHash)
                    ? string.Format("{0}/icons/{1}/{2}.{3}?size=256", _cdnBase, srcId, srcIconHash, srcIconHash.StartsWith("a_") ? "gif" : "png")
                    : "";
                string dstName = GetStr(dstGuild, "name");
                string dstIconHash = GetStr(dstGuild, "icon");
                string dstIconUrl = !string.IsNullOrEmpty(dstIconHash)
                    ? string.Format("{0}/icons/{1}/{2}.{3}?size=128", _cdnBase, dstId, dstIconHash, dstIconHash.StartsWith("a_") ? "gif" : "png")
                    : "";

                UpdateCloneStep(1, "Carregando cargos, canais, emojis e stickers...", delegate(CloneServerStatus s)
                {
                    s.SourceGuildName = srcName;
                    s.SourceGuildIcon = srcIconUrl;
                    s.TargetGuildName = dstName;
                    s.TargetGuildIcon = dstIconUrl;
                });

                var srcRoles = await GetArrayAsync("/guilds/" + srcId + "/roles", token, ct);
                var dstRoles = await GetArrayAsync("/guilds/" + dstId + "/roles", token, ct);
                var srcChannels = await GetArrayAsync("/guilds/" + srcId + "/channels", token, ct);
                var dstChannels = await GetArrayAsync("/guilds/" + dstId + "/channels", token, ct);
                var srcEmojis = opts.CloneEmojis ? await GetArrayAsync("/guilds/" + srcId + "/emojis", token, ct) : new List<Dictionary<string, object>>();
                var dstEmojis = opts.CloneEmojis ? await GetArrayAsync("/guilds/" + dstId + "/emojis", token, ct) : new List<Dictionary<string, object>>();
                var srcStickers = opts.CloneStickers ? await GetArrayAsync("/guilds/" + srcId + "/stickers", token, ct) : new List<Dictionary<string, object>>();
                var dstStickers = opts.CloneStickers ? await GetArrayAsync("/guilds/" + dstId + "/stickers", token, ct) : new List<Dictionary<string, object>>();

                if (opts.CloneBasics)
                {
                    UpdateCloneStep(2, "Atualizando nome e icone do servidor...");
                    var patch = new Dictionary<string, object> { { "name", srcName } };
                    if (!string.IsNullOrEmpty(srcIconUrl))
                    {
                        string iconData = await DownloadImageAsDataUriAsync(srcIconUrl, ct);
                        if (!string.IsNullOrEmpty(iconData)) patch["icon"] = iconData;
                    }
                    var pr = await SendApiAsync("PATCH", "/guilds/" + dstId, token, patch, ct);
                    if ((int)pr.Item1 < 200 || (int)pr.Item1 >= 300) IncrementCloneErr();
                }

                if (opts.CloneEmojis && dstEmojis.Count > 0)
                {
                    UpdateCloneStep(3, "Removendo emojis antigos do destino...");
                    foreach (var em in dstEmojis)
                    {
                        ct.ThrowIfCancellationRequested();
                        string eid = GetStr(em, "id");
                        var dr = await SendApiAsync("DELETE", "/guilds/" + dstId + "/emojis/" + eid, token, null, ct);
                        if ((int)dr.Item1 < 200 || (int)dr.Item1 >= 300) IncrementCloneErr();
                        await Task.Delay(250, ct);
                    }
                }

                if (opts.CloneStickers && dstStickers.Count > 0)
                {
                    UpdateCloneStep(4, "Removendo stickers antigos do destino...");
                    foreach (var st in dstStickers)
                    {
                        ct.ThrowIfCancellationRequested();
                        string sid = GetStr(st, "id");
                        var dr = await SendApiAsync("DELETE", "/guilds/" + dstId + "/stickers/" + sid, token, null, ct);
                        if ((int)dr.Item1 < 200 || (int)dr.Item1 >= 300) IncrementCloneErr();
                        await Task.Delay(250, ct);
                    }
                }

                if (opts.CloneChannels && dstChannels.Count > 0)
                {
                    UpdateCloneStep(5, "Removendo canais antigos do destino...");
                    foreach (var ch in dstChannels)
                    {
                        ct.ThrowIfCancellationRequested();
                        string cid = GetStr(ch, "id");
                        var dr = await SendApiAsync("DELETE", "/channels/" + cid, token, null, ct);
                        if ((int)dr.Item1 < 200 || (int)dr.Item1 >= 300) IncrementCloneErr();
                        await Task.Delay(250, ct);
                    }
                }

                var roleMap = new Dictionary<string, string>(StringComparer.Ordinal);
                roleMap[srcId] = dstId; // @everyone sempre tem o ID do proprio servidor

                if (opts.CloneRoles)
                {
                    UpdateCloneStep(6, "Removendo cargos antigos do destino...");
                    foreach (var rl in dstRoles)
                    {
                        ct.ThrowIfCancellationRequested();
                        string rid = GetStr(rl, "id");
                        if (rid == dstId || GetBool(rl, "managed") || GetStr(rl, "name") == "@everyone") continue;
                        var dr = await SendApiAsync("DELETE", "/guilds/" + dstId + "/roles/" + rid, token, null, ct);
                        if ((int)dr.Item1 < 200 || (int)dr.Item1 >= 300) IncrementCloneErr();
                        await Task.Delay(250, ct);
                    }

                    UpdateCloneStep(7, "Criando cargos e permissoes...");
                    var everyoneSrc = srcRoles.Find(delegate(Dictionary<string, object> r) { return GetStr(r, "id") == srcId || GetStr(r, "name") == "@everyone"; });
                    if (everyoneSrc != null)
                    {
                        await SendApiAsync("PATCH", "/guilds/" + dstId + "/roles/" + dstId, token, new Dictionary<string, object>
                        {
                            { "permissions", GetStr(everyoneSrc, "permissions", "0") }
                        }, ct);
                    }

                    var orderedRoles = new List<Dictionary<string, object>>();
                    foreach (var rl in srcRoles)
                    {
                        if (GetStr(rl, "id") == srcId || GetStr(rl, "name") == "@everyone" || GetBool(rl, "managed")) continue;
                        orderedRoles.Add(rl);
                    }
                    orderedRoles.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
                    {
                        return GetInt(b, "position").CompareTo(GetInt(a, "position"));
                    });

                    foreach (var rl in orderedRoles)
                    {
                        ct.ThrowIfCancellationRequested();
                        var cr = await SendApiAsync("POST", "/guilds/" + dstId + "/roles", token, new Dictionary<string, object>
                        {
                            { "name", GetStr(rl, "name", "cargo") },
                            { "permissions", GetStr(rl, "permissions", "0") },
                            { "color", GetInt(rl, "color") },
                            { "hoist", GetBool(rl, "hoist") },
                            { "mentionable", GetBool(rl, "mentionable") }
                        }, ct);
                        if ((int)cr.Item1 >= 200 && (int)cr.Item1 < 300)
                        {
                            var created = Json.Deserialize<Dictionary<string, object>>(cr.Item2);
                            if (created != null)
                            {
                                string newId = GetStr(created, "id");
                                if (!string.IsNullOrEmpty(newId)) roleMap[GetStr(rl, "id")] = newId;
                            }
                            lock (_statusLock) { _status.RolesCreated++; }
                        }
                        else
                        {
                            IncrementCloneErr();
                        }
                        await Task.Delay(300, ct);
                    }
                }

                if (opts.CloneChannels)
                {
                    var catMap = new Dictionary<string, string>(StringComparer.Ordinal);
                    var cats = srcChannels.FindAll(delegate(Dictionary<string, object> c) { return GetInt(c, "type") == 4; });
                    cats.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b) { return GetInt(a, "position").CompareTo(GetInt(b, "position")); });

                    UpdateCloneStep(8, "Criando categorias...");
                    foreach (var cat in cats)
                    {
                        ct.ThrowIfCancellationRequested();
                        var cr = await SendApiAsync("POST", "/guilds/" + dstId + "/channels", token, new Dictionary<string, object>
                        {
                            { "name", GetStr(cat, "name", "categoria") },
                            { "type", 4 },
                            { "permission_overwrites", RemapOverwrites(cat, roleMap) }
                        }, ct);
                        if ((int)cr.Item1 >= 200 && (int)cr.Item1 < 300)
                        {
                            var created = Json.Deserialize<Dictionary<string, object>>(cr.Item2);
                            if (created != null)
                            {
                                string newId = GetStr(created, "id");
                                if (!string.IsNullOrEmpty(newId)) catMap[GetStr(cat, "id")] = newId;
                            }
                            lock (_statusLock) { _status.CategoriesCreated++; }
                        }
                        else IncrementCloneErr();
                        await Task.Delay(350, ct);
                    }

                    UpdateCloneStep(9, "Criando canais de texto...");
                    var textChans = srcChannels.FindAll(delegate(Dictionary<string, object> c)
                    {
                        int t = GetInt(c, "type");
                        return t == 0 || t == 5 || t == 15;
                    });
                    textChans.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b) { return GetInt(a, "position").CompareTo(GetInt(b, "position")); });

                    foreach (var ch in textChans)
                    {
                        ct.ThrowIfCancellationRequested();
                        var payload = new Dictionary<string, object>
                        {
                            { "name", GetStr(ch, "name", "canal") },
                            { "type", 0 },
                            { "nsfw", GetBool(ch, "nsfw") },
                            { "rate_limit_per_user", GetInt(ch, "rate_limit_per_user") },
                            { "permission_overwrites", RemapOverwrites(ch, roleMap) }
                        };
                        string parentId = GetStr(ch, "parent_id");
                        string mappedParent;
                        if (!string.IsNullOrEmpty(parentId) && catMap.TryGetValue(parentId, out mappedParent))
                        {
                            payload["parent_id"] = mappedParent;
                        }
                        string topic = GetStr(ch, "topic");
                        if (!string.IsNullOrEmpty(topic)) payload["topic"] = topic;

                        var cr = await SendApiAsync("POST", "/guilds/" + dstId + "/channels", token, payload, ct);
                        if ((int)cr.Item1 >= 200 && (int)cr.Item1 < 300)
                        {
                            lock (_statusLock) { _status.ChannelsCreated++; }
                        }
                        else IncrementCloneErr();
                        await Task.Delay(350, ct);
                    }

                    UpdateCloneStep(10, "Criando canais de voz...");
                    var voiceChans = srcChannels.FindAll(delegate(Dictionary<string, object> c)
                    {
                        int t = GetInt(c, "type");
                        return t == 2 || t == 13;
                    });
                    voiceChans.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b) { return GetInt(a, "position").CompareTo(GetInt(b, "position")); });

                    foreach (var ch in voiceChans)
                    {
                        ct.ThrowIfCancellationRequested();
                        int bitrate = GetInt(ch, "bitrate", 64000);
                        if (bitrate > 96000) bitrate = 96000;
                        if (bitrate < 8000) bitrate = 64000;
                        var payload = new Dictionary<string, object>
                        {
                            { "name", GetStr(ch, "name", "call") },
                            { "type", 2 },
                            { "bitrate", bitrate },
                            { "user_limit", Math.Max(0, Math.Min(99, GetInt(ch, "user_limit"))) },
                            { "permission_overwrites", RemapOverwrites(ch, roleMap) }
                        };
                        string parentId = GetStr(ch, "parent_id");
                        string mappedParent;
                        if (!string.IsNullOrEmpty(parentId) && catMap.TryGetValue(parentId, out mappedParent))
                        {
                            payload["parent_id"] = mappedParent;
                        }
                        var cr = await SendApiAsync("POST", "/guilds/" + dstId + "/channels", token, payload, ct);
                        if ((int)cr.Item1 >= 200 && (int)cr.Item1 < 300)
                        {
                            lock (_statusLock) { _status.ChannelsCreated++; }
                        }
                        else IncrementCloneErr();
                        await Task.Delay(350, ct);
                    }
                }

                if (opts.CloneStickers)
                {
                    UpdateCloneStep(11, "Clonando stickers...");
                    foreach (var st in srcStickers)
                    {
                        ct.ThrowIfCancellationRequested();
                        string sid = GetStr(st, "id");
                        int fmt = GetInt(st, "format_type", 1);
                        string ext = fmt == 2 ? "apng" : (fmt == 4 ? "gif" : "png");
                        string stUrl = string.Format("{0}/stickers/{1}.{2}", _cdnBase, sid, ext);
                        try
                        {
                            byte[] bytes = await _http.GetByteArrayAsync(stUrl);
                            var sr = await SendMultipartStickerAsync(
                                dstId,
                                token,
                                GetStr(st, "name", "sticker"),
                                GetStr(st, "tags", "sticker"),
                                GetStr(st, "description"),
                                bytes,
                                ext,
                                ct);
                            if ((int)sr.Item1 >= 200 && (int)sr.Item1 < 300)
                            {
                                lock (_statusLock) { _status.StickersCreated++; }
                            }
                            else IncrementCloneErr();
                        }
                        catch
                        {
                            IncrementCloneErr();
                        }
                        await Task.Delay(600, ct);
                    }
                }

                if (opts.CloneEmojis)
                {
                    UpdateCloneStep(12, "Clonando emojis...");
                    foreach (var em in srcEmojis)
                    {
                        ct.ThrowIfCancellationRequested();
                        string eid = GetStr(em, "id");
                        bool anim = GetBool(em, "animated");
                        string emUrl = string.Format("{0}/emojis/{1}.{2}", _cdnBase, eid, anim ? "gif" : "png");
                        string dataUri = await DownloadImageAsDataUriAsync(emUrl, ct);
                        if (string.IsNullOrEmpty(dataUri))
                        {
                            IncrementCloneErr();
                            continue;
                        }
                        var er = await SendApiAsync("POST", "/guilds/" + dstId + "/emojis", token, new Dictionary<string, object>
                        {
                            { "name", GetStr(em, "name", "emoji") },
                            { "image", dataUri }
                        }, ct);
                        if ((int)er.Item1 >= 200 && (int)er.Item1 < 300)
                        {
                            lock (_statusLock) { _status.EmojisCreated++; }
                        }
                        else IncrementCloneErr();
                        await Task.Delay(450, ct);
                    }
                }

                lock (_statusLock)
                {
                    _status.Running = false;
                    _status.Finished = true;
                    _status.Phase = "completed";
                    _status.Step = 12;
                    _status.Message = "Clonagem concluida!";
                }
                ConsoleUi.Log("Servidor clonado: " + srcName + " -> " + dstName);
            }
            catch (OperationCanceledException)
            {
                lock (_statusLock)
                {
                    _status.Running = false;
                    _status.Finished = true;
                    _status.Cancelled = true;
                    _status.Phase = "cancelled";
                    _status.Message = "Clonagem cancelada.";
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("DiscordCloner", "Erro clonando servidor", ex);
                lock (_statusLock)
                {
                    _status.Running = false;
                    _status.Finished = true;
                    _status.Phase = "error";
                    _status.ErrorMessage = ex.Message;
                    _status.Message = "Falha: " + ex.Message;
                }
            }
        }

        private void IncrementCloneErr()
        {
            lock (_statusLock) { _status.Errors++; }
        }

        public async Task<InspectedUserProfile> InspectUserProfileAsync(string token, string userId)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            string id = (userId ?? "").Trim();
            if (!SnowflakeRegex.IsMatch(id))
            {
                throw new InvalidOperationException("Informe um User ID do Discord valido (15 a 22 digitos).");
            }

            Dictionary<string, object> userObj = null;
            Dictionary<string, object> profObj = null;
            bool fullLoaded = false;

            var fullRes = await SendApiAsync("GET", "/users/" + id + "/profile?with_mutual_guilds=false&with_mutual_friends=false", token);
            if ((int)fullRes.Item1 >= 200 && (int)fullRes.Item1 < 300)
            {
                var root = Json.Deserialize<Dictionary<string, object>>(fullRes.Item2);
                if (root != null)
                {
                    userObj = root.ContainsKey("user") ? root["user"] as Dictionary<string, object> : null;
                    profObj = root.ContainsKey("user_profile") ? root["user_profile"] as Dictionary<string, object> : null;
                    fullLoaded = userObj != null;
                }
            }

            if (userObj == null)
            {
                var basicRes = await SendApiAsync("GET", "/users/" + id, token);
                if ((int)basicRes.Item1 < 200 || (int)basicRes.Item1 >= 300)
                {
                    throw new InvalidOperationException("Usuario nao encontrado (" + (int)basicRes.Item1 + "): " + ExtractMsg(basicRes.Item2));
                }
                userObj = Json.Deserialize<Dictionary<string, object>>(basicRes.Item2) ?? new Dictionary<string, object>();
            }

            string avatarHash = GetStr(userObj, "avatar");
            string bannerHash = GetStr(userObj, "banner");
            string bannerColor = GetStr(userObj, "banner_color");
            int? accentInt = null;
            if (userObj.ContainsKey("accent_color") && userObj["accent_color"] != null)
            {
                try { accentInt = Convert.ToInt32(userObj["accent_color"]); } catch { }
            }
            if (string.IsNullOrEmpty(bannerColor) && accentInt.HasValue)
            {
                bannerColor = "#" + (accentInt.Value & 0xFFFFFF).ToString("X6");
            }
            if (!accentInt.HasValue && !string.IsNullOrEmpty(bannerColor))
            {
                string normHex;
                RgbColor col;
                if (ThemeManager.TryParseHex(bannerColor, out normHex, out col))
                {
                    accentInt = (col.R << 16) | (col.G << 8) | col.B;
                }
            }

            string bio = profObj != null ? GetStr(profObj, "bio") : GetStr(userObj, "bio");
            string pronouns = profObj != null ? GetStr(profObj, "pronouns") : "";
            long flags = GetLong(userObj, "public_flags");

            return new InspectedUserProfile
            {
                Id = GetStr(userObj, "id", id),
                Username = GetStr(userObj, "username"),
                GlobalName = GetStr(userObj, "global_name"),
                AvatarUrl = !string.IsNullOrEmpty(avatarHash)
                    ? string.Format("{0}/avatars/{1}/{2}.{3}?size=512", _cdnBase, id, avatarHash, avatarHash.StartsWith("a_") ? "gif" : "png")
                    : "",
                BannerUrl = !string.IsNullOrEmpty(bannerHash)
                    ? string.Format("{0}/banners/{1}/{2}.{3}?size=600", _cdnBase, id, bannerHash, bannerHash.StartsWith("a_") ? "gif" : "png")
                    : "",
                BannerColor = bannerColor,
                AccentColorInt = accentInt,
                Bio = bio ?? "",
                Pronouns = pronouns ?? "",
                Badges = DecodeBadges(flags),
                FullProfileLoaded = fullLoaded
            };
        }

        public async Task<Dictionary<string, object>> ApplyClonedProfileAsync(
            string token,
            string activeAccountName,
            CloneProfileRequest req)
        {
            if (req == null) throw new InvalidOperationException("Requisicao invalida.");
            InspectedUserProfile src = await InspectUserProfileAsync(token, req.UserId);
            string target = (req.Target ?? "local").Trim().ToLowerInvariant();
            string displayToSet = !string.IsNullOrWhiteSpace(src.GlobalName) ? src.GlobalName : "";

            // REGRA CRITICA: NUNCA clonar o @username (nome de usuario proprio).
            if (target == "local")
            {
                if (string.IsNullOrWhiteSpace(activeAccountName))
                {
                    throw new InvalidOperationException("Selecione uma conta ativa para salvar no perfil local.");
                }
                string avatarData = req.CloneAvatar && !string.IsNullOrEmpty(src.AvatarUrl)
                    ? await DownloadImageAsDataUriAsync(src.AvatarUrl)
                    : "";
                string bannerData = req.CloneBanner && !string.IsNullOrEmpty(src.BannerUrl)
                    ? await DownloadImageAsDataUriAsync(src.BannerUrl)
                    : "";

                AccountProfile saved = ProfileStore.UpdateCustom(
                    activeAccountName,
                    true, "custom",
                    req.CloneDisplayName, displayToSet,
                    false, "", // NUNCA altera handle/username
                    req.CloneAvatar && !string.IsNullOrEmpty(avatarData), avatarData,
                    req.CloneBanner && !string.IsNullOrEmpty(bannerData), bannerData,
                    req.CloneBannerColor && !string.IsNullOrEmpty(src.BannerColor), src.BannerColor,
                    req.CloneBio, src.Bio ?? "",
                    false);

                AccountSummary summary = TokenVault.ListAccounts().Find(delegate(AccountSummary s)
                {
                    return string.Equals(s.Name, activeAccountName, StringComparison.OrdinalIgnoreCase);
                }) ?? new AccountSummary { Name = activeAccountName };

                return new Dictionary<string, object>
                {
                    { "ok", true },
                    { "target", "local" },
                    { "profile", ProfileStore.BuildEffectivePayload(summary) },
                    { "note", saved != null ? "Perfil clonado no EchoStatus mantendo seu @usuario original!" : "" }
                };
            }

            if (target == "discord")
            {
                var mePatch = new Dictionary<string, object>();
                if (req.CloneDisplayName)
                {
                    mePatch["global_name"] = displayToSet;
                }
                if (req.CloneAvatar && !string.IsNullOrEmpty(src.AvatarUrl))
                {
                    string avData = await DownloadImageAsDataUriAsync(src.AvatarUrl);
                    if (!string.IsNullOrEmpty(avData)) mePatch["avatar"] = avData;
                }
                if (req.CloneBanner && !string.IsNullOrEmpty(src.BannerUrl))
                {
                    string bnData = await DownloadImageAsDataUriAsync(src.BannerUrl);
                    if (!string.IsNullOrEmpty(bnData)) mePatch["banner"] = bnData;
                }
                if (req.CloneBannerColor && src.AccentColorInt.HasValue)
                {
                    mePatch["accent_color"] = src.AccentColorInt.Value;
                }

                if (mePatch.Count > 0)
                {
                    var res = await SendApiAsync("PATCH", "/users/@me", token, mePatch);
                    if ((int)res.Item1 < 200 || (int)res.Item1 >= 300)
                    {
                        throw new InvalidOperationException("Erro atualizando perfil no Discord (" + (int)res.Item1 + "): " + ExtractMsg(res.Item2));
                    }
                }

                if (req.CloneBio)
                {
                    var bioRes = await SendApiAsync("PATCH", "/users/@me/profile", token, new Dictionary<string, object>
                    {
                        { "bio", src.Bio ?? "" }
                    });
                    if ((int)bioRes.Item1 < 200 || (int)bioRes.Item1 >= 300)
                    {
                        throw new InvalidOperationException("Perfil atualizado, mas falha na Bio (" + (int)bioRes.Item1 + "): " + ExtractMsg(bioRes.Item2));
                    }
                }

                if (!string.IsNullOrWhiteSpace(activeAccountName))
                {
                    string validateUrl = _apiBase + "/users/@me";
                    DiscordTokenValidationResult fresh = await DiscordStatusClient.ValidateTokenAsync(_http, token, validateUrl);
                    if (fresh.Ok) ProfileStore.UpdateDiscordMetadata(activeAccountName, fresh);
                }

                return new Dictionary<string, object>
                {
                    { "ok", true },
                    { "target", "discord" },
                    { "note", "Perfil aplicado na sua conta Discord mantendo seu @usuario original intacto!" }
                };
            }

            throw new InvalidOperationException("Destino invalido (use 'local' ou 'discord').");
        }

        public async Task<Dictionary<string, object>> ScrapeServerMediaAsync(string token, string guildId, string outputDirOverride = null)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            string id = (guildId ?? "").Trim();
            if (!SnowflakeRegex.IsMatch(id)) throw new InvalidOperationException("Informe um ID de servidor valido.");

            var gRes = await SendApiAsync("GET", "/guilds/" + id, token);
            if ((int)gRes.Item1 < 200 || (int)gRes.Item1 >= 300)
            {
                throw new InvalidOperationException("Servidor nao encontrado: " + ExtractMsg(gRes.Item2));
            }
            var g = Json.Deserialize<Dictionary<string, object>>(gRes.Item2) ?? new Dictionary<string, object>();
            string guildName = GetStr(g, "name", id);
            var emojis = await GetArrayAsync("/guilds/" + id + "/emojis", token, CancellationToken.None);
            var stickers = await GetArrayAsync("/guilds/" + id + "/stickers", token, CancellationToken.None);

            string basePic = string.IsNullOrWhiteSpace(outputDirOverride)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
                : outputDirOverride;
            string folderName = "EchoStatus_ServerPack_" + SanitizeFileName(guildName) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string outDir = Path.Combine(basePic, folderName);
            string emojiDir = Path.Combine(outDir, "emojis");
            string stickerDir = Path.Combine(outDir, "stickers");
            Directory.CreateDirectory(emojiDir);
            Directory.CreateDirectory(stickerDir);

            var downloaded = new List<Dictionary<string, object>>();

            string iconHash = GetStr(g, "icon");
            if (!string.IsNullOrEmpty(iconHash))
            {
                string ext = iconHash.StartsWith("a_") ? "gif" : "png";
                string u = string.Format("{0}/icons/{1}/{2}.{3}?size=1024", _cdnBase, id, iconHash, ext);
                string dst = Path.Combine(outDir, "icon." + ext);
                if (await DownloadFileSafeAsync(u, dst))
                {
                    downloaded.Add(new Dictionary<string, object> { { "kind", "icon" }, { "name", "icon" }, { "url", u }, { "path", dst } });
                }
            }

            string bannerHash = GetStr(g, "banner");
            if (!string.IsNullOrEmpty(bannerHash))
            {
                string ext = bannerHash.StartsWith("a_") ? "gif" : "png";
                string u = string.Format("{0}/banners/{1}/{2}.{3}?size=1024", _cdnBase, id, bannerHash, ext);
                string dst = Path.Combine(outDir, "banner." + ext);
                if (await DownloadFileSafeAsync(u, dst))
                {
                    downloaded.Add(new Dictionary<string, object> { { "kind", "banner" }, { "name", "banner" }, { "url", u }, { "path", dst } });
                }
            }

            foreach (var em in emojis)
            {
                string eid = GetStr(em, "id");
                string ename = SanitizeFileName(GetStr(em, "name", eid));
                bool anim = GetBool(em, "animated");
                string ext = anim ? "gif" : "png";
                string u = string.Format("{0}/emojis/{1}.{2}?size=128", _cdnBase, eid, ext);
                string dst = Path.Combine(emojiDir, ename + "_" + eid + "." + ext);
                if (await DownloadFileSafeAsync(u, dst))
                {
                    downloaded.Add(new Dictionary<string, object> { { "kind", "emoji" }, { "name", ename }, { "url", u }, { "path", dst } });
                }
            }

            foreach (var st in stickers)
            {
                string sid = GetStr(st, "id");
                string sname = SanitizeFileName(GetStr(st, "name", sid));
                int fmt = GetInt(st, "format_type", 1);
                string ext = fmt == 2 ? "apng" : (fmt == 4 ? "gif" : "png");
                string u = string.Format("{0}/stickers/{1}.{2}", _cdnBase, sid, ext);
                string dst = Path.Combine(stickerDir, sname + "_" + sid + "." + ext);
                if (await DownloadFileSafeAsync(u, dst))
                {
                    downloaded.Add(new Dictionary<string, object> { { "kind", "sticker" }, { "name", sname }, { "url", u }, { "path", dst } });
                }
            }

            return new Dictionary<string, object>
            {
                { "ok", true },
                { "guildName", guildName },
                { "folderPath", outDir },
                { "count", downloaded.Count },
                { "items", downloaded }
            };
        }

        public async Task<Dictionary<string, object>> ExportServerJsonAsync(string token, string guildId, string outputDirOverride = null)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            string id = (guildId ?? "").Trim();
            if (!SnowflakeRegex.IsMatch(id)) throw new InvalidOperationException("ID de servidor invalido.");

            var gRes = await SendApiAsync("GET", "/guilds/" + id, token);
            if ((int)gRes.Item1 < 200 || (int)gRes.Item1 >= 300)
            {
                throw new InvalidOperationException("Servidor nao encontrado: " + ExtractMsg(gRes.Item2));
            }
            var guild = Json.Deserialize<Dictionary<string, object>>(gRes.Item2) ?? new Dictionary<string, object>();
            string name = GetStr(guild, "name", id);
            var roles = await GetArrayAsync("/guilds/" + id + "/roles", token, CancellationToken.None);
            var channels = await GetArrayAsync("/guilds/" + id + "/channels", token, CancellationToken.None);
            var emojis = await GetArrayAsync("/guilds/" + id + "/emojis", token, CancellationToken.None);

            string outDir = GetBackupsDir(outputDirOverride);
            string filePath = Path.Combine(outDir, "EchoStatus_Server_" + SanitizeFileName(name) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json");
            var payload = new Dictionary<string, object>
            {
                { "exportedAt", DateTime.UtcNow.ToString("o") },
                { "guild", guild },
                { "roles", roles },
                { "channels", channels },
                { "emojis", emojis }
            };
            File.WriteAllText(filePath, Json.Serialize(payload), Encoding.UTF8);

            return new Dictionary<string, object>
            {
                { "ok", true },
                { "guildName", name },
                { "filePath", filePath },
                { "rolesCount", roles.Count },
                { "channelsCount", channels.Count },
                { "emojisCount", emojis.Count }
            };
        }

        public async Task<Dictionary<string, object>> BackupChannelMessagesAsync(
            string token,
            string channelId,
            int maxMessages = 300,
            string outputDirOverride = null)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            string cid = (channelId ?? "").Trim();
            if (!SnowflakeRegex.IsMatch(cid)) throw new InvalidOperationException("Informe um ID de canal ou DM valido.");
            int cap = Math.Max(50, Math.Min(1000, maxMessages));

            string channelName = cid;
            var chRes = await SendApiAsync("GET", "/channels/" + cid, token);
            if ((int)chRes.Item1 >= 200 && (int)chRes.Item1 < 300)
            {
                var chObj = Json.Deserialize<Dictionary<string, object>>(chRes.Item2);
                if (chObj != null)
                {
                    string n = GetStr(chObj, "name");
                    if (!string.IsNullOrEmpty(n)) channelName = n;
                }
            }

            var collected = new List<Dictionary<string, object>>();
            string before = "";
            while (collected.Count < cap)
            {
                int batch = Math.Min(100, cap - collected.Count);
                string q = "/channels/" + cid + "/messages?limit=" + batch + (string.IsNullOrEmpty(before) ? "" : "&before=" + before);
                var mRes = await SendApiAsync("GET", q, token);
                if ((int)mRes.Item1 < 200 || (int)mRes.Item1 >= 300)
                {
                    if (collected.Count == 0)
                    {
                        throw new InvalidOperationException("Nao foi possivel ler mensagens (" + (int)mRes.Item1 + "): " + ExtractMsg(mRes.Item2));
                    }
                    break;
                }
                var arr = Json.Deserialize<object[]>(mRes.Item2) ?? new object[0];
                if (arr.Length == 0) break;
                foreach (object o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d != null)
                    {
                        collected.Add(d);
                        before = GetStr(d, "id");
                    }
                }
                if (arr.Length < batch) break;
                await Task.Delay(220);
            }

            collected.Reverse();
            string outDir = GetBackupsDir(outputDirOverride);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string safe = SanitizeFileName(channelName);
            string jsonPath = Path.Combine(outDir, "EchoStatus_Backup_" + safe + "_" + stamp + ".json");
            string txtPath = Path.Combine(outDir, "EchoStatus_Backup_" + safe + "_" + stamp + ".txt");

            File.WriteAllText(jsonPath, Json.Serialize(new Dictionary<string, object>
            {
                { "channelId", cid },
                { "channelName", channelName },
                { "exportedAt", DateTime.UtcNow.ToString("o") },
                { "count", collected.Count },
                { "messages", collected }
            }), Encoding.UTF8);

            var txt = new StringBuilder();
            txt.AppendLine("EchoStatus Backup — #" + channelName + " (" + cid + ")");
            txt.AppendLine("Total: " + collected.Count + " mensagens");
            txt.AppendLine(new string('=', 60));
            foreach (var m in collected)
            {
                var auth = m.ContainsKey("author") ? m["author"] as Dictionary<string, object> : null;
                string who = auth != null ? (GetStr(auth, "global_name", GetStr(auth, "username", "?"))) : "?";
                string ts = GetStr(m, "timestamp");
                string content = GetStr(m, "content");
                txt.AppendLine("[" + ts + "] " + who + ": " + content);
            }
            File.WriteAllText(txtPath, txt.ToString(), Encoding.UTF8);

            return new Dictionary<string, object>
            {
                { "ok", true },
                { "channelName", channelName },
                { "count", collected.Count },
                { "jsonPath", jsonPath },
                { "txtPath", txtPath },
                { "folderPath", outDir }
            };
        }

        public ClearDmStatus GetClearDmStatus()
        {
            lock (_clearLock)
            {
                int elapsed = _clearStatus.Running && _clearStartedMs > 0
                    ? Math.Max(0, (int)((DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _clearStartedMs) / 1000))
                    : _clearStatus.ElapsedSec;
                return new ClearDmStatus
                {
                    Running = _clearStatus.Running,
                    Finished = _clearStatus.Finished,
                    Cancelled = _clearStatus.Cancelled,
                    Phase = _clearStatus.Phase ?? "idle",
                    TargetId = _clearStatus.TargetId ?? "",
                    ChannelId = _clearStatus.ChannelId ?? "",
                    TargetUserId = _clearStatus.TargetUserId ?? "",
                    TargetUsername = _clearStatus.TargetUsername ?? "",
                    TargetAvatarUrl = _clearStatus.TargetAvatarUrl ?? "",
                    ScannedCount = _clearStatus.ScannedCount,
                    FoundCount = _clearStatus.FoundCount,
                    DeletedCount = _clearStatus.DeletedCount,
                    FailedCount = _clearStatus.FailedCount,
                    TotalToDelete = _clearStatus.TotalToDelete,
                    DelayMs = _clearStatus.DelayMs > 0 ? _clearStatus.DelayMs : 700,
                    TimeFilterLabel = _clearStatus.TimeFilterLabel ?? "Todo o historico",
                    ElapsedSec = elapsed,
                    BackupTxtPath = _clearStatus.BackupTxtPath ?? "",
                    BackupFolderPath = _clearStatus.BackupFolderPath ?? "",
                    Message = _clearStatus.Message ?? "",
                    ErrorMessage = _clearStatus.ErrorMessage ?? "",
                    History = new List<ClearDmHistoryItem>(_clearHistory)
                };
            }
        }

        public bool CancelClearDm()
        {
            lock (_clearLock)
            {
                if (_clearCts != null && !_clearCts.IsCancellationRequested)
                {
                    _clearCts.Cancel();
                    _clearStatus.Cancelled = true;
                    _clearStatus.Message = "Cancelamento solicitado...";
                    return true;
                }
                return false;
            }
        }

        public ClearDmStatus StartClearDm(string token, ClearDmRequest req)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            }
            string rawTarget = req != null ? (req.TargetId ?? "").Trim() : "";
            if (!SnowflakeRegex.IsMatch(rawTarget))
            {
                throw new InvalidOperationException("Informe o ID numerico valido do usuario ou da DM (Snowflake).");
            }

            int delayMs = req != null && req.DelayMs > 0
                ? Math.Max(300, Math.Min(10000, req.DelayMs))
                : 700;
            long afterMs = req != null && req.AfterUtcMs > 0 ? req.AfterUtcMs : 0;
            long beforeMs = req != null && req.BeforeUtcMs > 0 ? req.BeforeUtcMs : 0;
            if (afterMs > 0 && beforeMs > 0 && beforeMs < afterMs)
            {
                throw new InvalidOperationException("Periodo invalido: a data final precisa ser posterior a data inicial.");
            }
            string periodLabel = req != null && !string.IsNullOrWhiteSpace(req.TimeFilterLabel)
                ? req.TimeFilterLabel.Trim()
                : "Todo o historico";
            bool doBackup = req != null && req.BackupBeforeDelete;

            CancellationTokenSource cts;
            lock (_clearLock)
            {
                if (_clearStatus.Running)
                {
                    throw new InvalidOperationException("Ja existe uma limpeza de DM em andamento.");
                }
                if (_clearCts != null) _clearCts.Dispose();
                _clearCts = new CancellationTokenSource();
                cts = _clearCts;
                _clearStartedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                _clearStatus = new ClearDmStatus
                {
                    Running = true,
                    Finished = false,
                    Cancelled = false,
                    Phase = "resolving",
                    TargetId = rawTarget,
                    ChannelId = "",
                    TargetUserId = "",
                    TargetUsername = rawTarget,
                    TargetAvatarUrl = "",
                    ScannedCount = 0,
                    FoundCount = 0,
                    DeletedCount = 0,
                    FailedCount = 0,
                    TotalToDelete = 0,
                    DelayMs = delayMs,
                    TimeFilterLabel = periodLabel,
                    ElapsedSec = 0,
                    BackupTxtPath = "",
                    BackupFolderPath = "",
                    Message = "Abrindo conversa e identificando usuario...",
                    ErrorMessage = "",
                    History = new List<ClearDmHistoryItem>(_clearHistory)
                };
            }

            Task.Run(async delegate
            {
                await RunClearDmLoopAsync(
                    token,
                    rawTarget,
                    afterMs,
                    beforeMs,
                    periodLabel,
                    delayMs,
                    doBackup,
                    cts.Token).ConfigureAwait(false);
            });

            return GetClearDmStatus();
        }

        internal static bool ShouldIncludeMessageForDmClear(
            Dictionary<string, object> msg,
            string myUserId,
            long afterUtcMs,
            long beforeUtcMs,
            out bool reachedOlderThanCutoff)
        {
            reachedOlderThanCutoff = false;
            if (msg == null) return false;

            string tsRaw = GetStr(msg, "timestamp");
            if (!string.IsNullOrEmpty(tsRaw))
            {
                DateTimeOffset dto;
                if (DateTimeOffset.TryParse(
                    tsRaw,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind | DateTimeStyles.AssumeUniversal,
                    out dto))
                {
                    long msgMs = dto.ToUnixTimeMilliseconds();
                    if (afterUtcMs > 0 && msgMs < afterUtcMs)
                    {
                        reachedOlderThanCutoff = true;
                        return false;
                    }
                    if (beforeUtcMs > 0 && msgMs > beforeUtcMs)
                    {
                        return false;
                    }
                }
            }

            Dictionary<string, object> auth = msg.ContainsKey("author")
                ? msg["author"] as Dictionary<string, object>
                : null;
            string authorId = auth != null ? GetStr(auth, "id") : "";
            if (string.IsNullOrEmpty(authorId) || !string.Equals(authorId, myUserId, StringComparison.Ordinal))
            {
                return false;
            }

            int msgType = GetInt(msg, "type", 0);
            // Discord DM deletaveis sao tipos de mensagem normal/resposta/comando/context-menu (nao avisos de sistema como chamada/pin).
            return msgType == 0 || msgType == 19 || msgType == 20 || msgType == 23;
        }

        private async Task RunClearDmLoopAsync(
            string token,
            string rawTargetId,
            long afterUtcMs,
            long beforeUtcMs,
            string periodLabel,
            int delayMs,
            bool backupBeforeDelete,
            CancellationToken ct)
        {
            try
            {
                var meRes = await SendApiAsync("GET", "/users/@me", token, null, ct).ConfigureAwait(false);
                if ((int)meRes.Item1 < 200 || (int)meRes.Item1 >= 300)
                {
                    throw new InvalidOperationException("Falha ao validar sua conta Discord (" + (int)meRes.Item1 + ").");
                }
                var meObj = Json.Deserialize<Dictionary<string, object>>(meRes.Item2) ?? new Dictionary<string, object>();
                string myUserId = GetStr(meObj, "id");
                if (string.IsNullOrEmpty(myUserId))
                {
                    throw new InvalidOperationException("Nao foi possivel identificar o seu ID Discord.");
                }

                string channelId = "";
                string targetUserId = "";
                string targetUsername = rawTargetId;
                string targetAvatarUrl = "";

                var chRes = await SendApiAsync("GET", "/channels/" + rawTargetId, token, null, ct).ConfigureAwait(false);
                if ((int)chRes.Item1 >= 200 && (int)chRes.Item1 < 300)
                {
                    var chObj = Json.Deserialize<Dictionary<string, object>>(chRes.Item2) ?? new Dictionary<string, object>();
                    channelId = GetStr(chObj, "id", rawTargetId);
                    var recipients = chObj.ContainsKey("recipients") ? chObj["recipients"] as System.Collections.IEnumerable : null;
                    if (recipients != null)
                    {
                        foreach (object item in recipients)
                        {
                            var rec = item as Dictionary<string, object>;
                            if (rec == null) continue;
                            string rid = GetStr(rec, "id");
                            if (!string.Equals(rid, myUserId, StringComparison.Ordinal) || string.IsNullOrEmpty(targetUserId))
                            {
                                targetUserId = rid;
                                targetUsername = GetStr(rec, "global_name", GetStr(rec, "username", rawTargetId));
                                string avHash = GetStr(rec, "avatar");
                                if (!string.IsNullOrEmpty(avHash))
                                {
                                    targetAvatarUrl = _cdnBase + "/avatars/" + rid + "/" + avHash + ".png?size=128";
                                }
                                if (!string.Equals(rid, myUserId, StringComparison.Ordinal)) break;
                            }
                        }
                    }
                    else
                    {
                        string chName = GetStr(chObj, "name");
                        if (!string.IsNullOrEmpty(chName)) targetUsername = "#" + chName;
                    }
                }
                else
                {
                    var userRes = await SendApiAsync("GET", "/users/" + rawTargetId, token, null, ct).ConfigureAwait(false);
                    if ((int)userRes.Item1 < 200 || (int)userRes.Item1 >= 300)
                    {
                        throw new InvalidOperationException("ID invalido. Nao foi encontrado usuario nem canal DM (" + (int)userRes.Item1 + ").");
                    }
                    var uObj = Json.Deserialize<Dictionary<string, object>>(userRes.Item2) ?? new Dictionary<string, object>();
                    targetUserId = GetStr(uObj, "id", rawTargetId);
                    targetUsername = GetStr(uObj, "global_name", GetStr(uObj, "username", rawTargetId));
                    string avHash = GetStr(uObj, "avatar");
                    if (!string.IsNullOrEmpty(avHash))
                    {
                        targetAvatarUrl = _cdnBase + "/avatars/" + targetUserId + "/" + avHash + ".png?size=128";
                    }

                    var dmRes = await SendApiAsync("POST", "/users/@me/channels", token, new Dictionary<string, object>
                    {
                        { "recipient_id", targetUserId }
                    }, ct).ConfigureAwait(false);
                    if ((int)dmRes.Item1 < 200 || (int)dmRes.Item1 >= 300)
                    {
                        throw new InvalidOperationException("Nao foi possivel abrir a DM com este usuario (" + (int)dmRes.Item1 + "): " + ExtractMsg(dmRes.Item2));
                    }
                    var dmObj = Json.Deserialize<Dictionary<string, object>>(dmRes.Item2) ?? new Dictionary<string, object>();
                    channelId = GetStr(dmObj, "id");
                }

                if (string.IsNullOrEmpty(channelId))
                {
                    throw new InvalidOperationException("Nao foi possivel obter o canal de DM para limpeza.");
                }

                lock (_clearLock)
                {
                    _clearStatus.ChannelId = channelId;
                    _clearStatus.TargetUserId = targetUserId;
                    _clearStatus.TargetUsername = targetUsername;
                    _clearStatus.TargetAvatarUrl = targetAvatarUrl;
                }

                if (backupBeforeDelete)
                {
                    ct.ThrowIfCancellationRequested();
                    lock (_clearLock)
                    {
                        _clearStatus.Phase = "backup";
                        _clearStatus.Message = "Salvando backup TXT/JSON antes de limpar...";
                    }
                    var bk = await BackupChannelMessagesAsync(token, channelId, 1000).ConfigureAwait(false);
                    lock (_clearLock)
                    {
                        _clearStatus.BackupTxtPath = bk.ContainsKey("txtPath") ? Convert.ToString(bk["txtPath"]) : "";
                        _clearStatus.BackupFolderPath = bk.ContainsKey("folderPath") ? Convert.ToString(bk["folderPath"]) : "";
                    }
                }

                lock (_clearLock)
                {
                    _clearStatus.Phase = "fetching";
                    _clearStatus.Message = "Buscando suas mensagens na DM (" + periodLabel + ")...";
                }

                var toDeleteIds = new List<string>();
                string beforeCursor = "";
                int scannedTotal = 0;

                for (int page = 0; page < 500; page++)
                {
                    ct.ThrowIfCancellationRequested();
                    string relPath = "/channels/" + channelId + "/messages?limit=100" +
                        (string.IsNullOrEmpty(beforeCursor) ? "" : "&before=" + beforeCursor);
                    var mRes = await SendApiAsync("GET", relPath, token, null, ct).ConfigureAwait(false);
                    if ((int)mRes.Item1 < 200 || (int)mRes.Item1 >= 300)
                    {
                        if (page == 0)
                        {
                            throw new InvalidOperationException("Erro ao buscar mensagens da DM (" + (int)mRes.Item1 + "): " + ExtractMsg(mRes.Item2));
                        }
                        break;
                    }

                    var arr = Json.Deserialize<object[]>(mRes.Item2) ?? new object[0];
                    if (arr.Length == 0) break;

                    bool reachedCutoff = false;
                    foreach (object item in arr)
                    {
                        var msg = item as Dictionary<string, object>;
                        if (msg == null) continue;
                        scannedTotal++;
                        string mid = GetStr(msg, "id");
                        if (!string.IsNullOrEmpty(mid)) beforeCursor = mid;

                        bool olderHit;
                        if (ShouldIncludeMessageForDmClear(msg, myUserId, afterUtcMs, beforeUtcMs, out olderHit))
                        {
                            if (!string.IsNullOrEmpty(mid)) toDeleteIds.Add(mid);
                        }
                        if (olderHit)
                        {
                            reachedCutoff = true;
                        }
                    }

                    lock (_clearLock)
                    {
                        _clearStatus.ScannedCount = scannedTotal;
                        _clearStatus.FoundCount = toDeleteIds.Count;
                        _clearStatus.Message = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} mensagens suas encontradas em {1} analisadas...",
                            toDeleteIds.Count,
                            scannedTotal);
                    }

                    if (reachedCutoff || arr.Length < 100) break;
                    await Task.Delay(320, ct).ConfigureAwait(false);
                }

                if (toDeleteIds.Count == 0)
                {
                    FinishClearDm("completed", "Nenhuma mensagem sua encontrada no periodo selecionado.", null);
                    return;
                }

                lock (_clearLock)
                {
                    _clearStatus.Phase = "deleting";
                    _clearStatus.TotalToDelete = toDeleteIds.Count;
                    _clearStatus.Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "Apagando 0/{0} mensagens...",
                        toDeleteIds.Count);
                }

                int deleted = 0;
                int failed = 0;
                for (int idx = 0; idx < toDeleteIds.Count; idx++)
                {
                    ct.ThrowIfCancellationRequested();
                    string msgId = toDeleteIds[idx];
                    var delRes = await SendApiAsync("DELETE", "/channels/" + channelId + "/messages/" + msgId, token, null, ct).ConfigureAwait(false);
                    int code = (int)delRes.Item1;
                    if ((code >= 200 && code < 300) || code == 404)
                    {
                        deleted++;
                    }
                    else
                    {
                        failed++;
                    }

                    lock (_clearLock)
                    {
                        _clearStatus.DeletedCount = deleted;
                        _clearStatus.FailedCount = failed;
                        _clearStatus.Message = string.Format(
                            CultureInfo.InvariantCulture,
                            "Apagando {0}/{1} mensagens...",
                            deleted + failed,
                            toDeleteIds.Count);
                    }

                    if (idx + 1 < toDeleteIds.Count)
                    {
                        await Task.Delay(delayMs, ct).ConfigureAwait(false);
                    }
                }

                string summaryMsg = failed > 0
                    ? string.Format(CultureInfo.InvariantCulture, "Concluido: {0} apagadas ({1} falharam).", deleted, failed)
                    : string.Format(CultureInfo.InvariantCulture, "Limpeza concluida! {0} mensagens apagadas.", deleted);
                FinishClearDm("completed", summaryMsg, null);
            }
            catch (OperationCanceledException)
            {
                FinishClearDm("cancelled", "Limpeza cancelada pelo usuario.", null);
            }
            catch (Exception ex)
            {
                FinishClearDm("error", "Erro na limpeza: " + ex.Message, ex.Message);
            }
        }

        private void FinishClearDm(string phase, string message, string errorMessage)
        {
            lock (_clearLock)
            {
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                int elapsed = _clearStartedMs > 0
                    ? Math.Max(0, (int)((nowMs - _clearStartedMs) / 1000))
                    : 0;
                _clearStatus.Running = false;
                _clearStatus.Finished = true;
                _clearStatus.Cancelled = phase == "cancelled";
                _clearStatus.Phase = phase;
                _clearStatus.ElapsedSec = elapsed;
                _clearStatus.Message = message ?? "";
                _clearStatus.ErrorMessage = errorMessage ?? "";

                if (phase == "completed" || (phase == "cancelled" && _clearStatus.DeletedCount > 0))
                {
                    _clearHistory.Insert(0, new ClearDmHistoryItem
                    {
                        Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                        TargetId = _clearStatus.TargetId ?? "",
                        TargetUserId = _clearStatus.TargetUserId ?? "",
                        ChannelId = _clearStatus.ChannelId ?? "",
                        TargetUsername = _clearStatus.TargetUsername ?? "",
                        TargetAvatarUrl = _clearStatus.TargetAvatarUrl ?? "",
                        DeletedCount = _clearStatus.DeletedCount,
                        ScannedCount = _clearStatus.ScannedCount,
                        TimeFilterLabel = _clearStatus.TimeFilterLabel ?? "Todo o historico",
                        DurationSec = elapsed,
                        HadBackup = !string.IsNullOrEmpty(_clearStatus.BackupTxtPath),
                        FinishedAtMs = nowMs
                    });
                    if (_clearHistory.Count > 15)
                    {
                        _clearHistory.RemoveRange(15, _clearHistory.Count - 15);
                    }
                }
                _clearStatus.History = new List<ClearDmHistoryItem>(_clearHistory);
            }
        }

        public LeaveGuildsStatus GetLeaveGuildsStatus()
        {
            lock (_leaveLock)
            {
                return new LeaveGuildsStatus
                {
                    Running = _leaveStatus.Running,
                    Finished = _leaveStatus.Finished,
                    Cancelled = _leaveStatus.Cancelled,
                    Phase = _leaveStatus.Phase ?? "idle",
                    Total = _leaveStatus.Total,
                    LeftCount = _leaveStatus.LeftCount,
                    SkippedCount = _leaveStatus.SkippedCount,
                    FailedCount = _leaveStatus.FailedCount,
                    CurrentGuildName = _leaveStatus.CurrentGuildName ?? "",
                    DelayMs = _leaveStatus.DelayMs > 0 ? _leaveStatus.DelayMs : 900,
                    Message = _leaveStatus.Message ?? "",
                    ErrorMessage = _leaveStatus.ErrorMessage ?? ""
                };
            }
        }

        public bool CancelLeaveGuilds()
        {
            lock (_leaveLock)
            {
                if (_leaveCts != null && !_leaveCts.IsCancellationRequested)
                {
                    _leaveCts.Cancel();
                    _leaveStatus.Cancelled = true;
                    _leaveStatus.Message = "Cancelamento solicitado...";
                    return true;
                }
                return false;
            }
        }

        public LeaveGuildsStatus StartLeaveGuilds(string token, LeaveGuildsRequest req)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new InvalidOperationException("Nenhuma conta Discord ativa.");
            }
            var uniqueIds = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (req != null && req.GuildIds != null)
            {
                foreach (string rawId in req.GuildIds)
                {
                    string gid = (rawId ?? "").Trim();
                    if (SnowflakeRegex.IsMatch(gid) && seen.Add(gid))
                    {
                        uniqueIds.Add(gid);
                    }
                }
            }
            if (uniqueIds.Count == 0)
            {
                throw new InvalidOperationException("Selecione ao menos um servidor valido para sair.");
            }
            int delayMs = req != null && req.DelayMs > 0
                ? Math.Max(400, Math.Min(10000, req.DelayMs))
                : 900;

            CancellationTokenSource cts;
            lock (_leaveLock)
            {
                if (_leaveStatus.Running)
                {
                    throw new InvalidOperationException("Ja existe uma saida em massa de servidores em andamento.");
                }
                if (_leaveCts != null) _leaveCts.Dispose();
                _leaveCts = new CancellationTokenSource();
                cts = _leaveCts;
                _leaveStatus = new LeaveGuildsStatus
                {
                    Running = true,
                    Finished = false,
                    Cancelled = false,
                    Phase = "running",
                    Total = uniqueIds.Count,
                    LeftCount = 0,
                    SkippedCount = 0,
                    FailedCount = 0,
                    CurrentGuildName = "",
                    DelayMs = delayMs,
                    Message = "Carregando lista de servidores...",
                    ErrorMessage = ""
                };
            }

            Task.Run(async delegate
            {
                await RunLeaveGuildsLoopAsync(token, uniqueIds, delayMs, cts.Token).ConfigureAwait(false);
            });

            return GetLeaveGuildsStatus();
        }

        private async Task RunLeaveGuildsLoopAsync(
            string token,
            List<string> guildIds,
            int delayMs,
            CancellationToken ct)
        {
            try
            {
                var guildMap = new Dictionary<string, DiscordGuildItem>(StringComparer.Ordinal);
                try
                {
                    List<DiscordGuildItem> currentGuilds = await ListGuildsAsync(token).ConfigureAwait(false);
                    foreach (DiscordGuildItem g in currentGuilds)
                    {
                        if (!string.IsNullOrEmpty(g.Id)) guildMap[g.Id] = g;
                    }
                }
                catch
                {
                }

                int left = 0;
                int skipped = 0;
                int failed = 0;
                for (int i = 0; i < guildIds.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    string gid = guildIds[i];
                    DiscordGuildItem meta;
                    string gName = guildMap.TryGetValue(gid, out meta) && !string.IsNullOrEmpty(meta.Name) ? meta.Name : gid;

                    lock (_leaveLock)
                    {
                        _leaveStatus.CurrentGuildName = gName;
                        _leaveStatus.Message = string.Format(
                            CultureInfo.InvariantCulture,
                            "Saindo de {0} ({1}/{2})...",
                            gName,
                            i + 1,
                            guildIds.Count);
                    }

                    // Discord nao permite sair de servidor onde voce e o Dono (owner=true).
                    if (meta != null && meta.Owner)
                    {
                        skipped++;
                        lock (_leaveLock) { _leaveStatus.SkippedCount = skipped; }
                        continue;
                    }

                    var res = await SendApiAsync("DELETE", "/users/@me/guilds/" + gid, token, new Dictionary<string, object>
                    {
                        { "lurking", false }
                    }, ct).ConfigureAwait(false);

                    int code = (int)res.Item1;
                    if ((code >= 200 && code < 300) || code == 404)
                    {
                        left++;
                    }
                    else
                    {
                        failed++;
                    }

                    lock (_leaveLock)
                    {
                        _leaveStatus.LeftCount = left;
                        _leaveStatus.FailedCount = failed;
                    }

                    if (i + 1 < guildIds.Count)
                    {
                        await Task.Delay(delayMs, ct).ConfigureAwait(false);
                    }
                }

                lock (_leaveLock)
                {
                    _leaveStatus.Running = false;
                    _leaveStatus.Finished = true;
                    _leaveStatus.Cancelled = false;
                    _leaveStatus.Phase = "completed";
                    _leaveStatus.CurrentGuildName = "";
                    _leaveStatus.Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "Concluido: saiu de {0} servidor(es){1}{2}.",
                        left,
                        skipped > 0 ? string.Format(CultureInfo.InvariantCulture, " ({0} ignorado por ser Dono)", skipped) : "",
                        failed > 0 ? string.Format(CultureInfo.InvariantCulture, " ({0} falharam)", failed) : "");
                }
            }
            catch (OperationCanceledException)
            {
                lock (_leaveLock)
                {
                    _leaveStatus.Running = false;
                    _leaveStatus.Finished = true;
                    _leaveStatus.Cancelled = true;
                    _leaveStatus.Phase = "cancelled";
                    _leaveStatus.Message = "Saida de servidores cancelada pelo usuario.";
                }
            }
            catch (Exception ex)
            {
                lock (_leaveLock)
                {
                    _leaveStatus.Running = false;
                    _leaveStatus.Finished = true;
                    _leaveStatus.Cancelled = false;
                    _leaveStatus.Phase = "error";
                    _leaveStatus.ErrorMessage = ex.Message;
                    _leaveStatus.Message = "Erro ao sair dos servidores: " + ex.Message;
                }
            }
        }

        private async Task<List<Dictionary<string, object>>> GetArrayAsync(string relPath, string token, CancellationToken ct)
        {
            var res = await SendApiAsync("GET", relPath, token, null, ct);
            var outList = new List<Dictionary<string, object>>();
            if ((int)res.Item1 < 200 || (int)res.Item1 >= 300) return outList;
            var arr = Json.Deserialize<object[]>(res.Item2) ?? new object[0];
            foreach (object o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d != null) outList.Add(d);
            }
            return outList;
        }

        private async Task<bool> DownloadFileSafeAsync(string url, string dest)
        {
            try
            {
                byte[] bytes = await _http.GetByteArrayAsync(url);
                if (bytes == null || bytes.Length == 0) return false;
                File.WriteAllBytes(dest, bytes);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<Dictionary<string, object>> RemapOverwrites(Dictionary<string, object> channel, Dictionary<string, string> roleMap)
        {
            var outList = new List<Dictionary<string, object>>();
            if (channel == null || !channel.ContainsKey("permission_overwrites")) return outList;
            var rawArr = channel["permission_overwrites"] as System.Collections.IEnumerable;
            if (rawArr == null) return outList;

            foreach (object item in rawArr)
            {
                var ow = item as Dictionary<string, object>;
                if (ow == null) continue;
                int typeVal = GetInt(ow, "type");
                string oldId = GetStr(ow, "id");
                string targetId = oldId;
                if (typeVal == 0)
                {
                    if (!roleMap.TryGetValue(oldId, out targetId)) continue;
                }
                outList.Add(new Dictionary<string, object>
                {
                    { "id", targetId },
                    { "type", typeVal },
                    { "allow", GetStr(ow, "allow", "0") },
                    { "deny", GetStr(ow, "deny", "0") }
                });
            }
            return outList;
        }

        internal static List<string> DecodeBadges(long flags)
        {
            var list = new List<string>();
            if ((flags & (1L << 0)) != 0) list.Add("Discord Staff");
            if ((flags & (1L << 1)) != 0) list.Add("Partner");
            if ((flags & (1L << 2)) != 0) list.Add("HypeSquad Events");
            if ((flags & (1L << 6)) != 0) list.Add("HypeSquad Bravery");
            if ((flags & (1L << 7)) != 0) list.Add("HypeSquad Brilliance");
            if ((flags & (1L << 8)) != 0) list.Add("HypeSquad Balance");
            if ((flags & (1L << 9)) != 0) list.Add("Early Supporter");
            if ((flags & (1L << 17)) != 0) list.Add("Verified Bot Dev");
            if ((flags & (1L << 22)) != 0) list.Add("Active Developer");
            return list;
        }

        private static string GetBackupsDir(string overrideDir)
        {
            string baseDir = string.IsNullOrWhiteSpace(overrideDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "EchoStatus_Backups")
                : overrideDir;
            Directory.CreateDirectory(baseDir);
            return baseDir;
        }

        private static string SanitizeFileName(string name)
        {
            string s = Regex.Replace((name ?? "server").Trim(), @"[^a-zA-Z0-9_\-]", "_");
            if (string.IsNullOrEmpty(s)) s = "item";
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }

        private static int ParseRetryAfterMs(string raw)
        {
            try
            {
                var d = Json.Deserialize<Dictionary<string, object>>(raw);
                if (d != null && d.ContainsKey("retry_after") && d["retry_after"] != null)
                {
                    double sec = Convert.ToDouble(d["retry_after"], CultureInfo.InvariantCulture);
                    return Math.Max(300, Math.Min(12000, (int)Math.Ceiling(sec * 1000.0)));
                }
            }
            catch
            {
            }
            return 1000;
        }

        private static string ExtractMsg(string raw)
        {
            try
            {
                var d = Json.Deserialize<Dictionary<string, object>>(raw);
                if (d != null && d.ContainsKey("message")) return Convert.ToString(d["message"]) ?? raw;
            }
            catch
            {
            }
            return (raw ?? "").Length > 140 ? raw.Substring(0, 140) : (raw ?? "");
        }

        private static string GetStr(Dictionary<string, object> d, string k, string fb = "")
        {
            object v;
            return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) ?? fb : fb;
        }

        private static bool GetBool(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return false;
            try { return Convert.ToBoolean(v); } catch { return false; }
        }

        private static int GetInt(Dictionary<string, object> d, string k, int fb = 0)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return fb;
            try { return Convert.ToInt32(v); } catch { return fb; }
        }

        private static long GetLong(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return 0;
            try { return Convert.ToInt64(v); } catch { return 0; }
        }
    }
}
