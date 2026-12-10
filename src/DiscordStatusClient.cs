using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class DiscordTokenValidationResult
    {
        public bool Ok { get; set; }
        public string Username { get; set; }
        public string UserId { get; set; }
        public string GlobalName { get; set; }
        public string AvatarUrl { get; set; }
        public string BannerUrl { get; set; }
        public string BannerColor { get; set; }
        public string Bio { get; set; }
        public string Error { get; set; }
        public bool Unauthorized { get; set; }
    }

    /// <summary>
    /// Envia atualizacoes de status personalizado para a API do Discord em fila sequencial,
    /// respeitando rate limits (429) e reautenticacao em caso de token expirado (401).
    /// </summary>
    public sealed class DiscordStatusClient
    {
        private const string DefaultApiSettingsUrl = "https://discord.com/api/v9/users/@me/settings";
        private const string DefaultApiMeUrl = "https://discord.com/api/v9/users/@me";
        private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static readonly string SuperProperties = BuildSuperProperties();

        private sealed class QueueEntry
        {
            public string Token { get; set; }
            public Dictionary<string, object> Body { get; set; }
            public string Label { get; set; }
        }

        private readonly HttpClient _http;
        private readonly string _apiSettingsUrl;
        private readonly string _apiMeUrl;
        private readonly Queue<QueueEntry> _queue = new Queue<QueueEntry>();
        private readonly object _queueLock = new object();
        private readonly SemaphoreSlim _patchWireLock = new SemaphoreSlim(1, 1);
        private bool _processing;
        private string _lastText;
        private volatile bool _hasWrittenStatusInSession;
        private volatile bool _pendingClear;
        private volatile bool _shuttingDown;
        private Action _onUnauthorized;

        public DiscordStatusClient(HttpClient http)
            : this(http, DefaultApiSettingsUrl, DefaultApiMeUrl)
        {
        }

        public DiscordStatusClient(HttpClient http, string apiSettingsUrl, string apiMeUrl)
        {
            _http = http;
            _apiSettingsUrl = apiSettingsUrl;
            _apiMeUrl = apiMeUrl;
        }

        public void OnUnauthorized(Action callback)
        {
            _onUnauthorized = callback;
        }

        public static string LastStatusFilePath
        {
            get { return System.IO.Path.Combine(TokenVault.ConfigDir, "last_status.txt"); }
        }

        public void MarkSessionOwnsStatus()
        {
            lock (_queueLock)
            {
                _hasWrittenStatusInSession = true;
            }
        }

        public bool OwnsActiveStatus()
        {
            lock (_queueLock)
            {
                return _hasWrittenStatusInSession || HasSavedEchoStatus();
            }
        }

        public void ResetSessionState()
        {
            lock (_queueLock)
            {
                _queue.Clear();
                _lastText = null;
                _hasWrittenStatusInSession = false;
                _pendingClear = false;
                _shuttingDown = false;
            }
            ClearSavedEchoStatus();
        }

        private static bool HasSavedEchoStatus()
        {
            try
            {
                return System.IO.File.Exists(LastStatusFilePath);
            }
            catch
            {
                return false;
            }
        }

        private static string ReadSavedEchoStatus()
        {
            try
            {
                if (!System.IO.File.Exists(LastStatusFilePath)) return null;
                return System.IO.File.ReadAllText(LastStatusFilePath, Encoding.UTF8).Trim();
            }
            catch
            {
                return null;
            }
        }

        private static void SaveEchoStatus(string text)
        {
            try
            {
                if (!System.IO.Directory.Exists(TokenVault.ConfigDir))
                {
                    System.IO.Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                System.IO.File.WriteAllText(LastStatusFilePath, (text ?? "").Trim(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static void ClearSavedEchoStatus()
        {
            try
            {
                if (System.IO.File.Exists(LastStatusFilePath))
                {
                    System.IO.File.Delete(LastStatusFilePath);
                }
            }
            catch
            {
            }
        }

        public async Task<string> CheckExistingCustomStatusAsync()
        {
            string token = TokenVault.GetLoadedToken();
            if (string.IsNullOrEmpty(token)) return null;

            try
            {
                var req = new HttpRequestMessage(HttpMethod.Get, _apiSettingsUrl);
                req.Headers.TryAddWithoutValidation("Authorization", token);
                req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                req.Headers.TryAddWithoutValidation("X-Super-Properties", SuperProperties);
                req.Headers.TryAddWithoutValidation("X-Discord-Locale", "en-US");
                req.Headers.TryAddWithoutValidation("Origin", "https://discord.com");
                req.Headers.TryAddWithoutValidation("Referer", "https://discord.com/channels/@me");

                using (var res = await _http.SendAsync(req))
                {
                    if (!res.IsSuccessStatusCode) return null;
                    string raw = await res.Content.ReadAsStringAsync();
                    var data = Json.Deserialize<Dictionary<string, object>>(raw);
                    if (data == null) return null;

                    object csObj;
                    if (!data.TryGetValue("custom_status", out csObj) || csObj == null)
                    {
                        return null;
                    }

                    var cs = csObj as Dictionary<string, object>;
                    if (cs == null) return null;

                    object expObj;
                    if (cs.TryGetValue("expires_at", out expObj) && expObj != null)
                    {
                        DateTimeOffset exp;
                        if (DateTimeOffset.TryParse(expObj.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out exp))
                        {
                            if (exp <= DateTimeOffset.UtcNow) return null;
                        }
                    }

                    object textObj;
                    object emojiObj;
                    cs.TryGetValue("text", out textObj);
                    cs.TryGetValue("emoji_name", out emojiObj);

                    string text = textObj != null ? textObj.ToString().Trim() : "";
                    string emoji = emojiObj != null ? emojiObj.ToString().Trim() : "";

                    // Se o status no Discord foi colocado pelo proprio EchoStatus, reconhece como proprio
                    string lastOwn = ReadSavedEchoStatus();
                    if (!string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(lastOwn) &&
                        string.Equals(text, lastOwn, StringComparison.Ordinal))
                    {
                        MarkSessionOwnsStatus();
                        return null;
                    }

                    if (!string.IsNullOrEmpty(text)) return text;
                    if (!string.IsNullOrEmpty(emoji)) return ":" + emoji + ":";
                }
            }
            catch
            {
            }
            return null;
        }

        public Task<DiscordTokenValidationResult> ValidateTokenAsync(string token)
        {
            return ValidateTokenAsync(_http, token, _apiMeUrl);
        }

        public static async Task<DiscordTokenValidationResult> ValidateTokenAsync(
            HttpClient http,
            string token,
            string apiMeUrl = DefaultApiMeUrl)
        {
            string cleanToken = (token ?? "").Trim().Trim('"');
            if (cleanToken.Length < 20)
            {
                return new DiscordTokenValidationResult
                {
                    Ok = false,
                    Error = "Token muito curto ou invalido."
                };
            }

            try
            {
                var req = new HttpRequestMessage(HttpMethod.Get, string.IsNullOrEmpty(apiMeUrl) ? DefaultApiMeUrl : apiMeUrl);
                req.Headers.TryAddWithoutValidation("Authorization", cleanToken);
                using (var res = await http.SendAsync(req))
                {
                    if (res.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        return new DiscordTokenValidationResult
                        {
                            Ok = false,
                            Unauthorized = true,
                            Error = "Token recusado pelo Discord (401). Verifique se copiou corretamente."
                        };
                    }
                    if (!res.IsSuccessStatusCode)
                    {
                        return new DiscordTokenValidationResult
                        {
                            Ok = false,
                            Error = "Discord retornou HTTP " + (int)res.StatusCode + "."
                        };
                    }

                    string raw = await res.Content.ReadAsStringAsync();
                    var me = Json.Deserialize<Dictionary<string, object>>(raw);
                    string verifiedUser = GetDictString(me, "username");
                    string userId = GetDictString(me, "id");
                    string globalName = GetDictString(me, "global_name");
                    string avatarUrl = BuildAvatarUrl(me, userId);
                    string bannerUrl = BuildBannerUrl(me, userId);
                    string bannerColor = ResolveBannerColor(me);
                    string bio = GetDictString(me, "bio");
                    return new DiscordTokenValidationResult
                    {
                        Ok = true,
                        Username = verifiedUser,
                        UserId = userId,
                        GlobalName = globalName,
                        AvatarUrl = avatarUrl,
                        BannerUrl = bannerUrl,
                        BannerColor = bannerColor,
                        Bio = bio
                    };
                }
            }
            catch (Exception ex)
            {
                return new DiscordTokenValidationResult
                {
                    Ok = false,
                    Error = "Erro de conexao com o Discord: " + ex.Message
                };
            }
        }

        public bool LastVerifyUnauthorized { get; private set; }

        public async Task<string> VerifyCurrentUserAsync()
        {
            LastVerifyUnauthorized = false;
            string token = TokenVault.GetLoadedToken();
            if (string.IsNullOrEmpty(token)) return null;

            DiscordTokenValidationResult res = await ValidateTokenAsync(token);
            if (!res.Ok)
            {
                if (res.Unauthorized)
                {
                    LastVerifyUnauthorized = true;
                    ConsoleUi.UpdateState(delegate(DashboardState s)
                    {
                        s.DiscordConnected = false;
                        s.DiscordState = "Token expirado (401)";
                    });
                }
                return null;
            }

            string username = res.Username ?? "";
            string activeName = TokenVault.GetActiveAccountName();
            if (!string.IsNullOrEmpty(activeName))
            {
                ProfileStore.UpdateDiscordMetadata(activeName, res);
            }
            ConsoleUi.UpdateState(delegate(DashboardState s)
            {
                s.DiscordConnected = true;
                s.DiscordState = "Conectado (@" + username + ")";
            });
            return username;
        }

        private static string GetDictString(Dictionary<string, object> dict, string key)
        {
            object val;
            return dict != null && dict.TryGetValue(key, out val) && val != null ? val.ToString() : "";
        }

        private static string BuildAvatarUrl(Dictionary<string, object> me, string userId)
        {
            if (string.IsNullOrEmpty(userId)) return "";
            string hash = GetDictString(me, "avatar");
            if (!string.IsNullOrEmpty(hash))
            {
                string ext = hash.StartsWith("a_", StringComparison.Ordinal) ? "gif" : "png";
                return string.Format("https://cdn.discordapp.com/avatars/{0}/{1}.{2}?size=256", userId, hash, ext);
            }

            string disc = GetDictString(me, "discriminator");
            long idx = 0;
            int discNum;
            if (!string.IsNullOrEmpty(disc) && disc != "0" && int.TryParse(disc, out discNum))
            {
                idx = Math.Abs(discNum) % 5;
            }
            else
            {
                ulong snow;
                if (ulong.TryParse(userId, out snow))
                {
                    idx = (long)((snow >> 22) % 6);
                }
            }
            return string.Format("https://cdn.discordapp.com/embed/avatars/{0}.png", idx);
        }

        private static string BuildBannerUrl(Dictionary<string, object> me, string userId)
        {
            if (string.IsNullOrEmpty(userId)) return "";
            string hash = GetDictString(me, "banner");
            if (string.IsNullOrEmpty(hash)) return "";
            string ext = hash.StartsWith("a_", StringComparison.Ordinal) ? "gif" : "png";
            return string.Format("https://cdn.discordapp.com/banners/{0}/{1}.{2}?size=600", userId, hash, ext);
        }

        private static string ResolveBannerColor(Dictionary<string, object> me)
        {
            string hex = GetDictString(me, "banner_color");
            if (!string.IsNullOrEmpty(hex) && hex.StartsWith("#")) return hex;
            object accObj;
            if (me != null && me.TryGetValue("accent_color", out accObj) && accObj != null)
            {
                int rgb;
                if (int.TryParse(accObj.ToString(), out rgb) && rgb > 0)
                {
                    return string.Format("#{0:X6}", rgb & 0xFFFFFF);
                }
            }
            return "";
        }

        private static string BuildSuperProperties()
        {
            var props = new Dictionary<string, object>
            {
                { "os", "Windows" },
                { "browser", "Chrome" },
                { "device", "" },
                { "system_locale", "en-US" },
                { "browser_user_agent", UserAgent },
                { "browser_version", "124.0.0.0" },
                { "os_version", "10" },
                { "referrer", "" },
                { "referring_domain", "" },
                { "referrer_current", "" },
                { "referring_domain_current", "" },
                { "release_channel", "stable" },
                { "client_build_number", 9999 },
                { "client_event_source", null }
            };
            string json = Json.Serialize(props);
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        }

        public void SetCustomStatus(string text, string emoji)
        {
            if (_shuttingDown) return;
            if (string.IsNullOrEmpty(emoji)) emoji = "musical_note";
            string token = TokenVault.GetLoadedToken();
            if (string.IsNullOrEmpty(token)) return;

            lock (_queueLock)
            {
                if (_shuttingDown) return;
                if (text == _lastText) return;
                _lastText = text;
                _hasWrittenStatusInSession = true;
                _pendingClear = false;

                string clipped = text != null && text.Length > 128 ? text.Substring(0, 128) : (text ?? "");
                var customStatus = new Dictionary<string, object>
                {
                    { "text", clipped },
                    { "emoji_name", emoji },
                    { "expires_at", null }
                };
                var body = new Dictionary<string, object>
                {
                    { "custom_status", customStatus }
                };

                _queue.Enqueue(new QueueEntry
                {
                    Token = token,
                    Body = body,
                    Label = clipped
                });

                if (!_processing)
                {
                    _processing = true;
                    Task.Run(new Func<Task>(ProcessQueueAsync));
                }
            }
        }

        public void ClearCustomStatus()
        {
            string token = TokenVault.GetLoadedToken();
            if (string.IsNullOrEmpty(token)) return;

            lock (_queueLock)
            {
                if (!_hasWrittenStatusInSession && !_pendingClear && !HasSavedEchoStatus()) return;
                _lastText = null;
                _pendingClear = true;

                QueueEntry inFlight = _processing && _queue.Count > 0 ? _queue.Peek() : null;
                _queue.Clear();
                if (inFlight != null && inFlight.Label != "(limpar)")
                {
                    _queue.Enqueue(inFlight);
                }

                var body = new Dictionary<string, object>
                {
                    { "custom_status", null }
                };

                _queue.Enqueue(new QueueEntry
                {
                    Token = token,
                    Body = body,
                    Label = "(limpar)"
                });

                if (!_processing)
                {
                    _processing = true;
                    Task.Run(new Func<Task>(ProcessQueueAsync));
                }
            }
        }

        private async Task<bool> SendClearStatusPatchAsync(string token, string successLog)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int retryWaitMs = 0;
                try
                {
                    var body = new Dictionary<string, object> { { "custom_status", null } };
                    using (var res = await SendSerializedPatchAsync(token, body))
                    {
                        if (res.IsSuccessStatusCode)
                        {
                            ConsoleUi.Log(successLog);
                            return true;
                        }
                        if ((int)res.StatusCode == 429)
                        {
                            string raw = await res.Content.ReadAsStringAsync();
                            double retryAfter = 0.5;
                            try
                            {
                                var data = Json.Deserialize<Dictionary<string, object>>(raw);
                                object ra;
                                if (data != null && data.TryGetValue("retry_after", out ra) && ra != null)
                                {
                                    retryAfter = Convert.ToDouble(ra, CultureInfo.InvariantCulture);
                                }
                            }
                            catch
                            {
                            }
                            retryWaitMs = Math.Max(200, Math.Min(2500, (int)Math.Ceiling(retryAfter * 1000.0)));
                        }
                        else if ((int)res.StatusCode < 500)
                        {
                            return false;
                        }
                        else
                        {
                            retryWaitMs = 250;
                        }
                    }
                }
                catch
                {
                    retryWaitMs = 250;
                }

                if (retryWaitMs > 0 && attempt < 2)
                {
                    await Task.Delay(retryWaitMs);
                }
            }
            return false;
        }

        public async Task<bool> ForceClearCustomStatusAsync()
        {
            string token = TokenVault.GetLoadedToken();
            if (string.IsNullOrEmpty(token)) return false;

            lock (_queueLock)
            {
                _queue.Clear();
                _lastText = null;
                _hasWrittenStatusInSession = false;
                _pendingClear = false;
            }
            ClearSavedEchoStatus();

            return await SendClearStatusPatchAsync(token, "Status anterior apagado no Discord.");
        }

        public Task ClearCustomStatusImmediateAsync()
        {
            return ClearImmediateInternalAsync(false);
        }

        public Task<bool> ShutdownAndClearAsync()
        {
            return ClearImmediateInternalAsync(true);
        }

        private async Task<bool> ClearImmediateInternalAsync(bool markShuttingDown)
        {
            if (markShuttingDown) _shuttingDown = true;

            string token = TokenVault.GetLoadedToken();
            if (string.IsNullOrEmpty(token)) return true;

            bool shouldClear;
            lock (_queueLock)
            {
                if (markShuttingDown) _shuttingDown = true;
                shouldClear = _hasWrittenStatusInSession
                    || _pendingClear
                    || HasSavedEchoStatus()
                    || !string.IsNullOrEmpty(_lastText);
                _queue.Clear();
                _lastText = null;
            }
            if (!shouldClear) return true;

            bool cleared = await SendClearStatusPatchAsync(token, "Status limpo no Discord ao encerrar.");
            lock (_queueLock)
            {
                _hasWrittenStatusInSession = false;
                _pendingClear = false;
            }
            ClearSavedEchoStatus();
            return cleared;
        }

        private async Task<HttpResponseMessage> SendSerializedPatchAsync(string token, Dictionary<string, object> body)
        {
            await _patchWireLock.WaitAsync();
            try
            {
                return await SendPatchAsync(token, body);
            }
            finally
            {
                _patchWireLock.Release();
            }
        }

        internal static void ApplyDiscordHeaders(HttpRequestMessage req, string token)
        {
            if (req == null) return;
            if (!string.IsNullOrEmpty(token)) req.Headers.TryAddWithoutValidation("Authorization", token);
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            req.Headers.TryAddWithoutValidation("X-Super-Properties", SuperProperties);
            req.Headers.TryAddWithoutValidation("X-Discord-Locale", "pt-BR");
            req.Headers.TryAddWithoutValidation("Origin", "https://discord.com");
            req.Headers.TryAddWithoutValidation("Referer", "https://discord.com/channels/@me");
        }

        private async Task<HttpResponseMessage> SendPatchAsync(string token, Dictionary<string, object> body)
        {
            var req = new HttpRequestMessage(new HttpMethod("PATCH"), _apiSettingsUrl);
            ApplyDiscordHeaders(req, token);
            req.Content = new StringContent(Json.Serialize(body), Encoding.UTF8, "application/json");
            return await _http.SendAsync(req);
        }

        private async Task ProcessQueueAsync()
        {
            while (true)
            {
                QueueEntry entry;
                lock (_queueLock)
                {
                    if (_shuttingDown || _queue.Count == 0)
                    {
                        _processing = false;
                        return;
                    }
                    entry = _queue.Peek();
                }

                if (_shuttingDown && entry.Label != "(limpar)")
                {
                    lock (_queueLock)
                    {
                        _processing = false;
                    }
                    return;
                }

                bool shift = true;
                try
                {
                    using (var res = await SendSerializedPatchAsync(entry.Token, entry.Body))
                    {
                        if ((int)res.StatusCode == 429)
                        {
                            string raw = await res.Content.ReadAsStringAsync();
                            double retryAfter = 1.0;
                            try
                            {
                                var data = Json.Deserialize<Dictionary<string, object>>(raw);
                                object ra;
                                if (data != null && data.TryGetValue("retry_after", out ra) && ra != null)
                                {
                                    retryAfter = Convert.ToDouble(ra, CultureInfo.InvariantCulture);
                                }
                            }
                            catch
                            {
                            }
                            int waitMs = Math.Max(250, (int)Math.Ceiling(retryAfter * 1000.0));
                            ConsoleUi.UpdateState(delegate(DashboardState s)
                            {
                                s.DiscordState = string.Format("Rate limit ({0}ms)", waitMs);
                                s.RateLimitsHit++;
                            });
                            ConsoleUi.Log(string.Format("Rate limit 429 - aguardando {0}ms...", waitMs));
                            await Task.Delay(waitMs);
                            shift = false;
                        }
                        else if (res.StatusCode == HttpStatusCode.Unauthorized)
                        {
                            bool genuinelyInvalid = false;
                            try
                            {
                                var checkReq = new HttpRequestMessage(HttpMethod.Get, _apiMeUrl);
                                checkReq.Headers.TryAddWithoutValidation("Authorization", entry.Token);
                                using (var checkRes = await _http.SendAsync(checkReq))
                                {
                                    genuinelyInvalid = (checkRes.StatusCode == HttpStatusCode.Unauthorized);
                                }
                            }
                            catch
                            {
                            }

                            if (genuinelyInvalid)
                            {
                                ConsoleUi.UpdateState(delegate(DashboardState s)
                                {
                                    s.DiscordConnected = false;
                                    s.DiscordState = "Token expirado - reconfigurando";
                                });
                                ConsoleUi.Log("Token expirado ou invalido. Reabrindo configuracao...");
                                lock (_queueLock)
                                {
                                    _queue.Clear();
                                    _lastText = null;
                                    _processing = false;
                                }
                                string failedAccount = TokenVault.GetActiveAccountName();
                                if (!string.IsNullOrEmpty(failedAccount) && failedAccount != "env")
                                {
                                    TokenVault.RemoveAccount(failedAccount);
                                }
                                if (_onUnauthorized != null)
                                {
                                    _onUnauthorized();
                                }
                                return;
                            }

                            ConsoleUi.Log("PATCH retornou 401, mas o token segue valido em /@me.");
                        }
                        else if (!res.IsSuccessStatusCode)
                        {
                            string errBody = await res.Content.ReadAsStringAsync();
                            ConsoleUi.UpdateState(delegate(DashboardState s) { s.HttpErrorCount++; });
                            ErrorLogger.LogError("DiscordStatus", string.Format("HTTP {0}: {1}", (int)res.StatusCode, errBody), null);
                            ConsoleUi.Log(string.Format("Erro PATCH {0}: {1}", (int)res.StatusCode, errBody));
                        }
                        else
                        {
                            if (entry.Label == "(limpar)")
                            {
                                lock (_queueLock)
                                {
                                    if (_queue.Count <= 1)
                                    {
                                        _hasWrittenStatusInSession = false;
                                        _pendingClear = false;
                                    }
                                }
                                ClearSavedEchoStatus();
                            }
                            else
                            {
                                SaveEchoStatus(entry.Label);
                            }

                            ConsoleUi.UpdateState(delegate(DashboardState s)
                            {
                                s.DiscordConnected = true;
                                if (string.IsNullOrEmpty(s.DiscordState) || s.DiscordState.StartsWith("Rate") || s.DiscordState.StartsWith("Aguardando"))
                                {
                                    s.DiscordState = "Conectado";
                                }
                                s.UpdatesSent++;
                                s.LastDiscordUpdateMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            });
                            ConsoleUi.Log(string.Format("Status -> \"{0}\"", entry.Label));
                        }
                    }
                }
                catch (Exception ex)
                {
                    ErrorLogger.LogError("DiscordStatus", "Erro de rede", ex);
                    ConsoleUi.Log("Erro de rede no Discord: " + ex.Message);
                }

                if (shift)
                {
                    lock (_queueLock)
                    {
                        if (_queue.Count > 0 && object.ReferenceEquals(_queue.Peek(), entry))
                        {
                            _queue.Dequeue();
                        }
                    }
                }
            }
        }
    }
}
