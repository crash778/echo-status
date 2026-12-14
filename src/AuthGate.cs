using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class AuthUserInfo
    {
        public int Uid { get; set; }
        public string Username { get; set; }
        public string Email { get; set; }
        public string MaskedEmail { get; set; }
        public bool IsVerified { get; set; }
        public bool IsOwner { get; set; }
        public string Role { get; set; }
        public List<string> Roles { get; set; }
        public bool HasTrustedHwid { get; set; }
        public string TrustedHwidPreview { get; set; }
        public string InviteUsed { get; set; }
        public long CreatedAtMs { get; set; }
        public long LastLoginMs { get; set; }
        public long UpdatedAtMs { get; set; }

        public AuthUserInfo()
        {
            Uid = -1;
            Roles = new List<string>();
        }
    }

    public sealed class AuthServerStatus
    {
        public bool Reachable { get; set; }
        public bool HasOwner { get; set; }
        public bool MailConfigured { get; set; }
        public bool WelcomeOnly { get; set; }
        public bool RequiresEmailCode { get; set; }
        public string ServerUrl { get; set; }
        public string Error { get; set; }
    }

    public sealed class AuthResult
    {
        public bool Ok { get; set; }
        public bool Authenticated { get; set; }
        public bool VerificationRequired { get; set; }
        public bool HwidChanged { get; set; }
        public bool HwidMismatch { get; set; }
        public bool AttemptsExhausted { get; set; }
        public string ChallengeId { get; set; }
        public string MaskedEmail { get; set; }
        public int ExpiresInSec { get; set; }
        public int RetryAfterSeconds { get; set; }
        public string Error { get; set; }
        public string DevPreviewCode { get; set; }
        public string WelcomeMessage { get; set; }
        public AuthUserInfo User { get; set; }
    }

    public sealed class AuthApiResponse
    {
        public bool Ok { get; set; }
        public int StatusCode { get; set; }
        public string Error { get; set; }
        public Dictionary<string, object> Data { get; set; }
    }

    /// <summary>
    /// Sistema de autenticacao multi-usuario baseado em servidor online, invites hexadecimais
    /// de 48 caracteres, UIDs sequenciais (UID 0 = Dono), verificacao por codigo de 6 digitos
    /// no e-mail e sessao "Lembre de mim" vinculada ao HWID (DPAPI CurrentUser).
    /// </summary>
    public static class AuthGate
    {
        public const string DefaultServerUrl = "https://echostatus-auth.onrender.com";
        public const string OwnerDiscordContact = "crashvh.";
        private static readonly Regex Hex48Regex = new Regex("^[0-9a-f]{48}$", RegexOptions.Compiled);
        private static readonly Regex Code6Regex = new Regex("^\\d{6}$", RegexOptions.Compiled);

        private static readonly byte[] TrustEntropy = Encoding.UTF8.GetBytes("EchoStatus::AuthTrust::v2");
        private static readonly byte[] RememberEntropy = Encoding.UTF8.GetBytes("EchoStatus::RememberMe::v2");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        private static readonly object _lock = new object();

        private static HttpClient _sharedHttp = CreateHttpClient();
        internal static string _overrideServerUrlForTests;
        internal static bool? OverrideIsDevBuildForTests { get; set; }

        internal static bool IsDevBuildActive
        {
            get { return OverrideIsDevBuildForTests.HasValue ? OverrideIsDevBuildForTests.Value : AppBuildVariant.IsDevBuild; }
        }

        private static bool _authenticated;
        private static bool _handoffAuthorizedInProcess;
        private static bool _manualLock;
        private static Task<AuthResult> _autoLoginInFlight;
        private static string _currentSessionToken = "";
        private static AuthUserInfo _currentUser;

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "EchoStatusClient/2.8");
            return client;
        }

        internal static void OverrideHttpClientForTests(HttpClient customClient, string serverUrl = null)
        {
            lock (_lock)
            {
                _sharedHttp = customClient ?? CreateHttpClient();
                _overrideServerUrlForTests = serverUrl;
            }
        }

        public static string ServerConfigFile
        {
            get { return Path.Combine(TokenVault.ConfigDir, "auth_server.json"); }
        }

        public static string RememberSessionFile
        {
            get { return Path.Combine(TokenVault.ConfigDir, "session_remember.dat"); }
        }

        public static string AuthTrustFile
        {
            get { return Path.Combine(TokenVault.ConfigDir, "auth_trust.dat"); }
        }

        public static string HandoffKeyFile
        {
            get { return Path.Combine(TokenVault.ConfigDir, "handoff.key"); }
        }

        public static bool IsAuthenticated
        {
            get
            {
                lock (_lock)
                {
                    return _authenticated;
                }
            }
        }

        public static AuthUserInfo CurrentUser
        {
            get
            {
                lock (_lock)
                {
                    return _currentUser;
                }
            }
        }

        public static string CurrentSessionToken
        {
            get
            {
                lock (_lock)
                {
                    return _currentSessionToken ?? "";
                }
            }
        }

        public static bool IsCurrentUserOwner()
        {
            lock (_lock)
            {
                return _authenticated && _currentUser != null && _currentUser.Uid == 0 && _currentUser.IsOwner;
            }
        }

        public static bool IsCurrentUserDev()
        {
            lock (_lock)
            {
                if (!_authenticated || _currentUser == null) return false;
                if (_currentUser.Uid == 0 || _currentUser.IsOwner) return true;
                string r = (_currentUser.Role ?? "").Trim().ToLowerInvariant();
                if (r == "dev" || r == "dono") return true;
                if (_currentUser.Roles != null)
                {
                    foreach (string item in _currentUser.Roles)
                    {
                        string cr = (item ?? "").Trim().ToLowerInvariant();
                        if (cr == "dev" || cr == "dono") return true;
                    }
                }
                return false;
            }
        }

        public static bool IsValidInviteFormat(string invite)
        {
            string norm = (invite ?? "").Trim().ToLowerInvariant();
            return Hex48Regex.IsMatch(norm);
        }

        public static string GetServerUrl()
        {
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(_overrideServerUrlForTests))
                {
                    return _overrideServerUrlForTests.TrimEnd('/');
                }
            }

            try
            {
                string envUrl = Environment.GetEnvironmentVariable("ECHO_AUTH_URL");
                if (!string.IsNullOrWhiteSpace(envUrl))
                {
                    return NormalizeServerUrl(envUrl);
                }
                if (File.Exists(ServerConfigFile))
                {
                    string raw = File.ReadAllText(ServerConfigFile, Encoding.UTF8);
                    var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                    if (dict != null && dict.ContainsKey("serverUrl"))
                    {
                        string u = Convert.ToString(dict["serverUrl"] ?? "");
                        if (!string.IsNullOrWhiteSpace(u))
                        {
                            return NormalizeServerUrl(u);
                        }
                    }
                }
            }
            catch
            {
            }
            return DefaultServerUrl;
        }

        public static string NormalizeServerUrl(string raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return DefaultServerUrl;
            if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                s = "https://" + s;
            }
            Uri parsed;
            if (!Uri.TryCreate(s, UriKind.Absolute, out parsed) ||
                (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            {
                return DefaultServerUrl;
            }
            return s.TrimEnd('/');
        }

        public static string SetServerUrl(string raw)
        {
            string norm = NormalizeServerUrl(raw);
            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                string payload = Json.Serialize(new Dictionary<string, object>
                {
                    { "serverUrl", norm },
                    { "updatedAt", DateTime.UtcNow.ToString("o") }
                });
                File.WriteAllText(ServerConfigFile, payload, Encoding.UTF8);
            }
            catch
            {
            }
            return norm;
        }

        public static bool HasRememberedSession()
        {
            try
            {
                return File.Exists(RememberSessionFile) && new FileInfo(RememberSessionFile).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static void ClearRememberedSession()
        {
            try { TokenVault.SecureDeleteFile(RememberSessionFile); } catch { }
            try { TokenVault.SecureDeleteFile(AuthTrustFile); } catch { }
        }

        private static void SaveRememberedSession(string sessionToken, string hwidHash, AuthUserInfo user)
        {
            if (string.IsNullOrWhiteSpace(sessionToken) || string.IsNullOrWhiteSpace(hwidHash)) return;
            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                var payloadObj = new Dictionary<string, object>
                {
                    { "sessionToken", sessionToken },
                    { "hwidHash", hwidHash.ToLowerInvariant() },
                    { "serverUrl", GetServerUrl() },
                    { "uid", user != null ? user.Uid : -1 },
                    { "username", user != null ? (user.Username ?? "") : "" },
                    { "email", user != null ? (user.Email ?? "") : "" },
                    { "isOwner", user != null && user.IsOwner },
                    { "role", user != null ? (user.Role ?? "member") : "member" },
                    { "savedAtUtc", DateTime.UtcNow.ToString("o") }
                };
                byte[] plain = Encoding.UTF8.GetBytes(Json.Serialize(payloadObj));
                byte[] cipher = ProtectedData.Protect(plain, RememberEntropy, DataProtectionScope.CurrentUser);
                Array.Clear(plain, 0, plain.Length);
                File.WriteAllText(RememberSessionFile, Convert.ToBase64String(cipher), Encoding.UTF8);
                TokenVault.HardenFileAcl(RememberSessionFile);
            }
            catch
            {
            }
        }

        private static Dictionary<string, object> LoadRememberedSession()
        {
            try
            {
                if (!File.Exists(RememberSessionFile)) return null;
                string b64 = File.ReadAllText(RememberSessionFile, Encoding.UTF8).Trim();
                if (string.IsNullOrEmpty(b64)) return null;
                byte[] cipher = Convert.FromBase64String(b64);
                byte[] plain = ProtectedData.Unprotect(cipher, RememberEntropy, DataProtectionScope.CurrentUser);
                string raw = Encoding.UTF8.GetString(plain);
                Array.Clear(plain, 0, plain.Length);
                return Json.Deserialize<Dictionary<string, object>>(raw);
            }
            catch
            {
                return null;
            }
        }

        internal static void AuthorizeForTests(int uid = 0, string username = "dono", string sessionToken = "test-session-token", string role = null)
        {
            lock (_lock)
            {
                _authenticated = true;
                _currentSessionToken = sessionToken ?? "test-session-token";
                _currentUser = new AuthUserInfo
                {
                    Uid = uid,
                    Username = username ?? "user",
                    Email = "test@echo.local",
                    MaskedEmail = "te**@echo.local",
                    IsVerified = true,
                    IsOwner = uid == 0,
                    Role = !string.IsNullOrWhiteSpace(role) ? role.Trim().ToLowerInvariant() : (uid == 0 ? "dono" : "member"),
                    HasTrustedHwid = true,
                    TrustedHwidPreview = HardwareId.ComputeFingerprint().Substring(0, 10) + "...",
                };
            }
        }

        public static bool WasManuallyLocked
        {
            get
            {
                lock (_lock)
                {
                    return _manualLock;
                }
            }
        }

        public static void LockSession()
        {
            lock (_lock)
            {
                _authenticated = false;
                _handoffAuthorizedInProcess = false;
                _manualLock = true;
                _currentSessionToken = "";
                _currentUser = null;
            }
        }

        public static void ResetForTests()
        {
            lock (_lock)
            {
                _authenticated = false;
                _handoffAuthorizedInProcess = false;
                _manualLock = false;
                _autoLoginInFlight = null;
                _currentSessionToken = "";
                _currentUser = null;
            }
        }

        public static async Task<AuthServerStatus> GetServerStatusAsync()
        {
            string baseUrl = GetServerUrl();
            try
            {
                HttpClient http;
                lock (_lock) { http = _sharedHttp; }
                HttpResponseMessage resp = await http.GetAsync(baseUrl + "/v1/auth/status");
                string text = await resp.Content.ReadAsStringAsync();
                var data = Json.Deserialize<Dictionary<string, object>>(text) ?? new Dictionary<string, object>();
                bool mailConf = GetBool(data, "mailConfigured");
                bool welcOnly = GetBool(data, "welcomeOnly", !mailConf);
                bool reqCode = data.ContainsKey("requiresEmailCode") ? GetBool(data, "requiresEmailCode") : (mailConf && !welcOnly);
                return new AuthServerStatus
                {
                    Reachable = resp.IsSuccessStatusCode,
                    HasOwner = GetBool(data, "hasOwner"),
                    MailConfigured = mailConf,
                    WelcomeOnly = welcOnly,
                    RequiresEmailCode = reqCode,
                    ServerUrl = baseUrl,
                    Error = resp.IsSuccessStatusCode ? "" : (GetStr(data, "error") ?? ("HTTP " + (int)resp.StatusCode))
                };
            }
            catch (Exception ex)
            {
                return new AuthServerStatus
                {
                    Reachable = false,
                    HasOwner = true,
                    MailConfigured = false,
                    WelcomeOnly = true,
                    RequiresEmailCode = false,
                    ServerUrl = baseUrl,
                    Error = "Servidor Auth inacessível em " + baseUrl + ": " + ex.Message
                };
            }
        }

        public static async Task<AuthResult> BootstrapOwnerAsync(string username, string email, string password, bool rememberMe = true)
        {
            string hwid = HardwareId.ComputeFingerprint();
            var body = new Dictionary<string, object>
            {
                { "username", (username ?? "").Trim() },
                { "email", (email ?? "").Trim().ToLowerInvariant() },
                { "password", password ?? "" },
                { "hwidHash", hwid },
                { "rememberMe", rememberMe }
            };
            AuthApiResponse res = await SendServerRequestAsync(HttpMethod.Post, "/v1/auth/bootstrap-owner", body, null, hwid);
            return ApplyAuthResponse(res, hwid, rememberMe);
        }

        public static async Task<AuthResult> RegisterAsync(string username, string email, string password, string inviteCode, bool rememberMe)
        {
            if (IsDevBuildActive)
            {
                return new AuthResult
                {
                    Ok = false,
                    Error = "A build DEV é exclusiva do Dono (UID #0). Use a build Normal para criar conta."
                };
            }
            string cleanUser = (username ?? "").Trim();
            string cleanEmail = (email ?? "").Trim().ToLowerInvariant();
            string normInvite = (inviteCode ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(cleanUser) || string.IsNullOrEmpty(cleanEmail) || string.IsNullOrEmpty(password))
            {
                return new AuthResult { Ok = false, Error = "Preencha nome, senha, e-mail e invite." };
            }
            if (!IsValidInviteFormat(normInvite))
            {
                return new AuthResult
                {
                    Ok = false,
                    Error = "Invite inválido. Cole o código de 48 caracteres hexadecimais recebido."
                };
            }

            string hwid = HardwareId.ComputeFingerprint();
            var body = new Dictionary<string, object>
            {
                { "username", cleanUser },
                { "email", cleanEmail },
                { "password", password },
                { "inviteCode", normInvite },
                { "hwidHash", hwid },
                { "rememberMe", rememberMe }
            };
            AuthApiResponse res = await SendServerRequestAsync(HttpMethod.Post, "/v1/auth/register", body, null, hwid);
            return ApplyAuthResponse(res, hwid, rememberMe);
        }

        public static async Task<AuthResult> VerifyEmailCodeAsync(string challengeId, string code, bool rememberMe)
        {
            string cleanId = (challengeId ?? "").Trim();
            string cleanCode = (code ?? "").Trim();
            if (string.IsNullOrEmpty(cleanId) || !Code6Regex.IsMatch(cleanCode))
            {
                return new AuthResult { Ok = false, Error = "Digite os 6 dígitos do código enviado por e-mail." };
            }

            string hwid = HardwareId.ComputeFingerprint();
            var body = new Dictionary<string, object>
            {
                { "challengeId", cleanId },
                { "code", cleanCode },
                { "hwidHash", hwid },
                { "rememberMe", rememberMe },
                { "devBuildOnly", IsDevBuildActive }
            };
            AuthApiResponse res = await SendServerRequestAsync(HttpMethod.Post, "/v1/auth/verify-code", body, null, hwid);
            return ApplyAuthResponse(res, hwid, rememberMe);
        }

        public static async Task<AuthResult> ResendVerificationCodeAsync(string challengeId)
        {
            string cleanId = (challengeId ?? "").Trim();
            if (string.IsNullOrEmpty(cleanId))
            {
                return new AuthResult { Ok = false, Error = "Solicitação de verificação inválida." };
            }
            string hwid = HardwareId.ComputeFingerprint();
            AuthApiResponse res = await SendServerRequestAsync(
                HttpMethod.Post,
                "/v1/auth/resend-code",
                new Dictionary<string, object> { { "challengeId", cleanId } },
                null,
                hwid);
            return ParseAuthResult(res);
        }

        public static async Task<AuthResult> LoginAsync(string loginInput, string passwordInput, bool rememberMe)
        {
            string cleanLogin = (loginInput ?? "").Trim();
            string cleanPass = passwordInput ?? "";
            if (string.IsNullOrEmpty(cleanLogin) || string.IsNullOrEmpty(cleanPass))
            {
                return new AuthResult { Ok = false, Error = "Informe nome (ou e-mail) e senha." };
            }

            string hwid = HardwareId.ComputeFingerprint();
            var body = new Dictionary<string, object>
            {
                { "login", cleanLogin },
                { "password", cleanPass },
                { "hwidHash", hwid },
                { "rememberMe", rememberMe },
                { "devBuildOnly", IsDevBuildActive }
            };
            AuthApiResponse res = await SendServerRequestAsync(HttpMethod.Post, "/v1/auth/login", body, null, hwid);
            return ApplyAuthResponse(res, hwid, rememberMe);
        }

        public static Task<AuthResult> EnsureAutoLoginAttemptedAsync()
        {
            lock (_lock)
            {
                if (_authenticated)
                {
                    return Task.FromResult(new AuthResult { Ok = true, Authenticated = true, User = _currentUser });
                }
                if (_manualLock || !HasRememberedSession())
                {
                    return Task.FromResult(new AuthResult { Ok = false, Authenticated = false });
                }
                if (_autoLoginInFlight == null || _autoLoginInFlight.IsCompleted)
                {
                    _autoLoginInFlight = TryAutoLoginAsync();
                }
                return _autoLoginInFlight;
            }
        }

        public static async Task<AuthResult> TryAutoLoginAsync()
        {
            Dictionary<string, object> saved = LoadRememberedSession();
            if (saved == null)
            {
                return new AuthResult { Ok = false, Authenticated = false };
            }

            string savedToken = GetStr(saved, "sessionToken");
            string savedHwid = (GetStr(saved, "hwidHash") ?? "").ToLowerInvariant();
            string liveHwid = HardwareId.ComputeFingerprint();

            // Formatação do PC ou troca de placa-mãe altera o HWID -> invalida Lembre de mim imediatamente
            if (string.IsNullOrEmpty(savedToken) || !string.Equals(savedHwid, liveHwid, StringComparison.OrdinalIgnoreCase))
            {
                ClearRememberedSession();
                return new AuthResult
                {
                    Ok = false,
                    Authenticated = false,
                    HwidMismatch = true,
                    Error = "Hardware ou sistema alterado detectado. Faça login novamente."
                };
            }

            var reqBody = new Dictionary<string, object>
            {
                { "sessionToken", savedToken },
                { "hwidHash", liveHwid },
                { "devBuildOnly", IsDevBuildActive }
            };
            AuthApiResponse res = await SendServerRequestAsync(HttpMethod.Post, "/v1/auth/auto-login", reqBody, savedToken, liveHwid);
            // Servidor gratuito (Render) pode estar acordando no primeiro ping -> tenta mais 1 vez antes de falhar
            if (!res.Ok && (res.StatusCode == 0 || res.StatusCode >= 500))
            {
                await Task.Delay(1500);
                res = await SendServerRequestAsync(HttpMethod.Post, "/v1/auth/auto-login", reqBody, savedToken, liveHwid);
            }

            if (!res.Ok)
            {
                if (res.StatusCode == 401 || res.StatusCode == 403 || GetBool(res.Data, "hwidMismatch"))
                {
                    ClearRememberedSession();
                }
                return ParseAuthResult(res);
            }

            AuthResult parsed = ParseAuthResult(res);
            if (parsed.Ok && parsed.Authenticated && parsed.User != null)
            {
                if (IsDevBuildActive && (parsed.User.Uid != 0 || !parsed.User.IsOwner))
                {
                    ClearRememberedSession();
                    return new AuthResult
                    {
                        Ok = false,
                        Authenticated = false,
                        Error = "A build DEV é exclusiva do Dono (UID #0). Acesso negado."
                    };
                }
                lock (_lock)
                {
                    _authenticated = true;
                    _manualLock = false;
                    _currentSessionToken = savedToken;
                    _currentUser = parsed.User;
                }
                MarkBackgroundTrusted();
            }
            return parsed;
        }

        public static async Task LogoutAsync(bool clearRemembered = true)
        {
            string tok;
            lock (_lock) { tok = _currentSessionToken; }
            if (!string.IsNullOrEmpty(tok))
            {
                try
                {
                    await SendServerRequestAsync(
                        HttpMethod.Post,
                        "/v1/auth/logout",
                        new Dictionary<string, object> { { "sessionToken", tok } },
                        tok,
                        HardwareId.ComputeFingerprint());
                }
                catch
                {
                }
            }
            LockSession();
            if (clearRemembered)
            {
                ClearRememberedSession();
            }
        }

        public static Task<AuthApiResponse> AdminOverviewAsync()
        {
            return SendOwnerAdminRequestAsync(HttpMethod.Get, "/v1/admin/overview", null);
        }

        public static Task<AuthApiResponse> AdminCreateInviteAsync(string label, int maxUses)
        {
            return SendOwnerAdminRequestAsync(
                HttpMethod.Post,
                "/v1/admin/invites",
                new Dictionary<string, object>
                {
                    { "label", label ?? "" },
                    { "maxUses", Math.Max(1, Math.Min(1000, maxUses)) }
                });
        }

        public static Task<AuthApiResponse> AdminRevokeInviteAsync(string code)
        {
            return SendOwnerAdminRequestAsync(
                HttpMethod.Post,
                "/v1/admin/invites/revoke",
                new Dictionary<string, object> { { "code", (code ?? "").Trim().ToLowerInvariant() } });
        }

        public static async Task<AuthApiResponse> AdminUpdateUserAsync(int targetUid, int? newUid, string newUsername, bool swapIfTaken, bool revokeHwid, string newRole = null, List<string> newRoles = null)
        {
            var body = new Dictionary<string, object>
            {
                { "targetUid", targetUid },
                { "swapIfTaken", swapIfTaken },
                { "revokeHwid", revokeHwid }
            };
            if (newUid.HasValue && newUid.Value >= 0) body["newUid"] = newUid.Value;
            if (!string.IsNullOrWhiteSpace(newUsername)) body["newUsername"] = newUsername.Trim();
            if (newRoles != null && newRoles.Count > 0) body["newRoles"] = newRoles;
            else if (!string.IsNullOrWhiteSpace(newRole)) body["newRole"] = newRole.Trim().ToLowerInvariant();
            AuthApiResponse res = await SendOwnerAdminRequestAsync(HttpMethod.Post, "/v1/admin/users/update", body);
            if (res != null && res.Ok && res.Data != null && res.Data.ContainsKey("user"))
            {
                AuthUserInfo updated = ParseUser(res.Data["user"] as Dictionary<string, object>);
                lock (_lock)
                {
                    if (updated != null && _currentUser != null && (_currentUser.Uid == targetUid || _currentUser.Uid == updated.Uid))
                    {
                        _currentUser = updated;
                    }
                }
            }
            return res;
        }

        public static Task<AuthApiResponse> AdminBulkUpdateRolesAsync(List<int> targetUids, List<string> roles, string mode = "set")
        {
            var body = new Dictionary<string, object>
            {
                { "targetUids", targetUids ?? new List<int>() },
                { "roles", roles ?? new List<string>() },
                { "mode", string.IsNullOrWhiteSpace(mode) ? "set" : mode.Trim().ToLowerInvariant() }
            };
            return SendOwnerAdminRequestAsync(HttpMethod.Post, "/v1/admin/users/bulk-roles", body);
        }

        public static Task<AuthApiResponse> AdminUpdateMailSettingsAsync(Dictionary<string, object> patch)
        {
            return SendOwnerAdminRequestAsync(HttpMethod.Post, "/v1/admin/mail-settings", patch ?? new Dictionary<string, object>());
        }

        public static Task<AuthApiResponse> AdminSendTestEmailAsync(string toEmail)
        {
            return SendOwnerAdminRequestAsync(
                HttpMethod.Post,
                "/v1/admin/mail-test",
                new Dictionary<string, object> { { "to", (toEmail ?? "").Trim().ToLowerInvariant() } });
        }

        public static Task<AuthApiResponse> UploadRpcImageAsync(string dataBase64, string fileName = null)
        {
            string cleanData = (dataBase64 ?? "").Trim();
            if (string.IsNullOrEmpty(cleanData))
            {
                return Task.FromResult(new AuthApiResponse
                {
                    Ok = false,
                    StatusCode = 400,
                    Error = "Selecione uma imagem válida para enviar."
                });
            }
            string hwid = HardwareId.ComputeFingerprint();
            string tok = CurrentSessionToken;
            if (string.IsNullOrEmpty(tok))
            {
                Dictionary<string, object> saved = LoadRememberedSession();
                if (saved != null && string.Equals(GetStr(saved, "hwidHash"), hwid, StringComparison.OrdinalIgnoreCase))
                {
                    tok = GetStr(saved, "sessionToken");
                }
            }
            if (string.IsNullOrEmpty(tok))
            {
                return Task.FromResult(new AuthApiResponse
                {
                    Ok = false,
                    StatusCode = 401,
                    Error = "Faça login no EchoStatus antes de enviar uma imagem do PC."
                });
            }
            var body = new Dictionary<string, object>
            {
                { "dataBase64", cleanData }
            };
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                body["fileName"] = fileName.Trim();
            }
            return SendServerRequestAsync(HttpMethod.Post, "/v1/rpc/images", body, tok, hwid);
        }

        private static Task<AuthApiResponse> SendOwnerAdminRequestAsync(HttpMethod method, string path, Dictionary<string, object> body)
        {
            if (!IsCurrentUserDev())
            {
                return Task.FromResult(new AuthApiResponse
                {
                    Ok = false,
                    StatusCode = 403,
                    Error = "Acesso restrito ao Dono (UID 0) ou cargo DEV."
                });
            }
            return SendServerRequestAsync(method, path, body, CurrentSessionToken, HardwareId.ComputeFingerprint());
        }

        private static AuthResult ApplyAuthResponse(AuthApiResponse res, string hwid, bool rememberMe)
        {
            AuthResult parsed = ParseAuthResult(res);
            if (parsed.Ok && parsed.Authenticated && parsed.User != null)
            {
                if (IsDevBuildActive && (parsed.User.Uid != 0 || !parsed.User.IsOwner))
                {
                    ClearRememberedSession();
                    return new AuthResult
                    {
                        Ok = false,
                        Authenticated = false,
                        Error = "A build DEV é exclusiva do Dono (UID #0). Apenas o Dono pode usar."
                    };
                }
                string tok = GetStr(res.Data, "sessionToken");
                lock (_lock)
                {
                    _authenticated = true;
                    _manualLock = false;
                    _currentSessionToken = tok ?? "";
                    _currentUser = parsed.User;
                }
                if (rememberMe && !string.IsNullOrEmpty(tok))
                {
                    SaveRememberedSession(tok, hwid, parsed.User);
                    MarkBackgroundTrusted();
                }
                else
                {
                    ClearRememberedSession();
                }
            }
            return parsed;
        }

        private static AuthResult ParseAuthResult(AuthApiResponse res)
        {
            var data = res != null && res.Data != null ? res.Data : new Dictionary<string, object>();
            return new AuthResult
            {
                Ok = res != null && res.Ok && GetBool(data, "ok", res.Ok),
                Authenticated = GetBool(data, "authenticated"),
                VerificationRequired = GetBool(data, "verificationRequired") || GetBool(data, "requiresEmailVerification"),
                HwidChanged = GetBool(data, "hwidChanged"),
                HwidMismatch = GetBool(data, "hwidMismatch"),
                AttemptsExhausted = GetBool(data, "attemptsExhausted"),
                ChallengeId = GetStr(data, "challengeId"),
                MaskedEmail = GetStr(data, "maskedEmail"),
                ExpiresInSec = GetInt(data, "expiresInSec"),
                RetryAfterSeconds = GetInt(data, "retryAfterSeconds"),
                DevPreviewCode = GetStr(data, "devPreviewCode"),
                WelcomeMessage = GetStr(data, "welcomeMessage"),
                Error = (res != null ? res.Error : null) ?? GetStr(data, "error"),
                User = ParseUser(data.ContainsKey("user") ? data["user"] as Dictionary<string, object> : null)
            };
        }

        private static AuthUserInfo ParseUser(Dictionary<string, object> dict)
        {
            if (dict == null) return null;
            string primaryRole = GetStr(dict, "role");
            var rolesList = new List<string>();
            if (dict.ContainsKey("roles") && dict["roles"] is System.Collections.IEnumerable)
            {
                foreach (object item in (System.Collections.IEnumerable)dict["roles"])
                {
                    string s = (Convert.ToString(item) ?? "").Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(s) && !rolesList.Contains(s))
                    {
                        rolesList.Add(s);
                    }
                }
            }
            if (rolesList.Count == 0 && !string.IsNullOrWhiteSpace(primaryRole))
            {
                rolesList.Add(primaryRole.Trim().ToLowerInvariant());
            }
            return new AuthUserInfo
            {
                Uid = GetInt(dict, "uid", -1),
                Username = GetStr(dict, "username"),
                Email = GetStr(dict, "email"),
                MaskedEmail = GetStr(dict, "maskedEmail"),
                IsVerified = GetBool(dict, "isVerified"),
                IsOwner = GetBool(dict, "isOwner"),
                Role = primaryRole,
                Roles = rolesList,
                HasTrustedHwid = GetBool(dict, "hasTrustedHwid"),
                TrustedHwidPreview = GetStr(dict, "trustedHwidPreview"),
                InviteUsed = GetStr(dict, "inviteUsed"),
                CreatedAtMs = GetLong(dict, "createdAtMs"),
                LastLoginMs = GetLong(dict, "lastLoginMs"),
                UpdatedAtMs = GetLong(dict, "updatedAtMs"),
            };
        }

        private static async Task<AuthApiResponse> SendServerRequestAsync(
            HttpMethod method,
            string path,
            Dictionary<string, object> body,
            string bearerToken,
            string hwidHash)
        {
            string baseUrl = GetServerUrl();
            try
            {
                HttpClient http;
                lock (_lock) { http = _sharedHttp; }
                var req = new HttpRequestMessage(method, baseUrl + path);
                if (!string.IsNullOrEmpty(bearerToken))
                {
                    req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearerToken);
                }
                if (!string.IsNullOrEmpty(hwidHash))
                {
                    req.Headers.TryAddWithoutValidation("X-Echo-Hwid", hwidHash);
                }
                if (body != null && method != HttpMethod.Get)
                {
                    req.Content = new StringContent(Json.Serialize(body), Encoding.UTF8, "application/json");
                }
                HttpResponseMessage resp = await http.SendAsync(req);
                string raw = await resp.Content.ReadAsStringAsync();
                Dictionary<string, object> data = null;
                try
                {
                    data = Json.Deserialize<Dictionary<string, object>>(raw);
                }
                catch
                {
                }
                if (data == null) data = new Dictionary<string, object>();
                bool ok = resp.IsSuccessStatusCode && GetBool(data, "ok", true);
                return new AuthApiResponse
                {
                    Ok = ok,
                    StatusCode = (int)resp.StatusCode,
                    Error = ok ? "" : (GetStr(data, "error") ?? ("Erro HTTP " + (int)resp.StatusCode)),
                    Data = data
                };
            }
            catch (Exception ex)
            {
                return new AuthApiResponse
                {
                    Ok = false,
                    StatusCode = 0,
                    Error = "Falha ao conectar no servidor Auth (" + baseUrl + "): " + ex.Message,
                    Data = new Dictionary<string, object>()
                };
            }
        }

        public static byte[] Pbkdf2Sha512(byte[] password, byte[] salt, int iterations, int outputBytes)
        {
            using (var hmac = new HMACSHA512(password))
            {
                int hashLen = 64;
                int blocks = (outputBytes + hashLen - 1) / hashLen;
                byte[] output = new byte[outputBytes];
                byte[] saltAndIndex = new byte[salt.Length + 4];
                Buffer.BlockCopy(salt, 0, saltAndIndex, 0, salt.Length);

                int offset = 0;
                for (int block = 1; block <= blocks; block++)
                {
                    saltAndIndex[salt.Length] = (byte)(block >> 24);
                    saltAndIndex[salt.Length + 1] = (byte)(block >> 16);
                    saltAndIndex[salt.Length + 2] = (byte)(block >> 8);
                    saltAndIndex[salt.Length + 3] = (byte)block;

                    byte[] u = hmac.ComputeHash(saltAndIndex);
                    byte[] t = (byte[])u.Clone();

                    for (int iter = 2; iter <= iterations; iter++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int j = 0; j < hashLen; j++)
                        {
                            t[j] ^= u[j];
                        }
                    }

                    int copyLen = Math.Min(hashLen, outputBytes - offset);
                    Buffer.BlockCopy(t, 0, output, offset, copyLen);
                    offset += copyLen;
                    Array.Clear(t, 0, t.Length);
                    Array.Clear(u, 0, u.Length);
                }

                Array.Clear(saltAndIndex, 0, saltAndIndex.Length);
                return output;
            }
        }

        public static bool PromptInteractiveLogin(
            Func<string, string> customPlainReader = null,
            Func<string, string> customMaskedReader = null)
        {
            Func<string, string> readPlain = customPlainReader ?? new Func<string, string>(CmdSetup.ReadPlainInput);
            Func<string, string> readMasked = customMaskedReader ?? new Func<string, string>(CmdSetup.ReadMaskedInput);

            while (true)
            {
                ConsoleUi.SetPromptPrefixLine(null);
                ConsoleUi.PrintAuthGateBox();
                AuthServerStatus srv = GetServerStatusAsync().GetAwaiter().GetResult();
                if (!Console.IsOutputRedirected)
                {
                    Console.WriteLine("   Servidor Auth: " + srv.ServerUrl + (srv.Reachable ? " [Online]" : " [Offline]"));
                    if (srv.Reachable && !srv.HasOwner)
                    {
                        Console.WriteLine("   [!] Nenhum Dono (UID 0) configurado ainda. Escolha [0] para criar o UID 0.");
                    }
                    if (IsDevBuildActive)
                    {
                        Console.WriteLine("   [DEV BUILD] Acesso exclusivo do Dono (UID #0).");
                        Console.WriteLine("   [1] Login Dono (UID #0)   [3] Trocar URL Servidor   [S] Sair");
                    }
                    else
                    {
                        Console.WriteLine("   [1] Login   [2] Registrar (Invite + E-mail)   [3] Trocar URL Servidor   [S] Sair");
                    }
                    Console.WriteLine();
                }

                string choice = (readPlain("Opcao: ") ?? "").Trim().ToLowerInvariant();
                if (choice == "s" || choice == "q" || choice == "sair" || choice == "exit")
                {
                    return false;
                }

                if (choice == "3")
                {
                    string nextUrl = readPlain("Nova URL do Servidor Auth (ex: https://... ou http://127.0.0.1:47890): ");
                    string saved = SetServerUrl(nextUrl);
                    Console.WriteLine("   [OK] Servidor definido para: " + saved);
                    if (!Console.IsInputRedirected) System.Threading.Thread.Sleep(800);
                    continue;
                }

                if (choice == "0" && srv.Reachable && !srv.HasOwner)
                {
                    string u = readPlain("Nome do Dono (UID 0): ");
                    string em = readPlain("E-mail do Dono: ");
                    string pw = readMasked("Senha: ");
                    AuthResult bootRes = BootstrapOwnerAsync(u, em, pw, true).GetAwaiter().GetResult();
                    if (bootRes.Ok && bootRes.Authenticated)
                    {
                        Console.WriteLine("   [OK] Conta Dono UID #0 criada e autenticada!");
                        return true;
                    }
                    Console.WriteLine("   [!] " + (bootRes.Error ?? "Falha ao criar Dono."));
                    if (!Console.IsInputRedirected) System.Threading.Thread.Sleep(1500);
                    continue;
                }

                if (choice == "2")
                {
                    if (IsDevBuildActive)
                    {
                        Console.WriteLine("   [!] Build DEV nao aceita registro de terceiros. Use a build Normal.");
                        if (!Console.IsInputRedirected) System.Threading.Thread.Sleep(1400);
                        continue;
                    }
                    Console.WriteLine("   Caso queira invite, mande mensagem no Discord para: " + OwnerDiscordContact);
                    string u = readPlain("Nome de usuario: ");
                    string em = readPlain("E-mail: ");
                    string pw = readMasked("Senha: ");
                    string inv = readPlain("Codigo Invite (48 hex): ");
                    bool rem = AskYesNo(readPlain, "Lembre de mim neste PC (vinculado ao HWID)? [S/n]: ", true);

                    AuthResult regRes = RegisterAsync(u, em, pw, inv, rem).GetAwaiter().GetResult();
                    if (!regRes.Ok)
                    {
                        Console.WriteLine("   [!] " + (regRes.Error ?? "Falha no registro."));
                        if (!Console.IsInputRedirected) System.Threading.Thread.Sleep(1500);
                        continue;
                    }
                    if (regRes.Authenticated)
                    {
                        Console.ForegroundColor = ConsoleColor.Green;
                        Console.WriteLine("   [OK] " + (!string.IsNullOrWhiteSpace(regRes.WelcomeMessage)
                            ? regRes.WelcomeMessage
                            : ("Boas-vindas ao EchoStatus! Caso queira saber alguma coisa, pergunte para o dono no Discord: " + OwnerDiscordContact)));
                        Console.ResetColor();
                        return true;
                    }
                    if (regRes.VerificationRequired)
                    {
                        if (Prompt6DigitCodeConsole(readPlain, regRes, rem)) return true;
                        continue;
                    }
                }
                else
                {
                    string login = readPlain("Nome ou E-mail: ");
                    ConsoleUi.SetPromptPrefixLine(" > Login: " + (login ?? "").Trim());
                    string pass = readMasked("Senha: ");
                    ConsoleUi.SetPromptPrefixLine(null);
                    bool rem = AskYesNo(readPlain, "Lembre de mim neste PC? [S/n]: ", true);

                    AuthResult loginRes = LoginAsync(login, pass, rem).GetAwaiter().GetResult();
                    if (loginRes.Ok && loginRes.Authenticated)
                    {
                        Console.ForegroundColor = ConsoleColor.Green;
                        Console.WriteLine("   [OK] Bem-vindo! UID #" + (loginRes.User != null ? loginRes.User.Uid : 0));
                        Console.ResetColor();
                        return true;
                    }
                    if (loginRes.VerificationRequired)
                    {
                        Console.WriteLine("   [!] Novo PC/HWID ou conta pendente: enviamos um codigo de 6 digitos para " + (loginRes.MaskedEmail ?? "seu e-mail") + ".");
                        if (Prompt6DigitCodeConsole(readPlain, loginRes, rem)) return true;
                        continue;
                    }

                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("   [!] " + (loginRes.Error ?? "Usuario ou senha incorretos."));
                    Console.ResetColor();
                    if (!Console.IsInputRedirected) System.Threading.Thread.Sleep(1300);
                }

                if (Console.IsInputRedirected && customPlainReader == null)
                {
                    return false;
                }
            }
        }

        private static bool Prompt6DigitCodeConsole(Func<string, string> readPlain, AuthResult pending, bool rememberMe)
        {
            Console.WriteLine("   Digite os 6 digitos enviados para " + (pending.MaskedEmail ?? "seu e-mail") + " (ou R para reenviar, C para cancelar):");
            while (true)
            {
                string input = (readPlain("Codigo (6 digitos): ") ?? "").Trim();
                if (string.Equals(input, "c", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                if (string.Equals(input, "r", StringComparison.OrdinalIgnoreCase))
                {
                    AuthResult resend = ResendVerificationCodeAsync(pending.ChallengeId).GetAwaiter().GetResult();
                    Console.WriteLine(resend.Ok ? "   [OK] Novo codigo enviado!" : "   [!] " + (resend.Error ?? "Erro ao reenviar."));
                    continue;
                }
                AuthResult verify = VerifyEmailCodeAsync(pending.ChallengeId, input, rememberMe).GetAwaiter().GetResult();
                if (verify.Ok && verify.Authenticated)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine("   [OK] E-mail verificado! Acesso liberado (UID #" + (verify.User != null ? verify.User.Uid : -1) + ").");
                    Console.ResetColor();
                    return true;
                }
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("   [!] " + (verify.Error ?? "Codigo incorreto."));
                Console.ResetColor();
                if (verify.AttemptsExhausted) return false;
            }
        }

        private static bool AskYesNo(Func<string, string> readPlain, string prompt, bool defaultYes)
        {
            string ans = (readPlain(prompt) ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(ans)) return defaultYes;
            return ans == "s" || ans == "sim" || ans == "y" || ans == "yes";
        }

        public static void MarkBackgroundTrusted()
        {
            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                string hwid = HardwareId.ComputeFingerprint();
                string marker = "AUTHv2::" + Environment.UserName + "::" + hwid;
                byte[] plain = Encoding.UTF8.GetBytes(marker);
                byte[] cipher = ProtectedData.Protect(plain, TrustEntropy, DataProtectionScope.CurrentUser);
                Array.Clear(plain, 0, plain.Length);
                File.WriteAllText(AuthTrustFile, Convert.ToBase64String(cipher), Encoding.UTF8);
                TokenVault.HardenFileAcl(AuthTrustFile);
            }
            catch
            {
            }
        }

        public static bool IsBackgroundTrustedForCurrentUser()
        {
            try
            {
                if (!File.Exists(AuthTrustFile)) return false;
                string b64 = File.ReadAllText(AuthTrustFile, Encoding.UTF8).Trim();
                if (string.IsNullOrEmpty(b64)) return false;

                byte[] cipher = Convert.FromBase64String(b64);
                byte[] plain = ProtectedData.Unprotect(cipher, TrustEntropy, DataProtectionScope.CurrentUser);
                string decoded = Encoding.UTF8.GetString(plain);
                Array.Clear(plain, 0, plain.Length);

                string expected = "AUTHv2::" + Environment.UserName + "::" + HardwareId.ComputeFingerprint();
                return string.Equals(decoded, expected, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static void IssueOneTimeHandoffToken()
        {
            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                long expTicks = DateTime.UtcNow.AddSeconds(25).Ticks;
                byte[] nonce = new byte[24];
                using (var rng = new RNGCryptoServiceProvider())
                {
                    rng.GetBytes(nonce);
                }
                string uidText = (_currentUser != null ? _currentUser.Uid : -1).ToString();
                string uname = _currentUser != null ? (_currentUser.Username ?? "") : "";
                bool isOwn = _currentUser != null && _currentUser.IsOwner;
                string urole = _currentUser != null ? (_currentUser.Role ?? (isOwn ? "dono" : "member")) : "member";
                string payload = expTicks.ToString() + ":" + uidText + ":" + (isOwn ? "1" : "0") + ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(uname)) + ":" + Convert.ToBase64String(nonce) + ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(urole));
                byte[] plain = Encoding.UTF8.GetBytes(payload);
                byte[] cipher = ProtectedData.Protect(plain, TrustEntropy, DataProtectionScope.CurrentUser);
                Array.Clear(plain, 0, plain.Length);
                File.WriteAllText(HandoffKeyFile, Convert.ToBase64String(cipher), Encoding.UTF8);
                TokenVault.HardenFileAcl(HandoffKeyFile);
            }
            catch
            {
            }
        }

        public static bool ConsumeValidHandoffToken()
        {
            lock (_lock)
            {
                if (_handoffAuthorizedInProcess) return true;
            }

            try
            {
                if (!File.Exists(HandoffKeyFile)) return false;
                string b64 = File.ReadAllText(HandoffKeyFile, Encoding.UTF8).Trim();
                TokenVault.SecureDeleteFile(HandoffKeyFile);
                if (string.IsNullOrEmpty(b64)) return false;

                byte[] cipher = Convert.FromBase64String(b64);
                byte[] plain = ProtectedData.Unprotect(cipher, TrustEntropy, DataProtectionScope.CurrentUser);
                string payload = Encoding.UTF8.GetString(plain);
                Array.Clear(plain, 0, plain.Length);

                string[] parts = payload.Split(':');
                if (parts.Length < 2) return false;
                long expTicks;
                if (!long.TryParse(parts[0], out expTicks)) return false;
                if (DateTime.UtcNow.Ticks > expTicks) return false;

                int uid = 0;
                bool isOwner = false;
                string uname = "";
                string urole = "member";
                if (parts.Length >= 5)
                {
                    int.TryParse(parts[1], out uid);
                    isOwner = parts[2] == "1";
                    try { uname = Encoding.UTF8.GetString(Convert.FromBase64String(parts[3])); } catch { }
                    urole = isOwner ? "dono" : "member";
                    if (parts.Length >= 6)
                    {
                        try { string decRole = Encoding.UTF8.GetString(Convert.FromBase64String(parts[5])); if (!string.IsNullOrWhiteSpace(decRole)) urole = decRole; } catch { }
                    }
                }
                if (IsDevBuildActive && (uid != 0 || !isOwner))
                {
                    return false;
                }

                lock (_lock)
                {
                    _handoffAuthorizedInProcess = true;
                    _authenticated = true;
                    if (_currentUser == null)
                    {
                        _currentUser = new AuthUserInfo
                        {
                            Uid = uid,
                            Username = uname,
                            IsOwner = isOwner,
                            Role = urole,
                            IsVerified = true,
                        };
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsBackgroundAuthorized(bool fromHandoff)
        {
            if (ConsumeValidHandoffToken()) return true;
            if (HasRememberedSession())
            {
                AuthResult res = TryAutoLoginAsync().GetAwaiter().GetResult();
                if (res.Ok && res.Authenticated) return true;
            }
            return false;
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return null;
            return Convert.ToString(dict[key]);
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool fallback = false)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            try { return Convert.ToBoolean(dict[key]); } catch { return fallback; }
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback = 0)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            try { return Convert.ToInt32(dict[key]); } catch { return fallback; }
        }

        private static long GetLong(Dictionary<string, object> dict, string key, long fallback = 0)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            try { return Convert.ToInt64(dict[key]); } catch { return fallback; }
        }
    }
}
