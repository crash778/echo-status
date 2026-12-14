using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class GuiLyricItem
    {
        public long timeMs { get; set; }
        public string text { get; set; }
    }

    public sealed class GuiRuntimeExtras
    {
        public string CurrentTrackId { get; set; }
        public string LyricsProviderLabel { get; set; }
        public bool HasCustomLyrics { get; set; }
        public bool LyricsNotFound { get; set; }
        public bool BlockedByExistingStatus { get; set; }
        public string ExistingStatusPreview { get; set; }
        public string FormattedStatus { get; set; }
        public int CurrentLyricIndex { get; set; }
        public List<GuiLyricItem> Lyrics { get; set; }
    }

    public sealed class GuiBridgeCallbacks
    {
        public Func<GuiRuntimeExtras> GetExtras { get; set; }
        public Func<Task<bool>> TogglePauseAsync { get; set; }
        public Func<Task<bool>> ForceClearStatusAsync { get; set; }
        public Action ResyncPlayback { get; set; }
        public Func<string, Task<bool>> SelectAccountAsync { get; set; }
        public Func<string, string, long, Task<List<LyricSearchCandidate>>> SearchLyricsAsync { get; set; }
        public Action<string> OnInvalidateLyrics { get; set; }
        public Func<bool, ChatRoomSnapshot> GetChatSnapshot { get; set; }
        public Func<string, Task<ChatMessage>> SendChatMessageAsync { get; set; }
        public Func<string, Task<ChatCommandResult>> ExecuteChatCommandAsync { get; set; }
        public Action ClearChatLocal { get; set; }
        public Action<Dictionary<string, object>> UpdateChatConfig { get; set; }
        public Action MarkChatRead { get; set; }
        public Func<string, string, string, string, Task> ModerationActionAsync { get; set; }
        public Func<bool, string, Task> SendChatPresenceAsync { get; set; }
        public Func<bool, bool, Task> UpdateVoicePresenceAsync { get; set; }
        public Func<string, int, Task<ChatMessage>> SendChatVoiceAsync { get; set; }
        public Func<string, string, string, Task<ChatMessage>> SendChatSfxAsync { get; set; }
        public Func<string, string, string, Task> SendRtcSignalAsync { get; set; }
        public Func<List<ChatRtcSignal>> DrainRtcSignals { get; set; }
        public Action OnConfigChanged { get; set; }
        public Action OnAuthSucceeded { get; set; }
        public Action OnOpenCmd { get; set; }
        public Action OnShutdownRequested { get; set; }
        public Func<Task> OnShutdownRequestedAsync { get; set; }
        public string DiscordApiMeUrlOverride { get; set; }
        public DiscordCloner ClonerOverride { get; set; }
        public DiscordPackageAnalyzer PackageAnalyzerOverride { get; set; }
        public CallMonitor CallMonitorOverride { get; set; }
        public Func<string, Task<bool>> MediaControlOverride { get; set; }
        public AudioAiEngine AudioAi { get; set; }
    }

    /// <summary>
    /// Servidor loopback HTTP/JSON sobre TcpListener com Bearer token por execucao,
    /// conectando a interface Desktop React/Electron diretamente ao motor C# do EchoStatus.
    /// </summary>
    public sealed class GuiBridgeServer : IDisposable
    {
        private const int MaxHeaderBytes = 65536;
        private const int MaxBodyBytes = 4194304;

        private readonly HttpClient _http;
        private readonly GuiBridgeCallbacks _callbacks;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        private readonly string _authToken;
        private TcpListener _listener;
        private volatile bool _running;
        private readonly object _cpuLock = new object();
        private long _lastCpuTicks = 0;
        private double _lastCpuTotalMs = 0;
        private long _cachedLogLen = -1;
        private long _cachedLogMtimeTicks = 0;
        private int _cachedLogLines = 0;
        private DiscordCloner _cloner;
        private DiscordPackageAnalyzer _pkgAnalyzer;
        private CallMonitor _callMonitor;
        private static readonly DateTime _procStartUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime();

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private DiscordCloner Cloner
        {
            get { return _callbacks.ClonerOverride ?? (_cloner ?? (_cloner = new DiscordCloner(_http))); }
        }

        private DiscordPackageAnalyzer PkgAnalyzer
        {
            get { return _callbacks.PackageAnalyzerOverride ?? (_pkgAnalyzer ?? (_pkgAnalyzer = new DiscordPackageAnalyzer(_http))); }
        }

        private CallMonitor Monitor
        {
            get { return _callbacks.CallMonitorOverride ?? (_callMonitor ?? (_callMonitor = new CallMonitor())); }
        }

        public int Port { get; private set; }
        public string AuthToken { get { return _authToken; } }

        public GuiBridgeServer(HttpClient http, GuiBridgeCallbacks callbacks = null, string authTokenOverride = null)
        {
            _http = http ?? new HttpClient();
            _callbacks = callbacks ?? new GuiBridgeCallbacks();
            _authToken = string.IsNullOrEmpty(authTokenOverride) ? GenerateRandomToken() : authTokenOverride;
        }

        private static string GenerateRandomToken()
        {
            byte[] buf = new byte[32];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            return Convert.ToBase64String(buf).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        public void Start(int port = 0)
        {
            if (_running) return;
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _running = true;
            Task.Run(new Func<Task>(AcceptLoopAsync));
        }

        public void Stop()
        {
            _running = false;
            try
            {
                if (_listener != null) _listener.Stop();
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            Stop();
            if (_cloner != null) { try { _cloner.Dispose(); } catch { } }
            if (_pkgAnalyzer != null) { try { _pkgAnalyzer.Dispose(); } catch { } }
            if (_callMonitor != null) { try { _callMonitor.Dispose(); } catch { } }
        }

        private async Task AcceptLoopAsync()
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    client = await _listener.AcceptTcpClientAsync();
                }
                catch
                {
                    if (!_running) break;
                    continue;
                }

                if (client != null)
                {
                    TcpClient captured = client;
                    Task ignored = Task.Run(delegate { return HandleClientAsync(captured); });
                }
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            {
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 10000;
                NetworkStream stream = client.GetStream();

                string errorMsg = null;
                try
                {
                    HttpRequestParsed req = await ReadHttpRequestAsync(stream);
                    if (req == null) return;

                    if (string.Equals(req.Method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
                    {
                        await WriteEmptyResponseAsync(stream, 204, "No Content");
                        return;
                    }

                    if (!IsLoopbackHostAndOriginSafe(req.Headers))
                    {
                        await WriteJsonAsync(stream, 403, "Forbidden", new Dictionary<string, object>
                        {
                            { "ok", false },
                            { "error", "Origem ou Host nao autorizado para bridge local." }
                        });
                        return;
                    }

                    if (string.Equals(req.Path, "/health", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(req.Method, "GET", StringComparison.OrdinalIgnoreCase))
                    {
                        await WriteJsonAsync(stream, 200, "OK", new Dictionary<string, object>
                        {
                            { "ok", true },
                            { "app", "EchoStatus" },
                            { "version", "2.1.0" }
                        });
                        return;
                    }

                    if (!IsBearerAuthorized(req.Headers))
                    {
                        await WriteJsonAsync(stream, 401, "Unauthorized", new Dictionary<string, object>
                        {
                            { "ok", false },
                            { "error", "Bridge token invalido ou ausente." }
                        });
                        return;
                    }

                    HttpResponsePayload res = await DispatchAsync(req);
                    await WriteJsonAsync(stream, res.StatusCode, res.ReasonPhrase, res.Body);
                }
                catch (Exception ex)
                {
                    ErrorLogger.LogError("GuiBridgeServer", "Erro na requisicao IPC", ex);
                    errorMsg = SecretSanitizer.Redact(ex.Message);
                }

                if (errorMsg != null)
                {
                    try
                    {
                        await WriteJsonAsync(stream, 500, "Internal Server Error", new Dictionary<string, object>
                        {
                            { "ok", false },
                            { "error", errorMsg }
                        });
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static bool IsLoopbackHostAndOriginSafe(Dictionary<string, string> headers)
        {
            if (headers == null) return true;
            string host;
            if (headers.TryGetValue("host", out host) && !string.IsNullOrWhiteSpace(host))
            {
                string h = host.Trim().ToLowerInvariant();
                bool okHost = h == "127.0.0.1"
                    || h == "localhost"
                    || h.StartsWith("127.0.0.1:", StringComparison.Ordinal)
                    || h.StartsWith("localhost:", StringComparison.Ordinal)
                    || h == "[::1]"
                    || h.StartsWith("[::1]:", StringComparison.Ordinal);
                if (!okHost) return false;
            }

            string origin;
            if (headers.TryGetValue("origin", out origin) && !string.IsNullOrWhiteSpace(origin))
            {
                string o = origin.Trim().ToLowerInvariant();
                if (o == "null") return true;
                bool okOrigin = o.StartsWith("file://", StringComparison.Ordinal)
                    || o.StartsWith("app://", StringComparison.Ordinal)
                    || o == "http://127.0.0.1"
                    || o == "http://localhost"
                    || o.StartsWith("http://127.0.0.1:", StringComparison.Ordinal)
                    || o.StartsWith("http://localhost:", StringComparison.Ordinal);
                if (!okOrigin) return false;
            }

            return true;
        }

        private bool IsBearerAuthorized(Dictionary<string, string> headers)
        {
            string auth;
            if (!headers.TryGetValue("authorization", out auth) || string.IsNullOrEmpty(auth))
            {
                return false;
            }
            const string prefix = "Bearer ";
            if (!auth.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string provided = auth.Substring(prefix.Length).Trim();
            byte[] a = Encoding.UTF8.GetBytes(provided);
            byte[] b = Encoding.UTF8.GetBytes(_authToken);
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private async Task<HttpResponsePayload> DispatchAsync(HttpRequestParsed req)
        {
            string method = req.Method.ToUpperInvariant();
            string path = req.Path;

            if (path == "/api/auth/status" && method == "GET")
            {
                if (!AuthGate.IsAuthenticated && !AuthGate.WasManuallyLocked && AuthGate.HasRememberedSession())
                {
                    AuthResult autoRes = await AuthGate.EnsureAutoLoginAttemptedAsync();
                    if (autoRes != null && autoRes.Authenticated)
                    {
                        FireOnAuthSucceeded();
                    }
                }
                AuthServerStatus srv = await AuthGate.GetServerStatusAsync();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "authenticated", AuthGate.IsAuthenticated },
                    { "isDevBuild", AuthGate.IsDevBuildActive },
                    { "trustExists", AuthGate.HasRememberedSession() },
                    { "rememberExists", AuthGate.HasRememberedSession() },
                    { "hwidPreview", ShortHwid(HardwareId.ComputeFingerprint()) },
                    { "ownerDiscord", AuthGate.OwnerDiscordContact },
                    { "currentUser", SerializeAuthUser(AuthGate.CurrentUser) },
                    { "serverStatus", SerializeServerStatus(srv) }
                });
            }

            if (path == "/api/auth/server-url" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string nextUrl = GetStr(body, "serverUrl");
                string saved = AuthGate.SetServerUrl(nextUrl);
                AuthServerStatus srv = await AuthGate.GetServerStatusAsync();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "serverUrl", saved },
                    { "serverStatus", SerializeServerStatus(srv) }
                });
            }

            if (path == "/api/auth/bootstrap-owner" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string user = GetStr(body, "username");
                string email = GetStr(body, "email");
                string pass = GetStr(body, "password");
                bool rem = GetBool(body, "rememberMe", true);
                AuthResult res = await AuthGate.BootstrapOwnerAsync(user, email, pass, rem);
                if (!res.Ok || !res.Authenticated)
                {
                    return Status(400, "Bad Request", BuildAuthErrorPayload(res, "Falha ao criar conta do Dono (UID 0)."));
                }
                FireOnAuthSucceeded();
                return Ok(BuildAuthSuccessPayload(res));
            }

            if (path == "/api/auth/register" && method == "POST")
            {
                if (AuthGate.IsDevBuildActive)
                {
                    return Status(403, "Forbidden", new Dictionary<string, object>
                    {
                        { "ok", false },
                        { "authenticated", false },
                        { "error", "Build DEV exclusiva do Dono (UID #0). Registro desabilitado aqui." }
                    });
                }
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string user = GetStr(body, "username");
                string email = GetStr(body, "email");
                string pass = GetStr(body, "password");
                string inviteCode = GetStr(body, "inviteCode");
                bool rem = GetBool(body, "rememberMe", false);
                AuthResult res = await AuthGate.RegisterAsync(user, email, pass, inviteCode, rem);
                if (!res.Ok)
                {
                    return Status(400, "Bad Request", BuildAuthErrorPayload(res, "Falha ao iniciar registro."));
                }
                return Ok(BuildAuthSuccessPayload(res));
            }

            if (path == "/api/auth/verify-code" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string challengeId = GetStr(body, "challengeId");
                string code = GetStr(body, "code");
                bool rem = GetBool(body, "rememberMe", false);
                AuthResult res = await AuthGate.VerifyEmailCodeAsync(challengeId, code, rem);
                if (!res.Ok || !res.Authenticated)
                {
                    return Status(401, "Unauthorized", BuildAuthErrorPayload(res, "Codigo de verificacao invalido."));
                }
                FireOnAuthSucceeded();
                return Ok(BuildAuthSuccessPayload(res));
            }

            if (path == "/api/auth/resend-code" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string challengeId = GetStr(body, "challengeId");
                AuthResult res = await AuthGate.ResendVerificationCodeAsync(challengeId);
                if (!res.Ok)
                {
                    int codeStatus = res.RetryAfterSeconds > 0 ? 429 : 400;
                    return Status(codeStatus, res.RetryAfterSeconds > 0 ? "Too Many Requests" : "Bad Request", BuildAuthErrorPayload(res, "Falha ao reenviar codigo."));
                }
                return Ok(BuildAuthSuccessPayload(res));
            }

            if (path == "/api/auth/login" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string login = GetStr(body, "login");
                if (string.IsNullOrEmpty(login)) login = GetStr(body, "username");
                string pass = GetStr(body, "password");
                bool rem = GetBool(body, "rememberMe", false);
                AuthResult authRes = await AuthGate.LoginAsync(login, pass, rem);
                if (!authRes.Ok)
                {
                    return Status(401, "Unauthorized", BuildAuthErrorPayload(authRes, "Nome ou senha incorretos."));
                }
                if (authRes.VerificationRequired && !authRes.Authenticated)
                {
                    return Ok(BuildAuthSuccessPayload(authRes));
                }
                if (!authRes.Authenticated)
                {
                    return Status(401, "Unauthorized", BuildAuthErrorPayload(authRes, "Falha na autenticacao."));
                }

                FireOnAuthSucceeded();
                return Ok(BuildAuthSuccessPayload(authRes));
            }

            if (path == "/api/auth/lock" && method == "POST")
            {
                AuthGate.LockSession();
                return Ok(new Dictionary<string, object> { { "ok", true }, { "authenticated", false } });
            }

            if (path == "/api/auth/logout" && method == "POST")
            {
                await AuthGate.LogoutAsync(true);
                return Ok(new Dictionary<string, object> { { "ok", true }, { "authenticated", false } });
            }

            // Encerramento limpo vindo do processo Electron (Bearer valido) sempre deve executar mesmo se a tela estiver bloqueada
            if (path == "/api/app/shutdown" && method == "POST")
            {
                bool completed = false;
                if (_callbacks.OnShutdownRequestedAsync != null)
                {
                    try
                    {
                        Task shutdownTask = _callbacks.OnShutdownRequestedAsync();
                        if (shutdownTask != null)
                        {
                            Task winner = await Task.WhenAny(shutdownTask, Task.Delay(5000));
                            completed = object.ReferenceEquals(winner, shutdownTask);
                        }
                    }
                    catch
                    {
                    }
                }
                else if (_callbacks.OnShutdownRequested != null)
                {
                    try { _callbacks.OnShutdownRequested(); } catch { }
                    completed = true;
                }
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "statusCleared", completed }
                });
            }

            if (!AuthGate.IsAuthenticated)
            {
                return Status(401, "Unauthorized", new Dictionary<string, object>
                {
                    { "ok", false },
                    { "error", "Autenticacao obrigatoria." }
                });
            }

            if (AuthGate.IsDevBuildActive && !AuthGate.IsCurrentUserOwner())
            {
                return Status(403, "Forbidden", new Dictionary<string, object>
                {
                    { "ok", false },
                    { "error", "Build DEV exclusiva do Dono (UID #0). Acesso negado." }
                });
            }

            if (path == "/api/state" && method == "GET")
            {
                return Ok(BuildFullStatePayload());
            }

            if (path == "/api/metrics" && method == "GET")
            {
                return Ok(BuildMetricsPayload());
            }

            if (path == "/api/playback/toggle-pause" && method == "POST")
            {
                if (_callbacks.TogglePauseAsync != null)
                {
                    await _callbacks.TogglePauseAsync();
                }
                DashboardState snap = ConsoleUi.GetDashboardSnapshot();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "paused", snap.IsPaused }
                });
            }

            if (path == "/api/playback/clear-status" && method == "POST")
            {
                bool cleared = true;
                if (_callbacks.ForceClearStatusAsync != null)
                {
                    cleared = await _callbacks.ForceClearStatusAsync();
                }
                return Ok(new Dictionary<string, object> { { "ok", cleared } });
            }

            if (path == "/api/playback/resync" && method == "POST")
            {
                if (_callbacks.ResyncPlayback != null)
                {
                    _callbacks.ResyncPlayback();
                }
                return Ok(new Dictionary<string, object> { { "ok", true } });
            }

            if (path == "/api/lyrics/search" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                DashboardState snap = ConsoleUi.GetDashboardSnapshot();
                string title = GetStr(body, "trackName", snap.TrackName ?? "").Trim();
                string artist = GetStr(body, "artistName", snap.ArtistName ?? "").Trim();
                long durMs = body.ContainsKey("durationMs") ? GetInt(body, "durationMs", (int)snap.DurationMs) : snap.DurationMs;

                if (string.IsNullOrWhiteSpace(title))
                {
                    return BadRequest("Informe o nome da musica para buscar.");
                }

                List<LyricSearchCandidate> found = _callbacks.SearchLyricsAsync != null
                    ? await _callbacks.SearchLyricsAsync(title, artist, durMs)
                    : await (new LyricsClient(_http)).SearchCandidatesAsync(title, artist, durMs);

                var candidatesPayload = new List<Dictionary<string, object>>();
                if (found != null)
                {
                    foreach (var c in found)
                    {
                        candidatesPayload.Add(new Dictionary<string, object>
                        {
                            { "id", c.Id ?? "" },
                            { "title", c.Title ?? "" },
                            { "artist", c.Artist ?? "" },
                            { "album", c.Album ?? "" },
                            { "durationMs", c.DurationMs },
                            { "source", c.Source ?? "" },
                            { "isSynced", c.IsSynced },
                            { "syncedLyrics", c.SyncedLyrics ?? "" },
                            { "plainLyrics", c.PlainLyrics ?? "" },
                            { "preview", c.Preview ?? "" },
                            { "externalUrl", c.ExternalUrl ?? "" }
                        });
                    }
                }
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "candidates", candidatesPayload }
                });
            }

            if (path == "/api/lyrics/custom" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                DashboardState snap = ConsoleUi.GetDashboardSnapshot();
                GuiRuntimeExtras extras = _callbacks.GetExtras != null ? _callbacks.GetExtras() : null;
                string trackId = GetStr(body, "trackId", extras != null ? (extras.CurrentTrackId ?? "") : "").Trim();
                if (string.IsNullOrEmpty(trackId) && !string.IsNullOrWhiteSpace(snap.TrackName))
                {
                    trackId = SmtcReader.MakeTrackId(snap.TrackName, snap.ArtistName ?? "");
                }

                if (string.IsNullOrEmpty(trackId))
                {
                    return BadRequest("Nenhuma faixa selecionada ou tocando no momento.");
                }

                bool remove = GetBool(body, "remove", false);
                if (remove)
                {
                    CustomLyricsStore.Remove(trackId);
                    if (_callbacks.OnInvalidateLyrics != null) _callbacks.OnInvalidateLyrics(trackId);
                    if (_callbacks.ResyncPlayback != null) _callbacks.ResyncPlayback();
                    return Ok(new Dictionary<string, object> { { "ok", true }, { "removed", true } });
                }

                string trackName = GetStr(body, "trackName", snap.TrackName ?? "");
                string artistName = GetStr(body, "artistName", snap.ArtistName ?? "");
                string source = GetStr(body, "source", "Personalizada");
                string syncedRaw = GetStr(body, "syncedLyrics", "");
                string plainRaw = GetStr(body, "plainLyrics", "");
                string rawText = !string.IsNullOrWhiteSpace(syncedRaw)
                    ? syncedRaw
                    : (!string.IsNullOrWhiteSpace(plainRaw) ? plainRaw : GetStr(body, "rawText", ""));

                if (string.IsNullOrWhiteSpace(rawText))
                {
                    return BadRequest("Cole ou escolha uma letra antes de salvar.");
                }

                bool isSynced;
                int lineCount;
                if (!CustomLyricsStore.SaveFromRawText(trackId, trackName, artistName, snap.DurationMs, source, rawText, out isSynced, out lineCount))
                {
                    return BadRequest("Nao foi possivel extrair versos validos do texto informado.");
                }

                ConsoleUi.UpdateState(delegate(DashboardState s) { s.LyricsNotFound = false; });
                if (_callbacks.OnInvalidateLyrics != null) _callbacks.OnInvalidateLyrics(trackId);
                if (_callbacks.ResyncPlayback != null) _callbacks.ResyncPlayback();

                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "trackId", trackId },
                    { "isSynced", isSynced },
                    { "lineCount", lineCount }
                });
            }

            if (path == "/api/accounts" && method == "GET")
            {
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "activeAccount", TokenVault.GetActiveAccountName() ?? "" },
                    { "accounts", BuildAccountListPayload() }
                });
            }

            if (path == "/api/accounts/select" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string name = GetStr(body, "name");
                if (string.IsNullOrWhiteSpace(name))
                {
                    return BadRequest("Nome da conta e obrigatorio.");
                }
                if (!TokenVault.AccountExists(name))
                {
                    return Status(404, "Not Found", new Dictionary<string, object>
                    {
                        { "ok", false },
                        { "error", "Conta nao encontrada no cofre." }
                    });
                }

                bool selected = false;
                if (_callbacks.SelectAccountAsync != null)
                {
                    selected = await _callbacks.SelectAccountAsync(name.Trim());
                }
                else
                {
                    selected = TokenVault.LoginAccount(name.Trim()) != null;
                }

                DashboardState snap = ConsoleUi.GetDashboardSnapshot();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", selected },
                    { "activeAccount", TokenVault.GetActiveAccountName() ?? "" },
                    { "discordConnected", snap.DiscordConnected },
                    { "discordState", snap.DiscordState ?? "" }
                });
            }

            if (path == "/api/accounts/register" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string name = GetStr(body, "name").Trim();
                string token = GetStr(body, "token").Trim().Trim('"');
                bool autoSelect = !body.ContainsKey("autoSelect") || GetBool(body, "autoSelect", true);

                if (!IsValidAccountName(name))
                {
                    return BadRequest("Nome invalido. Use apenas letras, numeros, espaco ou _ . - (1 a 40 caracteres).");
                }
                if (TokenVault.AccountExists(name))
                {
                    return BadRequest(string.Format("Ja existe uma conta com o nome \"{0}\".", name));
                }

                DiscordTokenValidationResult validation = await DiscordStatusClient.ValidateTokenAsync(
                    _http,
                    token,
                    _callbacks.DiscordApiMeUrlOverride);
                if (!validation.Ok)
                {
                    return BadRequest(validation.Error ?? "Token invalido ou recusado pelo Discord.");
                }

                string verifiedUser = validation.Username ?? "";
                TokenVault.SaveAccount(name, token, verifiedUser);
                ProfileStore.UpdateDiscordMetadata(name, validation);

                if (autoSelect && _callbacks.SelectAccountAsync != null)
                {
                    await _callbacks.SelectAccountAsync(name);
                }

                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "activeAccount", TokenVault.GetActiveAccountName() ?? "" },
                    { "account", ProfileStore.BuildEffectivePayload(new AccountSummary { Name = name, Username = verifiedUser, UpdatedAt = DateTime.UtcNow.ToString("o") }) },
                    { "accounts", BuildAccountListPayload() }
                });
            }

            if (path == "/api/accounts/profile" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string accountName = GetStr(body, "accountName").Trim();
                if (string.IsNullOrEmpty(accountName))
                {
                    accountName = TokenVault.GetActiveAccountName() ?? "";
                }
                if (string.IsNullOrEmpty(accountName) || !TokenVault.AccountExists(accountName))
                {
                    return BadRequest("Selecione ou informe uma conta valida para personalizar o perfil.");
                }

                bool resetCustom = GetBool(body, "resetCustom", false);
                ProfileStore.UpdateCustom(
                    accountName,
                    body.ContainsKey("profileMode"), GetStr(body, "profileMode"),
                    body.ContainsKey("customDisplayName"), GetStr(body, "customDisplayName"),
                    body.ContainsKey("customHandle"), GetStr(body, "customHandle"),
                    body.ContainsKey("customAvatarDataUrl"), GetStr(body, "customAvatarDataUrl"),
                    body.ContainsKey("customBannerDataUrl"), GetStr(body, "customBannerDataUrl"),
                    body.ContainsKey("customBannerColor"), GetStr(body, "customBannerColor"),
                    body.ContainsKey("customBio"), GetStr(body, "customBio"),
                    resetCustom);

                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "accounts", BuildAccountListPayload() }
                });
            }

            if (path == "/api/accounts/profile/refresh" && method == "POST")
            {
                string token = TokenVault.GetLoadedToken();
                string active = TokenVault.GetActiveAccountName();
                if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(active))
                {
                    return BadRequest("Nenhuma conta ativa carregada para sincronizar.");
                }

                DiscordTokenValidationResult fresh = await DiscordStatusClient.ValidateTokenAsync(
                    _http,
                    token,
                    _callbacks.DiscordApiMeUrlOverride);
                if (!fresh.Ok)
                {
                    return BadRequest(fresh.Error ?? "Nao foi possivel obter perfil no Discord.");
                }
                ProfileStore.UpdateDiscordMetadata(active, fresh);

                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "accounts", BuildAccountListPayload() }
                });
            }

            if ((path == "/api/accounts" && method == "DELETE") ||
                (path == "/api/accounts/remove" && method == "POST"))
            {
                string name = "";
                if (method == "DELETE")
                {
                    req.Query.TryGetValue("name", out name);
                }
                else
                {
                    name = GetStr(ParseJsonBody(req.Body), "name");
                }

                name = (name ?? "").Trim();
                if (string.IsNullOrEmpty(name))
                {
                    return BadRequest("Informe o nome da conta para remover.");
                }

                string activeBefore = TokenVault.GetActiveAccountName();
                bool removed = TokenVault.RemoveAccount(name);
                if (!removed)
                {
                    return Status(404, "Not Found", new Dictionary<string, object>
                    {
                        { "ok", false },
                        { "error", "Conta nao encontrada." }
                    });
                }
                ProfileStore.Remove(name);

                bool removedActive = !string.IsNullOrEmpty(activeBefore) &&
                    string.Equals(activeBefore, name, StringComparison.OrdinalIgnoreCase);
                if (removedActive && _callbacks.ForceClearStatusAsync != null)
                {
                    try { await _callbacks.ForceClearStatusAsync(); } catch { }
                }

                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "activeAccount", TokenVault.GetActiveAccountName() ?? "" },
                    { "accounts", BuildAccountListPayload() }
                });
            }

            if (path == "/api/config" && method == "GET")
            {
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "config", BuildThemeDict(ThemeManager.Current) },
                    { "startupEnabled", StartupManager.IsStartupEnabled() }
                });
            }

            if (path == "/api/config" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                ThemeConfig cfg = ThemeManager.Current;

                if (body.ContainsKey("PresetName")) cfg.PresetName = GetStr(body, "PresetName", cfg.PresetName);
                ApplyHexIfPresent(body, "AccentHex", delegate(string h) { cfg.AccentHex = h; });
                ApplyHexIfPresent(body, "SecondaryHex", delegate(string h) { cfg.SecondaryHex = h; });
                ApplyHexIfPresent(body, "BackgroundHex", delegate(string h) { cfg.BackgroundHex = h; });
                ApplyHexIfPresent(body, "TextHex", delegate(string h) { cfg.TextHex = h; });
                ApplyHexIfPresent(body, "CaptionHex", delegate(string h) { cfg.CaptionHex = h; });

                if (body.ContainsKey("RgbMode")) cfg.RgbMode = GetBool(body, "RgbMode", cfg.RgbMode);
                if (body.ContainsKey("RgbSpeed")) cfg.RgbSpeed = Clamp(GetInt(body, "RgbSpeed", cfg.RgbSpeed), 1, 10);
                if (body.ContainsKey("StealthMode")) cfg.StealthMode = GetBool(body, "StealthMode", cfg.StealthMode);
                if (body.ContainsKey("AutoPauseMinutes")) cfg.AutoPauseMinutes = Clamp(GetInt(body, "AutoPauseMinutes", cfg.AutoPauseMinutes), 0, 1440);
                if (body.ContainsKey("PlayCounterInStatus")) cfg.PlayCounterInStatus = GetBool(body, "PlayCounterInStatus", cfg.PlayCounterInStatus);
                if (body.ContainsKey("TimezoneInStatus")) cfg.TimezoneInStatus = GetBool(body, "TimezoneInStatus", cfg.TimezoneInStatus);
                if (body.ContainsKey("VisualizerInStatus")) cfg.VisualizerInStatus = GetBool(body, "VisualizerInStatus", cfg.VisualizerInStatus);
                if (body.ContainsKey("AutoTranslateLyrics")) cfg.AutoTranslateLyrics = GetBool(body, "AutoTranslateLyrics", cfg.AutoTranslateLyrics);
                if (body.ContainsKey("AutoTranslateChineseOnly")) cfg.AutoTranslateChineseOnly = GetBool(body, "AutoTranslateChineseOnly", cfg.AutoTranslateChineseOnly);
                if (body.ContainsKey("AutoTranslateChat")) cfg.AutoTranslateChat = GetBool(body, "AutoTranslateChat", cfg.AutoTranslateChat);
                if (body.ContainsKey("ChatTranslateLang"))
                {
                    string rawLang = GetStr(body, "ChatTranslateLang", "pt").Trim().ToLowerInvariant();
                    cfg.ChatTranslateLang = rawLang == "en" ? "en" : "pt";
                }
                if (body.ContainsKey("EcoMode")) cfg.EcoMode = GetBool(body, "EcoMode", cfg.EcoMode);
                if (body.ContainsKey("LyricOffsetMs")) cfg.LyricOffsetMs = Clamp(GetInt(body, "LyricOffsetMs", cfg.LyricOffsetMs), -10000, 10000);
                if (body.ContainsKey("AutoMuteInCall")) cfg.AutoMuteInCall = GetBool(body, "AutoMuteInCall", cfg.AutoMuteInCall);
                if (body.ContainsKey("AutoPauseStatusInCall")) cfg.AutoPauseStatusInCall = GetBool(body, "AutoPauseStatusInCall", cfg.AutoPauseStatusInCall);
                if (body.ContainsKey("CallDuckPercent")) cfg.CallDuckPercent = Clamp(GetInt(body, "CallDuckPercent", cfg.CallDuckPercent), 0, 50);

                ThemeManager.Save(cfg);

                string startupErr = null;
                if (body.ContainsKey("startupEnabled"))
                {
                    bool enableStartup = GetBool(body, "startupEnabled", StartupManager.IsStartupEnabled());
                    StartupManager.SetStartupEnabled(enableStartup, out startupErr);
                }

                if (_callbacks.OnConfigChanged != null)
                {
                    try { _callbacks.OnConfigChanged(); } catch { }
                }

                return Ok(new Dictionary<string, object>
                {
                    { "ok", string.IsNullOrEmpty(startupErr) },
                    { "error", startupErr ?? "" },
                    { "config", BuildThemeDict(ThemeManager.Current) },
                    { "startupEnabled", StartupManager.IsStartupEnabled() }
                });
            }

            if (path == "/api/config/preset" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string presetKey = GetStr(body, "preset");
                ThemeConfig cur = ThemeManager.Current;
                ThemeConfig preset = ThemeManager.CreatePreset(presetKey);
                ThemeManager.CopyNonColorPreferences(cur, preset);
                ThemeManager.Save(preset);

                if (_callbacks.OnConfigChanged != null)
                {
                    try { _callbacks.OnConfigChanged(); } catch { }
                }

                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "config", BuildThemeDict(ThemeManager.Current) }
                });
            }

            if (path == "/api/changelog" && method == "GET")
            {
                var list = new List<Dictionary<string, object>>();
                foreach (ChangelogEntry e in ChangelogData.Entries)
                {
                    list.Add(new Dictionary<string, object>
                    {
                        { "version", e.Version ?? "" },
                        { "date", e.Date ?? "" },
                        { "bigUpdate", e.BigUpdate },
                        { "added", e.Added ?? new string[0] },
                        { "changed", e.Changed ?? new string[0] },
                        { "removed", e.Removed ?? new string[0] }
                    });
                }
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "entries", list }
                });
            }

            if (path == "/api/logs/errors" && method == "GET")
            {
                string[] lines = new string[0];
                try
                {
                    if (File.Exists(ErrorLogger.LogFilePath))
                    {
                        string[] all = File.ReadAllLines(ErrorLogger.LogFilePath, Encoding.UTF8);
                        int take = Math.Min(all.Length, 200);
                        lines = new string[take];
                        Array.Copy(all, all.Length - take, lines, 0, take);
                    }
                }
                catch
                {
                }
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "path", ErrorLogger.LogFilePath },
                    { "lines", lines }
                });
            }

            if (path == "/api/logs/errors" && method == "DELETE")
            {
                try
                {
                    if (File.Exists(ErrorLogger.LogFilePath))
                    {
                        File.WriteAllText(ErrorLogger.LogFilePath, string.Empty, Encoding.UTF8);
                    }
                }
                catch (Exception ex)
                {
                    return Status(500, "Internal Server Error", new Dictionary<string, object>
                    {
                        { "ok", false },
                        { "error", ex.Message }
                    });
                }
                return Ok(new Dictionary<string, object> { { "ok", true } });
            }

            if (path == "/api/playhistory" && method == "DELETE")
            {
                string trackId = GetQueryParam(req, "trackId").Trim();
                string artistName = GetQueryParam(req, "artist").Trim();
                bool purgeAllNonMusic = GetQueryParam(req, "purge") == "1";
                int removedCount = 0;
                if (purgeAllNonMusic)
                {
                    removedCount = PlayHistory.PurgeIgnoredNonMusic();
                }
                else if (!string.IsNullOrEmpty(artistName))
                {
                    removedCount = PlayHistory.RemoveArtist(artistName);
                }
                else if (!string.IsNullOrEmpty(trackId))
                {
                    if (PlayHistory.RemoveTrack(trackId)) removedCount = 1;
                }
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "removedCount", removedCount }
                });
            }

            if (path == "/api/playhistory" && method == "GET")
            {
                WrappedSummary wrapped = PlayHistory.GetWrappedSummary();
                var items = new List<Dictionary<string, object>>();
                foreach (WrappedTrackStat t in wrapped.TopTracks)
                {
                    items.Add(new Dictionary<string, object>
                    {
                        { "trackId", t.TrackId ?? "" },
                        { "trackName", t.TrackName ?? "" },
                        { "artistName", t.ArtistName ?? "" },
                        { "count", t.PlayCount },
                        { "listenedMs", t.ListenedMs },
                        { "lastPlayedMs", t.LastPlayedMs }
                    });
                }
                var artistsOut = new List<Dictionary<string, object>>();
                foreach (WrappedArtistStat a in wrapped.TopArtists)
                {
                    artistsOut.Add(new Dictionary<string, object>
                    {
                        { "artistName", a.ArtistName ?? "" },
                        { "count", a.PlayCount },
                        { "listenedMs", a.ListenedMs }
                    });
                }
                var gamesOut = new List<Dictionary<string, object>>();
                foreach (WrappedGameStat g in wrapped.TopGames)
                {
                    gamesOut.Add(new Dictionary<string, object>
                    {
                        { "gameName", g.GameName ?? "" },
                        { "playedMs", g.PlayedMs },
                        { "lastPlayedMs", g.LastPlayedMs }
                    });
                }

                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "totalPlays", wrapped.TotalPlays },
                    { "totalUniqueTracks", wrapped.TotalUniqueTracks },
                    { "totalUniqueArtists", wrapped.TotalUniqueArtists },
                    { "totalListeningMs", wrapped.TotalListeningMs },
                    { "totalGameMs", wrapped.TotalGameMs },
                    { "items", items },
                    { "topTracks", items },
                    { "topArtists", artistsOut },
                    { "topGames", gamesOut }
                });
            }

            if (path == "/api/chat/messages" && method == "GET")
            {
                string readFlag = "";
                if (req.Query != null) req.Query.TryGetValue("read", out readFlag);
                bool markRead = readFlag == "1" || string.Equals(readFlag, "true", StringComparison.OrdinalIgnoreCase);

                ChatRoomSnapshot chatSnap = _callbacks.GetChatSnapshot != null
                    ? _callbacks.GetChatSnapshot(markRead)
                    : new ChatRoomSnapshot { Status = "Desconectado", RoomCode = ChatClient.DefaultRoomCode, RelayBaseUrl = ChatClient.DefaultRelayUrl, ShareNowPlaying = true, Messages = new List<ChatMessage>() };

                Dictionary<string, object> payload = BuildChatSummaryPayload(chatSnap);
                var msgList = new List<Dictionary<string, object>>();
                if (chatSnap != null && chatSnap.Messages != null)
                {
                    foreach (ChatMessage m in chatSnap.Messages)
                    {
                        msgList.Add(SerializeChatMessage(m));
                    }
                }
                payload["ok"] = true;
                payload["messages"] = msgList;
                return Ok(payload);
            }

            if (path == "/api/chat/send" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string text = GetStr(body, "text").Trim();
                if (string.IsNullOrWhiteSpace(text))
                {
                    return BadRequest("Digite uma mensagem antes de enviar.");
                }
                if (_callbacks.SendChatMessageAsync == null)
                {
                    return BadRequest("Servico de chat indisponivel no momento.");
                }
                try
                {
                    ChatMessage sent = await _callbacks.SendChatMessageAsync(text);
                    return Ok(new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "message", SerializeChatMessage(sent) }
                    });
                }
                catch (Exception ex)
                {
                    return BadRequest("Falha ao enviar mensagem: " + ex.Message);
                }
            }

            if (path == "/api/chat/command" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string command = GetStr(body, "command").Trim();
                if (string.IsNullOrWhiteSpace(command))
                {
                    return BadRequest("Informe o comando.");
                }
                if (_callbacks.ExecuteChatCommandAsync == null)
                {
                    return BadRequest("Executor de comandos indisponivel.");
                }
                try
                {
                    ChatCommandResult cmdRes = await _callbacks.ExecuteChatCommandAsync(command);
                    ChatRoomSnapshot chatSnap = _callbacks.GetChatSnapshot != null
                        ? _callbacks.GetChatSnapshot(false)
                        : null;
                    Dictionary<string, object> payload = BuildChatSummaryPayload(chatSnap);
                    payload["ok"] = true;
                    payload["handled"] = cmdRes != null && cmdRes.Handled;
                    payload["clearLocalOnly"] = cmdRes != null && cmdRes.ClearLocalOnly;
                    payload["notice"] = cmdRes != null ? (cmdRes.Notice ?? "") : "";
                    return Ok(payload);
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/chat/local-clear" && method == "POST")
            {
                if (_callbacks.ClearChatLocal != null) _callbacks.ClearChatLocal();
                ChatRoomSnapshot chatSnap = _callbacks.GetChatSnapshot != null ? _callbacks.GetChatSnapshot(false) : null;
                Dictionary<string, object> payload = BuildChatSummaryPayload(chatSnap);
                payload["ok"] = true;
                return Ok(payload);
            }

            if (path == "/api/chat/config" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                if (_callbacks.UpdateChatConfig != null)
                {
                    _callbacks.UpdateChatConfig(body);
                }
                ChatRoomSnapshot chatSnap = _callbacks.GetChatSnapshot != null
                    ? _callbacks.GetChatSnapshot(false)
                    : null;
                Dictionary<string, object> payload = BuildChatSummaryPayload(chatSnap);
                payload["ok"] = true;
                return Ok(payload);
            }

            if (path == "/api/chat/mark-read" && method == "POST")
            {
                if (_callbacks.MarkChatRead != null) _callbacks.MarkChatRead();
                return Ok(new Dictionary<string, object> { { "ok", true } });
            }

            if (path == "/api/chat/dismiss-announcement" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string key = GetStr(body, "key").Trim();
                List<string> savedKeys = SaveDismissedAnnouncementKey(key);
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "dismissedAnnouncementKeys", savedKeys }
                });
            }

            if (path == "/api/chat/mod" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string action = GetStr(body, "action").Trim();
                string target = GetStr(body, "targetSenderId").Trim();
                if (string.IsNullOrEmpty(target)) target = GetStr(body, "target").Trim();
                string value = GetStr(body, "value").Trim();
                string reason = GetStr(body, "reason").Trim();
                if (string.IsNullOrWhiteSpace(action))
                {
                    return BadRequest("Acao de moderacao nao informada.");
                }
                if (_callbacks.ModerationActionAsync == null)
                {
                    return BadRequest("Servico de moderacao indisponivel.");
                }
                try
                {
                    await _callbacks.ModerationActionAsync(action, target, value, reason);
                    ChatRoomSnapshot chatSnap = _callbacks.GetChatSnapshot != null
                        ? _callbacks.GetChatSnapshot(false)
                        : null;
                    Dictionary<string, object> payload = BuildChatSummaryPayload(chatSnap);
                    payload["ok"] = true;
                    return Ok(payload);
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/chat/presence" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                bool hasShare = body.ContainsKey("isSharingScreen");
                bool sharing = hasShare && Convert.ToBoolean(body["isSharingScreen"]);
                string shareTitle = GetStr(body, "shareTitle").Trim();
                bool hasVoice = body.ContainsKey("inVoiceCall") || body.ContainsKey("voiceMuted");

                if (hasShare && _callbacks.SendChatPresenceAsync != null)
                {
                    try { await _callbacks.SendChatPresenceAsync(sharing, shareTitle); } catch { }
                }
                if (hasVoice && _callbacks.UpdateVoicePresenceAsync != null)
                {
                    bool inVoice = body.ContainsKey("inVoiceCall") && Convert.ToBoolean(body["inVoiceCall"]);
                    bool vMuted = body.ContainsKey("voiceMuted") && Convert.ToBoolean(body["voiceMuted"]);
                    try { await _callbacks.UpdateVoicePresenceAsync(inVoice, vMuted); } catch { }
                }
                ChatRoomSnapshot chatSnap = _callbacks.GetChatSnapshot != null
                    ? _callbacks.GetChatSnapshot(false)
                    : null;
                Dictionary<string, object> payload = BuildChatSummaryPayload(chatSnap);
                payload["ok"] = true;
                return Ok(payload);
            }

            if (path == "/api/chat/voice" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string mediaData = GetStr(body, "mediaData").Trim();
                int durMs = 1000;
                if (body.ContainsKey("durationMs"))
                {
                    try { durMs = Convert.ToInt32(body["durationMs"]); } catch { }
                }
                if (_callbacks.SendChatVoiceAsync == null)
                {
                    return BadRequest("Envio de audio indisponivel.");
                }
                try
                {
                    ChatMessage sent = await _callbacks.SendChatVoiceAsync(mediaData, durMs);
                    return Ok(new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "message", SerializeChatMessage(sent) }
                    });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/chat/sfx" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string soundId = GetStr(body, "soundId").Trim();
                string label = GetStr(body, "label").Trim();
                string audioData = GetStr(body, "audioData").Trim();
                if (_callbacks.SendChatSfxAsync == null)
                {
                    return BadRequest("Soundboard indisponivel.");
                }
                try
                {
                    ChatMessage sent = await _callbacks.SendChatSfxAsync(soundId, label, audioData);
                    return Ok(new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "message", SerializeChatMessage(sent) }
                    });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/chat/rtc/signal" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string toSenderId = GetStr(body, "toSenderId").Trim();
                string signalType = GetStr(body, "signalType").Trim();
                string payloadJson = GetStr(body, "payloadJson");
                if (string.IsNullOrEmpty(signalType))
                {
                    return BadRequest("Tipo de sinal RTC ausente.");
                }
                if (_callbacks.SendRtcSignalAsync != null)
                {
                    await _callbacks.SendRtcSignalAsync(toSenderId, signalType, payloadJson);
                }
                return Ok(new Dictionary<string, object> { { "ok", true } });
            }

            if (path == "/api/chat/rtc/signals" && method == "GET")
            {
                List<ChatRtcSignal> list = _callbacks.DrainRtcSignals != null
                    ? _callbacks.DrainRtcSignals()
                    : new List<ChatRtcSignal>();
                var signals = new List<Dictionary<string, object>>();
                if (list != null)
                {
                    foreach (ChatRtcSignal s in list)
                    {
                        signals.Add(new Dictionary<string, object>
                        {
                            { "id", s.Id ?? "" },
                            { "fromSenderId", s.FromSenderId ?? "" },
                            { "toSenderId", s.ToSenderId ?? "" },
                            { "signalType", s.SignalType ?? "" },
                            { "payloadJson", s.PayloadJson ?? "" },
                            { "sentAtMs", s.SentAtMs }
                        });
                    }
                }
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "signals", signals }
                });
            }

            if (path == "/api/discord/guilds" && method == "GET")
            {
                try
                {
                    List<DiscordGuildItem> guilds = await Cloner.ListGuildsAsync(TokenVault.GetLoadedToken());
                    var list = new List<Dictionary<string, object>>();
                    foreach (var g in guilds)
                    {
                        list.Add(new Dictionary<string, object>
                        {
                            { "id", g.Id ?? "" },
                            { "name", g.Name ?? "" },
                            { "iconUrl", g.IconUrl ?? "" },
                            { "owner", g.Owner },
                            { "canManage", g.CanManage },
                            { "memberCount", g.MemberCount }
                        });
                    }
                    return Ok(new Dictionary<string, object> { { "ok", true }, { "guilds", list } });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/guilds/create" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    DiscordGuildItem created = await Cloner.CreateGuildAsync(TokenVault.GetLoadedToken(), GetStr(body, "name"));
                    return Ok(new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "guild", new Dictionary<string, object>
                            {
                                { "id", created.Id ?? "" },
                                { "name", created.Name ?? "" },
                                { "iconUrl", created.IconUrl ?? "" },
                                { "owner", true },
                                { "canManage", true },
                                { "memberCount", 1 }
                            }
                        }
                    });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/clone-server" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    var opts = new CloneServerOptions
                    {
                        SourceGuildId = GetStr(body, "sourceGuildId"),
                        TargetGuildId = GetStr(body, "targetGuildId"),
                        CloneBasics = GetBool(body, "cloneBasics", true),
                        CloneRoles = GetBool(body, "cloneRoles", true),
                        CloneChannels = GetBool(body, "cloneChannels", true),
                        CloneEmojis = GetBool(body, "cloneEmojis", true),
                        CloneStickers = GetBool(body, "cloneStickers", true)
                    };
                    CloneServerStatus st = Cloner.StartCloneServer(TokenVault.GetLoadedToken(), opts);
                    return Ok(new Dictionary<string, object> { { "ok", true }, { "status", SerializeCloneStatus(st) } });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/clone-server/status" && method == "GET")
            {
                return Ok(new Dictionary<string, object> { { "ok", true }, { "status", SerializeCloneStatus(Cloner.GetCloneStatus()) } });
            }

            if (path == "/api/discord/clone-server/cancel" && method == "POST")
            {
                bool cancelled = Cloner.CancelClone();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "cancelled", cancelled },
                    { "status", SerializeCloneStatus(Cloner.GetCloneStatus()) }
                });
            }

            if (path == "/api/discord/profile/inspect" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    InspectedUserProfile p = await Cloner.InspectUserProfileAsync(TokenVault.GetLoadedToken(), GetStr(body, "userId"));
                    return Ok(new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "profile", new Dictionary<string, object>
                            {
                                { "id", p.Id ?? "" },
                                { "username", p.Username ?? "" },
                                { "globalName", p.GlobalName ?? "" },
                                { "avatarUrl", p.AvatarUrl ?? "" },
                                { "bannerUrl", p.BannerUrl ?? "" },
                                { "bannerColor", p.BannerColor ?? "" },
                                { "bio", p.Bio ?? "" },
                                { "pronouns", p.Pronouns ?? "" },
                                { "badges", p.Badges ?? new List<string>() },
                                { "fullProfileLoaded", p.FullProfileLoaded }
                            }
                        }
                    });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/profile/clone" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    var cloneReq = new CloneProfileRequest
                    {
                        UserId = GetStr(body, "userId"),
                        Target = GetStr(body, "target", "local"),
                        CloneDisplayName = GetBool(body, "cloneDisplayName", true),
                        CloneAvatar = GetBool(body, "cloneAvatar", true),
                        CloneBanner = GetBool(body, "cloneBanner", true),
                        CloneBannerColor = GetBool(body, "cloneBannerColor", true),
                        CloneBio = GetBool(body, "cloneBio", true)
                    };
                    var result = await Cloner.ApplyClonedProfileAsync(
                        TokenVault.GetLoadedToken(),
                        TokenVault.GetActiveAccountName(),
                        cloneReq);
                    return Ok(result);
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/scrape-server-media" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    var result = await Cloner.ScrapeServerMediaAsync(TokenVault.GetLoadedToken(), GetStr(body, "guildId"));
                    return Ok(result);
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/export-server-json" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    var result = await Cloner.ExportServerJsonAsync(TokenVault.GetLoadedToken(), GetStr(body, "guildId"));
                    return Ok(result);
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/backup-channel" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    int maxMsgs = body.ContainsKey("maxMessages") ? GetInt(body, "maxMessages", 300) : 300;
                    var result = await Cloner.BackupChannelMessagesAsync(TokenVault.GetLoadedToken(), GetStr(body, "channelId"), maxMsgs);
                    return Ok(result);
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/clear-dm" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    var clearReq = new ClearDmRequest
                    {
                        TargetId = GetStr(body, "targetId"),
                        AfterUtcMs = GetLong(body, "afterUtcMs", 0),
                        BeforeUtcMs = GetLong(body, "beforeUtcMs", 0),
                        TimeFilterLabel = GetStr(body, "timeFilterLabel", "Todo o historico"),
                        DelayMs = body.ContainsKey("delayMs") ? GetInt(body, "delayMs", 700) : 700,
                        BackupBeforeDelete = GetBool(body, "backupBeforeDelete", false)
                    };
                    ClearDmStatus status = Cloner.StartClearDm(TokenVault.GetLoadedToken(), clearReq);
                    return Ok(new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "status", SerializeClearDmStatus(status) }
                    });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/clear-dm/status" && method == "GET")
            {
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "status", SerializeClearDmStatus(Cloner.GetClearDmStatus()) }
                });
            }

            if (path == "/api/discord/clear-dm/cancel" && method == "POST")
            {
                bool cancelled = Cloner.CancelClearDm();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "cancelled", cancelled },
                    { "status", SerializeClearDmStatus(Cloner.GetClearDmStatus()) }
                });
            }

            if (path == "/api/discord/leave-guilds" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    var ids = new List<string>();
                    if (body.ContainsKey("guildIds") && body["guildIds"] is System.Collections.IEnumerable)
                    {
                        foreach (object item in (System.Collections.IEnumerable)body["guildIds"])
                        {
                            string s = Convert.ToString(item);
                            if (!string.IsNullOrWhiteSpace(s)) ids.Add(s.Trim());
                        }
                    }
                    int delayMs = body.ContainsKey("delayMs") ? GetInt(body, "delayMs", 900) : 900;
                    LeaveGuildsStatus status = Cloner.StartLeaveGuilds(TokenVault.GetLoadedToken(), new LeaveGuildsRequest
                    {
                        GuildIds = ids,
                        DelayMs = delayMs
                    });
                    return Ok(new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "status", SerializeLeaveGuildsStatus(status) }
                    });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/discord/leave-guilds/status" && method == "GET")
            {
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "status", SerializeLeaveGuildsStatus(Cloner.GetLeaveGuildsStatus()) }
                });
            }

            if (path == "/api/discord/leave-guilds/cancel" && method == "POST")
            {
                bool cancelled = Cloner.CancelLeaveGuilds();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "cancelled", cancelled },
                    { "status", SerializeLeaveGuildsStatus(Cloner.GetLeaveGuildsStatus()) }
                });
            }

            if (path == "/api/discord/open-folder" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    string rawPath = GetStr(body, "folderPath").Trim();
                    string full = string.IsNullOrWhiteSpace(rawPath) ? "" : Path.GetFullPath(rawPath);
                    string picRoot = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
                    string dlRoot = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
                    bool allowed = !string.IsNullOrEmpty(full) && Directory.Exists(full) &&
                        (IsPathUnderDirectory(full, picRoot) || IsPathUnderDirectory(full, dlRoot));
                    if (!allowed) return BadRequest("Pasta invalida.");
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + full + "\"") { UseShellExecute = true });
                    return Ok(new Dictionary<string, object> { { "ok", true } });
                }
                catch (Exception ex)
                {
                    return BadRequest(SecretSanitizer.Redact(ex.Message));
                }
            }

            if (path == "/api/media/control" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string cmd = GetStr(body, "command").Trim().ToLowerInvariant();
                if (cmd != "prev" && cmd != "playpause" && cmd != "next")
                {
                    return BadRequest("Comando de midia invalido (use prev, playpause ou next).");
                }
                bool sent = _callbacks.MediaControlOverride != null
                    ? await _callbacks.MediaControlOverride(cmd)
                    : await SmtcReader.SendCommandAsync(cmd);
                return Ok(new Dictionary<string, object> { { "ok", sent }, { "command", cmd } });
            }

            if (path == "/api/media/pulse" && method == "GET")
            {
                AudioPulseSample pulse = AudioPulseMonitor.GetCurrentPulse();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "active", pulse.Active },
                    { "silent", pulse.Silent },
                    { "rms", pulse.Rms },
                    { "beat", pulse.Beat },
                    { "bass", pulse.Bass },
                    { "mid", pulse.Mid },
                    { "vocal", pulse.Vocal },
                    { "flux", pulse.Flux }
                });
            }

            if (path == "/api/input/key-state" && method == "GET")
            {
                int vk = 0;
                int.TryParse(GetQueryParam(req, "vk"), out vk);
                bool pressed = vk >= 8 && vk <= 254 && (GetAsyncKeyState(vk) & 0x8000) != 0;
                return Ok(new Dictionary<string, object> { { "ok", true }, { "vk", vk }, { "pressed", pressed } });
            }

            if (path == "/api/games" && method == "GET")
            {
                GameDetectorConfig gcfg = GameDetector.LoadConfig();
                DetectedGameInfo active = GameDetector.DetectActiveGame();
                var builtinPayload = new List<Dictionary<string, object>>();
                foreach (var r in GameDetector.BuiltinRules)
                {
                    builtinPayload.Add(new Dictionary<string, object>
                    {
                        { "processName", r.ProcessName },
                        { "displayName", r.DisplayName },
                        { "rpcDetails", r.RpcDetails ?? "" },
                        { "rpcState", r.RpcState ?? "" },
                        { "builtin", true }
                    });
                }
                var customPayload = new List<Dictionary<string, object>>();
                foreach (var r in gcfg.CustomRules)
                {
                    customPayload.Add(new Dictionary<string, object>
                    {
                        { "processName", r.ProcessName },
                        { "displayName", r.DisplayName },
                        { "rpcDetails", r.RpcDetails ?? "" },
                        { "rpcState", r.RpcState ?? "" },
                        { "builtin", false }
                    });
                }
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "enabled", gcfg.Enabled },
                    { "autoGameMode", gcfg.AutoGameMode },
                    { "autoRpcSwitch", gcfg.AutoRpcSwitch },
                    { "activeGame", SerializeActiveGame(active) },
                    { "customRules", customPayload },
                    { "builtinRules", builtinPayload }
                });
            }

            if (path == "/api/games" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                GameDetectorConfig cfg = GameDetector.LoadConfig();
                if (body.ContainsKey("enabled")) cfg.Enabled = GetBool(body, "enabled", cfg.Enabled);
                if (body.ContainsKey("autoGameMode")) cfg.AutoGameMode = GetBool(body, "autoGameMode", cfg.AutoGameMode);
                if (body.ContainsKey("autoRpcSwitch")) cfg.AutoRpcSwitch = GetBool(body, "autoRpcSwitch", cfg.AutoRpcSwitch);

                string addProc = GetStr(body, "addProcessName");
                if (!string.IsNullOrWhiteSpace(addProc))
                {
                    string norm = GameDetector.NormalizeProcName(addProc);
                    if (!string.IsNullOrEmpty(norm))
                    {
                        cfg.CustomRules.RemoveAll(delegate(GameRule x) { return x.ProcessName == norm; });
                        cfg.CustomRules.Add(new GameRule
                        {
                            ProcessName = norm,
                            DisplayName = GetStr(body, "addDisplayName", norm),
                            RpcDetails = GetStr(body, "addRpcDetails"),
                            RpcState = GetStr(body, "addRpcState"),
                            Builtin = false
                        });
                    }
                }
                string removeProc = GetStr(body, "removeProcessName");
                if (!string.IsNullOrWhiteSpace(removeProc))
                {
                    string norm = GameDetector.NormalizeProcName(removeProc);
                    cfg.CustomRules.RemoveAll(delegate(GameRule x) { return x.ProcessName == norm; });
                }

                GameDetectorConfig saved = GameDetector.SaveConfig(cfg);
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "enabled", saved.Enabled },
                    { "autoGameMode", saved.AutoGameMode },
                    { "autoRpcSwitch", saved.AutoRpcSwitch },
                    { "activeGame", SerializeActiveGame(GameDetector.DetectActiveGame()) }
                });
            }

            if (path == "/api/package/analyze" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    string zipPath = GetStr(body, "zipPath");
                    bool saveSnap = !body.ContainsKey("saveSnapshot") || GetBool(body, "saveSnapshot", true);
                    PkgAnalyzer.StartAnalyze(zipPath, saveSnap);
                    return Ok(new Dictionary<string, object> { { "ok", true }, { "status", SerializePkgStatus(PkgAnalyzer.GetStatus()) } });
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/package/status" && method == "GET")
            {
                return Ok(new Dictionary<string, object> { { "ok", true }, { "status", SerializePkgStatus(PkgAnalyzer.GetStatus()) } });
            }

            if (path == "/api/package/saved" && method == "GET")
            {
                return Ok(new Dictionary<string, object> { { "ok", true }, { "items", DiscordPackageAnalyzer.ListSavedSnapshots() } });
            }

            if (path == "/api/package/saved/view" && method == "GET")
            {
                string sid = GetQueryParam(req, "id");
                var stats = DiscordPackageAnalyzer.LoadSavedSnapshot(sid);
                if (stats == null) return BadRequest("Analise nao encontrada.");
                return Ok(new Dictionary<string, object> { { "ok", true }, { "stats", stats } });
            }

            if (path == "/api/package/saved" && method == "DELETE")
            {
                string sid = GetQueryParam(req, "id");
                return Ok(new Dictionary<string, object> { { "ok", DiscordPackageAnalyzer.DeleteSavedSnapshot(sid) } });
            }

            if (path == "/api/monitor/status" && method == "GET")
            {
                ChatRoomSnapshot monSnap = _callbacks.GetChatSnapshot != null ? _callbacks.GetChatSnapshot(false) : null;
                if (monSnap != null) Monitor.IngestEchoStatusRoomSnapshot(monSnap);
                return Ok(Monitor.GetSnapshot());
            }

            if (path == "/api/monitor/toggle" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    bool enable = GetBool(body, "enable", false);
                    if (enable)
                    {
                        Monitor.StartDiscordGateway(TokenVault.GetLoadedToken());
                    }
                    else
                    {
                        Monitor.StopDiscordGateway();
                    }
                    if (body.ContainsKey("watchAll"))
                    {
                        Monitor.SetWatchAll(GetBool(body, "watchAll", true));
                    }
                    return Ok(Monitor.GetSnapshot());
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/monitor/targets" && method == "POST")
            {
                try
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    if (body.ContainsKey("watchAll"))
                    {
                        Monitor.SetWatchAll(GetBool(body, "watchAll", true));
                    }
                    string uid = GetStr(body, "userId");
                    if (!string.IsNullOrWhiteSpace(uid))
                    {
                        Monitor.AddTarget(uid, GetStr(body, "label"));
                    }
                    return Ok(Monitor.GetSnapshot());
                }
                catch (Exception ex)
                {
                    return BadRequest(ex.Message);
                }
            }

            if (path == "/api/monitor/targets" && method == "DELETE")
            {
                string uid = GetQueryParam(req, "userId");
                Monitor.RemoveTarget(uid);
                return Ok(Monitor.GetSnapshot());
            }

            if (path == "/api/monitor/clear" && method == "POST")
            {
                Monitor.ClearHistory();
                return Ok(Monitor.GetSnapshot());
            }

            if (path == "/api/admin/overview" && method == "GET")
            {
                if (!AuthGate.IsCurrentUserDev())
                {
                    return Status(403, "Forbidden", new Dictionary<string, object> { { "ok", false }, { "error", "Acesso restrito ao Dono (UID 0) ou cargo DEV." } });
                }
                return ForwardAdminResponse(await AuthGate.AdminOverviewAsync());
            }

            if (path == "/api/admin/invites" && method == "POST")
            {
                if (!AuthGate.IsCurrentUserDev())
                {
                    return Status(403, "Forbidden", new Dictionary<string, object> { { "ok", false }, { "error", "Acesso restrito ao Dono (UID 0) ou cargo DEV." } });
                }
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                return ForwardAdminResponse(await AuthGate.AdminCreateInviteAsync(
                    GetStr(body, "label"),
                    GetInt(body, "maxUses", 1)));
            }

            if (path == "/api/admin/invites/revoke" && method == "POST")
            {
                if (!AuthGate.IsCurrentUserDev())
                {
                    return Status(403, "Forbidden", new Dictionary<string, object> { { "ok", false }, { "error", "Acesso restrito ao Dono (UID 0) ou cargo DEV." } });
                }
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                return ForwardAdminResponse(await AuthGate.AdminRevokeInviteAsync(GetStr(body, "code")));
            }

            if (path == "/api/admin/users/update" && method == "POST")
            {
                if (!AuthGate.IsCurrentUserDev())
                {
                    return Status(403, "Forbidden", new Dictionary<string, object> { { "ok", false }, { "error", "Acesso restrito ao Dono (UID 0) ou cargo DEV." } });
                }
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                int targetUid = GetInt(body, "targetUid", -1);
                int? newUid = null;
                if (body != null && body.ContainsKey("newUid") && body["newUid"] != null && !string.IsNullOrWhiteSpace(Convert.ToString(body["newUid"])))
                {
                    int parsedUid;
                    if (int.TryParse(Convert.ToString(body["newUid"]), out parsedUid) && parsedUid >= 0)
                    {
                        newUid = parsedUid;
                    }
                }
                List<string> newRoles = null;
                if (body != null && body.ContainsKey("newRoles") && body["newRoles"] is System.Collections.IEnumerable && !(body["newRoles"] is string))
                {
                    newRoles = new List<string>();
                    foreach (object item in (System.Collections.IEnumerable)body["newRoles"])
                    {
                        string r = (Convert.ToString(item) ?? "").Trim().ToLowerInvariant();
                        if (!string.IsNullOrEmpty(r) && !newRoles.Contains(r)) newRoles.Add(r);
                    }
                }
                return ForwardAdminResponse(await AuthGate.AdminUpdateUserAsync(
                    targetUid,
                    newUid,
                    GetStr(body, "newUsername"),
                    GetBool(body, "swapIfTaken", true),
                    GetBool(body, "revokeHwid", false),
                    GetStr(body, "newRole"),
                    newRoles));
            }

            if (path == "/api/admin/users/bulk-roles" && method == "POST")
            {
                if (!AuthGate.IsCurrentUserDev())
                {
                    return Status(403, "Forbidden", new Dictionary<string, object> { { "ok", false }, { "error", "Acesso restrito ao Dono (UID 0) ou cargo DEV." } });
                }
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                var uids = new List<int>();
                if (body != null && body.ContainsKey("targetUids") && body["targetUids"] is System.Collections.IEnumerable && !(body["targetUids"] is string))
                {
                    foreach (object item in (System.Collections.IEnumerable)body["targetUids"])
                    {
                        int parsedUid;
                        if (int.TryParse(Convert.ToString(item), out parsedUid) && parsedUid >= 0 && !uids.Contains(parsedUid))
                        {
                            uids.Add(parsedUid);
                        }
                    }
                }
                var roles = new List<string>();
                if (body != null && body.ContainsKey("roles") && body["roles"] is System.Collections.IEnumerable && !(body["roles"] is string))
                {
                    foreach (object item in (System.Collections.IEnumerable)body["roles"])
                    {
                        string r = (Convert.ToString(item) ?? "").Trim().ToLowerInvariant();
                        if (!string.IsNullOrEmpty(r) && !roles.Contains(r)) roles.Add(r);
                    }
                }
                return ForwardAdminResponse(await AuthGate.AdminBulkUpdateRolesAsync(uids, roles, GetStr(body, "mode")));
            }

            if (path == "/api/admin/mail-settings" && method == "POST")
            {
                if (!AuthGate.IsCurrentUserDev())
                {
                    return Status(403, "Forbidden", new Dictionary<string, object> { { "ok", false }, { "error", "Acesso restrito ao Dono (UID 0) ou cargo DEV." } });
                }
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                return ForwardAdminResponse(await AuthGate.AdminUpdateMailSettingsAsync(body));
            }

            if (path == "/api/admin/mail-test" && method == "POST")
            {
                if (!AuthGate.IsCurrentUserDev())
                {
                    return Status(403, "Forbidden", new Dictionary<string, object> { { "ok", false }, { "error", "Acesso restrito ao Dono (UID 0) ou cargo DEV." } });
                }
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                return ForwardAdminResponse(await AuthGate.AdminSendTestEmailAsync(GetStr(body, "to")));
            }

            if (path == "/api/rpc/upload-image" && method == "POST")
            {
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                return ForwardAdminResponse(await AuthGate.UploadRpcImageAsync(
                    GetStr(body, "dataBase64"),
                    GetStr(body, "fileName")));
            }

            if (path == "/api/app/open-cmd" && method == "POST")
            {
                if (_callbacks.OnOpenCmd != null)
                {
                    _callbacks.OnOpenCmd();
                }
                else
                {
                    AuthGate.IssueOneTimeHandoffToken();
                    BackgroundLauncher.SpawnNewConsoleWindow("--from-handoff");
                }
                return Ok(new Dictionary<string, object> { { "ok", true } });
            }

            if (path == "/api/ai/status" && method == "GET")
            {
                AudioAiEngine ai = _callbacks.AudioAi;
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "aiStatus", SerializeAudioAiStatus(ai != null ? ai.GetStatus() : null) }
                });
            }

            if (path == "/api/ai/install" && method == "POST")
            {
                AudioAiEngine ai = _callbacks.AudioAi;
                if (ai == null) return BadRequest("Motor IA indisponivel.");
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                string modelSize = body != null && body.ContainsKey("modelSize") ? GetStr(body, "modelSize") : null;
                await ai.StartInstallLocalWhisperAsync(modelSize);
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "aiStatus", SerializeAudioAiStatus(ai.GetStatus()) }
                });
            }

            if (path == "/api/ai/config" && method == "POST")
            {
                AudioAiEngine ai = _callbacks.AudioAi;
                if (ai == null) return BadRequest("Motor IA indisponivel.");
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                bool? autoListen = body != null && body.ContainsKey("autoListenMissingLyrics")
                    ? (bool?)GetBool(body, "autoListenMissingLyrics", true)
                    : null;
                ai.UpdateConfig(
                    autoListen,
                    body != null && body.ContainsKey("modelSize") ? GetStr(body, "modelSize") : null,
                    body != null && body.ContainsKey("languageHint") ? GetStr(body, "languageHint") : null,
                    body != null && body.ContainsKey("engineMode") ? GetStr(body, "engineMode") : null,
                    body != null && body.ContainsKey("cloudProvider") ? GetStr(body, "cloudProvider") : null,
                    body != null && body.ContainsKey("cloudApiKey") ? GetStr(body, "cloudApiKey") : null,
                    body != null && GetBool(body, "clearCloudKey", false));
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "aiStatus", SerializeAudioAiStatus(ai.GetStatus()) }
                });
            }

            if (path == "/api/ai/listen/start" && method == "POST")
            {
                AudioAiEngine ai = _callbacks.AudioAi;
                if (ai == null) return BadRequest("Motor IA indisponivel.");
                Dictionary<string, object> body = ParseJsonBody(req.Body);
                DashboardState snap = ConsoleUi.GetDashboardSnapshot();
                GuiRuntimeExtras ex = _callbacks.GetExtras != null ? _callbacks.GetExtras() : new GuiRuntimeExtras();
                string tid = body != null && body.ContainsKey("trackId") && !string.IsNullOrWhiteSpace(GetStr(body, "trackId"))
                    ? GetStr(body, "trackId")
                    : (!string.IsNullOrEmpty(ex.CurrentTrackId) ? ex.CurrentTrackId : snap.TrackId);
                string tName = body != null && body.ContainsKey("trackName") && !string.IsNullOrWhiteSpace(GetStr(body, "trackName"))
                    ? GetStr(body, "trackName")
                    : snap.TrackName;
                string aName = body != null && body.ContainsKey("artistName") && !string.IsNullOrWhiteSpace(GetStr(body, "artistName"))
                    ? GetStr(body, "artistName")
                    : snap.ArtistName;
                long durMs = body != null && body.ContainsKey("durationMs") ? GetLong(body, "durationMs", snap.DurationMs) : snap.DurationMs;
                if (string.IsNullOrWhiteSpace(tName)) return BadRequest("Nenhuma musica tocando para ouvir com IA.");

                CustomLyricEntry custEntry = CustomLyricsStore.Get(tid);
                string existingPlain = custEntry != null ? custEntry.RawText : null;
                ai.StartForTrack(tid, tName, aName, durMs, existingPlain, existingPlain != null ? "Manual" : null, true);
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "aiStatus", SerializeAudioAiStatus(ai.GetStatus()) }
                });
            }

            if (path == "/api/ai/listen/analyze" && method == "POST")
            {
                AudioAiEngine ai = _callbacks.AudioAi;
                if (ai == null) return BadRequest("Motor IA indisponivel.");
                ai.RequestAnalyzeNow();
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "aiStatus", SerializeAudioAiStatus(ai.GetStatus()) }
                });
            }

            if (path == "/api/ai/listen/stop" && method == "POST")
            {
                AudioAiEngine ai = _callbacks.AudioAi;
                if (ai == null) return BadRequest("Motor IA indisponivel.");
                ai.StopCurrentSession(true);
                return Ok(new Dictionary<string, object>
                {
                    { "ok", true },
                    { "aiStatus", SerializeAudioAiStatus(ai.GetStatus()) }
                });
            }

            if (path == "/api/ai/found-notice/dismiss" && method == "POST")
            {
                AudioAiEngine ai = _callbacks.AudioAi;
                if (ai != null)
                {
                    Dictionary<string, object> body = ParseJsonBody(req.Body);
                    string nid = body != null ? GetStr(body, "id") : null;
                    ai.DismissFoundNotice(nid);
                }
                return Ok(new Dictionary<string, object> { { "ok", true } });
            }

            return Status(404, "Not Found", new Dictionary<string, object>
            {
                { "ok", false },
                { "error", "Endpoint nao encontrado." }
            });
        }

        private static Dictionary<string, object> SerializeActiveGame(DetectedGameInfo g)
        {
            if (g == null) g = new DetectedGameInfo { Detected = false };
            return new Dictionary<string, object>
            {
                { "detected", g.Detected },
                { "processName", g.ProcessName ?? "" },
                { "displayName", g.DisplayName ?? "" },
                { "rpcDetails", g.RpcDetails ?? "" },
                { "rpcState", g.RpcState ?? "" }
            };
        }

        private static Dictionary<string, object> SerializePkgStatus(PackageAnalyzeStatus st)
        {
            if (st == null) st = new PackageAnalyzeStatus();
            return new Dictionary<string, object>
            {
                { "running", st.Running },
                { "finished", st.Finished },
                { "progress", st.Progress },
                { "message", st.Message ?? "" },
                { "errorMessage", st.ErrorMessage ?? "" },
                { "result", st.Result }
            };
        }

        private static Dictionary<string, object> SerializeCloneStatus(CloneServerStatus st)
        {
            if (st == null) st = new CloneServerStatus { Phase = "idle", TotalSteps = 12 };
            return new Dictionary<string, object>
            {
                { "running", st.Running },
                { "finished", st.Finished },
                { "cancelled", st.Cancelled },
                { "phase", st.Phase ?? "idle" },
                { "step", st.Step },
                { "totalSteps", st.TotalSteps },
                { "message", st.Message ?? "" },
                { "sourceGuildName", st.SourceGuildName ?? "" },
                { "sourceGuildIcon", st.SourceGuildIcon ?? "" },
                { "targetGuildName", st.TargetGuildName ?? "" },
                { "targetGuildIcon", st.TargetGuildIcon ?? "" },
                { "rolesCreated", st.RolesCreated },
                { "categoriesCreated", st.CategoriesCreated },
                { "channelsCreated", st.ChannelsCreated },
                { "emojisCreated", st.EmojisCreated },
                { "stickersCreated", st.StickersCreated },
                { "errors", st.Errors },
                { "errorMessage", st.ErrorMessage ?? "" }
            };
        }

        private static Dictionary<string, object> SerializeClearDmStatus(ClearDmStatus st)
        {
            if (st == null) st = new ClearDmStatus { Phase = "idle", DelayMs = 700 };
            var hist = new List<Dictionary<string, object>>();
            if (st.History != null)
            {
                foreach (ClearDmHistoryItem h in st.History)
                {
                    if (h == null) continue;
                    hist.Add(new Dictionary<string, object>
                    {
                        { "id", h.Id ?? "" },
                        { "targetId", h.TargetId ?? "" },
                        { "targetUserId", h.TargetUserId ?? "" },
                        { "channelId", h.ChannelId ?? "" },
                        { "targetUsername", h.TargetUsername ?? "" },
                        { "targetAvatarUrl", h.TargetAvatarUrl ?? "" },
                        { "deletedCount", h.DeletedCount },
                        { "scannedCount", h.ScannedCount },
                        { "timeFilterLabel", h.TimeFilterLabel ?? "" },
                        { "durationSec", h.DurationSec },
                        { "hadBackup", h.HadBackup },
                        { "finishedAtMs", h.FinishedAtMs }
                    });
                }
            }
            return new Dictionary<string, object>
            {
                { "running", st.Running },
                { "finished", st.Finished },
                { "cancelled", st.Cancelled },
                { "phase", st.Phase ?? "idle" },
                { "targetId", st.TargetId ?? "" },
                { "channelId", st.ChannelId ?? "" },
                { "targetUserId", st.TargetUserId ?? "" },
                { "targetUsername", st.TargetUsername ?? "" },
                { "targetAvatarUrl", st.TargetAvatarUrl ?? "" },
                { "scannedCount", st.ScannedCount },
                { "foundCount", st.FoundCount },
                { "deletedCount", st.DeletedCount },
                { "failedCount", st.FailedCount },
                { "totalToDelete", st.TotalToDelete },
                { "delayMs", st.DelayMs > 0 ? st.DelayMs : 700 },
                { "timeFilterLabel", st.TimeFilterLabel ?? "" },
                { "elapsedSec", st.ElapsedSec },
                { "backupTxtPath", st.BackupTxtPath ?? "" },
                { "backupFolderPath", st.BackupFolderPath ?? "" },
                { "message", st.Message ?? "" },
                { "errorMessage", st.ErrorMessage ?? "" },
                { "history", hist }
            };
        }

        private static Dictionary<string, object> SerializeLeaveGuildsStatus(LeaveGuildsStatus st)
        {
            if (st == null) st = new LeaveGuildsStatus { Phase = "idle", DelayMs = 900 };
            return new Dictionary<string, object>
            {
                { "running", st.Running },
                { "finished", st.Finished },
                { "cancelled", st.Cancelled },
                { "phase", st.Phase ?? "idle" },
                { "total", st.Total },
                { "leftCount", st.LeftCount },
                { "skippedCount", st.SkippedCount },
                { "failedCount", st.FailedCount },
                { "currentGuildName", st.CurrentGuildName ?? "" },
                { "delayMs", st.DelayMs > 0 ? st.DelayMs : 900 },
                { "message", st.Message ?? "" },
                { "errorMessage", st.ErrorMessage ?? "" }
            };
        }

        private Dictionary<string, object> BuildFullStatePayload()
        {
            DashboardState snap = ConsoleUi.GetDashboardSnapshot();
            GuiRuntimeExtras extras = _callbacks.GetExtras != null ? _callbacks.GetExtras() : new GuiRuntimeExtras();
            ThemeConfig cfg = ThemeManager.Current;
            List<Dictionary<string, object>> accounts = BuildAccountListPayload();
            Dictionary<string, int> playCounts = PlayHistory.GetAllCounts();

            int totalPlays = 0;
            foreach (var kv in playCounts) totalPlays += kv.Value;

            var lyricsPayload = new List<Dictionary<string, object>>();
            if (extras != null && extras.Lyrics != null)
            {
                foreach (GuiLyricItem item in extras.Lyrics)
                {
                    lyricsPayload.Add(new Dictionary<string, object>
                    {
                        { "timeMs", item.timeMs },
                        { "text", item.text ?? "" }
                    });
                }
            }

            ChatRoomSnapshot chatSnap = _callbacks.GetChatSnapshot != null ? _callbacks.GetChatSnapshot(false) : null;
            if (chatSnap != null) Monitor.IngestEchoStatusRoomSnapshot(chatSnap);
            VoiceCallStatus vcStatus = VoiceCallDetector.Detect(chatSnap);
            DetectedGameInfo activeGame = GameDetector.DetectActiveGame();
            GameDetectorConfig gameCfg = GameDetector.LoadConfig();
            return new Dictionary<string, object>
            {
                { "ok", true },
                { "authenticated", AuthGate.IsAuthenticated },
                { "isDevBuild", AuthGate.IsDevBuildActive },
                { "buildChannel", AuthGate.IsDevBuildActive ? "DEV" : AppBuildVariant.ChannelLabel },
                { "isRootOwner", AuthGate.IsCurrentUserOwner() },
                { "hasDevAccess", AuthGate.IsCurrentUserDev() },
                { "authServerUrl", AuthGate.GetServerUrl() },
                { "hwidPreview", ShortHwid(HardwareId.ComputeFingerprint()) },
                { "currentUser", SerializeAuthUser(AuthGate.CurrentUser) },
                { "activeAccount", TokenVault.GetActiveAccountName() ?? "" },
                { "accountCount", accounts.Count },
                { "accounts", accounts },
                { "paused", snap.IsPaused },
                { "pauseNote", snap.PauseNote ?? "" },
                { "voiceCallActive", vcStatus.InVoiceCall },
                { "voiceCallSource", vcStatus.Source ?? "" },
                { "callAutoMuted", vcStatus.InVoiceCall && cfg.AutoMuteInCall },
                { "callAutoPausedStatus", vcStatus.InVoiceCall && cfg.AutoPauseStatusInCall },
                { "blockedByExistingStatus", extras != null && extras.BlockedByExistingStatus },
                { "existingStatusPreview", extras != null ? (extras.ExistingStatusPreview ?? "") : "" },
                { "autoPauseRemainingSec", snap.AutoPauseRemainingSec },
                { "discordConnected", snap.DiscordConnected },
                { "discordState", snap.DiscordState ?? "" },
                { "updatesSent", snap.UpdatesSent },
                { "isPlaying", snap.IsPlaying },
                { "trackPlayCount", snap.TrackPlayCount },
                { "sourceApp", snap.SourceApp ?? "" },
                { "trackName", snap.TrackName ?? "" },
                { "artistName", snap.ArtistName ?? "" },
                { "albumName", snap.AlbumName ?? "" },
                { "progressMs", snap.ProgressMs },
                { "durationMs", snap.DurationMs },
                { "stateTimestampMs", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() },
                { "prevLyric", snap.PrevLyric ?? "" },
                { "currentLyric", snap.CurrentLyric ?? "" },
                { "nextLyric", snap.NextLyric ?? "" },
                { "totalLyricLines", snap.TotalLyricLines },
                { "currentTrackId", extras != null ? (extras.CurrentTrackId ?? "") : "" },
                { "lyricsProvider", extras != null ? (extras.LyricsProviderLabel ?? "") : "" },
                { "hasCustomLyrics", extras != null && extras.HasCustomLyrics },
                { "lyricsNotFound", snap.LyricsNotFound || (extras != null && extras.LyricsNotFound) },
                { "currentLyricIndex", extras != null ? extras.CurrentLyricIndex : -1 },
                { "lyricSourceNote", snap.LyricSourceNote ?? "" },
                { "formattedStatus", extras != null ? (extras.FormattedStatus ?? "") : "" },
                { "lyrics", lyricsPayload },
                { "logs", ConsoleUi.GetGuiLogs() },
                { "config", BuildThemeDict(cfg) },
                { "startupEnabled", StartupManager.IsStartupEnabled() },
                { "activeGame", SerializeActiveGame(activeGame) },
                { "gameAutoMode", gameCfg.AutoGameMode },
                { "gameAutoRpcSwitch", gameCfg.AutoRpcSwitch },
                { "totalPlaysRecorded", totalPlays },
                { "totalUniqueTracks", playCounts.Count },
                { "aiStatus", SerializeAudioAiStatus(_callbacks.AudioAi != null ? _callbacks.AudioAi.GetStatus() : null) },
                { "chat", BuildChatSummaryPayload(chatSnap) }
            };
        }

        private static Dictionary<string, object> SerializeAudioAiStatus(AudioAiStatus st)
        {
            if (st == null)
            {
                return new Dictionary<string, object>
                {
                    { "autoListenMissingLyrics", true },
                    { "modelSize", "base" },
                    { "languageHint", "auto" },
                    { "engineMode", "local" },
                    { "cloudProvider", "groq" },
                    { "hasCloudKey", false },
                    { "installed", false },
                    { "installing", false },
                    { "installProgressPct", 0 },
                    { "installNote", "" },
                    { "phase", "idle" },
                    { "active", false },
                    { "trackId", "" },
                    { "trackName", "" },
                    { "artistName", "" },
                    { "recordedMs", 0 },
                    { "targetDurationMs", 0 },
                    { "vocalDetected", false },
                    { "researchSummary", "" },
                    { "liveTranscript", "" },
                    { "foundCount", 0 },
                    { "message", "" },
                    { "errorMessage", "" },
                    { "foundNotice", null }
                };
            }

            Dictionary<string, object> noticePayload = null;
            if (st.FoundNotice != null)
            {
                noticePayload = new Dictionary<string, object>
                {
                    { "id", st.FoundNotice.Id ?? "" },
                    { "trackId", st.FoundNotice.TrackId ?? "" },
                    { "trackName", st.FoundNotice.TrackName ?? "" },
                    { "artistName", st.FoundNotice.ArtistName ?? "" },
                    { "sourceLabel", st.FoundNotice.SourceLabel ?? "" },
                    { "lineCount", st.FoundNotice.LineCount },
                    { "previewLine", st.FoundNotice.PreviewLine ?? "" },
                    { "createdAtMs", st.FoundNotice.CreatedAtMs }
                };
            }

            return new Dictionary<string, object>
            {
                { "autoListenMissingLyrics", st.AutoListenMissingLyrics },
                { "modelSize", st.ModelSize ?? "base" },
                { "languageHint", st.LanguageHint ?? "auto" },
                { "engineMode", st.EngineMode ?? "local" },
                { "cloudProvider", st.CloudProvider ?? "groq" },
                { "hasCloudKey", st.HasCloudKey },
                { "installed", st.Installed },
                { "installing", st.Installing },
                { "installProgressPct", st.InstallProgressPct },
                { "installNote", st.InstallNote ?? "" },
                { "phase", st.Phase ?? "idle" },
                { "active", st.Active },
                { "trackId", st.TrackId ?? "" },
                { "trackName", st.TrackName ?? "" },
                { "artistName", st.ArtistName ?? "" },
                { "recordedMs", st.RecordedMs },
                { "targetDurationMs", st.TargetDurationMs },
                { "vocalDetected", st.VocalDetected },
                { "researchSummary", st.ResearchSummary ?? "" },
                { "liveTranscript", st.LiveTranscript ?? "" },
                { "foundCount", st.FoundCount },
                { "message", st.Message ?? "" },
                { "errorMessage", st.ErrorMessage ?? "" },
                { "foundNotice", noticePayload }
            };
        }

        private Dictionary<string, object> BuildMetricsPayload()
        {
            double ramMb = 0;
            double privMb = 0;
            double cpuPct = 0;
            int threads = 0;
            long uptimeSec = (long)Math.Max(0, (DateTime.UtcNow - _procStartUtc).TotalSeconds);
            try
            {
                var proc = Process.GetCurrentProcess();
                proc.Refresh();
                ramMb = Math.Round(proc.WorkingSet64 / 1048576.0, 1);
                privMb = Math.Round(proc.PrivateMemorySize64 / 1048576.0, 1);
                threads = proc.Threads.Count;
                double curCpuMs = proc.TotalProcessorTime.TotalMilliseconds;
                long nowTicks = DateTime.UtcNow.Ticks;
                lock (_cpuLock)
                {
                    if (_lastCpuTicks > 0)
                    {
                        double elapsedMs = (nowTicks - _lastCpuTicks) / (double)TimeSpan.TicksPerMillisecond;
                        if (elapsedMs > 50)
                        {
                            double deltaMs = Math.Max(0, curCpuMs - _lastCpuTotalMs);
                            cpuPct = Math.Round(
                                Math.Min(100.0, (deltaMs / (elapsedMs * Math.Max(1, Environment.ProcessorCount))) * 100.0),
                                2);
                        }
                    }
                    _lastCpuTicks = nowTicks;
                    _lastCpuTotalMs = curCpuMs;
                }
            }
            catch
            {
            }

            int errorLines = 0;
            try
            {
                string logPath = ErrorLogger.LogFilePath;
                if (File.Exists(logPath))
                {
                    var fi = new FileInfo(logPath);
                    long mtime = fi.LastWriteTimeUtc.Ticks;
                    if (fi.Length == _cachedLogLen && mtime == _cachedLogMtimeTicks)
                    {
                        errorLines = _cachedLogLines;
                    }
                    else
                    {
                        int count = 0;
                        using (var sr = new StreamReader(new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), Encoding.UTF8))
                        {
                            while (sr.ReadLine() != null) count++;
                        }
                        _cachedLogLen = fi.Length;
                        _cachedLogMtimeTicks = mtime;
                        _cachedLogLines = count;
                        errorLines = count;
                    }
                }
            }
            catch
            {
            }

            DashboardState snap = ConsoleUi.GetDashboardSnapshot();
            ChatRoomSnapshot chatForMetrics = _callbacks.GetChatSnapshot != null ? _callbacks.GetChatSnapshot(false) : null;
            VoiceCallStatus vcMetrics = VoiceCallDetector.Detect(chatForMetrics);
            return new Dictionary<string, object>
            {
                { "ok", true },
                { "backendRamMb", ramMb },
                { "backendPrivateMb", privMb },
                { "backendCpuPct", cpuPct },
                { "backendThreads", threads },
                { "backendUptimeSec", uptimeSec },
                { "updatesSent", snap.UpdatesSent },
                { "rateLimitsHit", snap.RateLimitsHit },
                { "httpErrorCount", snap.HttpErrorCount },
                { "lastDiscordUpdateMs", snap.LastDiscordUpdateMs },
                { "errorLogLinesCount", errorLines },
                { "voiceCallActive", vcMetrics.InVoiceCall },
                { "voiceCallSource", vcMetrics.Source ?? "" }
            };
        }

        private static Dictionary<string, object> BuildChatSummaryPayload(ChatRoomSnapshot snap)
        {
            var peersList = new List<Dictionary<string, object>>();
            if (snap != null && snap.Peers != null)
            {
                foreach (ChatPeerInfo p in snap.Peers)
                {
                    peersList.Add(new Dictionary<string, object>
                    {
                        { "senderId", p.SenderId ?? "" },
                        { "displayName", p.DisplayName ?? "EchoUser" },
                        { "forcedNickname", p.ForcedNickname ?? "" },
                        { "handle", p.Handle ?? "" },
                        { "avatarUrl", p.AvatarUrl ?? "" },
                        { "accentColor", p.AccentColor ?? "#1DB954" },
                        { "role", p.Role ?? "" },
                        { "isDev", p.IsDev },
                        { "isRootOwner", p.IsRootOwner },
                        { "playingTrack", p.PlayingTrack ?? "" },
                        { "playingGame", p.PlayingGame ?? "" },
                        { "isSelf", p.IsSelf },
                        { "isOnline", p.IsOnline },
                        { "isMuted", p.IsMuted },
                        { "mutedUntilMs", p.MutedUntilMs },
                        { "isBanned", p.IsBanned },
                        { "isSharingScreen", p.IsSharingScreen },
                        { "shareTitle", p.ShareTitle ?? "" },
                        { "inVoiceCall", p.InVoiceCall },
                        { "voiceMuted", p.VoiceMuted },
                        { "lastSeenMs", p.LastSeenMs }
                    });
                }
            }

            var auditList = new List<Dictionary<string, object>>();
            if (snap != null && snap.AuditLog != null)
            {
                foreach (ChatAuditEntry e in snap.AuditLog)
                {
                    auditList.Add(new Dictionary<string, object>
                    {
                        { "id", e.Id ?? "" },
                        { "timestampMs", e.TimestampMs },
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

            return new Dictionary<string, object>
            {
                { "connected", snap != null && snap.Connected },
                { "status", snap != null ? (snap.Status ?? "") : "Desconectado" },
                { "roomCode", snap != null ? (snap.RoomCode ?? ChatClient.DefaultRoomCode) : ChatClient.DefaultRoomCode },
                { "hasPassword", snap != null && snap.HasPassword },
                { "relayBaseUrl", snap != null ? (snap.RelayBaseUrl ?? ChatClient.DefaultRelayUrl) : ChatClient.DefaultRelayUrl },
                { "nickname", snap != null ? (snap.Nickname ?? "") : "" },
                { "shareNowPlaying", snap == null || snap.ShareNowPlaying },
                { "clientId", snap != null ? (snap.ClientId ?? "") : "" },
                { "myRole", snap != null ? (snap.MyRole ?? "") : "" },
                { "myIsRootOwner", snap != null && snap.MyIsRootOwner },
                { "myIsDev", snap != null && snap.MyIsDev },
                { "roomLocked", snap != null && snap.RoomLocked },
                { "slowModeSec", snap != null ? snap.SlowModeSec : 0 },
                { "myMutedUntilMs", snap != null ? snap.MyMutedUntilMs : 0L },
                { "myBanned", snap != null && snap.MyBanned },
                { "unreadCount", snap != null ? snap.UnreadCount : 0 },
                { "lastPreview", snap != null ? (snap.LastPreview ?? "") : "" },
                { "auditRetentionDays", snap != null && snap.AuditRetentionDays > 0 ? snap.AuditRetentionDays : ChatAdmin.AuditRetentionDays },
                { "announcement", snap != null && snap.Announcement != null && snap.Announcement.Active && !string.IsNullOrWhiteSpace(snap.Announcement.Text)
                    ? new Dictionary<string, object>
                    {
                        { "id", snap.Announcement.Id ?? "" },
                        { "text", snap.Announcement.Text ?? "" },
                        { "authorName", snap.Announcement.AuthorName ?? "" },
                        { "authorRole", snap.Announcement.AuthorRole ?? "" },
                        { "sentAtMs", snap.Announcement.SentAtMs },
                        { "active", true }
                    }
                    : null },
                { "dismissedAnnouncementKeys", LoadDismissedAnnouncementKeys() },
                { "peers", peersList },
                { "auditLog", auditList }
            };
        }

        private static Dictionary<string, object> SerializeChatMessage(ChatMessage m)
        {
            if (m == null) return new Dictionary<string, object>();
            return new Dictionary<string, object>
            {
                { "id", m.Id ?? "" },
                { "senderId", m.SenderId ?? "" },
                { "displayName", m.DisplayName ?? "" },
                { "handle", m.Handle ?? "" },
                { "avatarUrl", m.AvatarUrl ?? "" },
                { "accentColor", m.AccentColor ?? "#1DB954" },
                { "playingTrack", m.PlayingTrack ?? "" },
                { "text", m.Text ?? "" },
                { "translatedText", m.TranslatedText ?? "" },
                { "sourceLang", m.SourceLang ?? "" },
                { "translatedLang", m.TranslatedLang ?? "" },
                { "msgKind", m.MsgKind ?? "chat" },
                { "senderRole", m.SenderRole ?? "" },
                { "mediaData", m.MediaData ?? "" },
                { "mediaDurationMs", m.MediaDurationMs },
                { "mediaLabel", m.MediaLabel ?? "" },
                { "sentAtMs", m.SentAtMs },
                { "isSelf", m.IsSelf }
            };
        }

        private static List<Dictionary<string, object>> BuildAccountListPayload()
        {
            var outList = new List<Dictionary<string, object>>();
            List<AccountSummary> accounts = TokenVault.ListAccounts();
            foreach (AccountSummary acc in accounts)
            {
                outList.Add(ProfileStore.BuildEffectivePayload(acc));
            }
            return outList;
        }

        private static Dictionary<string, object> BuildThemeDict(ThemeConfig cfg)
        {
            return new Dictionary<string, object>
            {
                { "PresetName", cfg.PresetName ?? "Obsidian Dark" },
                { "AccentHex", cfg.AccentHex ?? "#FFFFFF" },
                { "SecondaryHex", cfg.SecondaryHex ?? "#22C55E" },
                { "BackgroundHex", cfg.BackgroundHex ?? "#000000" },
                { "TextHex", cfg.TextHex ?? "#FAFAFA" },
                { "CaptionHex", cfg.CaptionHex ?? "#0A0A0A" },
                { "RgbMode", cfg.RgbMode },
                { "RgbSpeed", cfg.RgbSpeed },
                { "StealthMode", cfg.StealthMode },
                { "AutoPauseMinutes", cfg.AutoPauseMinutes },
                { "PlayCounterInStatus", cfg.PlayCounterInStatus },
                { "TimezoneInStatus", cfg.TimezoneInStatus },
                { "VisualizerInStatus", cfg.VisualizerInStatus },
                { "AutoTranslateLyrics", cfg.AutoTranslateLyrics },
                { "AutoTranslateChineseOnly", cfg.AutoTranslateChineseOnly },
                { "AutoTranslateChat", cfg.AutoTranslateChat },
                { "ChatTranslateLang", string.IsNullOrEmpty(cfg.ChatTranslateLang) ? "pt" : cfg.ChatTranslateLang },
                { "EcoMode", cfg.EcoMode },
                { "LyricOffsetMs", cfg.LyricOffsetMs },
                { "AutoMuteInCall", cfg.AutoMuteInCall },
                { "AutoPauseStatusInCall", cfg.AutoPauseStatusInCall },
                { "CallDuckPercent", cfg.CallDuckPercent }
            };
        }

        private static bool IsValidAccountName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string s = name.Trim();
            if (s.Length > 40) return false;
            foreach (char c in s)
            {
                if (!char.IsLetterOrDigit(c) && c != '_' && c != '-' && c != '.' && c != ' ')
                {
                    return false;
                }
            }
            return true;
        }

        private static void ApplyHexIfPresent(Dictionary<string, object> body, string key, Action<string> apply)
        {
            object obj;
            if (!body.TryGetValue(key, out obj) || obj == null) return;
            string norm;
            RgbColor unused;
            if (ThemeManager.TryParseHex(obj.ToString(), out norm, out unused))
            {
                apply(norm);
            }
        }

        private static int Clamp(int val, int min, int max)
        {
            return Math.Max(min, Math.Min(max, val));
        }

        private Dictionary<string, object> ParseJsonBody(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new Dictionary<string, object>();
            try
            {
                var dict = _json.Deserialize<Dictionary<string, object>>(raw);
                return dict ?? new Dictionary<string, object>();
            }
            catch
            {
                return new Dictionary<string, object>();
            }
        }

        private static string GetStr(Dictionary<string, object> dict, string key, string fallback = "")
        {
            object obj;
            if (dict != null && dict.TryGetValue(key, out obj) && obj != null)
            {
                return obj.ToString();
            }
            return fallback;
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            object obj;
            if (dict == null || !dict.TryGetValue(key, out obj) || obj == null) return fallback;
            bool b;
            return bool.TryParse(obj.ToString(), out b) ? b : fallback;
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback)
        {
            object obj;
            if (dict == null || !dict.TryGetValue(key, out obj) || obj == null) return fallback;
            int i;
            if (int.TryParse(obj.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) return i;
            double d;
            if (double.TryParse(obj.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return (int)Math.Round(d);
            return fallback;
        }

        private static long GetLong(Dictionary<string, object> dict, string key, long fallback)
        {
            object obj;
            if (dict == null || !dict.TryGetValue(key, out obj) || obj == null) return fallback;
            long v;
            if (long.TryParse(obj.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
            double d;
            if (double.TryParse(obj.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return (long)Math.Round(d);
            return fallback;
        }

        private static HttpResponsePayload Ok(Dictionary<string, object> body)
        {
            return new HttpResponsePayload { StatusCode = 200, ReasonPhrase = "OK", Body = body };
        }

        private static HttpResponsePayload BadRequest(string error)
        {
            return Status(400, "Bad Request", new Dictionary<string, object>
            {
                { "ok", false },
                { "error", error }
            });
        }

        private static HttpResponsePayload Status(int code, string reason, Dictionary<string, object> body)
        {
            return new HttpResponsePayload { StatusCode = code, ReasonPhrase = reason, Body = body };
        }

        private static async Task<HttpRequestParsed> ReadHttpRequestAsync(NetworkStream stream)
        {
            byte[] headerBuf = new byte[MaxHeaderBytes];
            int total = 0;
            int headerEnd = -1;

            while (total < MaxHeaderBytes)
            {
                int read = await stream.ReadAsync(headerBuf, total, MaxHeaderBytes - total);
                if (read <= 0) return null;
                total += read;
                headerEnd = FindHeaderEnd(headerBuf, total);
                if (headerEnd >= 0) break;
            }
            if (headerEnd < 0) return null;

            string headerText = Encoding.ASCII.GetString(headerBuf, 0, headerEnd);
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return null;

            string[] reqLine = lines[0].Split(' ');
            if (reqLine.Length < 2) return null;

            string method = reqLine[0].Trim();
            string rawTarget = reqLine[1].Trim();
            string path = rawTarget;
            var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            int qIdx = rawTarget.IndexOf('?');
            if (qIdx >= 0)
            {
                path = rawTarget.Substring(0, qIdx);
                ParseQueryString(rawTarget.Substring(qIdx + 1), query);
            }

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0) continue;
                string k = lines[i].Substring(0, colon).Trim().ToLowerInvariant();
                string v = lines[i].Substring(colon + 1).Trim();
                headers[k] = v;
            }

            int contentLength = 0;
            string clStr;
            if (headers.TryGetValue("content-length", out clStr))
            {
                int.TryParse(clStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out contentLength);
            }
            if (contentLength < 0 || contentLength > MaxBodyBytes) return null;

            int bodyStart = headerEnd + 4;
            int preReadBody = total - bodyStart;
            string bodyStr = "";

            if (contentLength > 0)
            {
                byte[] bodyBytes = new byte[contentLength];
                int copied = Math.Min(preReadBody, contentLength);
                if (copied > 0) Buffer.BlockCopy(headerBuf, bodyStart, bodyBytes, 0, copied);

                while (copied < contentLength)
                {
                    int r = await stream.ReadAsync(bodyBytes, copied, contentLength - copied);
                    if (r <= 0) break;
                    copied += r;
                }
                bodyStr = Encoding.UTF8.GetString(bodyBytes, 0, copied);
            }

            return new HttpRequestParsed
            {
                Method = method,
                Path = path,
                Query = query,
                Headers = headers,
                Body = bodyStr
            };
        }

        private static int FindHeaderEnd(byte[] buf, int len)
        {
            for (int i = 0; i <= len - 4; i++)
            {
                if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
                {
                    return i;
                }
            }
            return -1;
        }

        private static void ParseQueryString(string qs, Dictionary<string, string> target)
        {
            if (string.IsNullOrEmpty(qs)) return;
            string[] pairs = qs.Split('&');
            foreach (string pair in pairs)
            {
                if (string.IsNullOrEmpty(pair)) continue;
                int eq = pair.IndexOf('=');
                if (eq < 0)
                {
                    target[Uri.UnescapeDataString(pair.Replace('+', ' '))] = "";
                }
                else
                {
                    string k = Uri.UnescapeDataString(pair.Substring(0, eq).Replace('+', ' '));
                    string v = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                    target[k] = v;
                }
            }
        }

        private static string GetQueryParam(HttpRequestParsed req, string key)
        {
            if (req == null || req.Query == null || string.IsNullOrEmpty(key)) return "";
            string val;
            return req.Query.TryGetValue(key, out val) ? (val ?? "") : "";
        }

        private static bool IsPathUnderDirectory(string candidateFull, string rootFull)
        {
            if (string.IsNullOrEmpty(candidateFull) || string.IsNullOrEmpty(rootFull)) return false;
            string cleanRoot = rootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(candidateFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), cleanRoot, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return candidateFull.StartsWith(cleanRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private async Task WriteJsonAsync(NetworkStream stream, int statusCode, string reason, Dictionary<string, object> body)
        {
            string jsonText = _json.Serialize(body);
            byte[] payload = Encoding.UTF8.GetBytes(jsonText);
            string head = string.Format(
                "HTTP/1.1 {0} {1}\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                "Content-Length: {2}\r\n" +
                "Cache-Control: no-store\r\n" +
                "X-Content-Type-Options: nosniff\r\n" +
                "X-Frame-Options: DENY\r\n" +
                "Referrer-Policy: no-referrer\r\n" +
                "Connection: close\r\n\r\n",
                statusCode,
                reason,
                payload.Length);
            byte[] headBytes = Encoding.ASCII.GetBytes(head);
            await stream.WriteAsync(headBytes, 0, headBytes.Length);
            await stream.WriteAsync(payload, 0, payload.Length);
            await stream.FlushAsync();
        }

        private static async Task WriteEmptyResponseAsync(NetworkStream stream, int statusCode, string reason)
        {
            string head = string.Format(
                "HTTP/1.1 {0} {1}\r\n" +
                "Content-Length: 0\r\n" +
                "Cache-Control: no-store\r\n" +
                "X-Content-Type-Options: nosniff\r\n" +
                "X-Frame-Options: DENY\r\n" +
                "Connection: close\r\n\r\n",
                statusCode,
                reason);
            byte[] headBytes = Encoding.ASCII.GetBytes(head);
            await stream.WriteAsync(headBytes, 0, headBytes.Length);
            await stream.FlushAsync();
        }

        private void FireOnAuthSucceeded()
        {
            if (_callbacks != null && _callbacks.OnAuthSucceeded != null)
            {
                try { _callbacks.OnAuthSucceeded(); } catch { }
            }
        }

        private static string ShortHwid(string hwid)
        {
            if (string.IsNullOrEmpty(hwid)) return "";
            return hwid.Length > 12 ? hwid.Substring(0, 12) + "..." : hwid;
        }

        private static readonly object _dismissLock = new object();

        private static string DismissedAnnouncementsFile
        {
            get { return Path.Combine(TokenVault.ConfigDir, "chat_dismissed_announcements.json"); }
        }

        private static List<string> LoadDismissedAnnouncementKeys()
        {
            lock (_dismissLock)
            {
                try
                {
                    if (!File.Exists(DismissedAnnouncementsFile)) return new List<string>();
                    string raw = File.ReadAllText(DismissedAnnouncementsFile, Encoding.UTF8);
                    var ser = new JavaScriptSerializer();
                    var list = ser.Deserialize<List<string>>(raw);
                    return list ?? new List<string>();
                }
                catch
                {
                    return new List<string>();
                }
            }
        }

        private static List<string> SaveDismissedAnnouncementKey(string key)
        {
            lock (_dismissLock)
            {
                List<string> keys = LoadDismissedAnnouncementKeys();
                if (!string.IsNullOrWhiteSpace(key))
                {
                    string clean = key.Trim();
                    keys.Remove(clean);
                    keys.Add(clean);
                    if (keys.Count > 30)
                    {
                        keys.RemoveRange(0, keys.Count - 30);
                    }
                    try
                    {
                        if (!Directory.Exists(TokenVault.ConfigDir))
                        {
                            Directory.CreateDirectory(TokenVault.ConfigDir);
                        }
                        var ser = new JavaScriptSerializer();
                        File.WriteAllText(DismissedAnnouncementsFile, ser.Serialize(keys), Encoding.UTF8);
                    }
                    catch
                    {
                    }
                }
                return keys;
            }
        }

        private static Dictionary<string, object> SerializeAuthUser(AuthUserInfo user)
        {
            if (user == null) return null;
            List<string> roles = user.Roles != null && user.Roles.Count > 0
                ? new List<string>(user.Roles)
                : new List<string> { user.Role ?? (user.IsOwner ? "dono" : "member") };
            return new Dictionary<string, object>
            {
                { "uid", user.Uid },
                { "username", user.Username ?? "" },
                { "email", user.Email ?? "" },
                { "maskedEmail", user.MaskedEmail ?? "" },
                { "isVerified", user.IsVerified },
                { "isOwner", user.IsOwner },
                { "role", user.Role ?? "member" },
                { "roles", roles },
                { "hasTrustedHwid", user.HasTrustedHwid },
                { "trustedHwidPreview", user.TrustedHwidPreview ?? "" },
                { "inviteUsed", user.InviteUsed ?? "" },
                { "createdAtMs", user.CreatedAtMs },
                { "lastLoginMs", user.LastLoginMs },
                { "updatedAtMs", user.UpdatedAtMs }
            };
        }

        private static Dictionary<string, object> SerializeServerStatus(AuthServerStatus srv)
        {
            if (srv == null) return new Dictionary<string, object>();
            return new Dictionary<string, object>
            {
                { "reachable", srv.Reachable },
                { "hasOwner", srv.HasOwner },
                { "mailConfigured", srv.MailConfigured },
                { "welcomeOnly", srv.WelcomeOnly },
                { "requiresEmailCode", srv.RequiresEmailCode },
                { "serverUrl", srv.ServerUrl ?? AuthGate.DefaultServerUrl },
                { "error", srv.Error ?? "" }
            };
        }

        private static Dictionary<string, object> BuildAuthErrorPayload(AuthResult res, string fallbackError)
        {
            return new Dictionary<string, object>
            {
                { "ok", false },
                { "authenticated", false },
                { "verificationRequired", res != null && res.VerificationRequired },
                { "hwidChanged", res != null && res.HwidChanged },
                { "hwidMismatch", res != null && res.HwidMismatch },
                { "attemptsExhausted", res != null && res.AttemptsExhausted },
                { "challengeId", res != null ? (res.ChallengeId ?? "") : "" },
                { "maskedEmail", res != null ? (res.MaskedEmail ?? "") : "" },
                { "error", (res != null && !string.IsNullOrEmpty(res.Error)) ? res.Error : fallbackError },
                { "retryAfterSeconds", res != null ? res.RetryAfterSeconds : 0 }
            };
        }

        private Dictionary<string, object> BuildAuthSuccessPayload(AuthResult res)
        {
            var payload = new Dictionary<string, object>
            {
                { "ok", true },
                { "authenticated", res != null && res.Authenticated },
                { "verificationRequired", res != null && res.VerificationRequired },
                { "hwidChanged", res != null && res.HwidChanged },
                { "challengeId", res != null ? (res.ChallengeId ?? "") : "" },
                { "maskedEmail", res != null ? (res.MaskedEmail ?? "") : "" },
                { "expiresInSec", res != null ? res.ExpiresInSec : 0 },
                { "user", SerializeAuthUser(res != null ? res.User : null) }
            };
            if (res != null && !string.IsNullOrEmpty(res.DevPreviewCode))
            {
                payload["devPreviewCode"] = res.DevPreviewCode;
            }
            if (res != null && !string.IsNullOrEmpty(res.WelcomeMessage))
            {
                payload["welcomeMessage"] = res.WelcomeMessage;
            }
            if (res != null && res.Authenticated)
            {
                payload["accounts"] = BuildAccountListPayload();
            }
            return payload;
        }

        private static HttpResponsePayload ForwardAdminResponse(AuthApiResponse res)
        {
            if (res == null)
            {
                return Status(502, "Bad Gateway", new Dictionary<string, object>
                {
                    { "ok", false },
                    { "error", "Sem resposta do servidor Auth." }
                });
            }
            Dictionary<string, object> body = res.Data != null
                ? new Dictionary<string, object>(res.Data)
                : new Dictionary<string, object>();
            body["ok"] = res.Ok;
            if (!res.Ok && (!body.ContainsKey("error") || string.IsNullOrEmpty(Convert.ToString(body["error"]))))
            {
                body["error"] = res.Error ?? "Falha no servidor Auth.";
            }
            if (res.Ok)
            {
                return Ok(body);
            }
            int code = res.StatusCode >= 400 ? res.StatusCode : 502;
            string reason = code == 401 ? "Unauthorized" : code == 403 ? "Forbidden" : code == 404 ? "Not Found" : code == 409 ? "Conflict" : "Bad Request";
            return Status(code, reason, body);
        }

        private sealed class HttpRequestParsed
        {
            public string Method;
            public string Path;
            public Dictionary<string, string> Query;
            public Dictionary<string, string> Headers;
            public string Body;
        }

        private sealed class HttpResponsePayload
        {
            public int StatusCode;
            public string ReasonPhrase;
            public Dictionary<string, object> Body;
        }
    }
}
