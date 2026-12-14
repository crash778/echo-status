using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DiscordLyricsStatus
{
    internal static class Program
    {
        private const int PollIntervalMs = 1000;
        private const int PollPlayingEcoMs = 2500;
        private const int PollIdleEcoMs = 4500;
        private const int UiTickNormalMs = 200;
        private const int UiTickNormalEcoMs = 500;
        private const int UiTickRgbMs = 45;
        private const int UiTickRgbEcoMs = 140;
        private const long SeekThresholdMs = 3000;

        private static readonly HttpClient Http = new HttpClient();
        private static readonly LyricsClient Lyrics = new LyricsClient(Http);
        private static readonly AudioAiEngine AudioAi = new AudioAiEngine(Http, Lyrics);
        private static readonly TranslatorClient Translator = new TranslatorClient(Http);
        private static readonly DiscordStatusClient Status = new DiscordStatusClient(Http);
        private static readonly ChatClient Chat = new ChatClient();

        private static string _currentTrackId;
        private static int _currentPlayCount;
        private static int _vizStep;
        private static int _playbackGeneration;
        private static LyricScheduler _scheduler;
        private static long _lastProgressMs;
        private static long _lastDurationMs;
        private static long _lastPollTimeMs;
        private static bool _isPlayingNow;
        private static double _rgbPhaseDeg;

        private static DateTime _autoPauseDeadlineUtc = DateTime.MaxValue;
        private static volatile bool _running = true;
        private static volatile bool _pausedForSetup = false;
        private static volatile bool _pausedManual = false;
        private static volatile bool _pausedForCall = false;
        private static volatile bool _blockedByExistingStatus = false;
        private static volatile bool _allowAutoBackground = false;
        private static volatile bool _handedOffToBackground = false;
        private static readonly object _handoffLock = new object();
        private static readonly SemaphoreSlim _setupGate = new SemaphoreSlim(1, 1);
        private static readonly object _lyricListLock = new object();
        private static List<GuiLyricItem> _currentLyricLines = new List<GuiLyricItem>();
        private static int _currentLyricIndex = -1;
        private static string _lastFormattedStatus = "";
        private static string _lastLyricsProviderLabel = "";
        private static bool _hasCustomLyricsActive = false;
        private static bool _lyricsNotFoundActive = false;
        private static string _existingStatusPreview = "";
        private static volatile bool _guiBridgeActive = false;
        private static bool _chatEventsWired = false;
        private static volatile bool _chatSharingScreen = false;
        private static string _chatShareTitle = "";
        private static volatile bool _chatInVoiceCall = false;
        private static volatile bool _chatVoiceMuted = false;

        [STAThread]
        private static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            TokenVault.MigrateLegacyDirectoryIfNeeded();

            TaskScheduler.UnobservedTaskException += delegate(object sender, UnobservedTaskExceptionEventArgs ev)
            {
                ev.SetObserved();
                try { ErrorLogger.LogError("TaskScheduler", "UnobservedTaskException", ev.Exception); } catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs ev)
            {
                try { ErrorLogger.LogError("AppDomain", "UnhandledException", ev.ExceptionObject as Exception); } catch { }
                try
                {
                    if (!_handedOffToBackground && Interlocked.Exchange(ref _shutdownClearedOnce, 1) == 0)
                    {
                        if (_scheduler != null) _scheduler.Stop();
                        AudioAi.Dispose();
                        Status.ShutdownAndClearAsync().Wait(3500);
                    }
                }
                catch
                {
                }
            };
            AppDomain.CurrentDomain.ProcessExit += delegate
            {
                try
                {
                    if (!_handedOffToBackground && Interlocked.Exchange(ref _shutdownClearedOnce, 1) == 0)
                    {
                        if (_scheduler != null) _scheduler.Stop();
                        AudioAi.Dispose();
                        Status.ShutdownAndClearAsync().Wait(3500);
                    }
                }
                catch
                {
                }
            };

            bool resetRequested = false;
            bool plainRequested = false;
            bool backgroundRequested = false;
            bool detachedRequested = false;
            bool fromHandoffRequested = false;
            bool stopRequested = false;
            bool guiBridgeRequested = false;
            int parentPid = 0;
            string desktopExeArg = null;
            string directAccount = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "--reset", StringComparison.OrdinalIgnoreCase))
                    {
                        resetRequested = true;
                    }
                    else if (string.Equals(a, "--plain", StringComparison.OrdinalIgnoreCase))
                    {
                        plainRequested = true;
                    }
                    else if (string.Equals(a, "--background", StringComparison.OrdinalIgnoreCase))
                    {
                        backgroundRequested = true;
                    }
                    else if (string.Equals(a, "--detached", StringComparison.OrdinalIgnoreCase))
                    {
                        detachedRequested = true;
                    }
                    else if (string.Equals(a, "--from-handoff", StringComparison.OrdinalIgnoreCase))
                    {
                        fromHandoffRequested = true;
                    }
                    else if (string.Equals(a, "--gui-bridge", StringComparison.OrdinalIgnoreCase))
                    {
                        guiBridgeRequested = true;
                    }
                    else if (string.Equals(a, "--parent-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out parentPid);
                    }
                    else if (string.Equals(a, "--desktop-exe", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        desktopExeArg = args[++i];
                    }
                    else if (string.Equals(a, "--stop", StringComparison.OrdinalIgnoreCase))
                    {
                        stopRequested = true;
                    }
                    else if (string.Equals(a, "--account", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        directAccount = args[++i];
                    }
                }
            }

            if (stopRequested)
            {
                BackgroundLauncher.SignalEvent(BackgroundLauncher.StopEventName);
                Console.WriteLine("Sinal de encerramento enviado ao EchoStatus em segundo plano.");
                return 0;
            }

            if (backgroundRequested && !detachedRequested && BackgroundLauncher.HasAttachedConsoleWindow())
            {
                if (fromHandoffRequested && AuthGate.ConsumeValidHandoffToken())
                {
                    AuthGate.IssueOneTimeHandoffToken();
                }
                BackgroundLauncher.SpawnDetachedBackground(directAccount, fromHandoffRequested);
                return 0;
            }

            ConsoleUi.Initialize(plainRequested || backgroundRequested || guiBridgeRequested);
            ThemeManager.Load();
            if (!backgroundRequested && !guiBridgeRequested)
            {
                ConsoleUi.ApplyThemeNow();
            }

            try
            {
                if (guiBridgeRequested)
                {
                    RunGuiBridgeAsync(parentPid, desktopExeArg).GetAwaiter().GetResult();
                }
                else if (backgroundRequested)
                {
                    RunBackground(directAccount, fromHandoffRequested);
                }
                else
                {
                    RunForegroundAsync(resetRequested, directAccount, fromHandoffRequested).GetAwaiter().GetResult();
                }
                return 0;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("Program.Main", "Erro fatal", ex);
                if (!backgroundRequested && !guiBridgeRequested)
                {
                    ConsoleUi.StopDashboard();
                    Console.Error.WriteLine("[Erro Fatal] " + ex.Message);
                }
                return 1;
            }
        }

        private static void OnLineChange(LyricEvent ev, int expectedGeneration)
        {
            if (ev == null || ev.Current == null || _pausedManual || _pausedForSetup) return;
            if (expectedGeneration != _playbackGeneration) return;

            string rawText = ev.Current.Text != null ? ev.Current.Text.Trim() : "";
            bool isInstrumental = LyricsClient.IsInstrumentalText(rawText);
            DashboardState snap = ConsoleUi.GetDashboardSnapshot();

            string uiLine;
            string discordPayload;
            if (isInstrumental)
            {
                uiLine = "♪ Instrumental / Fundo musical";
                string trackBanner = !string.IsNullOrWhiteSpace(snap.TrackName)
                    ? (!string.IsNullOrWhiteSpace(snap.ArtistName)
                        ? string.Format("♪ {0} — {1}", snap.TrackName, snap.ArtistName)
                        : string.Format("♪ {0}", snap.TrackName))
                    : "♪ Instrumental";
                discordPayload = StatusFormatter.FormatDiscordStatus(trackBanner, _currentPlayCount, _vizStep, ThemeManager.Current);
            }
            else
            {
                string cleanLine = rawText.Length >= 2 ? rawText : (rawText + " ♪").Trim().PadRight(2, '♪');
                int step = Interlocked.Increment(ref _vizStep);
                uiLine = cleanLine;
                discordPayload = StatusFormatter.FormatDiscordStatus(cleanLine, _currentPlayCount, step, ThemeManager.Current);
            }

            lock (_lyricListLock)
            {
                _currentLyricIndex = ev.Index;
                _lastFormattedStatus = discordPayload;
            }

            ConsoleUi.UpdateState(delegate(DashboardState s)
            {
                s.PrevLyric = ev.Previous != null ? ev.Previous.Text : "";
                s.CurrentLyric = uiLine;
                s.NextLyric = ev.Next != null ? ev.Next.Text : "";
                s.TotalLyricLines = ev.Total;
            });

            Status.SetCustomStatus(discordPayload, "musical_note");
        }

        private static void RefreshAutoPauseDeadline()
        {
            int mins = ThemeManager.Current.AutoPauseMinutes;
            if (mins > 0)
            {
                _autoPauseDeadlineUtc = DateTime.UtcNow.AddMinutes(mins);
                ConsoleUi.UpdateState(delegate(DashboardState s) { s.AutoPauseRemainingSec = mins * 60; });
            }
            else
            {
                _autoPauseDeadlineUtc = DateTime.MaxValue;
                ConsoleUi.UpdateState(delegate(DashboardState s) { s.AutoPauseRemainingSec = 0; });
            }
        }

        private static void CheckAutoPauseTimer()
        {
            if (_pausedManual || _pausedForSetup || _autoPauseDeadlineUtc == DateTime.MaxValue) return;

            double remSec = (_autoPauseDeadlineUtc - DateTime.UtcNow).TotalSeconds;
            if (remSec <= 0)
            {
                _pausedManual = true;
                _autoPauseDeadlineUtc = DateTime.MaxValue;
                if (_scheduler != null)
                {
                    _scheduler.Stop();
                    _scheduler = null;
                }
                _currentTrackId = null;
                Status.ClearCustomStatus();
                ConsoleUi.UpdateState(delegate(DashboardState s)
                {
                    s.IsPaused = true;
                    s.PauseNote = "Temporizador atingido (aperte P para retomar)";
                    s.AutoPauseRemainingSec = 0;
                });
                ConsoleUi.Log("Auto-pausa atingida pelo temporizador.");
            }
            else
            {
                int secInt = (int)Math.Ceiling(remSec);
                ConsoleUi.UpdateState(delegate(DashboardState s) { s.AutoPauseRemainingSec = secInt; });
            }
        }

        private static async Task<bool> CheckAndGuardExistingStatusAsync(bool showDialog)
        {
            string existing = await Status.CheckExistingCustomStatusAsync();
            if (!string.IsNullOrEmpty(existing))
            {
                _blockedByExistingStatus = true;
                _pausedManual = true;
                lock (_lyricListLock)
                {
                    _existingStatusPreview = existing;
                }
                ConsoleUi.UpdateState(delegate(DashboardState s)
                {
                    s.IsPaused = true;
                    s.PauseNote = "Status proprio ativo no Discord! Remova la ou clique Limpar.";
                    s.DiscordState = "Status proprio detectado";
                });
                ConsoleUi.Log("Status ja ativo no Discord (\"" + ConsoleUi.Truncate(existing, 28) + "\").");
                if (showDialog && BackgroundLauncher.AskClearExistingStatusDialog(existing))
                {
                    bool cleared = await Status.ForceClearCustomStatusAsync();
                    if (cleared)
                    {
                        _blockedByExistingStatus = false;
                        _pausedManual = false;
                        lock (_lyricListLock) { _existingStatusPreview = ""; }
                        ConsoleUi.UpdateState(delegate(DashboardState s)
                        {
                            s.IsPaused = false;
                            s.PauseNote = string.Empty;
                            s.DiscordState = "Conectado";
                        });
                        ConsoleUi.Log("Status anterior apagado pelo usuario. Iniciando letras.");
                        return true;
                    }

                    ConsoleUi.Log("Nao foi possivel apagar o status anterior no Discord. Continuando pausado.");
                }
                return false;
            }

            _blockedByExistingStatus = false;
            lock (_lyricListLock) { _existingStatusPreview = ""; }
            return true;
        }

        private static void CheckCallAutoPause()
        {
            if (_pausedForSetup || _pausedManual) return;
            ThemeConfig curCfg = ThemeManager.Current;
            ChatRoomSnapshot cs = Chat != null ? Chat.GetSnapshot(false) : null;
            VoiceCallStatus vc = VoiceCallDetector.Detect(cs);
            bool wantPause = curCfg.AutoPauseStatusInCall && vc.InVoiceCall;

            if (wantPause && !_pausedForCall)
            {
                _pausedForCall = true;
                Interlocked.Increment(ref _playbackGeneration);
                if (_scheduler != null)
                {
                    _scheduler.Stop();
                    _scheduler = null;
                }
                _currentTrackId = null;
                _isPlayingNow = false;
                Status.ClearCustomStatus();
                ConsoleUi.UpdateState(delegate(DashboardState s)
                {
                    s.IsPaused = true;
                    s.PauseNote = "Em call (" + (string.IsNullOrEmpty(vc.Source) ? "Voz" : vc.Source) + ") — Auto-Pausa";
                });
                ConsoleUi.Log("Call detectada (" + vc.Source + ") — status pausado automaticamente.");
            }
            else if (!wantPause && _pausedForCall)
            {
                _pausedForCall = false;
                if (!_pausedManual)
                {
                    ConsoleUi.UpdateState(delegate(DashboardState s)
                    {
                        s.IsPaused = false;
                        s.PauseNote = "";
                    });
                    ConsoleUi.Log("Call encerrada — sincronia de letras retomada.");
                }
            }
        }

        private static async Task PollOnceAsync()
        {
            CheckAutoPauseTimer();
            CheckCallAutoPause();
            if (_pausedForSetup || _pausedManual || _pausedForCall || !_running) return;
            if (_guiBridgeActive && (!AuthGate.IsAuthenticated || string.IsNullOrEmpty(TokenVault.GetLoadedToken()))) return;

            try
            {
                DetectedGameInfo activeGameNow = GameDetector.DetectActiveGame();
                if (activeGameNow != null && activeGameNow.Detected && !string.IsNullOrWhiteSpace(activeGameNow.DisplayName))
                {
                    long curGamePollNow = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    if (_lastPollTimeMs > 0)
                    {
                        long gDelta = curGamePollNow - _lastPollTimeMs;
                        if (gDelta > 0 && gDelta <= 10000)
                        {
                            PlayHistory.AddGameTimeMs(activeGameNow.DisplayName, gDelta);
                        }
                    }
                }

                TrackInfo track = await SmtcReader.GetCurrentTrackAsync();
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

                if (track == null || !track.IsPlaying)
                {
                    if (_currentTrackId != null || _isPlayingNow || Status.OwnsActiveStatus())
                    {
                        Interlocked.Increment(ref _playbackGeneration);
                        ConsoleUi.Log("Reproducao pausada ou parada. Limpando status.");
                        if (_scheduler != null)
                        {
                            _scheduler.Stop();
                            _scheduler = null;
                        }
                        _currentTrackId = null;
                        _isPlayingNow = false;
                        _lastProgressMs = track != null ? track.ProgressMs : 0;
                        _lastDurationMs = track != null ? track.DurationMs : 0;
                        lock (_lyricListLock)
                        {
                            _currentLyricLines = new List<GuiLyricItem>();
                            _currentLyricIndex = -1;
                            _lastFormattedStatus = "";
                            _lastLyricsProviderLabel = "";
                            _hasCustomLyricsActive = false;
                            _lyricsNotFoundActive = false;
                        }

                        ConsoleUi.UpdateState(delegate(DashboardState s)
                        {
                            s.TrackId = track != null ? (track.TrackId ?? "") : "";
                            s.LyricsNotFound = false;
                            s.IsPlaying = false;
                            s.PrevLyric = "";
                            s.CurrentLyric = "";
                            s.NextLyric = "";
                            s.TotalLyricLines = 0;
                            s.LyricSourceNote = track == null
                                ? "Nenhuma midia ativa no momento."
                                : "Musica pausada.";
                            if (track == null)
                            {
                                s.TrackName = "";
                                s.ArtistName = "";
                                s.AlbumName = "";
                                s.SourceApp = "";
                                s.ProgressMs = 0;
                                s.DurationMs = 0;
                                s.TrackPlayCount = 0;
                            }
                            else
                            {
                                s.ProgressMs = track.ProgressMs;
                                s.DurationMs = track.DurationMs;
                            }
                        });

                        Status.ClearCustomStatus();
                    }
                    _lastPollTimeMs = nowMs;
                    return;
                }

                _isPlayingNow = true;
                _lastDurationMs = track.DurationMs;

                if (!string.Equals(track.TrackId, _currentTrackId, StringComparison.Ordinal))
                {
                    int gen = Interlocked.Increment(ref _playbackGeneration);
                    _currentTrackId = track.TrackId;
                    _currentPlayCount = PlayHistory.RecordPlayWithMeta(track.TrackId, track.TrackName, track.ArtistName);
                    ConsoleUi.Log(string.Format("Tocando ({0}x): \"{1}\" - {2}", _currentPlayCount, track.TrackName, track.ArtistName));

                    if (_scheduler != null)
                    {
                        _scheduler.Stop();
                        _scheduler = null;
                    }
                    lock (_lyricListLock)
                    {
                        _lastLyricsProviderLabel = "";
                        _hasCustomLyricsActive = false;
                        _lyricsNotFoundActive = false;
                    }

                    ConsoleUi.UpdateState(delegate(DashboardState s)
                    {
                        s.TrackId = track.TrackId ?? "";
                        s.LyricsNotFound = false;
                        s.IsPlaying = true;
                        s.TrackPlayCount = _currentPlayCount;
                        s.SourceApp = track.SourceApp;
                        s.TrackName = track.TrackName;
                        s.ArtistName = track.ArtistName;
                        s.AlbumName = track.AlbumName;
                        s.ProgressMs = track.ProgressMs;
                        s.DurationMs = track.DurationMs;
                        s.PrevLyric = "";
                        s.CurrentLyric = "";
                        s.NextLyric = "";
                        s.TotalLyricLines = 0;
                        s.LyricSourceNote = "Buscando letra em multiplas fontes...";
                    });

                    LyricFetchResult fetched = await Lyrics.GetLyricsDetailedAsync(
                        track.TrackId,
                        track.TrackName,
                        track.ArtistName,
                        track.AlbumName,
                        track.DurationMs);
                    List<LyricLine> lines = fetched != null ? fetched.Lines : null;
                    string srcLabel = fetched != null ? (fetched.SourceLabel ?? "") : "";
                    bool hasCustom = CustomLyricsStore.HasCustom(track.TrackId);

                    if (!_running || _pausedForSetup || _pausedManual || gen != _playbackGeneration) return;

                    if (lines != null && lines.Count > 0)
                    {
                        ThemeConfig trCfg = ThemeManager.Current;
                        bool translateAll = trCfg.AutoTranslateLyrics;
                        bool translateChinese = !translateAll && trCfg.AutoTranslateChineseOnly && TranslatorClient.IsChineseLyrics(lines);
                        if (translateAll || translateChinese)
                        {
                            ConsoleUi.UpdateState(delegate(DashboardState s)
                            {
                                s.LyricSourceNote = translateChinese
                                    ? "Letra em chines detectada -> traduzindo para Portugues..."
                                    : "Traduzindo letra para Portugues...";
                            });
                            TranslationOutcome tr = await Translator.TranslateLyricsAsync(track.TrackId, lines, "pt", translateChinese);
                            if (!_running || _pausedForSetup || _pausedManual || gen != _playbackGeneration) return;
                            if (tr != null && tr.Lines != null && tr.Lines.Count > 0)
                            {
                                lines = tr.Lines;
                                if (tr.WasTranslated)
                                {
                                    string srcLang = translateChinese
                                        ? "ZH"
                                        : (string.IsNullOrEmpty(tr.DetectedSourceLang) ? "auto" : tr.DetectedSourceLang.ToUpperInvariant());
                                    srcLabel = string.IsNullOrEmpty(srcLabel)
                                        ? (srcLang + "→PT")
                                        : (srcLabel + " • " + srcLang + "→PT");
                                    ConsoleUi.Log(string.Format("Letra traduzida ({0} -> PT, {1} versos).", srcLang, tr.TranslatedCount));
                                }
                            }
                        }
                    }

                    if (lines != null && lines.Count > 0)
                    {
                        var guiLines = new List<GuiLyricItem>(lines.Count);
                        foreach (LyricLine ln in lines)
                        {
                            guiLines.Add(new GuiLyricItem { timeMs = ln.TimeMs, text = ln.Text ?? "" });
                        }
                        lock (_lyricListLock)
                        {
                            _currentLyricLines = guiLines;
                            _currentLyricIndex = -1;
                            _lastFormattedStatus = "";
                            _lastLyricsProviderLabel = srcLabel;
                            _hasCustomLyricsActive = hasCustom;
                            _lyricsNotFoundActive = false;
                        }
                        ConsoleUi.UpdateState(delegate(DashboardState s)
                        {
                            s.LyricsNotFound = false;
                            s.LyricSourceNote = string.IsNullOrEmpty(srcLabel)
                                ? string.Format("{0} versos carregados", lines.Count)
                                : string.Format("Letra via {0} ({1} versos)", srcLabel, lines.Count);
                        });
                        int capturedGen = gen;
                        long netDelayMs = Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - nowMs);
                        int offsetMs = ThemeManager.Current.LyricOffsetMs;
                        long startPosMs = track.ProgressMs + netDelayMs;
                        if (lines[0].TimeMs + offsetMs > startPosMs + 1200)
                        {
                            string waitLabel = !string.IsNullOrWhiteSpace(track.ArtistName)
                                ? string.Format("♪ {0} — {1}", track.TrackName, track.ArtistName)
                                : string.Format("♪ {0}", track.TrackName);
                            string waitPayload = StatusFormatter.FormatDiscordStatus(waitLabel, _currentPlayCount, _vizStep, ThemeManager.Current);
                            lock (_lyricListLock)
                            {
                                _lastFormattedStatus = waitPayload;
                            }
                            ConsoleUi.UpdateState(delegate(DashboardState s)
                            {
                                s.CurrentLyric = "♪ Intro instrumental / aguardando vocal...";
                                s.NextLyric = lines[0].Text ?? "";
                            });
                            Status.SetCustomStatus(waitPayload, "musical_note");
                        }
                        _scheduler = new LyricScheduler(lines, delegate(LyricEvent ev) { OnLineChange(ev, capturedGen); }, offsetMs);
                        _scheduler.Start(startPosMs);

                        if (fetched != null && fetched.IsAutoEstimated && !hasCustom && _guiBridgeActive)
                        {
                            var plainSb = new StringBuilder();
                            foreach (LyricLine pl in lines)
                            {
                                if (!string.IsNullOrWhiteSpace(pl.Text)) plainSb.AppendLine(pl.Text.Trim());
                            }
                            AudioAi.StartForTrack(track.TrackId, track.TrackName, track.ArtistName, track.DurationMs, plainSb.ToString(), srcLabel, false);
                        }
                        else if (fetched != null && !fetched.IsAutoEstimated)
                        {
                            AudioAi.StopCurrentSession(true);
                        }
                    }
                    else
                    {
                        string fallback = string.Format("♪ {0} — {1}", track.TrackName, track.ArtistName);
                        string discordPayload = StatusFormatter.FormatDiscordStatus(fallback, _currentPlayCount, Interlocked.Increment(ref _vizStep), ThemeManager.Current);
                        lock (_lyricListLock)
                        {
                            _currentLyricLines = new List<GuiLyricItem>();
                            _currentLyricIndex = -1;
                            _lastFormattedStatus = discordPayload;
                            _lastLyricsProviderLabel = "";
                            _hasCustomLyricsActive = false;
                            _lyricsNotFoundActive = true;
                        }
                        ConsoleUi.Log(string.Format("AVISO: Nao encontrei letra para \"{0}\" — aperte [L] para buscar ou colar manualmente.", track.TrackName));
                        ConsoleUi.UpdateState(delegate(DashboardState s)
                        {
                            s.TotalLyricLines = 0;
                            s.LyricsNotFound = true;
                            s.LyricSourceNote = "Nao encontrei a letra — pesquisando profundamente & ouvindo com IA...";
                        });
                        Status.SetCustomStatus(discordPayload, "musical_note");
                        if (_guiBridgeActive)
                        {
                            AudioAi.StartForTrack(track.TrackId, track.TrackName, track.ArtistName, track.DurationMs, null, null, false);
                        }
                    }
                }
                else
                {
                    if (_lastPollTimeMs > 0)
                    {
                        long listenDelta = nowMs - _lastPollTimeMs;
                        if (listenDelta > 0 && listenDelta <= 10000)
                        {
                            PlayHistory.AddListeningTimeMs(track.TrackId, track.TrackName, track.ArtistName, listenDelta);
                        }
                    }
                    if (_scheduler != null && _lastPollTimeMs > 0)
                    {
                        long elapsed = nowMs - _lastPollTimeMs;
                        long expected = _lastProgressMs + elapsed;
                        long drift = Math.Abs(track.ProgressMs - expected);
                        if (drift > SeekThresholdMs)
                        {
                            ConsoleUi.Log(string.Format("Salto na musica ({0:F1}s). Ressincronizando.", drift / 1000.0));
                            _scheduler.Restart(track.ProgressMs);
                        }
                    }

                    AudioAi.NotifyTrackProgress(track.TrackId, track.ProgressMs, track.DurationMs);
                    ConsoleUi.UpdateState(delegate(DashboardState s)
                    {
                        s.TrackId = track.TrackId ?? "";
                        s.LyricsNotFound = _lyricsNotFoundActive;
                        s.IsPlaying = true;
                        s.ProgressMs = track.ProgressMs;
                        s.DurationMs = track.DurationMs;
                    });
                }

                _lastProgressMs = track.ProgressMs;
                _lastPollTimeMs = nowMs;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("PollOnce", "Erro ao ler midia", ex);
                ConsoleUi.Log("Erro ao ler midia: " + ex.Message);
            }
        }

        private static async Task PollLoopAsync()
        {
            while (_running)
            {
                await PollOnceAsync();
                try
                {
                    var cfg = ThemeManager.Current;
                    int waitMs = cfg.EcoMode
                        ? (_isPlayingNow && !_pausedManual && !_pausedForSetup ? PollPlayingEcoMs : PollIdleEcoMs)
                        : PollIntervalMs;
                    await Task.Delay(waitMs);
                }
                catch
                {
                }
            }
        }

        private static void ApplyLoginState(SetupResult res)
        {
            ConsoleUi.UpdateState(delegate(DashboardState s)
            {
                s.AccountName = res.AccountName;
                s.UpdatesSent = 0;
                s.IsPaused = false;
                s.PauseNote = "";
                s.PrevLyric = "";
                s.CurrentLyric = "";
                s.NextLyric = "";
                s.TotalLyricLines = 0;
                if (!string.IsNullOrEmpty(res.Username))
                {
                    s.DiscordConnected = true;
                    s.DiscordState = "Conectado (@" + res.Username + ")";
                }
                else
                {
                    s.DiscordConnected = true;
                    s.DiscordState = "Pronto";
                }
            });
        }

        private static bool TryAutoLoginAccount(string accountName)
        {
            if (TokenVault.HasEnvToken())
            {
                ConsoleUi.UpdateState(delegate(DashboardState s) { s.AccountName = "DISCORD_USER_TOKEN"; });
                return true;
            }

            if (string.IsNullOrWhiteSpace(accountName))
            {
                accountName = TokenVault.GetLastUsedAccountName();
                if (string.IsNullOrWhiteSpace(accountName))
                {
                    return false;
                }
            }

            AccountSummary acc = TokenVault.LoginAccount(accountName);
            if (acc == null) return false;

            ApplyLoginState(new SetupResult
            {
                AccountName = acc.Name,
                Mode = "dpapi",
                Username = acc.Username,
                Token = TokenVault.GetLoadedToken()
            });
            return true;
        }

        private static async Task<bool> SelectAccountOnStartAsync(string directAccount)
        {
            if (TokenVault.HasEnvToken())
            {
                ConsoleUi.UpdateState(delegate(DashboardState s) { s.AccountName = "DISCORD_USER_TOKEN"; });
                ConsoleUi.Log("Usando token da variavel DISCORD_USER_TOKEN.");
                return true;
            }

            if (TokenVault.HasLegacyPlaintextFile())
            {
                TokenVault.SecureDeleteFile(TokenVault.LegacyPlaintextFile);
            }

            if (!string.IsNullOrWhiteSpace(directAccount))
            {
                if (TryAutoLoginAccount(directAccount))
                {
                    ConsoleUi.Log("Login direto na conta \"" + TokenVault.GetActiveAccountName() + "\".");
                    return true;
                }
                ConsoleUi.Log("Conta \"" + directAccount + "\" nao encontrada. Abrindo menu...");
            }

            SetupResult res = await CmdSetup.RunMenuAsync(Http);
            if (res == null)
            {
                return false;
            }

            ApplyLoginState(res);
            return true;
        }

        private static void StopAndClearStatusSync(string message)
        {
            _allowAutoBackground = false;
            _running = false;
            if (_scheduler != null) _scheduler.Stop();
            ConsoleUi.StopDashboard();
            if (!string.IsNullOrEmpty(message))
            {
                Console.WriteLine(message);
            }
            try
            {
                Status.ShutdownAndClearAsync().Wait(4000);
            }
            catch
            {
            }
            TokenVault.ClearMemorySession();
        }

        private static bool TryHandoffToBackground()
        {
            lock (_handoffLock)
            {
                if (!_allowAutoBackground || _handedOffToBackground) return false;
                bool canSkipCheck = !_blockedByExistingStatus;
                _handedOffToBackground = true;
                _allowAutoBackground = false;
                _running = false;
                if (_scheduler != null) _scheduler.Stop();
                Chat.Stop();
                AudioAi.Dispose();
                AuthGate.IssueOneTimeHandoffToken();
                return BackgroundLauncher.SpawnDetachedBackground(TokenVault.GetActiveAccountName(), canSkipCheck);
            }
        }

        private static bool HandleWindowCloseEvent()
        {
            lock (_handoffLock)
            {
                if (_handedOffToBackground) return false;

                _allowAutoBackground = false;
                _running = false;
                if (_scheduler != null) _scheduler.Stop();
                Chat.Stop();
                AudioAi.Dispose();
                try { Status.ShutdownAndClearAsync().Wait(4000); } catch { }
                TokenVault.ClearMemorySession();
                return false;
            }
        }

        private static Task TogglePauseCmdAsync()
        {
            return TogglePauseInternalAsync(true);
        }

        private static async Task TogglePauseInternalAsync(bool showDialogs)
        {
            if (_pausedManual)
            {
                if (_blockedByExistingStatus)
                {
                    bool ok = await CheckAndGuardExistingStatusAsync(showDialogs);
                    if (!ok) return;
                }
                _pausedManual = false;
                _currentTrackId = null;
                RefreshAutoPauseDeadline();
                ConsoleUi.UpdateState(delegate(DashboardState s)
                {
                    s.IsPaused = false;
                    s.PauseNote = "";
                    s.DiscordState = "Ativo";
                });
                ConsoleUi.Log("Atualizacoes retomadas.");
            }
            else
            {
                _pausedManual = true;
                _autoPauseDeadlineUtc = DateTime.MaxValue;
                if (_scheduler != null)
                {
                    _scheduler.Stop();
                    _scheduler = null;
                }
                _currentTrackId = null;
                Status.ClearCustomStatus();
                ConsoleUi.UpdateState(delegate(DashboardState s)
                {
                    s.IsPaused = true;
                    s.PauseNote = showDialogs
                        ? "Pausado pelo usuario (aperte P para retomar)"
                        : "Pausado pelo usuario";
                    s.AutoPauseRemainingSec = 0;
                });
                ConsoleUi.Log("Pausado pelo usuario.");
            }
        }

        private static async Task SwitchAccountInteractiveAsync(bool clearPreviousStatus)
        {
            await _setupGate.WaitAsync();
            try
            {
                if (_pausedForSetup) return;
                _pausedForSetup = true;
                _allowAutoBackground = false;
                _pausedManual = false;
                _blockedByExistingStatus = false;
                if (_scheduler != null)
                {
                    _scheduler.Stop();
                    _scheduler = null;
                }
                _currentTrackId = null;
                _isPlayingNow = false;

                if (clearPreviousStatus)
                {
                    await Status.ClearCustomStatusImmediateAsync();
                }
                Status.ResetSessionState();
                TokenVault.ClearMemorySession();

                ConsoleUi.StopDashboard();
                ConsoleUi.PrintBanner();

                SetupResult sr = await CmdSetup.RunMenuAsync(Http);
                if (sr == null)
                {
                    _running = false;
                    return;
                }

                ApplyLoginState(sr);
                await Status.VerifyCurrentUserAsync();
                await CheckAndGuardExistingStatusAsync(true);
                RefreshAutoPauseDeadline();
                _pausedForSetup = false;
                _allowAutoBackground = true;
                ConsoleUi.StartDashboard();
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("SwitchAccount", "Erro ao trocar conta", ex);
                ConsoleUi.Log("Erro ao trocar conta: " + ex.Message);
                _pausedForSetup = false;
                if (_running) ConsoleUi.StartDashboard();
            }
            finally
            {
                _setupGate.Release();
            }
        }

        private static async Task OpenVisualConfigAsync()
        {
            await _setupGate.WaitAsync();
            try
            {
                bool prevTranslate = ThemeManager.Current.AutoTranslateLyrics;
                bool prevTranslateZh = ThemeManager.Current.AutoTranslateChineseOnly;
                bool prevChatTr = ThemeManager.Current.AutoTranslateChat;
                string prevChatLang = ThemeManager.Current.ChatTranslateLang;
                int prevOffset = ThemeManager.Current.LyricOffsetMs;
                _pausedForSetup = true;
                ConsoleUi.StopDashboard();
                CmdSetup.RunThemeMenu(null);
                RefreshAutoPauseDeadline();
                ThemeConfig nextCfg = ThemeManager.Current;
                if (nextCfg.AutoTranslateChat != prevChatTr
                    || !string.Equals(nextCfg.ChatTranslateLang, prevChatLang, StringComparison.OrdinalIgnoreCase))
                {
                    Task ignoredChatTr = Chat.RetranslateExistingAsync();
                }
                if (nextCfg.AutoTranslateLyrics != prevTranslate
                    || nextCfg.AutoTranslateChineseOnly != prevTranslateZh
                    || nextCfg.LyricOffsetMs != prevOffset)
                {
                    Interlocked.Increment(ref _playbackGeneration);
                    if (_scheduler != null)
                    {
                        _scheduler.Stop();
                        _scheduler = null;
                    }
                    _currentTrackId = null;
                    if (nextCfg.AutoTranslateLyrics != prevTranslate)
                    {
                        ConsoleUi.Log(nextCfg.AutoTranslateLyrics
                            ? "Tradutor automatico ATIVADO — recarregando letra em portugues..."
                            : "Tradutor automatico DESATIVADO — restaurando idioma original...");
                    }
                    if (nextCfg.AutoTranslateChineseOnly != prevTranslateZh)
                    {
                        ConsoleUi.Log(nextCfg.AutoTranslateChineseOnly
                            ? "Tradutor automatico SO Chines ATIVADO — traduzindo faixas em chines para PT..."
                            : "Tradutor automatico SO Chines DESATIVADO.");
                    }
                    if (nextCfg.LyricOffsetMs != prevOffset)
                    {
                        ConsoleUi.Log(string.Format("Sincronia das letras ajustada para {0}{1} ms.",
                            nextCfg.LyricOffsetMs > 0 ? "+" : "", nextCfg.LyricOffsetMs));
                    }
                }
                _pausedForSetup = false;
                if (_running) ConsoleUi.StartDashboard();
            }
            finally
            {
                _setupGate.Release();
            }
        }

        private static async Task OpenLyricsMenuAsync()
        {
            await _setupGate.WaitAsync();
            try
            {
                _pausedForSetup = true;
                ConsoleUi.StopDashboard();
                DashboardState snap = ConsoleUi.GetDashboardSnapshot();
                string activeTrackId = _currentTrackId ?? snap.TrackId ?? "";
                bool changed = await CmdSetup.RunLyricsMenuAsync(
                    Http,
                    activeTrackId,
                    snap.TrackName ?? "",
                    snap.ArtistName ?? "",
                    snap.DurationMs,
                    null,
                    Lyrics);

                if (changed)
                {
                    if (!string.IsNullOrEmpty(activeTrackId))
                    {
                        Lyrics.InvalidateCache(activeTrackId);
                        Translator.InvalidateTrack(activeTrackId);
                    }
                    Interlocked.Increment(ref _playbackGeneration);
                    if (_scheduler != null)
                    {
                        _scheduler.Stop();
                        _scheduler = null;
                    }
                    _currentTrackId = null;
                    _lyricsNotFoundActive = false;
                    ConsoleUi.Log("Letra atualizada! Recarregando sincronia no Discord...");
                }
                _pausedForSetup = false;
                if (_running) ConsoleUi.StartDashboard();
            }
            finally
            {
                _setupGate.Release();
            }
        }

        private static void ResolveActiveIdentity(
            out string displayName,
            out string handle,
            out string avatarUrl,
            out string accentColor,
            out string playingTrack,
            out string playingGame)
        {
            string accName = TokenVault.GetActiveAccountName() ?? "";
            AccountSummary sum = null;
            if (!string.IsNullOrEmpty(accName))
            {
                foreach (AccountSummary s in TokenVault.ListAccounts())
                {
                    if (string.Equals(s.Name, accName, StringComparison.OrdinalIgnoreCase))
                    {
                        sum = s;
                        break;
                    }
                }
            }

            string bannerColor;
            ProfileStore.ResolveEffectiveIdentity(sum, out displayName, out handle, out avatarUrl, out bannerColor);
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = Environment.UserName ?? "EchoUser";
            }
            accentColor = string.IsNullOrWhiteSpace(bannerColor) ? ThemeManager.Current.AccentHex : bannerColor;

            DashboardState snap = ConsoleUi.GetDashboardSnapshot();
            playingTrack = (snap.IsPlaying && !snap.IsPaused && !string.IsNullOrWhiteSpace(snap.TrackName))
                ? (string.IsNullOrWhiteSpace(snap.ArtistName) ? snap.TrackName : string.Format("{0} — {1}", snap.TrackName, snap.ArtistName))
                : "";
            DetectedGameInfo g = GameDetector.DetectActiveGame();
            playingGame = (g != null && g.Detected && !string.IsNullOrWhiteSpace(g.DisplayName))
                ? g.DisplayName.Trim()
                : "";
        }

        private static async Task<ChatMessage> SendChatWithActiveIdentityAsync(string text)
        {
            string displayName, handle, avatarUrl, accentColor, playingTrack, playingGame;
            ResolveActiveIdentity(out displayName, out handle, out avatarUrl, out accentColor, out playingTrack, out playingGame);
            return await Chat.SendMessageAsync(text, displayName, handle, avatarUrl, accentColor, playingTrack);
        }

        private static async Task<ChatCommandResult> ExecuteChatCommandWithActiveIdentityAsync(string command)
        {
            string displayName, handle, avatarUrl, accentColor, playingTrack, playingGame;
            ResolveActiveIdentity(out displayName, out handle, out avatarUrl, out accentColor, out playingTrack, out playingGame);
            return await Chat.ExecuteSlashCommandAsync(command, displayName);
        }

        private static async Task SendPresenceWithActiveIdentityAsync(bool isSharing, string shareTitle)
        {
            _chatSharingScreen = isSharing;
            _chatShareTitle = shareTitle ?? "";
            string displayName, handle, avatarUrl, accentColor, playingTrack, playingGame;
            ResolveActiveIdentity(out displayName, out handle, out avatarUrl, out accentColor, out playingTrack, out playingGame);
            await Chat.SendPresenceAsync(displayName, handle, avatarUrl, accentColor, playingTrack, isSharing, _chatShareTitle, _chatInVoiceCall, _chatVoiceMuted, playingGame);
        }

        private static async Task UpdateVoicePresenceWithActiveIdentityAsync(bool inVoice, bool muted)
        {
            _chatInVoiceCall = inVoice;
            _chatVoiceMuted = muted;
            string displayName, handle, avatarUrl, accentColor, playingTrack, playingGame;
            ResolveActiveIdentity(out displayName, out handle, out avatarUrl, out accentColor, out playingTrack, out playingGame);
            await Chat.SendPresenceAsync(displayName, handle, avatarUrl, accentColor, playingTrack, _chatSharingScreen, _chatShareTitle, inVoice, muted, playingGame);
        }

        private static async Task<ChatMessage> SendVoiceWithActiveIdentityAsync(string mediaDataUrl, int durationMs)
        {
            string displayName, handle, avatarUrl, accentColor, playingTrack, playingGame;
            ResolveActiveIdentity(out displayName, out handle, out avatarUrl, out accentColor, out playingTrack, out playingGame);
            return await Chat.SendVoiceMessageAsync(mediaDataUrl, durationMs, displayName, handle, avatarUrl, accentColor, playingTrack);
        }

        private static async Task<ChatMessage> SendSfxWithActiveIdentityAsync(string soundId, string label, string customAudio)
        {
            string displayName, handle, avatarUrl, accentColor, playingTrack, playingGame;
            ResolveActiveIdentity(out displayName, out handle, out avatarUrl, out accentColor, out playingTrack, out playingGame);
            return await Chat.SendSoundboardAsync(soundId, label, customAudio, displayName, handle, avatarUrl, accentColor, playingTrack);
        }

        private static async Task SendModerationWithActiveIdentityAsync(string action, string target, string value, string reason)
        {
            string displayName, handle, avatarUrl, accentColor, playingTrack, playingGame;
            ResolveActiveIdentity(out displayName, out handle, out avatarUrl, out accentColor, out playingTrack, out playingGame);
            await Chat.SendModerationActionAsync(action, target, value, reason, displayName);
        }

        private static void WireChatEvents()
        {
            if (_chatEventsWired) return;
            _chatEventsWired = true;
            Chat.StateChanged += delegate
            {
                ChatRoomSnapshot snap = Chat.GetSnapshot(false);
                ConsoleUi.UpdateState(delegate(DashboardState s)
                {
                    s.ChatRoom = snap.RoomCode;
                    s.ChatConnected = snap.Connected;
                    s.ChatUnreadCount = snap.UnreadCount;
                    s.ChatLastPreview = snap.LastPreview;
                });
            };
            Chat.PresenceRequested += delegate
            {
                Task ignored = Task.Run(delegate
                {
                    return SendPresenceWithActiveIdentityAsync(_chatSharingScreen, _chatShareTitle);
                });
            };
        }

        private static async Task OpenChatMenuAsync()
        {
            await _setupGate.WaitAsync();
            try
            {
                _pausedForSetup = true;
                ConsoleUi.StopDashboard();
                await ChatConsoleUi.RunChatScreenAsync(
                    Chat,
                    SendChatWithActiveIdentityAsync,
                    null,
                    SendModerationWithActiveIdentityAsync,
                    SendVoiceWithActiveIdentityAsync,
                    SendSfxWithActiveIdentityAsync);
                _pausedForSetup = false;
                if (_running) ConsoleUi.StartDashboard();
            }
            finally
            {
                _setupGate.Release();
            }
        }

        private static async Task OpenScreenMenuAsync()
        {
            await _setupGate.WaitAsync();
            try
            {
                _pausedForSetup = true;
                ConsoleUi.StopDashboard();
                while (true)
                {
                    try { Console.Clear(); } catch { }
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine("======================================================================");
                    Console.WriteLine("  ECHOSTATUS TELA & AUDIO (CMD)");
                    Console.WriteLine("======================================================================");
                    Console.ResetColor();
                    Console.WriteLine("  Pasta padrao: " + ScreenRecorderCmd.OutputDirectory);
                    Console.WriteLine();
                    Console.WriteLine("  [1] Gravar Tela em Video (.avi MJPEG direto em disco)");
                    Console.WriteLine("  [2] Capturar Print / Screenshot (.png)");
                    Console.WriteLine("  [3] Gravar Audio do Sistema / PC (.wav WASAPI)");
                    Console.WriteLine("  [4] Gravar Microfone (.wav)");
                    Console.WriteLine("  [5] Abrir Pasta de Gravacoes");
                    Console.WriteLine("  [0] Voltar ao Painel");
                    Console.WriteLine();
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine("  Dica: Para Overlay em Jogos, Call de Voz WebRTC e Painel de Som visual,");
                    Console.WriteLine("  use tambem a versao Desktop (EchoStatus.exe).");
                    Console.ResetColor();
                    Console.Write("\n  Escolha: ");

                    string opt = (Console.ReadLine() ?? "").Trim();
                    if (opt == "0" || opt == "") break;

                    if (opt == "1")
                    {
                        Console.WriteLine("\n  [*] Gravando tela em 10 FPS (Videos\\EchoStatus)...");
                        Console.WriteLine("  [*] Pressione QUALQUER TECLA a qualquer momento para parar e salvar.");
                        using (var cts = new CancellationTokenSource())
                        {
                            int frames = 0;
                            string outFile = null;
                            Exception recErr = null;
                            Task recTask = Task.Run(delegate
                            {
                                try
                                {
                                    outFile = ScreenRecorderCmd.RecordScreenToAvi(10, cts.Token, out frames);
                                }
                                catch (Exception ex)
                                {
                                    recErr = ex;
                                }
                            });

                            var sw = Stopwatch.StartNew();
                            while (!recTask.IsCompleted)
                            {
                                if (!Console.IsInputRedirected && Console.KeyAvailable)
                                {
                                    Console.ReadKey(true);
                                    cts.Cancel();
                                    break;
                                }
                                Console.Write("\r  [REC] Tempo: {0:mm\\:ss}   ", sw.Elapsed);
                                await Task.Delay(250);
                            }
                            await recTask;
                            Console.WriteLine();
                            if (recErr != null)
                            {
                                Console.ForegroundColor = ConsoleColor.Red;
                                Console.WriteLine("  [!] Erro ao gravar: " + recErr.Message);
                                Console.ResetColor();
                            }
                            else
                            {
                                Console.ForegroundColor = ConsoleColor.Green;
                                Console.WriteLine("  [OK] Gravacao salva ({0} frames): {1}", frames, outFile);
                                Console.ResetColor();
                            }
                        }
                        Console.Write("\n  Pressione qualquer tecla para continuar...");
                        if (!Console.IsInputRedirected) Console.ReadKey(true);
                    }
                    else if (opt == "2")
                    {
                        try
                        {
                            string png = ScreenRecorderCmd.CaptureScreenshotPng();
                            Console.ForegroundColor = ConsoleColor.Green;
                            Console.WriteLine("\n  [OK] Screenshot salva: " + png);
                            Console.ResetColor();
                        }
                        catch (Exception ex)
                        {
                            Console.ForegroundColor = ConsoleColor.Red;
                            Console.WriteLine("\n  [!] Erro no print: " + ex.Message);
                            Console.ResetColor();
                        }
                        Console.Write("\n  Pressione qualquer tecla para continuar...");
                        if (!Console.IsInputRedirected) Console.ReadKey(true);
                    }
                    else if (opt == "3" || opt == "4")
                    {
                        bool isSysAudio = (opt == "3");
                        Console.WriteLine(isSysAudio
                            ? "\n  [*] Gravando Audio do Sistema / PC (.wav WASAPI Loopback)..."
                            : "\n  [*] Gravando Microfone (.wav)...");
                        Console.WriteLine("  [*] Pressione QUALQUER TECLA para parar e salvar.");
                        using (var cts = new CancellationTokenSource())
                        {
                            int durMs = 0;
                            string outWav = null;
                            Exception audErr = null;
                            Task audTask = Task.Run(delegate
                            {
                                try
                                {
                                    outWav = isSysAudio
                                        ? AudioRecorderCmd.RecordSystemAudioToWav(cts.Token, out durMs)
                                        : AudioRecorderCmd.RecordMicToWav(44100, 2, 1800, cts.Token, out durMs);
                                }
                                catch (Exception ex)
                                {
                                    audErr = ex;
                                }
                            });

                            var sw = Stopwatch.StartNew();
                            while (!audTask.IsCompleted)
                            {
                                if (!Console.IsInputRedirected && Console.KeyAvailable)
                                {
                                    Console.ReadKey(true);
                                    cts.Cancel();
                                    break;
                                }
                                Console.Write("\r  [AUDIO REC] Tempo: {0:mm\\:ss}   ", sw.Elapsed);
                                await Task.Delay(250);
                            }
                            await audTask;
                            Console.WriteLine();
                            if (audErr != null)
                            {
                                Console.ForegroundColor = ConsoleColor.Red;
                                Console.WriteLine("  [!] Erro ao gravar audio: " + audErr.Message);
                                Console.ResetColor();
                            }
                            else
                            {
                                Console.ForegroundColor = ConsoleColor.Green;
                                Console.WriteLine("  [OK] Audio salvo ({0:0.0}s): {1}", durMs / 1000.0, outWav);
                                Console.ResetColor();
                            }
                        }
                        Console.Write("\n  Pressione qualquer tecla para continuar...");
                        if (!Console.IsInputRedirected) Console.ReadKey(true);
                    }
                    else if (opt == "5")
                    {
                        try
                        {
                            System.IO.Directory.CreateDirectory(ScreenRecorderCmd.OutputDirectory);
                            Process.Start("explorer.exe", ScreenRecorderCmd.OutputDirectory);
                        }
                        catch { }
                    }
                }
                _pausedForSetup = false;
                if (_running) ConsoleUi.StartDashboard();
            }
            finally
            {
                _setupGate.Release();
            }
        }

        private static async Task RunForegroundAsync(bool resetRequested, string directAccount, bool fromHandoff)
        {
            ConsoleUi.PrintBanner();

            bool sessionUnlocked = (fromHandoff && AuthGate.ConsumeValidHandoffToken())
                || (AuthGate.HasRememberedSession() && AuthGate.TryAutoLoginAsync().GetAwaiter().GetResult().Authenticated);
            if (!sessionUnlocked)
            {
                if (!AuthGate.PromptInteractiveLogin())
                {
                    Console.WriteLine("Saindo...");
                    return;
                }
                ConsoleUi.PrintBanner();
            }

            BackgroundLauncher.SignalEvent(BackgroundLauncher.HandoffEventName);

            if (resetRequested)
            {
                ConsoleUi.Log("--reset: apagando todas as contas salvas...");
                TokenVault.ClearAllAccounts();
            }

            BackgroundLauncher.RegisterCloseHandler(delegate
            {
                return HandleWindowCloseEvent();
            });

            Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
                StopAndClearStatusSync("Encerrando e limpando status no Discord...");
                Console.WriteLine("Status limpo. Ate logo!");
            };

            Status.OnUnauthorized(delegate
            {
                Task.Run(delegate { return SwitchAccountInteractiveAsync(false); });
            });

            bool loggedIn = await SelectAccountOnStartAsync(directAccount);
            if (!loggedIn)
            {
                if (!_handedOffToBackground) Console.WriteLine("Saindo...");
                return;
            }

            BackgroundLauncher.SignalEvent(BackgroundLauncher.HandoffEventName);

            await Status.VerifyCurrentUserAsync();
            if (fromHandoff)
            {
                Status.MarkSessionOwnsStatus();
            }
            else
            {
                await CheckAndGuardExistingStatusAsync(true);
            }
            RefreshAutoPauseDeadline();

            Chat.SetTranslator(Translator);
            WireChatEvents();
            Chat.Start();

            _allowAutoBackground = true;
            ConsoleUi.StartDashboard();

            // Loop de rede/SMTC desacoplado para manter animacao RGB sem travamentos
            Task pollTask = Task.Run(new Func<Task>(PollLoopAsync));

            while (_running)
            {
                try
                {
                    if (!Console.IsInputRedirected && Console.KeyAvailable)
                    {
                        ConsoleKeyInfo key = Console.ReadKey(true);
                        if (key.Key == ConsoleKey.P)
                        {
                            await TogglePauseCmdAsync();
                            continue;
                        }
                        if (key.Key == ConsoleKey.D0 || key.Key == ConsoleKey.NumPad0)
                        {
                            StopAndClearStatusSync("Encerrando e limpando status no Discord...");
                            break;
                        }
                        if (key.Key == ConsoleKey.B)
                        {
                            if (TryHandoffToBackground())
                            {
                                ConsoleUi.StopDashboard();
                                Console.ForegroundColor = ConsoleColor.Green;
                                Console.WriteLine(ThemeManager.Current.StealthMode
                                    ? "EchoStatus rodando em Modo Stealth (use o Gerenciador de Tarefas para fechar)."
                                    : "EchoStatus rodando em segundo plano! Confira o icone perto do relogio.");
                                Console.ResetColor();
                                await Task.Delay(900);
                            }
                            break;
                        }
                        if (key.Key == ConsoleKey.T)
                        {
                            await SwitchAccountInteractiveAsync(true);
                            continue;
                        }
                        if (key.Key == ConsoleKey.C)
                        {
                            await OpenVisualConfigAsync();
                            continue;
                        }
                        if (key.Key == ConsoleKey.L)
                        {
                            await OpenLyricsMenuAsync();
                            continue;
                        }
                        if (key.Key == ConsoleKey.M)
                        {
                            await OpenChatMenuAsync();
                            continue;
                        }
                    }
                }
                catch
                {
                }

                if (_isPlayingNow && !_pausedForSetup && !_pausedManual && _lastPollTimeMs > 0)
                {
                    long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    long est = _lastProgressMs + Math.Max(0, nowMs - _lastPollTimeMs);
                    if (_lastDurationMs > 0 && est > _lastDurationMs) est = _lastDurationMs;
                    ConsoleUi.UpdateState(delegate(DashboardState s)
                    {
                        s.ProgressMs = est;
                    });
                }

                var cfg = ThemeManager.Current;
                int uiDelay = cfg.EcoMode
                    ? (cfg.RgbMode ? UiTickRgbEcoMs : UiTickNormalEcoMs)
                    : (cfg.RgbMode ? UiTickRgbMs : UiTickNormalMs);
                if (cfg.RgbMode)
                {
                    double scale = cfg.EcoMode ? ((double)UiTickRgbEcoMs / UiTickRgbMs) : 1.0;
                    _rgbPhaseDeg = (_rgbPhaseDeg + cfg.RgbSpeed * 1.15 * scale) % 360.0;
                }
                ConsoleUi.TickAnimation(_rgbPhaseDeg, cfg.RgbMode);

                try
                {
                    await Task.Delay(uiDelay);
                }
                catch
                {
                }
            }

            if (!_handedOffToBackground)
            {
                ConsoleUi.StopDashboard();
            }
            try { await Task.WhenAny(pollTask, Task.Delay(400)); } catch { }
        }

        private static void RunBackground(string directAccount, bool fromHandoff)
        {
            if (!AuthGate.IsBackgroundAuthorized(fromHandoff))
            {
                BackgroundLauncher.SpawnNewConsoleWindow("");
                return;
            }

            BackgroundLauncher.SignalEvent(BackgroundLauncher.HandoffEventName);
            Thread.Sleep(250);

            BootAccountChoice bootChoice = BootAccountSelector.Resolve(
                TokenVault.ListAccounts(),
                directAccount,
                fromHandoff,
                TokenVault.HasEnvToken(),
                TokenVault.GetLastUsedAccountName(),
                delegate(IList<AccountSummary> accs) { return AccountPickerForm.PickAccount(accs); });

            if (bootChoice.Action == BootAccountAction.NeedSetup)
            {
                AuthGate.IssueOneTimeHandoffToken();
                BackgroundLauncher.SpawnNewConsoleWindow("--from-handoff");
                return;
            }
            if (bootChoice.Action == BootAccountAction.Cancelled || !TryAutoLoginAccount(bootChoice.AccountName))
            {
                return;
            }

            bool stealth = ThemeManager.Current.StealthMode;

            var tray = new TrayHost(
                TokenVault.GetActiveAccountName(),
                stealth,
                delegate { return ConsoleUi.GetTraySnapshot(); },
                delegate(bool paused)
                {
                    _pausedManual = paused;
                    Interlocked.Increment(ref _playbackGeneration);
                    if (paused)
                    {
                        if (_scheduler != null)
                        {
                            _scheduler.Stop();
                            _scheduler = null;
                        }
                        _currentTrackId = null;
                        _isPlayingNow = false;
                        Status.ClearCustomStatus();
                        ConsoleUi.UpdateState(delegate(DashboardState s) { s.IsPaused = true; });
                    }
                    else
                    {
                        RefreshAutoPauseDeadline();
                        ConsoleUi.UpdateState(delegate(DashboardState s) { s.IsPaused = false; });
                    }
                });

            Status.OnUnauthorized(delegate
            {
                BackgroundLauncher.SpawnNewConsoleWindow("");
                tray.StopAndExit(true);
            });

            Task workerTask = Task.Run(async delegate
            {
                for (int attempt = 0; attempt < 5 && _running; attempt++)
                {
                    string user = await Status.VerifyCurrentUserAsync();
                    if (!string.IsNullOrEmpty(user) || Status.LastVerifyUnauthorized) break;
                    try { await Task.Delay(2500); } catch { }
                }
                if (fromHandoff)
                {
                    Status.MarkSessionOwnsStatus();
                }
                else
                {
                    await CheckAndGuardExistingStatusAsync(!stealth);
                }
                RefreshAutoPauseDeadline();
                await PollLoopAsync();
            });

            Application.Run(tray);
            _running = false;
            if (_scheduler != null) _scheduler.Stop();

            if (tray.ExitInfo.ClearDiscordStatus)
            {
                try
                {
                    if (Interlocked.Exchange(ref _shutdownClearedOnce, 1) == 0)
                    {
                        Status.ShutdownAndClearAsync().Wait(4000);
                    }
                }
                catch
                {
                }
            }
            TokenVault.ClearMemorySession();
            try { Task.WhenAny(workerTask, Task.Delay(500)).Wait(600); } catch { }
        }

        private static async Task<bool> SelectAndActivateGuiAccountAsync(string accountName)
        {
            await _setupGate.WaitAsync();
            try
            {
                _pausedForSetup = true;
                Interlocked.Increment(ref _playbackGeneration);
                if (_scheduler != null)
                {
                    _scheduler.Stop();
                    _scheduler = null;
                }
                _currentTrackId = null;
                _isPlayingNow = false;
                lock (_lyricListLock)
                {
                    _currentLyricLines = new List<GuiLyricItem>();
                    _currentLyricIndex = -1;
                    _lastFormattedStatus = "";
                    _existingStatusPreview = "";
                }

                if (!string.IsNullOrEmpty(TokenVault.GetLoadedToken()))
                {
                    await Status.ClearCustomStatusImmediateAsync();
                }
                Status.ResetSessionState();

                AccountSummary sum = TokenVault.LoginAccount(accountName);
                if (sum == null)
                {
                    _pausedForSetup = false;
                    return false;
                }

                ApplyLoginState(new SetupResult
                {
                    AccountName = sum.Name,
                    Mode = "dpapi",
                    Username = sum.Username
                });

                BackgroundLauncher.SignalEvent(BackgroundLauncher.HandoffEventName);
                await Status.VerifyCurrentUserAsync();
                await CheckAndGuardExistingStatusAsync(false);
                RefreshAutoPauseDeadline();
                _pausedForSetup = false;
                return true;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("GuiAccountSelect", "Erro ao ativar conta", ex);
                _pausedForSetup = false;
                return false;
            }
            finally
            {
                _setupGate.Release();
            }
        }

        private static void ActivateAuthenticatedGuiSession()
        {
            BackgroundLauncher.SignalEvent(BackgroundLauncher.HandoffEventName);
            Chat.SetTranslator(Translator);
            WireChatEvents();
            Chat.Start();
            if (TokenVault.HasEnvToken())
            {
                ConsoleUi.UpdateState(delegate(DashboardState s) { s.AccountName = "DISCORD_USER_TOKEN"; });
                Task.Run(delegate { return Status.VerifyCurrentUserAsync(); });
                return;
            }

            List<AccountSummary> accounts = TokenVault.ListAccounts();
            if (accounts.Count == 1)
            {
                string only = accounts[0].Name;
                Task.Run(delegate { return SelectAndActivateGuiAccountAsync(only); });
            }
        }

        private static int _shutdownClearedOnce;

        private static async Task RunGuiBridgeAsync(int parentPid, string desktopExePath)
        {
            _guiBridgeActive = true;
            Interlocked.Exchange(ref _shutdownClearedOnce, 0);

            BackgroundLauncher.RegisterCloseHandler(delegate
            {
                _running = false;
                _pausedManual = true;
                Interlocked.Increment(ref _playbackGeneration);
                if (_scheduler != null) { try { _scheduler.Stop(); } catch { } }
                try { Chat.Stop(); } catch { }
                if (Interlocked.Exchange(ref _shutdownClearedOnce, 1) == 0)
                {
                    try { Status.ShutdownAndClearAsync().Wait(3800); } catch { }
                }
                TokenVault.ClearMemorySession();
                return false;
            });

            Status.OnUnauthorized(delegate
            {
                _pausedManual = true;
                if (_scheduler != null)
                {
                    _scheduler.Stop();
                    _scheduler = null;
                }
                ConsoleUi.UpdateState(delegate(DashboardState s)
                {
                    s.DiscordConnected = false;
                    s.DiscordState = "Token expirado (401)";
                    s.IsPaused = true;
                    s.PauseNote = "Token do Discord expirado (401). Atualize a conta em Contas.";
                });
                ConsoleUi.Log("Token expirado (401). Selecione ou adicione uma conta valida.");
            });

            var callbacks = new GuiBridgeCallbacks
            {
                AudioAi = AudioAi,
                GetExtras = delegate
                {
                    lock (_lyricListLock)
                    {
                        return new GuiRuntimeExtras
                        {
                            CurrentTrackId = _currentTrackId ?? "",
                            LyricsProviderLabel = _lastLyricsProviderLabel,
                            HasCustomLyrics = _hasCustomLyricsActive,
                            LyricsNotFound = _lyricsNotFoundActive,
                            BlockedByExistingStatus = _blockedByExistingStatus,
                            ExistingStatusPreview = _existingStatusPreview,
                            FormattedStatus = _lastFormattedStatus,
                            CurrentLyricIndex = _currentLyricIndex,
                            Lyrics = new List<GuiLyricItem>(_currentLyricLines)
                        };
                    }
                },
                TogglePauseAsync = async delegate
                {
                    await TogglePauseInternalAsync(false);
                    return ConsoleUi.GetDashboardSnapshot().IsPaused;
                },
                ForceClearStatusAsync = async delegate
                {
                    bool cleared = await Status.ForceClearCustomStatusAsync();
                    if (cleared)
                    {
                        _blockedByExistingStatus = false;
                        _pausedManual = false;
                        _currentTrackId = null;
                        lock (_lyricListLock) { _existingStatusPreview = ""; }
                        RefreshAutoPauseDeadline();
                        ConsoleUi.UpdateState(delegate(DashboardState s)
                        {
                            s.IsPaused = false;
                            s.PauseNote = string.Empty;
                            s.DiscordState = "Conectado";
                        });
                        ConsoleUi.Log("Status anterior apagado. Sincronizacao retomada.");
                    }
                    return cleared;
                },
                ResyncPlayback = delegate
                {
                    Interlocked.Increment(ref _playbackGeneration);
                    if (_scheduler != null)
                    {
                        _scheduler.Stop();
                        _scheduler = null;
                    }
                    _currentTrackId = null;
                },
                SelectAccountAsync = delegate(string name)
                {
                    return SelectAndActivateGuiAccountAsync(name);
                },
                SearchLyricsAsync = delegate(string title, string artist, long durationMs)
                {
                    return Lyrics.SearchCandidatesAsync(title, artist, durationMs);
                },
                OnInvalidateLyrics = delegate(string trackId)
                {
                    Lyrics.InvalidateCache(trackId);
                    Translator.InvalidateTrack(trackId);
                },
                GetChatSnapshot = delegate(bool markRead)
                {
                    return Chat.GetSnapshot(markRead);
                },
                SendChatMessageAsync = delegate(string text)
                {
                    return SendChatWithActiveIdentityAsync(text);
                },
                ExecuteChatCommandAsync = delegate(string cmd)
                {
                    return ExecuteChatCommandWithActiveIdentityAsync(cmd);
                },
                ClearChatLocal = delegate
                {
                    Chat.ClearLocalMessages();
                },
                UpdateChatConfig = delegate(Dictionary<string, object> body)
                {
                    bool hasRoom = body.ContainsKey("roomCode");
                    bool hasPass = body.ContainsKey("password");
                    bool hasRelay = body.ContainsKey("relayBaseUrl");
                    bool hasNick = body.ContainsKey("nickname");
                    bool? shareTrack = body.ContainsKey("shareNowPlaying")
                        ? (bool?)Convert.ToBoolean(body["shareNowPlaying"])
                        : null;
                    Chat.UpdatePreferences(
                        hasRoom, hasRoom ? Convert.ToString(body["roomCode"]) : "",
                        hasPass, hasPass ? Convert.ToString(body["password"]) : "",
                        hasRelay, hasRelay ? Convert.ToString(body["relayBaseUrl"]) : "",
                        hasNick, hasNick ? Convert.ToString(body["nickname"]) : "",
                        shareTrack);
                },
                MarkChatRead = delegate
                {
                    Chat.MarkRead();
                },
                ModerationActionAsync = delegate(string action, string target, string value, string reason)
                {
                    return SendModerationWithActiveIdentityAsync(action, target, value, reason);
                },
                SendChatPresenceAsync = delegate(bool isSharing, string shareTitle)
                {
                    return SendPresenceWithActiveIdentityAsync(isSharing, shareTitle);
                },
                UpdateVoicePresenceAsync = delegate(bool inVoice, bool vMuted)
                {
                    return UpdateVoicePresenceWithActiveIdentityAsync(inVoice, vMuted);
                },
                SendChatVoiceAsync = delegate(string mediaData, int durMs)
                {
                    return SendVoiceWithActiveIdentityAsync(mediaData, durMs);
                },
                SendChatSfxAsync = delegate(string soundId, string label, string customAudio)
                {
                    return SendSfxWithActiveIdentityAsync(soundId, label, customAudio);
                },
                SendRtcSignalAsync = delegate(string toSenderId, string signalType, string payloadJson)
                {
                    return Chat.SendRtcSignalAsync(toSenderId, signalType, payloadJson);
                },
                DrainRtcSignals = delegate
                {
                    return Chat.DrainRtcSignals();
                },
                OnConfigChanged = delegate
                {
                    RefreshAutoPauseDeadline();
                    Interlocked.Increment(ref _playbackGeneration);
                    if (_scheduler != null)
                    {
                        _scheduler.Stop();
                        _scheduler = null;
                    }
                    _currentTrackId = null;
                    Task ignoredChatTr = Chat.RetranslateExistingAsync();
                },
                OnAuthSucceeded = delegate
                {
                    ActivateAuthenticatedGuiSession();
                },
                OnOpenCmd = delegate
                {
                    _pausedManual = true;
                    Interlocked.Increment(ref _playbackGeneration);
                    if (_scheduler != null)
                    {
                        _scheduler.Stop();
                        _scheduler = null;
                    }
                    _currentTrackId = null;
                    ConsoleUi.UpdateState(delegate(DashboardState s)
                    {
                        s.IsPaused = true;
                        s.PauseNote = "Transferido para janela CMD (clique Retomar para usar aqui)";
                    });
                    AuthGate.IssueOneTimeHandoffToken();
                    BackgroundLauncher.SpawnNewConsoleWindow("--from-handoff");
                },
                OnShutdownRequested = delegate
                {
                    _running = false;
                    _pausedManual = true;
                },
                OnShutdownRequestedAsync = async delegate
                {
                    _allowAutoBackground = false;
                    _pausedManual = true;
                    _running = false;
                    Interlocked.Increment(ref _playbackGeneration);
                    if (_scheduler != null)
                    {
                        _scheduler.Stop();
                        _scheduler = null;
                    }
                    Chat.Stop();
                    AudioAi.StopCurrentSession(true);
                    if (Interlocked.Exchange(ref _shutdownClearedOnce, 1) == 0)
                    {
                        await Status.ShutdownAndClearAsync();
                    }
                }
            };

            AudioAi.OnLyricsReady = delegate(string foundTrackId, string foundSrc, List<LyricLine> foundLines)
            {
                if (_running && !_pausedForSetup && !_pausedManual &&
                    !string.IsNullOrEmpty(foundTrackId) &&
                    string.Equals(_currentTrackId, foundTrackId, StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref _playbackGeneration);
                    _currentTrackId = null;
                }
            };

            using (var bridge = new GuiBridgeServer(Http, callbacks))
            {
                bridge.Start(0);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "ECHOBRIDGE {0} {1}", bridge.Port, bridge.AuthToken));
                Console.Out.Flush();

                Task ignoredStartupTask = Task.Run(delegate
                {
                    if (!string.IsNullOrEmpty(desktopExePath))
                    {
                        StartupManager.RegisterDesktopExecutable(desktopExePath);
                    }
                    StartupManager.MigrateLegacyBackgroundStartupIfNeeded();
                });

                Chat.SetTranslator(Translator);
                if (AuthGate.IsAuthenticated)
                {
                    ActivateAuthenticatedGuiSession();
                }
                else if (AuthGate.HasRememberedSession())
                {
                    Task ignoredAutoTask = AuthGate.EnsureAutoLoginAttemptedAsync().ContinueWith(delegate(Task<AuthResult> t)
                    {
                        if (!t.IsFaulted && t.Result != null && t.Result.Authenticated)
                        {
                            ActivateAuthenticatedGuiSession();
                        }
                    });
                }

                Task pollTask = Task.Run(new Func<Task>(PollLoopAsync));
                long lastParentCheckMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

                while (_running)
                {
                    if (_isPlayingNow && !_pausedForSetup && !_pausedManual && _lastPollTimeMs > 0)
                    {
                        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        long est = _lastProgressMs + Math.Max(0, nowMs - _lastPollTimeMs);
                        if (_lastDurationMs > 0 && est > _lastDurationMs) est = _lastDurationMs;
                        ConsoleUi.UpdateState(delegate(DashboardState s) { s.ProgressMs = est; });
                    }

                    if (parentPid > 0)
                    {
                        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        if (nowMs - lastParentCheckMs >= 400)
                        {
                            lastParentCheckMs = nowMs;
                            try
                            {
                                using (Process p = Process.GetProcessById(parentPid))
                                {
                                    if (p.HasExited) _running = false;
                                }
                            }
                            catch
                            {
                                _running = false;
                            }
                        }
                    }

                    try { await Task.Delay(250); } catch { }
                }

                if (_scheduler != null) _scheduler.Stop();
                Chat.Stop();
                AudioAi.Dispose();
                if (Interlocked.Exchange(ref _shutdownClearedOnce, 1) == 0)
                {
                    try
                    {
                        await Task.WhenAny(Status.ShutdownAndClearAsync(), Task.Delay(4000));
                    }
                    catch
                    {
                    }
                }
                TokenVault.ClearMemorySession();
                try { await Task.WhenAny(pollTask, Task.Delay(400)); } catch { }
            }
        }
    }
}
