using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class AudioAiConfig
    {
        public bool AutoListenMissingLyrics { get; set; }
        public string ModelSize { get; set; }
        public string LanguageHint { get; set; }
        public string EngineMode { get; set; }
        public string CloudProvider { get; set; }
        public string CloudApiKey { get; set; }
    }

    public sealed class LyricsFoundNotice
    {
        public string Id { get; set; }
        public string TrackId { get; set; }
        public string TrackName { get; set; }
        public string ArtistName { get; set; }
        public string SourceLabel { get; set; }
        public int LineCount { get; set; }
        public string PreviewLine { get; set; }
        public long CreatedAtMs { get; set; }
    }

    public sealed class AudioAiStatus
    {
        public bool AutoListenMissingLyrics { get; set; }
        public string ModelSize { get; set; }
        public string LanguageHint { get; set; }
        public string EngineMode { get; set; }
        public string CloudProvider { get; set; }
        public bool HasCloudKey { get; set; }
        public bool Installed { get; set; }
        public bool Installing { get; set; }
        public int InstallProgressPct { get; set; }
        public string InstallNote { get; set; }
        public string Phase { get; set; }
        public bool Active { get; set; }
        public string TrackId { get; set; }
        public string TrackName { get; set; }
        public string ArtistName { get; set; }
        public long RecordedMs { get; set; }
        public long TargetDurationMs { get; set; }
        public bool VocalDetected { get; set; }
        public string ResearchSummary { get; set; }
        public string LiveTranscript { get; set; }
        public int FoundCount { get; set; }
        public string Message { get; set; }
        public string ErrorMessage { get; set; }
        public LyricsFoundNotice FoundNotice { get; set; }
    }

    /// <summary>
    /// Motor de Escuta IA & Pesquisa Profunda do EchoStatus:
    /// - Reamostra audio WASAPI Loopback do sistema em 16 kHz PCM 16-bit mono sem FFmpeg.
    /// - Provisiona opcionalmente whisper-cli.exe (ggml-org/whisper.cpp b5907) + modelo multilingual.
    /// - Ouve a musica inteira em background, transcreve em tempo real / passagem completa,
    ///   alinha texto simples se disponivel e dispara notificacao em Chat Box ao concluir.
    /// </summary>
    public sealed class AudioAiEngine : IDisposable
    {
        public const string DefaultWhisperZipUrl = "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip";

        private static readonly byte[] KeyEntropy = Encoding.UTF8.GetBytes("EchoStatus::AudioAi::v1");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        private static readonly Regex HallucinationRegex = new Regex(
            @"^(?:\[.*\]|\(.*\)|♪+|music|musica|música|applause|aplausos|risos|silence|silencio|blank_audio|subtitle.*|legendas.*|amara\.org|obrigado por assistir.*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex WordSplitRegex = new Regex(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);

        private readonly HttpClient _http;
        private readonly LyricsClient _lyrics;
        private readonly object _lock = new object();
        private readonly object _cfgLock = new object();

        private AudioAiConfig _config;
        private AudioAiStatus _status;
        private CancellationTokenSource _sessionCts;
        private CancellationTokenSource _installCts;
        private Task _sessionTask;
        private bool _forceAnalyzeNow;
        private string _activePlainHint;
        private string _activePlainSource;
        private int _peekBusy;
        private volatile bool _disposed;

        private static string _testAiDirOverride;
        private static Func<string, string, string, CancellationToken, Task<List<LyricLine>>> _testTranscribeOverride;
        private static Func<string, CancellationToken, Task<bool>> _testRecorderOverride;

        public Action<string, string, List<LyricLine>> OnLyricsReady { get; set; }
        public Action<LyricsFoundNotice> OnFoundNotice { get; set; }

        public AudioAiEngine(HttpClient http, LyricsClient lyrics)
        {
            _http = http ?? new HttpClient();
            _lyrics = lyrics;
            _config = LoadConfigInternal();
            _status = BuildInitialStatus();
        }

        public static string ConfigFilePath
        {
            get { return Path.Combine(TokenVault.ConfigDir, "audio_ai.json"); }
        }

        public static string AiRootDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(_testAiDirOverride)) return _testAiDirOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EchoStatus", "ai");
            }
        }

        public static void OverrideAiDirForTests(string dir)
        {
            _testAiDirOverride = dir;
        }

        public static void OverrideTranscribeRunnerForTests(Func<string, string, string, CancellationToken, Task<List<LyricLine>>> runner)
        {
            _testTranscribeOverride = runner;
        }

        public static void OverrideLoopbackRecorderForTests(Func<string, CancellationToken, Task<bool>> recorder)
        {
            _testRecorderOverride = recorder;
        }

        private AudioAiStatus BuildInitialStatus()
        {
            AudioAiConfig c = GetConfig();
            return new AudioAiStatus
            {
                AutoListenMissingLyrics = c.AutoListenMissingLyrics,
                ModelSize = c.ModelSize,
                LanguageHint = c.LanguageHint,
                EngineMode = c.EngineMode,
                CloudProvider = c.CloudProvider,
                HasCloudKey = !string.IsNullOrEmpty(c.CloudApiKey),
                Installed = IsLocalWhisperReady(c.ModelSize),
                Phase = "idle",
                Message = "Pronto para pesquisar e ouvir musicas sem letra sincronizada."
            };
        }

        public static string GetModelUrl(string modelSize)
        {
            string s = NormalizeModelSize(modelSize);
            return string.Format("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-{0}.bin", s);
        }

        public static string GetModelFileName(string modelSize)
        {
            return string.Format("ggml-{0}.bin", NormalizeModelSize(modelSize));
        }

        public static string NormalizeModelSize(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "tiny" || s == "small") return s;
            return "base";
        }

        public static string NormalizeLanguageHint(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "pt" || s == "en" || s == "es" || s == "zh" || s == "ja" || s == "ko") return s;
            return "auto";
        }

        public static string GetWhisperCliPath()
        {
            string binDir = Path.Combine(AiRootDirectory, "bin");
            if (!Directory.Exists(binDir)) return null;
            string direct = Path.Combine(binDir, "Release", "whisper-cli.exe");
            if (File.Exists(direct)) return direct;
            string rootDirect = Path.Combine(binDir, "whisper-cli.exe");
            if (File.Exists(rootDirect)) return rootDirect;
            try
            {
                string[] hits = Directory.GetFiles(binDir, "whisper-cli.exe", SearchOption.AllDirectories);
                return hits.Length > 0 ? hits[0] : null;
            }
            catch
            {
                return null;
            }
        }

        public static string GetModelPath(string modelSize)
        {
            return Path.Combine(AiRootDirectory, "models", GetModelFileName(modelSize));
        }

        public static bool IsLocalWhisperReady(string modelSize)
        {
            string cli = GetWhisperCliPath();
            string mod = GetModelPath(modelSize);
            return !string.IsNullOrEmpty(cli) && File.Exists(cli) && File.Exists(mod) && new FileInfo(mod).Length > 1024 * 1024;
        }

        public AudioAiConfig GetConfig()
        {
            lock (_cfgLock)
            {
                return new AudioAiConfig
                {
                    AutoListenMissingLyrics = _config.AutoListenMissingLyrics,
                    ModelSize = _config.ModelSize,
                    LanguageHint = _config.LanguageHint,
                    EngineMode = _config.EngineMode,
                    CloudProvider = _config.CloudProvider,
                    CloudApiKey = _config.CloudApiKey
                };
            }
        }

        public AudioAiStatus GetStatus()
        {
            lock (_lock)
            {
                AudioAiConfig c = GetConfig();
                return new AudioAiStatus
                {
                    AutoListenMissingLyrics = c.AutoListenMissingLyrics,
                    ModelSize = c.ModelSize,
                    LanguageHint = c.LanguageHint,
                    EngineMode = c.EngineMode,
                    CloudProvider = c.CloudProvider,
                    HasCloudKey = !string.IsNullOrEmpty(c.CloudApiKey),
                    Installed = IsLocalWhisperReady(c.ModelSize),
                    Installing = _status.Installing,
                    InstallProgressPct = _status.InstallProgressPct,
                    InstallNote = _status.InstallNote ?? "",
                    Phase = _status.Phase ?? "idle",
                    Active = _status.Active,
                    TrackId = _status.TrackId ?? "",
                    TrackName = _status.TrackName ?? "",
                    ArtistName = _status.ArtistName ?? "",
                    RecordedMs = _status.RecordedMs,
                    TargetDurationMs = _status.TargetDurationMs,
                    VocalDetected = _status.VocalDetected,
                    ResearchSummary = _status.ResearchSummary ?? "",
                    LiveTranscript = _status.LiveTranscript ?? "",
                    FoundCount = _status.FoundCount,
                    Message = _status.Message ?? "",
                    ErrorMessage = _status.ErrorMessage ?? "",
                    FoundNotice = _status.FoundNotice != null
                        ? new LyricsFoundNotice
                        {
                            Id = _status.FoundNotice.Id,
                            TrackId = _status.FoundNotice.TrackId,
                            TrackName = _status.FoundNotice.TrackName,
                            ArtistName = _status.FoundNotice.ArtistName,
                            SourceLabel = _status.FoundNotice.SourceLabel,
                            LineCount = _status.FoundNotice.LineCount,
                            PreviewLine = _status.FoundNotice.PreviewLine,
                            CreatedAtMs = _status.FoundNotice.CreatedAtMs
                        }
                        : null
                };
            }
        }

        public AudioAiConfig UpdateConfig(
            bool? autoListen,
            string modelSize,
            string langHint,
            string engineMode,
            string cloudProvider,
            string rawCloudApiKey,
            bool clearCloudKey = false)
        {
            lock (_cfgLock)
            {
                if (autoListen.HasValue) _config.AutoListenMissingLyrics = autoListen.Value;
                if (!string.IsNullOrWhiteSpace(modelSize)) _config.ModelSize = NormalizeModelSize(modelSize);
                if (!string.IsNullOrWhiteSpace(langHint)) _config.LanguageHint = NormalizeLanguageHint(langHint);
                if (!string.IsNullOrWhiteSpace(engineMode))
                {
                    string em = engineMode.Trim().ToLowerInvariant();
                    _config.EngineMode = em == "cloud" ? "cloud" : "local";
                }
                if (!string.IsNullOrWhiteSpace(cloudProvider))
                {
                    string cp = cloudProvider.Trim().ToLowerInvariant();
                    _config.CloudProvider = (cp == "openai" || cp == "gemini") ? cp : "groq";
                }
                if (clearCloudKey)
                {
                    _config.CloudApiKey = "";
                }
                else if (!string.IsNullOrWhiteSpace(rawCloudApiKey))
                {
                    _config.CloudApiKey = rawCloudApiKey.Trim();
                }
                SaveConfigInternal(_config);
            }
            lock (_lock)
            {
                _status.Installed = IsLocalWhisperReady(_config.ModelSize);
            }
            return GetConfig();
        }

        public void DismissFoundNotice(string noticeId)
        {
            lock (_lock)
            {
                if (_status.FoundNotice != null &&
                    (string.IsNullOrEmpty(noticeId) || string.Equals(_status.FoundNotice.Id, noticeId, StringComparison.Ordinal)))
                {
                    _status.FoundNotice = null;
                }
            }
        }

        public bool CanTranscribeWithAi()
        {
            if (_testTranscribeOverride != null) return true;
            AudioAiConfig cfg = GetConfig();
            if (cfg.EngineMode == "cloud" && !string.IsNullOrEmpty(cfg.CloudApiKey)) return true;
            return IsLocalWhisperReady(cfg.ModelSize);
        }

        public Task<bool> StartInstallLocalWhisperAsync(string modelSizeOverride = null)
        {
            if (!string.IsNullOrWhiteSpace(modelSizeOverride))
            {
                UpdateConfig(null, modelSizeOverride, null, "local", null, null, false);
            }
            lock (_lock)
            {
                if (_status.Installing) return Task.FromResult(false);
                _status.Installing = true;
                _status.InstallProgressPct = 0;
                _status.InstallNote = "Preparando download do motor Whisper AI...";
                _status.ErrorMessage = "";
                _installCts = new CancellationTokenSource();
            }

            AudioAiConfig cfg = GetConfig();
            CancellationToken ct = _installCts.Token;
            Task ignored = Task.Run(async delegate
            {
                try
                {
                    string root = AiRootDirectory;
                    string binDir = Path.Combine(root, "bin");
                    string modelsDir = Path.Combine(root, "models");
                    Directory.CreateDirectory(binDir);
                    Directory.CreateDirectory(modelsDir);

                    if (string.IsNullOrEmpty(GetWhisperCliPath()))
                    {
                        string zipPath = Path.Combine(root, "whisper-bin-x64.zip.part");
                        SetInstallProgress(5, "Baixando motor Whisper Windows x64 (~8.7 MB)...");
                        await DownloadFileWithProgressAsync(DefaultWhisperZipUrl, zipPath, 5, 35, "Baixando Whisper...", ct);
                        SetInstallProgress(38, "Descompactando binarios do Whisper...");
                        using (var arch = ZipFile.OpenRead(zipPath))
                        {
                            string fullDest = Path.GetFullPath(binDir);
                            foreach (ZipArchiveEntry entry in arch.Entries)
                            {
                                string destPath = Path.GetFullPath(Path.Combine(fullDest, entry.FullName));
                                if (!destPath.StartsWith(fullDest + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                                if (string.IsNullOrEmpty(entry.Name))
                                {
                                    Directory.CreateDirectory(destPath);
                                    continue;
                                }
                                Directory.CreateDirectory(Path.GetDirectoryName(destPath));
                                entry.ExtractToFile(destPath, true);
                            }
                        }
                        try { File.Delete(zipPath); } catch { }
                    }

                    string modPath = GetModelPath(cfg.ModelSize);
                    if (!File.Exists(modPath) || new FileInfo(modPath).Length < 1024 * 1024)
                    {
                        string modPart = modPath + ".part";
                        SetInstallProgress(40, string.Format("Baixando modelo {0} multilingual...", cfg.ModelSize));
                        await DownloadFileWithProgressAsync(
                            GetModelUrl(cfg.ModelSize),
                            modPart,
                            40,
                            98,
                            string.Format("Baixando modelo ggml-{0}.bin...", cfg.ModelSize),
                            ct);
                        if (File.Exists(modPath)) File.Delete(modPath);
                        File.Move(modPart, modPath);
                    }

                    lock (_lock)
                    {
                        _status.Installing = false;
                        _status.InstallProgressPct = 100;
                        _status.Installed = IsLocalWhisperReady(cfg.ModelSize);
                        _status.InstallNote = "Motor Whisper IA instalado e pronto para ouvir musicas!";
                    }
                    ConsoleUi.Log(string.Format("IA Local Whisper ({0}) instalada com sucesso.", cfg.ModelSize));
                }
                catch (Exception ex)
                {
                    lock (_lock)
                    {
                        _status.Installing = false;
                        _status.InstallProgressPct = 0;
                        _status.InstallNote = "";
                        _status.ErrorMessage = "Falha ao instalar Whisper: " + ex.Message;
                    }
                    ErrorLogger.LogError("AudioAiEngine", "Erro instalando Whisper", ex);
                }
            });
            return Task.FromResult(true);
        }

        private void SetInstallProgress(int pct, string note)
        {
            lock (_lock)
            {
                _status.InstallProgressPct = Math.Max(0, Math.Min(100, pct));
                _status.InstallNote = note ?? "";
            }
        }

        private async Task DownloadFileWithProgressAsync(string url, string destFile, int pctFrom, int pctTo, string label, CancellationToken ct)
        {
            using (var res = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                res.EnsureSuccessStatusCode();
                long total = res.Content.Headers.ContentLength ?? -1L;
                using (var src = await res.Content.ReadAsStreamAsync())
                using (var dst = new FileStream(destFile, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[65536];
                    long copied = 0;
                    int n;
                    while ((n = await src.ReadAsync(buf, 0, buf.Length, ct)) > 0)
                    {
                        await dst.WriteAsync(buf, 0, n, ct);
                        copied += n;
                        if (total > 0)
                        {
                            int pct = pctFrom + (int)Math.Round(((double)copied / total) * (pctTo - pctFrom));
                            SetInstallProgress(pct, string.Format("{0} ({1} / {2} MB)",
                                label,
                                Math.Round(copied / 1048576.0, 1),
                                Math.Round(total / 1048576.0, 1)));
                        }
                    }
                }
            }
        }

        public void StartForTrack(
            string trackId,
            string trackName,
            string artistName,
            long durationMs,
            string existingPlainLyrics = null,
            string existingPlainSource = null,
            bool manualTrigger = false)
        {
            if (_disposed || string.IsNullOrWhiteSpace(trackName)) return;
            AudioAiConfig cfg = GetConfig();
            if (!manualTrigger && !cfg.AutoListenMissingLyrics) return;

            string curTrack;
            bool alreadyActive;
            bool shouldFinalizePrevious = false;
            Task prevTask = null;
            lock (_lock)
            {
                curTrack = _status.TrackId ?? "";
                alreadyActive = _status.Active && string.Equals(curTrack, trackId ?? "", StringComparison.Ordinal);
                if (!manualTrigger && alreadyActive) return;
                if (_status.Active && _status.Phase == "listening" && _status.RecordedMs >= 18000)
                {
                    shouldFinalizePrevious = true;
                    _forceAnalyzeNow = true;
                    prevTask = _sessionTask;
                }
            }

            if (shouldFinalizePrevious && prevTask != null)
            {
                // Deixa a faixa anterior fechar o WAV e concluir transcricao em background em vez de descarta-la
                try { prevTask.Wait(1500); } catch { }
            }

            StopCurrentSession(true);

            var cts = new CancellationTokenSource();
            lock (_lock)
            {
                _sessionCts = cts;
                _forceAnalyzeNow = false;
                _activePlainHint = existingPlainLyrics ?? "";
                _activePlainSource = existingPlainSource ?? "";
                _status.Active = true;
                _status.Phase = "researching";
                _status.TrackId = trackId ?? "";
                _status.TrackName = trackName;
                _status.ArtistName = artistName ?? "";
                _status.RecordedMs = 0;
                _status.TargetDurationMs = Math.Max(0, durationMs);
                _status.VocalDetected = false;
                _status.ResearchSummary = "Pesquisando metadados e fontes alternativas...";
                _status.LiveTranscript = "";
                _status.FoundCount = 0;
                _status.ErrorMessage = "";
                _status.Message = string.Format("Pesquisando e preparando escuta de \"{0}\"...", trackName);
            }

            _sessionTask = Task.Run(() => RunTrackAiPipelineAsync(trackId ?? "", trackName, artistName ?? "", durationMs, manualTrigger, cts.Token));
        }

        public void NotifyTrackProgress(string trackId, long progressMs, long durationMs)
        {
            lock (_lock)
            {
                if (!_status.Active || !string.Equals(_status.TrackId, trackId ?? "", StringComparison.Ordinal)) return;
                if (durationMs > _status.TargetDurationMs) _status.TargetDurationMs = durationMs;
                if (_status.Phase == "listening" && durationMs > 25000 && progressMs >= durationMs - 2500 && _status.RecordedMs >= 18000)
                {
                    _forceAnalyzeNow = true;
                }
            }
        }

        public void RequestAnalyzeNow()
        {
            lock (_lock)
            {
                if (_status.Active)
                {
                    _forceAnalyzeNow = true;
                }
            }
        }

        public void StopCurrentSession(bool cancelOnly = true)
        {
            CancellationTokenSource cts;
            Task t;
            lock (_lock)
            {
                cts = _sessionCts;
                t = _sessionTask;
                _sessionCts = null;
                _sessionTask = null;
                if (cancelOnly)
                {
                    _status.Active = false;
                    if (_status.Phase == "researching" || _status.Phase == "listening")
                    {
                        _status.Phase = "idle";
                    }
                }
            }
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
            if (t != null)
            {
                try { t.Wait(1000); } catch { }
            }
        }

        private async Task RunTrackAiPipelineAsync(
            string trackId,
            string trackName,
            string artistName,
            long durationMs,
            bool manualTrigger,
            CancellationToken ct)
        {
            string tempWav = Path.Combine(Path.GetTempPath(), "echo-ai-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                // Fase 1: Pesquisa Profunda em metadados + todas as fontes publicas
                DeepResearchResult deep = null;
                if (_lyrics != null)
                {
                    deep = await _lyrics.DeepMusicResearchAsync(trackId, trackName, artistName, durationMs, ct);
                }
                if (ct.IsCancellationRequested) return;

                if (deep != null)
                {
                    lock (_lock)
                    {
                        _status.ResearchSummary = deep.Summary ?? "";
                        if (deep.OfficialDurationMs > _status.TargetDurationMs)
                        {
                            _status.TargetDurationMs = deep.OfficialDurationMs;
                        }
                        if (deep.FoundPlain && string.IsNullOrWhiteSpace(_activePlainHint))
                        {
                            _activePlainHint = deep.PlainLyrics;
                            _activePlainSource = deep.PlainSource ?? "Pesquisa Profunda";
                        }
                    }

                    if (deep.FoundSynced)
                    {
                        PublishFoundLyrics(trackId, trackName, artistName, deep.SyncedSource ?? "Pesquisa Profunda", deep.SyncedLines);
                        return;
                    }
                }

                // Se usuario manualmente acionou e motor Whisper nao estiver instalado ainda, tenta instalar automaticamente
                AudioAiConfig cfg = GetConfig();
                if (!CanTranscribeWithAi() && manualTrigger && cfg.EngineMode == "local")
                {
                    lock (_lock)
                    {
                        _status.Phase = "installing";
                        _status.Message = "Baixando Whisper Local pela primeira vez para ouvir a musica...";
                    }
                    await StartInstallLocalWhisperAsync(cfg.ModelSize);
                    for (int w = 0; w < 240 && !ct.IsCancellationRequested; w++)
                    {
                        AudioAiStatus snap = GetStatus();
                        if (!snap.Installing) break;
                        await Task.Delay(500, ct);
                    }
                }

                if (ct.IsCancellationRequested) return;

                if (!CanTranscribeWithAi())
                {
                    lock (_lock)
                    {
                        _status.Active = false;
                        _status.Phase = "idle";
                        _status.Message = string.IsNullOrEmpty(_activePlainHint)
                            ? "Pesquisa Profunda concluida sem letra sincronizada. Instale o Whisper IA local (1 clique) ou adicione chave Groq/OpenAI para transcrever ouvindo o audio."
                            : "Pesquisa Profunda encontrou texto sem tempo (" + _activePlainSource + "). Instale o Whisper IA local para sincronizar ouvindo a musica inteira!";
                    }
                    return;
                }

                // Fase 2: Ouvir a musica inteira via WASAPI Loopback (16 kHz mono WAV) + peek ao vivo a cada ~12s
                lock (_lock)
                {
                    _status.Phase = "listening";
                    _status.Message = "Ouvindo a musica pelo audio do PC (aguardando encerrar faixa ou clique Analisar Agora)...";
                }

                long effectiveTargetMs = Math.Max(durationMs, deep != null ? deep.OfficialDurationMs : 0);
                long maxCapMs = effectiveTargetMs > 15000 ? Math.Min(420000L, effectiveTargetMs + 6000L) : 240000L;
                long lastPeekAtMs = 0;

                bool recordedOk;
                if (_testRecorderOverride != null)
                {
                    recordedOk = await _testRecorderOverride(tempWav, ct);
                    if (recordedOk && File.Exists(tempWav))
                    {
                        long wavBytes = new FileInfo(tempWav).Length;
                        long recSimMs = Math.Max(18000L, (long)((Math.Max(0, wavBytes - 44) / 2.0) / 16.0));
                        lock (_lock)
                        {
                            _status.RecordedMs = recSimMs;
                            _status.VocalDetected = true;
                        }
                    }
                }
                else
                {
                    recordedOk = await RecordLoopback16kAsync(tempWav, maxCapMs, delegate(long recMs, bool vocalNow, string partialSlicePath)
                    {
                        lock (_lock)
                        {
                            _status.RecordedMs = recMs;
                            _status.VocalDetected = vocalNow;
                        }

                        if (!string.IsNullOrEmpty(partialSlicePath) && recMs - lastPeekAtMs >= 12000 && vocalNow)
                        {
                            if (Interlocked.CompareExchange(ref _peekBusy, 1, 0) == 0)
                            {
                                lastPeekAtMs = recMs;
                                string sliceCopy = partialSlicePath;
                                Task ignoredPeek = Task.Run(async delegate
                                {
                                    try
                                    {
                                        var sliceLines = await TranscribeWavWithConfiguredEngineAsync(sliceCopy, trackName, artistName, cfg, ct);
                                        if (sliceLines != null && sliceLines.Count > 0)
                                        {
                                            string lastTxt = sliceLines[sliceLines.Count - 1].Text;
                                            lock (_lock)
                                            {
                                                _status.LiveTranscript = lastTxt;
                                            }
                                        }
                                    }
                                    catch
                                    {
                                    }
                                    finally
                                    {
                                        Interlocked.Exchange(ref _peekBusy, 0);
                                        try { File.Delete(sliceCopy); } catch { }
                                    }
                                });
                            }
                            else
                            {
                                try { File.Delete(partialSlicePath); } catch { }
                            }
                        }
                        else if (!string.IsNullOrEmpty(partialSlicePath))
                        {
                            try { File.Delete(partialSlicePath); } catch { }
                        }
                        return Task.FromResult(true);
                    }, ct);
                }

                if (ct.IsCancellationRequested || !recordedOk || !File.Exists(tempWav) || new FileInfo(tempWav).Length < 32000)
                {
                    lock (_lock)
                    {
                        _status.Active = false;
                        _status.Phase = "idle";
                        _status.Message = "Captura insuficiente de audio para transcrever.";
                    }
                    return;
                }

                // Fase 3: Analise completa da musica inteira + alinhamento com texto pesquisado (se houver)
                lock (_lock)
                {
                    _status.Phase = "analyzing";
                    _status.Message = "Analisando o audio completo da musica com IA e sincronizando versos...";
                }

                List<LyricLine> aiLines = await TranscribeWavWithConfiguredEngineAsync(tempWav, trackName, artistName, cfg, ct);
                aiLines = FilterWhisperLines(aiLines);

                string plainHint;
                string plainSrc;
                lock (_lock)
                {
                    plainHint = _activePlainHint;
                    plainSrc = _activePlainSource;
                }

                List<LyricLine> finalLines = aiLines;
                string finalSource = cfg.EngineMode == "cloud" ? ("IA " + cfg.CloudProvider.ToUpperInvariant()) : "IA Whisper";
                if (!string.IsNullOrWhiteSpace(plainHint) && aiLines != null && aiLines.Count > 0)
                {
                    var aligned = AlignPlainLyricsToWhisperSegments(plainHint, aiLines);
                    if (aligned.Count > 0)
                    {
                        finalLines = aligned;
                        finalSource = string.IsNullOrEmpty(plainSrc) ? "IA Sync" : (plainSrc + " + IA Sync");
                    }
                }

                if (finalLines != null && finalLines.Count > 0)
                {
                    PublishFoundLyrics(trackId, trackName, artistName, finalSource, finalLines);
                }
                else
                {
                    lock (_lock)
                    {
                        _status.Active = false;
                        _status.Phase = "idle";
                        _status.Message = "A IA ouviu o audio, mas nao identificou versos claros nesta faixa (pode ser apenas instrumental).";
                    }
                }
            }
            catch (OperationCanceledException)
            {
                lock (_lock)
                {
                    _status.Active = false;
                    _status.Phase = "idle";
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("AudioAiEngine", "Erro no pipeline Audio IA", ex);
                lock (_lock)
                {
                    _status.Active = false;
                    _status.Phase = "error";
                    _status.ErrorMessage = ex.Message;
                    _status.Message = "Erro durante analise IA: " + ex.Message;
                }
            }
            finally
            {
                try { if (File.Exists(tempWav)) File.Delete(tempWav); } catch { }
            }
        }

        private void PublishFoundLyrics(string trackId, string trackName, string artistName, string sourceLabel, List<LyricLine> lines)
        {
            if (lines == null || lines.Count == 0) return;

            // Persiste no CustomLyricsStore para que todas as proximas execucoes da faixa carreguem em 0ms
            var lrcSb = new StringBuilder();
            foreach (LyricLine l in lines)
            {
                TimeSpan ts = TimeSpan.FromMilliseconds(Math.Max(0, l.TimeMs));
                string txt = string.IsNullOrWhiteSpace(l.Text) ? "[instrumental]" : l.Text.Trim();
                lrcSb.AppendFormat(CultureInfo.InvariantCulture, "[{0:00}:{1:00}.{2:00}] {3}\n",
                    (int)ts.TotalMinutes, ts.Seconds, ts.Milliseconds / 10, txt);
            }
            CustomLyricsStore.Save(trackId, trackName, artistName, sourceLabel ?? "IA", true, lrcSb.ToString());
            if (_lyrics != null) _lyrics.InvalidateCache(trackId);

            string preview = "";
            foreach (LyricLine l in lines)
            {
                if (!string.IsNullOrWhiteSpace(l.Text) && !LyricsClient.IsInstrumentalText(l.Text))
                {
                    preview = l.Text.Trim();
                    break;
                }
            }

            var notice = new LyricsFoundNotice
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 12),
                TrackId = trackId ?? "",
                TrackName = trackName ?? "",
                ArtistName = artistName ?? "",
                SourceLabel = sourceLabel ?? "IA",
                LineCount = lines.Count,
                PreviewLine = preview,
                CreatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            lock (_lock)
            {
                _status.Active = false;
                _status.Phase = "found";
                _status.FoundCount = lines.Count;
                _status.Message = string.Format("Achou a letra de \"{0}\" ({1} versos via {2})!", trackName, lines.Count, sourceLabel);
                _status.FoundNotice = notice;
            }

            ConsoleUi.Log(string.Format("IA concluiu escuta: achei a letra de \"{0}\" ({1} versos via {2})!", trackName, lines.Count, sourceLabel));
            try
            {
                if (OnLyricsReady != null) OnLyricsReady(trackId, sourceLabel, lines);
            }
            catch
            {
            }
            try
            {
                if (OnFoundNotice != null) OnFoundNotice(notice);
            }
            catch
            {
            }
        }

        private async Task<bool> RecordLoopback16kAsync(
            string destWavPath,
            long maxRecordMs,
            Func<long, bool, string, Task> onSliceTick,
            CancellationToken ct)
        {
            AudioRecorderCmd.IMMDeviceEnumerator enumerator = null;
            AudioRecorderCmd.IMMDevice device = null;
            AudioRecorderCmd.IAudioClient client = null;
            AudioRecorderCmd.IAudioCaptureClient capture = null;
            IntPtr pMixFmt = IntPtr.Zero;

            try
            {
                enumerator = (AudioRecorderCmd.IMMDeviceEnumerator)new AudioRecorderCmd.MMDeviceEnumeratorCom();
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return false;

                Guid iidClient = typeof(AudioRecorderCmd.IAudioClient).GUID;
                object clientObj;
                if (device.Activate(ref iidClient, 23, IntPtr.Zero, out clientObj) != 0) return false;
                client = clientObj as AudioRecorderCmd.IAudioClient;
                if (client == null || client.GetMixFormat(out pMixFmt) != 0 || pMixFmt == IntPtr.Zero) return false;

                ushort wFormatTag = (ushort)Marshal.ReadInt16(pMixFmt, 0);
                short nChannels = Marshal.ReadInt16(pMixFmt, 2);
                int nSamplesPerSec = Marshal.ReadInt32(pMixFmt, 4);
                short nBlockAlign = Marshal.ReadInt16(pMixFmt, 12);
                short wBitsPerSample = Marshal.ReadInt16(pMixFmt, 14);
                bool isFloat = (wFormatTag == 3) || (wFormatTag == 0xFFFE && wBitsPerSample == 32);

                const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
                if (client.Initialize(0, AUDCLNT_STREAMFLAGS_LOOPBACK, 10000000L, 0, pMixFmt, IntPtr.Zero) != 0) return false;

                Guid iidCap = typeof(AudioRecorderCmd.IAudioCaptureClient).GUID;
                object capObj;
                if (client.GetService(ref iidCap, out capObj) != 0) return false;
                capture = capObj as AudioRecorderCmd.IAudioCaptureClient;
                if (capture == null || client.Start() != 0) return false;

                uint dataBytes = 0;
                var rollingPcm = new List<byte>(16000 * 2 * 12);
                long recordedMs = 0;
                double phaseAcc = 0;
                double prevRms = 0, sBass = 0, sMid = 0, sVocal = 0, sFlux = 0, sBeat = 0;
                byte[] rawBuf = new byte[65536];
                var sw = Stopwatch.StartNew();

                using (var fs = new FileStream(destWavPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                using (var bw = new BinaryWriter(fs, Encoding.ASCII))
                {
                    WriteWavHeader(bw, 16000, 1, 16, 0);

                    while (!ct.IsCancellationRequested)
                    {
                        bool stopNow;
                        lock (_lock) stopNow = _forceAnalyzeNow;
                        if (stopNow || sw.ElapsedMilliseconds >= maxRecordMs) break;

                        int nextPacket = 0;
                        capture.GetNextPacketSize(out nextPacket);
                        if (nextPacket == 0)
                        {
                            await Task.Delay(25, ct);
                            continue;
                        }

                        float[] vocalMono = new float[2048];
                        int vocalCount = 0;

                        while (nextPacket > 0)
                        {
                            IntPtr pData;
                            int framesRead, flags;
                            long devPos, qpcPos;
                            if (capture.GetBuffer(out pData, out framesRead, out flags, out devPos, out qpcPos) != 0) break;

                            try
                            {
                                bool silentFlag = (flags & 2) != 0 || pData == IntPtr.Zero;
                                int inBytes = framesRead * Math.Max(1, (int)nBlockAlign);
                                byte[] pcm16;

                                if (silentFlag || framesRead <= 0)
                                {
                                    int outSamples = Math.Max(1, (int)Math.Round(framesRead * (16000.0 / Math.Max(8000, nSamplesPerSec))));
                                    pcm16 = new byte[outSamples * 2];
                                }
                                else
                                {
                                    if (inBytes > rawBuf.Length) rawBuf = new byte[inBytes];
                                    Marshal.Copy(pData, rawBuf, 0, inBytes);
                                    pcm16 = ResamplePcmTo16kMonoBytes(
                                        rawBuf,
                                        inBytes,
                                        nSamplesPerSec,
                                        nChannels,
                                        nBlockAlign,
                                        wBitsPerSample,
                                        isFloat,
                                        ref phaseAcc);
                                }

                                fs.Write(pcm16, 0, pcm16.Length);
                                dataBytes += (uint)pcm16.Length;
                                recordedMs = (long)((dataBytes / 2.0) / 16.0);

                                for (int i = 0; i < pcm16.Length; i++) rollingPcm.Add(pcm16[i]);
                                if (rollingPcm.Count > 16000 * 2 * 12)
                                {
                                    rollingPcm.RemoveRange(0, rollingPcm.Count - 16000 * 2 * 12);
                                }

                                int sampleCnt = pcm16.Length / 2;
                                if (vocalCount + sampleCnt <= vocalMono.Length)
                                {
                                    for (int s = 0; s < sampleCnt; s++)
                                    {
                                        short sv = (short)(pcm16[s * 2] | (pcm16[s * 2 + 1] << 8));
                                        vocalMono[vocalCount++] = sv / 32768f;
                                    }
                                }
                            }
                            finally
                            {
                                capture.ReleaseBuffer(framesRead);
                            }

                            capture.GetNextPacketSize(out nextPacket);
                        }

                        AudioPulseMonitor.ComputeBandsFromMono(vocalMono, vocalCount, ref prevRms, ref sBass, ref sMid, ref sVocal, ref sFlux, ref sBeat);
                        bool hasVocalEnergy = prevRms > 0.015 && (sVocal > 0.14 || sMid > 0.16);

                        string slicePath = null;
                        if (rollingPcm.Count >= 16000 * 2 * 10 && hasVocalEnergy)
                        {
                            slicePath = Path.Combine(Path.GetTempPath(), "echo-ai-slice-" + Guid.NewGuid().ToString("N") + ".wav");
                            WriteWavFile(slicePath, rollingPcm.ToArray(), 16000, 1, 16);
                        }
                        if (onSliceTick != null)
                        {
                            await onSliceTick(recordedMs, hasVocalEnergy, slicePath);
                        }
                    }

                    try { client.Stop(); } catch { }
                    fs.Seek(4, SeekOrigin.Begin);
                    bw.Write((uint)(36 + dataBytes));
                    fs.Seek(40, SeekOrigin.Begin);
                    bw.Write(dataBytes);
                }

                return dataBytes >= 32000;
            }
            finally
            {
                if (pMixFmt != IntPtr.Zero) Marshal.FreeCoTaskMem(pMixFmt);
                if (capture != null) Marshal.ReleaseComObject(capture);
                if (client != null) Marshal.ReleaseComObject(client);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        private async Task<List<LyricLine>> TranscribeWavWithConfiguredEngineAsync(
            string wavPath,
            string trackName,
            string artistName,
            AudioAiConfig cfg,
            CancellationToken ct)
        {
            if (_testTranscribeOverride != null)
            {
                return await _testTranscribeOverride(wavPath, trackName, artistName, ct);
            }

            if (cfg.EngineMode == "cloud" && !string.IsNullOrEmpty(cfg.CloudApiKey))
            {
                return await TranscribeCloudApiAsync(wavPath, cfg, ct);
            }
            return await TranscribeLocalWhisperAsync(wavPath, trackName, artistName, cfg, ct);
        }

        private async Task<List<LyricLine>> TranscribeLocalWhisperAsync(
            string wavPath,
            string trackName,
            string artistName,
            AudioAiConfig cfg,
            CancellationToken ct)
        {
            string cli = GetWhisperCliPath();
            string mod = GetModelPath(cfg.ModelSize);
            if (string.IsNullOrEmpty(cli) || !File.Exists(cli) || !File.Exists(mod))
            {
                return new List<LyricLine>();
            }

            string outBase = Path.Combine(Path.GetTempPath(), "echo-wout-" + Guid.NewGuid().ToString("N"));
            string outLrc = outBase + ".lrc";
            try
            {
                int threads = Math.Max(2, Math.Min(8, Environment.ProcessorCount / 2));
                string lang = NormalizeLanguageHint(cfg.LanguageHint);
                string prompt = SanitizeCliPrompt(string.IsNullOrWhiteSpace(artistName) ? trackName : (trackName + " - " + artistName));

                var argsSb = new StringBuilder();
                argsSb.Append("-m \"").Append(mod).Append("\" ");
                argsSb.Append("-f \"").Append(wavPath).Append("\" ");
                argsSb.Append("-l ").Append(lang).Append(" ");
                argsSb.Append("-t ").Append(threads.ToString(CultureInfo.InvariantCulture)).Append(" ");
                argsSb.Append("-ml 55 -sow -sns -np -olrc ");
                if (!string.IsNullOrEmpty(prompt))
                {
                    argsSb.Append("--prompt \"").Append(prompt).Append("\" ");
                }
                argsSb.Append("-of \"").Append(outBase).Append("\"");

                var psi = new ProcessStartInfo
                {
                    FileName = cli,
                    Arguments = argsSb.ToString(),
                    WorkingDirectory = Path.GetDirectoryName(cli),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return new List<LyricLine>();
                    using (ct.Register(delegate { try { if (!proc.HasExited) proc.Kill(); } catch { } }))
                    {
                        await Task.Run(delegate { proc.WaitForExit(95000); }, ct);
                    }
                    if (!proc.HasExited)
                    {
                        try { proc.Kill(); } catch { }
                    }
                }

                if (File.Exists(outLrc))
                {
                    string rawLrc = File.ReadAllText(outLrc, Encoding.UTF8);
                    return LyricsClient.ParseLrc(rawLrc);
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("AudioAiEngine", "Erro executando whisper-cli.exe", ex);
            }
            finally
            {
                try { if (File.Exists(outLrc)) File.Delete(outLrc); } catch { }
            }
            return new List<LyricLine>();
        }

        private async Task<List<LyricLine>> TranscribeCloudApiAsync(string wavPath, AudioAiConfig cfg, CancellationToken ct)
        {
            if (cfg.CloudProvider == "gemini")
            {
                return await TranscribeGeminiAudioAsync(wavPath, cfg.CloudApiKey, ct);
            }

            string endpoint = cfg.CloudProvider == "openai"
                ? "https://api.openai.com/v1/audio/transcriptions"
                : "https://api.groq.com/openai/v1/audio/transcriptions";
            string model = cfg.CloudProvider == "openai" ? "whisper-1" : "whisper-large-v3-turbo";

            byte[] wavBytes = File.ReadAllBytes(wavPath);
            using (var form = new MultipartFormDataContent())
            {
                var fileContent = new ByteArrayContent(wavBytes);
                fileContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
                form.Add(fileContent, "file", "track.wav");
                form.Add(new StringContent(model), "model");
                form.Add(new StringContent("verbose_json"), "response_format");
                string lang = NormalizeLanguageHint(cfg.LanguageHint);
                if (lang != "auto") form.Add(new StringContent(lang), "language");

                var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.CloudApiKey);
                req.Content = form;

                using (var res = await _http.SendAsync(req, ct))
                {
                    if (!res.IsSuccessStatusCode) return new List<LyricLine>();
                    string body = await res.Content.ReadAsStringAsync();
                    var root = Json.Deserialize<Dictionary<string, object>>(body);
                    var segs = root != null && root.ContainsKey("segments") ? root["segments"] as ArrayList : null;
                    var list = new List<LyricLine>();
                    if (segs != null)
                    {
                        foreach (object o in segs)
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            double startSec = d.ContainsKey("start") && d["start"] != null ? Convert.ToDouble(d["start"], CultureInfo.InvariantCulture) : 0;
                            string text = d.ContainsKey("text") && d["text"] != null ? d["text"].ToString().Trim() : "";
                            if (!string.IsNullOrEmpty(text))
                            {
                                list.Add(new LyricLine { TimeMs = Math.Max(0, (long)Math.Round(startSec * 1000.0)), Text = text });
                            }
                        }
                    }
                    return list;
                }
            }
        }

        private async Task<List<LyricLine>> TranscribeGeminiAudioAsync(string wavPath, string apiKey, CancellationToken ct)
        {
            byte[] wavBytes = File.ReadAllBytes(wavPath);
            if (wavBytes.Length > 18 * 1024 * 1024) return new List<LyricLine>();

            string endpoint = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent";
            var payload = new Dictionary<string, object>
            {
                {
                    "contents", new object[]
                    {
                        new Dictionary<string, object>
                        {
                            {
                                "parts", new object[]
                                {
                                    new Dictionary<string, object>
                                    {
                                        { "text", "Transcreva fielmente a letra cantada neste audio em formato LRC ([mm:ss.xx] verso). Ignore trechos puramente instrumentais ou marque [mm:ss.xx] [instrumental]. Responda apenas as linhas LRC." }
                                    },
                                    new Dictionary<string, object>
                                    {
                                        {
                                            "inlineData", new Dictionary<string, object>
                                            {
                                                { "mimeType", "audio/wav" },
                                                { "data", Convert.ToBase64String(wavBytes) }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            };

            var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
            req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
            req.Content = new StringContent(Json.Serialize(payload), Encoding.UTF8, "application/json");
            using (var res = await _http.SendAsync(req, ct))
            {
                if (!res.IsSuccessStatusCode) return new List<LyricLine>();
                string raw = await res.Content.ReadAsStringAsync();
                var root = Json.Deserialize<Dictionary<string, object>>(raw);
                var cands = root != null && root.ContainsKey("candidates") ? root["candidates"] as ArrayList : null;
                if (cands == null || cands.Count == 0) return new List<LyricLine>();
                var c0 = cands[0] as Dictionary<string, object>;
                var content = c0 != null && c0.ContainsKey("content") ? c0["content"] as Dictionary<string, object> : null;
                var parts = content != null && content.ContainsKey("parts") ? content["parts"] as ArrayList : null;
                if (parts == null || parts.Count == 0) return new List<LyricLine>();
                var p0 = parts[0] as Dictionary<string, object>;
                string txt = p0 != null && p0.ContainsKey("text") && p0["text"] != null ? p0["text"].ToString() : "";
                return LyricsClient.ParseLrc(txt);
            }
        }

        public static byte[] ResamplePcmTo16kMonoBytes(
            byte[] srcRaw,
            int bytesRead,
            int srcRate,
            int srcChannels,
            int srcBlockAlign,
            int srcBitsPerSample,
            bool isFloat,
            ref double phaseAcc)
        {
            if (srcRaw == null || bytesRead <= 0 || srcRate <= 0 || srcBlockAlign <= 0) return new byte[0];
            int totalFrames = bytesRead / srcBlockAlign;
            if (totalFrames <= 0) return new byte[0];

            int chCount = Math.Max(1, srcChannels);
            float[] mono = new float[totalFrames];
            for (int f = 0; f < totalFrames; f++)
            {
                double sum = 0;
                for (int c = 0; c < chCount; c++)
                {
                    if (isFloat)
                    {
                        int off = f * srcBlockAlign + c * 4;
                        if (off + 4 <= bytesRead) sum += BitConverter.ToSingle(srcRaw, off);
                    }
                    else if (srcBitsPerSample == 16)
                    {
                        int off = f * srcBlockAlign + c * 2;
                        if (off + 2 <= bytesRead) sum += BitConverter.ToInt16(srcRaw, off) / 32768.0;
                    }
                }
                mono[f] = (float)(sum / chCount);
            }

            double step = (double)srcRate / 16000.0;
            var outBytes = new List<byte>((int)(totalFrames / Math.Max(1.0, step)) * 2 + 16);
            double pos = phaseAcc;

            while (pos < totalFrames - 1)
            {
                int idx = (int)pos;
                double frac = pos - idx;
                float sample = mono[idx] + (float)frac * (mono[idx + 1] - mono[idx]);
                if (sample > 1f) sample = 1f;
                else if (sample < -1f) sample = -1f;
                short s16 = (short)(sample * 32767f);
                outBytes.Add((byte)(s16 & 0xFF));
                outBytes.Add((byte)((s16 >> 8) & 0xFF));
                pos += step;
            }
            phaseAcc = pos - (totalFrames - 1);
            if (phaseAcc < 0) phaseAcc = 0;
            return outBytes.ToArray();
        }

        public static void WriteWavFile(string path, byte[] pcm16, int sampleRate, int channels, int bitsPerSample)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (var bw = new BinaryWriter(fs, Encoding.ASCII))
            {
                uint dataLen = (uint)(pcm16 != null ? pcm16.Length : 0);
                WriteWavHeader(bw, sampleRate, channels, bitsPerSample, dataLen);
                if (dataLen > 0) bw.Write(pcm16);
            }
        }

        private static void WriteWavHeader(BinaryWriter bw, int sampleRate, int channels, int bitsPerSample, uint dataBytes)
        {
            short blockAlign = (short)(channels * (bitsPerSample / 8));
            int byteRate = sampleRate * blockAlign;
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write((uint)(36 + dataBytes));
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write((uint)16);
            bw.Write((ushort)1);
            bw.Write((ushort)channels);
            bw.Write((uint)sampleRate);
            bw.Write((uint)byteRate);
            bw.Write(blockAlign);
            bw.Write((ushort)bitsPerSample);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataBytes);
        }

        public static List<LyricLine> FilterWhisperLines(List<LyricLine> rawLines)
        {
            var result = new List<LyricLine>();
            if (rawLines == null) return result;
            string prev = "";
            int repeatCount = 0;
            foreach (LyricLine item in rawLines)
            {
                if (item == null) continue;
                string txt = (item.Text ?? "").Trim();
                if (string.IsNullOrEmpty(txt))
                {
                    if (result.Count > 0 && !LyricsClient.IsInstrumentalText(result[result.Count - 1].Text))
                    {
                        result.Add(new LyricLine { TimeMs = item.TimeMs, Text = "" });
                    }
                    continue;
                }
                if (HallucinationRegex.IsMatch(txt)) continue;
                if (string.Equals(txt, prev, StringComparison.OrdinalIgnoreCase))
                {
                    repeatCount++;
                    if (repeatCount >= 2) continue;
                }
                else
                {
                    repeatCount = 0;
                    prev = txt;
                }
                result.Add(new LyricLine { TimeMs = Math.Max(0, item.TimeMs), Text = txt });
            }
            return result;
        }

        public static List<LyricLine> AlignPlainLyricsToWhisperSegments(string plainLyrics, List<LyricLine> whisperSegments)
        {
            if (string.IsNullOrWhiteSpace(plainLyrics) || whisperSegments == null || whisperSegments.Count == 0)
            {
                return whisperSegments ?? new List<LyricLine>();
            }

            string[] rawLines = plainLyrics.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var cleanLines = new List<string>();
            foreach (string r in rawLines)
            {
                string t = r.Trim();
                if (string.IsNullOrEmpty(t)) continue;
                if (t.StartsWith("[", StringComparison.Ordinal) && t.EndsWith("]", StringComparison.Ordinal) &&
                    !LyricsClient.IsInstrumentalText(t))
                {
                    continue;
                }
                cleanLines.Add(t);
            }
            if (cleanLines.Count == 0) return whisperSegments;

            long[] anchors = new long[cleanLines.Count];
            for (int i = 0; i < anchors.Length; i++) anchors[i] = -1;

            int wCursor = 0;
            for (int i = 0; i < cleanLines.Count; i++)
            {
                if (LyricsClient.IsInstrumentalText(cleanLines[i])) continue;
                int bestIdx = -1;
                double bestScore = 0.25;
                int limit = Math.Min(whisperSegments.Count, wCursor + 8);
                for (int w = wCursor; w < limit; w++)
                {
                    if (string.IsNullOrWhiteSpace(whisperSegments[w].Text)) continue;
                    double sim = ComputeLineSimilarity(cleanLines[i], whisperSegments[w].Text);
                    if (sim > bestScore)
                    {
                        bestScore = sim;
                        bestIdx = w;
                    }
                }
                if (bestIdx >= 0)
                {
                    anchors[i] = whisperSegments[bestIdx].TimeMs;
                    wCursor = bestIdx + 1;
                }
            }

            // Garante ancora minima se poucos trechos casaram literalmente
            int anchoredCount = 0;
            for (int i = 0; i < anchors.Length; i++) if (anchors[i] >= 0) anchoredCount++;
            if (anchoredCount == 0)
            {
                long firstT = whisperSegments[0].TimeMs;
                long lastT = Math.Max(firstT + cleanLines.Count * 2000L, whisperSegments[whisperSegments.Count - 1].TimeMs + 3000L);
                long step = Math.Max(1500L, (lastT - firstT) / cleanLines.Count);
                for (int i = 0; i < cleanLines.Count; i++) anchors[i] = firstT + i * step;
            }
            else
            {
                if (anchors[0] < 0) anchors[0] = whisperSegments[0].TimeMs;
                int lastKnown = 0;
                for (int i = 1; i < anchors.Length; i++)
                {
                    if (anchors[i] >= 0)
                    {
                        int gap = i - lastKnown;
                        if (gap > 1)
                        {
                            long span = Math.Max(gap * 1200L, anchors[i] - anchors[lastKnown]);
                            long step = span / gap;
                            for (int k = 1; k < gap; k++) anchors[lastKnown + k] = anchors[lastKnown] + k * step;
                        }
                        lastKnown = i;
                    }
                }
                for (int i = lastKnown + 1; i < anchors.Length; i++)
                {
                    anchors[i] = anchors[i - 1] + 2800L;
                }
            }

            var aligned = new List<LyricLine>(cleanLines.Count);
            long minNext = 0;
            for (int i = 0; i < cleanLines.Count; i++)
            {
                long t = Math.Max(minNext, anchors[i]);
                aligned.Add(new LyricLine
                {
                    TimeMs = t,
                    Text = LyricsClient.IsInstrumentalText(cleanLines[i]) ? "" : cleanLines[i]
                });
                minNext = t + 350;
            }
            return aligned;
        }

        private static double ComputeLineSimilarity(string a, string b)
        {
            string ca = LyricsClient.RemoveDiacritics((a ?? "").ToLowerInvariant());
            string cb = LyricsClient.RemoveDiacritics((b ?? "").ToLowerInvariant());
            string[] ta = WordSplitRegex.Split(ca);
            string[] tb = WordSplitRegex.Split(cb);
            var setA = new HashSet<string>();
            var setB = new HashSet<string>();
            foreach (string w in ta) if (w.Length >= 2) setA.Add(w);
            foreach (string w in tb) if (w.Length >= 2) setB.Add(w);
            if (setA.Count == 0 || setB.Count == 0) return 0;

            int inter = 0;
            foreach (string w in setA) if (setB.Contains(w)) inter++;
            return (2.0 * inter) / (setA.Count + setB.Count);
        }

        private static string SanitizeCliPrompt(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length && sb.Length < 100; i++)
            {
                char c = raw[i];
                if (c == '"' || c == '\r' || c == '\n' || c == '\\') sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static AudioAiConfig LoadConfigInternal()
        {
            var cfg = new AudioAiConfig
            {
                AutoListenMissingLyrics = true,
                ModelSize = "base",
                LanguageHint = "auto",
                EngineMode = "local",
                CloudProvider = "groq",
                CloudApiKey = ""
            };
            try
            {
                if (!File.Exists(ConfigFilePath)) return cfg;
                string raw = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                if (dict == null) return cfg;

                object v;
                bool b;
                if (dict.TryGetValue("AutoListenMissingLyrics", out v) && v != null && bool.TryParse(v.ToString(), out b))
                    cfg.AutoListenMissingLyrics = b;
                if (dict.TryGetValue("ModelSize", out v) && v != null)
                    cfg.ModelSize = NormalizeModelSize(v.ToString());
                if (dict.TryGetValue("LanguageHint", out v) && v != null)
                    cfg.LanguageHint = NormalizeLanguageHint(v.ToString());
                if (dict.TryGetValue("EngineMode", out v) && v != null)
                    cfg.EngineMode = v.ToString().Trim().ToLowerInvariant() == "cloud" ? "cloud" : "local";
                if (dict.TryGetValue("CloudProvider", out v) && v != null)
                {
                    string cp = v.ToString().Trim().ToLowerInvariant();
                    cfg.CloudProvider = (cp == "openai" || cp == "gemini") ? cp : "groq";
                }
                if (dict.TryGetValue("CloudApiKeyEnc", out v) && v != null && !string.IsNullOrWhiteSpace(v.ToString()))
                {
                    byte[] enc = Convert.FromBase64String(v.ToString());
                    byte[] plain = ProtectedData.Unprotect(enc, KeyEntropy, DataProtectionScope.CurrentUser);
                    cfg.CloudApiKey = Encoding.UTF8.GetString(plain);
                }
            }
            catch
            {
            }
            return cfg;
        }

        private static void SaveConfigInternal(AudioAiConfig cfg)
        {
            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                string encB64 = "";
                if (!string.IsNullOrEmpty(cfg.CloudApiKey))
                {
                    byte[] enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(cfg.CloudApiKey), KeyEntropy, DataProtectionScope.CurrentUser);
                    encB64 = Convert.ToBase64String(enc);
                }
                var dict = new Dictionary<string, object>
                {
                    { "AutoListenMissingLyrics", cfg.AutoListenMissingLyrics },
                    { "ModelSize", cfg.ModelSize ?? "base" },
                    { "LanguageHint", cfg.LanguageHint ?? "auto" },
                    { "EngineMode", cfg.EngineMode ?? "local" },
                    { "CloudProvider", cfg.CloudProvider ?? "groq" },
                    { "CloudApiKeyEnc", encB64 }
                };
                File.WriteAllText(ConfigFilePath, Json.Serialize(dict), Encoding.UTF8);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            _disposed = true;
            StopCurrentSession(true);
            if (_installCts != null)
            {
                try { _installCts.Cancel(); } catch { }
            }
        }
    }
}
