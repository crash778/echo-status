using System;
using System.Collections.Generic;
using System.Text;

namespace DiscordLyricsStatus
{
    public sealed class DashboardState
    {
        public string AccountName { get; set; }
        public string DiscordState { get; set; }
        public bool DiscordConnected { get; set; }
        public int UpdatesSent { get; set; }
        public int RateLimitsHit { get; set; }
        public int HttpErrorCount { get; set; }
        public long LastDiscordUpdateMs { get; set; }

        public bool IsPaused { get; set; }
        public string PauseNote { get; set; }
        public int AutoPauseRemainingSec { get; set; }

        public bool IsPlaying { get; set; }
        public int TrackPlayCount { get; set; }
        public string SourceApp { get; set; }
        public string TrackName { get; set; }
        public string ArtistName { get; set; }
        public string AlbumName { get; set; }
        public long ProgressMs { get; set; }
        public long DurationMs { get; set; }

        public string PrevLyric { get; set; }
        public string CurrentLyric { get; set; }
        public string NextLyric { get; set; }
        public int TotalLyricLines { get; set; }
        public string TrackId { get; set; }
        public bool LyricsNotFound { get; set; }
        public string LyricSourceNote { get; set; }

        public string ChatRoom { get; set; }
        public bool ChatConnected { get; set; }
        public int ChatUnreadCount { get; set; }
        public string ChatLastPreview { get; set; }
    }

    /// <summary>
    /// Interface visual TrueColor (24-bit ANSI com renderizacao em buffer unico sem travar no modo RGB).
    /// </summary>
    public static class ConsoleUi
    {
        private const int MaxLogs = 5;
        private const int MaxGuiLogs = 60;
        private static readonly string[] EqualizerFrames = new[]
        {
            "▂▄▆█▆▄",
            "▄▆█▆▄▂",
            "▆█▆▄▂▄",
            "█▆▄▂▄▆",
            "▆▄▂▄▆█",
            "▄▂▄▆█▆"
        };

        private static readonly object _uiLock = new object();
        private static readonly Queue<string> _logs = new Queue<string>();
        private static readonly Queue<string> _guiLogs = new Queue<string>();
        private static readonly DashboardState _state = new DashboardState
        {
            DiscordState = "Aguardando login",
            DiscordConnected = false,
            LyricSourceNote = "Aguardando musica..."
        };

        private static bool _dashboardActive;
        private static bool _plainMode;
        private static bool _vtEnabled;
        private static int _lastWidth = -1;
        private static int _lastHeight = -1;
        private static int _lastMenuWinW = -1;
        private static int _lastMenuWinH = -1;
        private static double _rgbPhaseDeg;
        private static int _animTick;
        private static long _lastDwmUpdateMs;
        private static volatile bool _renderDirty;
        private static Action _activeMenuDrawer;
        private static string _promptPrefixLine;

        public static void Initialize(bool forcePlain)
        {
            lock (_uiLock)
            {
                _plainMode = forcePlain || Console.IsOutputRedirected;
                _vtEnabled = !_plainMode && NativeWindowTheme.EnableVirtualTerminal();
                try
                {
                    Console.OutputEncoding = Encoding.UTF8;
                    Console.InputEncoding = Encoding.UTF8;
                    Console.Title = "EchoStatus";
                }
                catch
                {
                }
            }
        }

        public static void ApplyThemeNow()
        {
            lock (_uiLock)
            {
                if (_plainMode) return;
                ApplyChromeAndPalette(_rgbPhaseDeg);
            }
        }

        public static void TickAnimation(double newRgbPhaseDeg, bool rgbModeActive)
        {
            lock (_uiLock)
            {
                _rgbPhaseDeg = newRgbPhaseDeg;
                _animTick++;
                if (_plainMode) return;

                if (rgbModeActive)
                {
                    long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    if (nowMs - _lastDwmUpdateMs >= 95)
                    {
                        _lastDwmUpdateMs = nowMs;
                        RgbColor acc = ThemeManager.GetEffectiveAccent(_rgbPhaseDeg);
                        RgbColor cap = ThemeManager.GetEffectiveCaption(_rgbPhaseDeg);
                        NativeWindowTheme.ApplyWindowChrome(cap, acc);
                    }
                    if (_dashboardActive)
                    {
                        RenderInternal();
                        _renderDirty = false;
                    }
                }
                else if (_dashboardActive && (_renderDirty || _state.IsPlaying))
                {
                    RenderInternal();
                    _renderDirty = false;
                }
            }
        }

        private static void ClearScreenCleanly()
        {
            try
            {
                if (_vtEnabled && !Console.IsOutputRedirected)
                {
                    Console.Write("\x1b[0m\x1b[2J\x1b[3J\x1b[H");
                }
                else
                {
                    Console.Clear();
                }
                Console.SetCursorPosition(0, 0);
            }
            catch
            {
            }
        }

        private static void RecordMenuViewport()
        {
            try
            {
                _lastMenuWinW = Console.WindowWidth;
                _lastMenuWinH = Console.WindowHeight;
            }
            catch
            {
            }
        }

        public static void SetPromptPrefixLine(string line)
        {
            lock (_uiLock)
            {
                _promptPrefixLine = line;
            }
        }

        public static bool RedrawPromptIfResized(string prompt, string visibleValue)
        {
            lock (_uiLock)
            {
                if (_plainMode || _activeMenuDrawer == null || Console.IsOutputRedirected)
                {
                    return false;
                }
                try
                {
                    int curW = Console.WindowWidth;
                    int curH = Console.WindowHeight;
                    if (curW == _lastMenuWinW && curH == _lastMenuWinH)
                    {
                        return false;
                    }
                    _activeMenuDrawer();
                    if (!string.IsNullOrEmpty(_promptPrefixLine))
                    {
                        Console.WriteLine(_promptPrefixLine);
                    }
                    Console.ForegroundColor = ConsoleColor.Cyan;
                    Console.Write(" > ");
                    Console.ForegroundColor = ConsoleColor.White;
                    Console.Write(prompt ?? "");
                    Console.Write(visibleValue ?? "");
                    Console.ResetColor();
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        private static void ApplyChromeAndPalette(double phaseDeg)
        {
            RgbColor acc = ThemeManager.GetEffectiveAccent(phaseDeg);
            RgbColor cap = ThemeManager.GetEffectiveCaption(phaseDeg);
            RgbColor bg = ThemeManager.GetEffectiveBackground();
            RgbColor fg = ThemeManager.GetEffectiveText();

            NativeWindowTheme.ApplyWindowChrome(cap, acc);
            NativeWindowTheme.ApplyTerminalBackground(bg, fg);
        }

        public static void PrintBanner()
        {
            lock (_uiLock)
            {
                PrintBannerInternal(true);
            }
        }

        private static void PrintBannerInternal(bool clearScreen)
        {
            if (_plainMode)
            {
                Console.WriteLine("=== EchoStatus ===");
                return;
            }

            ApplyChromeAndPalette(_rgbPhaseDeg);
            if (clearScreen) ClearScreenCleanly();

            int w = GetBoxWidth();
            var cfg = ThemeManager.Current;
            RgbColor accent = ThemeManager.GetEffectiveAccent(_rgbPhaseDeg);
            RgbColor secondary = ThemeManager.GetEffectiveSecondary(_rgbPhaseDeg);
            RgbColor text = ThemeManager.GetEffectiveText();
            RgbColor bg = ThemeManager.GetEffectiveBackground();

            var sb = new StringBuilder(2048);
            AppendBorderLine(sb, w, '╔', '═', '╗', accent, bg, cfg.RgbMode);
            AppendCenteredRow(sb, w, "♪  ECHOSTATUS  ♪", accent, text, bg, cfg.RgbMode);
            AppendCenteredRow(sb, w,
                string.Format("Tema: {0}  |  Barra: {1}  |  Fundo: {2}",
                    cfg.PresetName ?? "Custom",
                    cfg.RgbMode ? "RGB" : cfg.CaptionHex,
                    cfg.BackgroundHex),
                accent, secondary, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╚', '═', '╝', accent, bg, cfg.RgbMode);
            sb.AppendLine();
            Console.Write(sb.ToString());
        }

        public static void PrintAuthGateBox()
        {
            lock (_uiLock)
            {
                _activeMenuDrawer = delegate { PrintAuthGateBoxInternal(); };
                PrintAuthGateBoxInternal();
            }
        }

        private static void PrintAuthGateBoxInternal()
        {
            if (_plainMode)
            {
                Console.WriteLine("=== Autenticacao Obrigatoria ===");
                return;
            }

            ApplyChromeAndPalette(_rgbPhaseDeg);
            ClearScreenCleanly();
            RecordMenuViewport();
            try { Console.CursorVisible = true; } catch { }

            var cfg = ThemeManager.Current;
            RgbColor accent = ThemeManager.GetEffectiveAccent(_rgbPhaseDeg);
            RgbColor secondary = ThemeManager.GetEffectiveSecondary(_rgbPhaseDeg);
            RgbColor text = ThemeManager.GetEffectiveText();
            RgbColor muted = BlendColor(text, ThemeManager.GetEffectiveBackground(), 0.45);
            RgbColor bg = ThemeManager.GetEffectiveBackground();

            int w = GetBoxWidth();
            var sb = new StringBuilder(2048);
            AppendBorderLine(sb, w, '╔', '═', '╗', accent, bg, cfg.RgbMode);
            AppendCenteredRow(sb, w, "ECHOSTATUS  •  LOGIN / REGISTRO", accent, text, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
            AppendRow(sb, w, " Entre com sua conta ou crie uma nova usando Invite + E-mail (6 digitos).", accent, secondary, bg, cfg.RgbMode);
            AppendRow(sb, w, " Sessao 'Lembre de mim' vinculada ao HWID deste PC.", accent, muted, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╚', '═', '╝', accent, bg, cfg.RgbMode);
            sb.AppendLine();
            Console.Write(sb.ToString());
        }

        public static void PrintAccountMenu(List<AccountSummary> accounts)
        {
            lock (_uiLock)
            {
                List<AccountSummary> snapshot = accounts != null ? new List<AccountSummary>(accounts) : new List<AccountSummary>();
                _activeMenuDrawer = delegate
                {
                    PrintBannerInternal(true);
                    PrintAccountMenuInternal(snapshot);
                };
                PrintAccountMenuInternal(snapshot);
            }
        }

        private static void PrintAccountMenuInternal(List<AccountSummary> accounts)
        {
            if (_plainMode)
            {
                Console.WriteLine("=== Menu de Contas ===");
                if (accounts != null)
                {
                    foreach (var acc in accounts)
                    {
                        Console.WriteLine(" - " + acc.Name + (string.IsNullOrEmpty(acc.Username) ? "" : " (@" + acc.Username + ")"));
                    }
                }
                return;
            }

            RecordMenuViewport();
            try { Console.CursorVisible = true; } catch { }

            var cfg = ThemeManager.Current;
            RgbColor accent = ThemeManager.GetEffectiveAccent(_rgbPhaseDeg);
            RgbColor secondary = ThemeManager.GetEffectiveSecondary(_rgbPhaseDeg);
            RgbColor text = ThemeManager.GetEffectiveText();
            RgbColor muted = BlendColor(text, ThemeManager.GetEffectiveBackground(), 0.45);
            RgbColor bg = ThemeManager.GetEffectiveBackground();

            int w = GetBoxWidth();
            var sb = new StringBuilder(4096);
            AppendBorderLine(sb, w, '╔', '═', '╗', accent, bg, cfg.RgbMode);
            AppendCenteredRow(sb, w, "ECHOSTATUS  •  LOGIN / REGISTER", accent, text, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
            AppendRow(sb, w, " Contas salvas:", accent, secondary, bg, cfg.RgbMode);

            if (accounts == null || accounts.Count == 0)
            {
                AppendRow(sb, w, "   (Nenhuma conta cadastrada ainda — escolha [2] Register)", accent, new RgbColor(255, 209, 102), bg, cfg.RgbMode);
            }
            else
            {
                foreach (var acc in accounts)
                {
                    string userTag = string.IsNullOrEmpty(acc.Username) ? "" : " (@" + acc.Username + ")";
                    AppendRow(sb, w, "   ● " + acc.Name + userTag, accent, new RgbColor(87, 242, 135), bg, cfg.RgbMode);
                }
            }

            AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [1] Login     — Entrar usando o nome da conta", accent, text, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [2] Register  — Cadastrar nova conta (nome + token)", accent, text, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [3] Remover   — Apagar uma conta salva", accent, text, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [4] Config    — Cores (#HEX), RGB, fundo, timer, stealth e saida", accent, secondary, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [5] Changelog — Ver tudo que foi adicionado, alterado e removido", accent, secondary, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [0] Sair      — Fechar o aplicativo", accent, muted, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╚', '═', '╝', accent, bg, cfg.RgbMode);
            sb.AppendLine();
            Console.Write(sb.ToString());
        }

        public static void PrintRegisterBox()
        {
            lock (_uiLock)
            {
                _activeMenuDrawer = delegate { PrintRegisterBoxInternal(); };
                PrintRegisterBoxInternal();
            }
        }

        private static void PrintRegisterBoxInternal()
        {
            if (_plainMode)
            {
                Console.WriteLine("=== Registrar Nova Conta (nome + token) ===");
                return;
            }

            ApplyChromeAndPalette(_rgbPhaseDeg);
            ClearScreenCleanly();
            RecordMenuViewport();
            try { Console.CursorVisible = true; } catch { }

            var cfg = ThemeManager.Current;
            RgbColor green = new RgbColor(87, 242, 135);
            RgbColor secondary = ThemeManager.GetEffectiveSecondary(_rgbPhaseDeg);
            RgbColor text = ThemeManager.GetEffectiveText();
            RgbColor bg = ThemeManager.GetEffectiveBackground();

            int w = GetBoxWidth();
            var sb = new StringBuilder(2048);
            AppendBorderLine(sb, w, '╔', '═', '╗', green, bg, cfg.RgbMode);
            AppendCenteredRow(sb, w, "REGISTER  •  CADASTRAR CONTA", green, text, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╠', '═', '╣', green, bg, cfg.RgbMode);
            AppendRow(sb, w, " Como pegar seu Discord User Token:", green, secondary, bg, cfg.RgbMode);
            AppendRow(sb, w, "  1. Abra discord.com/app no navegador e aperte F12 -> Network", green, text, bg, cfg.RgbMode);
            AppendRow(sb, w, "  2. Faca qualquer acao no Discord (ex: trocar de servidor)", green, text, bg, cfg.RgbMode);
            AppendRow(sb, w, "  3. Clique em uma requisicao -> Request Headers -> Authorization", green, text, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╚', '═', '╝', green, bg, cfg.RgbMode);
            sb.AppendLine();
            Console.Write(sb.ToString());
        }

        public static void PrintLyricsMenu(string trackName, string artistName, bool hasCustom, bool notFound)
        {
            lock (_uiLock)
            {
                _activeMenuDrawer = delegate { PrintLyricsMenuInternal(trackName, artistName, hasCustom, notFound); };
                PrintLyricsMenuInternal(trackName, artistName, hasCustom, notFound);
            }
        }

        private static void PrintLyricsMenuInternal(string trackName, string artistName, bool hasCustom, bool notFound)
        {
            if (_plainMode)
            {
                Console.WriteLine("=== Letras (Busca Multi-Fonte & Manual) ===");
                return;
            }

            ApplyChromeAndPalette(_rgbPhaseDeg);
            ClearScreenCleanly();
            RecordMenuViewport();
            try { Console.CursorVisible = true; } catch { }

            ThemeConfig cfg = ThemeManager.Current;
            RgbColor accent = ThemeManager.GetEffectiveAccent(_rgbPhaseDeg);
            RgbColor secondary = ThemeManager.GetEffectiveSecondary(_rgbPhaseDeg);
            RgbColor text = ThemeManager.GetEffectiveText();
            RgbColor bg = ThemeManager.GetEffectiveBackground();
            RgbColor muted = BlendColor(text, bg, 0.45);
            RgbColor green = new RgbColor(87, 242, 135);
            RgbColor yellow = new RgbColor(255, 209, 102);

            int w = GetBoxWidth();
            var sb = new StringBuilder(4096);
            AppendBorderLine(sb, w, '╔', '═', '╗', accent, bg, cfg.RgbMode);
            AppendCenteredRow(sb, w, "LETRAS  •  BUSCA ONLINE MULTI-FONTE & LETRA MANUAL", accent, text, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);

            string targetLabel = string.IsNullOrEmpty(trackName)
                ? "Nenhuma musica tocando no momento"
                : (string.IsNullOrEmpty(artistName) ? trackName : string.Format("{0} — {1}", trackName, artistName));
            AppendRow(sb, w, "  Faixa ativa: " + Truncate(targetLabel, Math.Max(20, w - 18)), accent, secondary, bg, cfg.RgbMode);

            if (hasCustom)
            {
                AppendRow(sb, w, "  Status     : [Letra personalizada salva no PC]", accent, green, bg, cfg.RgbMode);
            }
            else if (notFound)
            {
                AppendRow(sb, w, "  Aviso      : [!] Nao encontrei em nenhuma fonte automatica!", accent, yellow, bg, cfg.RgbMode);
            }

            AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [1] Buscar letra online (LRCLIB / KuGou / NetEase / Lyrics.ovh)", accent, green, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [2] Colar letra manual (.lrc ou texto simples pro perfil)", accent, secondary, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [3] Remover letra salva desta musica", accent, text, bg, cfg.RgbMode);
            AppendRow(sb, w, "  [0] Voltar ao painel", accent, muted, bg, cfg.RgbMode);
            AppendBorderLine(sb, w, '╚', '═', '╝', accent, bg, cfg.RgbMode);
            sb.AppendLine();
            Console.Write(sb.ToString());
        }

        public static void PrintNotFoundAlertBox(string trackLabel)
        {
            if (_plainMode)
            {
                Console.WriteLine(string.Format("[AVISO] Nao encontrei a letra de \"{0}\". Voce vai ter que achar manualmente.", trackLabel ?? ""));
                return;
            }
            ThemeConfig cfg = ThemeManager.Current;
            RgbColor yellow = new RgbColor(255, 209, 102);
            RgbColor text = ThemeManager.GetEffectiveText();
            RgbColor bg = ThemeManager.GetEffectiveBackground();
            int w = Math.Min(GetBoxWidth(), 78);
            var sb = new StringBuilder(1024);
            AppendBorderLine(sb, w, '╔', '═', '╗', yellow, bg, false);
            AppendRow(sb, w, "  [!] AVISO — LETRA NAO ENCONTRADA", yellow, yellow, bg, false);
            AppendRow(sb, w, "  Nao encontrei: " + Truncate(trackLabel ?? "musica atual", Math.Max(20, w - 20)), yellow, text, bg, false);
            AppendRow(sb, w, "  Voce tera que achar outro nome ou colar manualmente na opcao [2].", yellow, text, bg, false);
            AppendBorderLine(sb, w, '╚', '═', '╝', yellow, bg, false);
            Console.WriteLine(sb.ToString());
        }

        public static void PrintThemeMenu(ThemeConfig cfg, string wtSettingsPath)
        {
            lock (_uiLock)
            {
                _activeMenuDrawer = delegate { PrintThemeMenuInternal(ThemeManager.Current, wtSettingsPath); };
                PrintThemeMenuInternal(cfg, wtSettingsPath);
            }
        }

        private static void PrintThemeMenuInternal(ThemeConfig cfg, string wtSettingsPath)
        {
            if (_plainMode)
            {
                Console.WriteLine("=== Configuracoes (Visual / Timer / Stealth / Saida) ===");
                return;
            }

            ApplyChromeAndPalette(_rgbPhaseDeg);
            ClearScreenCleanly();
            RecordMenuViewport();
            try { Console.CursorVisible = true; } catch { }

                RgbColor accent = ThemeManager.GetEffectiveAccent(_rgbPhaseDeg);
                RgbColor secondary = ThemeManager.GetEffectiveSecondary(_rgbPhaseDeg);
                RgbColor text = ThemeManager.GetEffectiveText();
                RgbColor bg = ThemeManager.GetEffectiveBackground();
                RgbColor muted = BlendColor(text, bg, 0.45);
                RgbColor green = new RgbColor(87, 242, 135);
                RgbColor yellow = new RgbColor(255, 209, 102);

                int w = GetBoxWidth();
                var sb = new StringBuilder(6144);
                AppendBorderLine(sb, w, '╔', '═', '╗', accent, bg, cfg.RgbMode);
                AppendCenteredRow(sb, w, "CONFIGURACOES  •  VISUAL, TIMER, STEALTH & SAIDA", accent, text, bg, cfg.RgbMode);
                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  Tema: {0}  |  RGB: {1}  |  Fundo: {2}",
                    cfg.PresetName ?? "Custom", cfg.RgbMode ? "LIGADO" : "Desligado", cfg.BackgroundHex),
                    accent, secondary, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  Bordas: {0}  |  Barra (X): {1}  |  Texto: {2}",
                    cfg.AccentHex, cfg.CaptionHex, cfg.TextHex),
                    accent, text, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  WinTerminal: {0}",
                    string.IsNullOrEmpty(wtSettingsPath) ? "Nao detectado (CMD usa cor solida)" : "Detectado (aceita foto de fundo)"),
                    accent, muted, bg, cfg.RgbMode);

                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
                AppendRow(sb, w, "  [1] Tema Discord Dark (#5865F2)   [2] Tema Spotify Neon (#1DB954)", accent, text, bg, cfg.RgbMode);
                AppendRow(sb, w, "  [3] Tema Cyberpunk    (#FF2E93)   [4] Tema Gamer RGB (Arco-iris)", accent, green, bg, cfg.RgbMode);
                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
                AppendRow(sb, w, "  [5] Cor principal / bordas (#HEX)       [6] Cor barra superior (#HEX)", accent, secondary, bg, cfg.RgbMode);
                AppendRow(sb, w, "  [7] Cor de fundo do CMD (#HEX)          [8] Cor do texto (#HEX)", accent, secondary, bg, cfg.RgbMode);
                AppendRow(sb, w, "  [9] Ligar / Desligar Modo RGB animado", accent, text, bg, cfg.RgbMode);
                AppendRow(sb, w, "  [10] Foto de fundo do PC (Windows Terminal) / Remover foto", accent, yellow, bg, cfg.RgbMode);
                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [11] Temporizador de pausa automatica: [{0}]",
                    cfg.AutoPauseMinutes > 0 ? cfg.AutoPauseMinutes + " min" : "Desativado"),
                    accent, cfg.AutoPauseMinutes > 0 ? yellow : text, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [12] Modo Stealth [{0}] (totalmente oculto, fechar pelo Gerenciador de Tarefas)",
                    cfg.StealthMode ? "ATIVADO" : "Desativado"),
                    accent, cfg.StealthMode ? yellow : text, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [13] Contador de reproducoes no status: [{0}]",
                    cfg.PlayCounterInStatus ? "ATIVADO" : "Desativado"),
                    accent, cfg.PlayCounterInStatus ? green : muted, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [14] Fuso horario / hora no status:     [{0}]",
                    cfg.TimezoneInStatus ? "ATIVADO" : "Desativado"),
                    accent, cfg.TimezoneInStatus ? green : muted, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [15] Visualizador de audio no status:   [{0}]",
                    cfg.VisualizerInStatus ? "ATIVADO" : "Desativado"),
                    accent, cfg.VisualizerInStatus ? green : muted, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [16] Tradutor automatico de letras (PT):[{0}]",
                    cfg.AutoTranslateLyrics ? "ATIVADO" : "Desativado"),
                    accent, cfg.AutoTranslateLyrics ? green : muted, bg, cfg.RgbMode);
                bool startupOn = StartupManager.IsStartupEnabled();
                AppendRow(sb, w, string.Format("  [17] Iniciar com Windows em 2o plano:  [{0}]",
                    startupOn ? "ATIVADO" : "Desativado"),
                    accent, startupOn ? green : muted, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [18] Modo Economia de CPU:              [{0}]",
                    cfg.EcoMode ? "ATIVADO" : "Desativado"),
                    accent, cfg.EcoMode ? green : muted, bg, cfg.RgbMode);
                string offsetLabel = cfg.LyricOffsetMs == 0
                    ? "0 ms"
                    : string.Format("{0}{1} ms", cfg.LyricOffsetMs > 0 ? "+" : "", cfg.LyricOffsetMs);
                AppendRow(sb, w, string.Format("  [19] Sincronia das letras (atraso):     [{0}]",
                    offsetLabel),
                    accent, cfg.LyricOffsetMs != 0 ? yellow : muted, bg, cfg.RgbMode);
                string chatTrLang = string.Equals(cfg.ChatTranslateLang, "en", StringComparison.OrdinalIgnoreCase) ? "EN" : "PT";
                AppendRow(sb, w, string.Format("  [20] Tradutor automatico no Chat:       [{0}]",
                    cfg.AutoTranslateChat ? ("ATIVADO -> " + chatTrLang) : "Desativado"),
                    accent, cfg.AutoTranslateChat ? green : muted, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [21] Idioma alvo da traducao no Chat:   [{0}]", chatTrLang),
                    accent, secondary, bg, cfg.RgbMode);
                AppendRow(sb, w, string.Format("  [22] Tradutor automatico SO Chines:     [{0}]",
                    cfg.AutoTranslateChineseOnly ? "ATIVADO" : "Desativado"),
                    accent, cfg.AutoTranslateChineseOnly ? green : muted, bg, cfg.RgbMode);
                AppendRow(sb, w, "  [0] Voltar", accent, muted, bg, cfg.RgbMode);
                AppendBorderLine(sb, w, '╚', '═', '╝', accent, bg, cfg.RgbMode);
                sb.AppendLine();
                Console.Write(sb.ToString());
        }

        public static void PrintChangelog(ChangelogEntry[] entries)
        {
            lock (_uiLock)
            {
                _activeMenuDrawer = delegate { PrintChangelogInternal(entries); };
                PrintChangelogInternal(entries);
            }
        }

        private static void PrintChangelogInternal(ChangelogEntry[] entries)
        {
                if (_plainMode)
                {
                    Console.WriteLine("=== Changelog EchoStatus ===");
                    if (entries != null)
                    {
                        foreach (var e in entries)
                        {
                            Console.WriteLine(string.Format("{0} ({1})", e.Version, e.Date));
                        }
                    }
                    return;
                }

                ClearScreenCleanly();
                RecordMenuViewport();
                try { Console.CursorVisible = true; } catch { }
                var cfg = ThemeManager.Current;
                RgbColor accent = ThemeManager.GetEffectiveAccent(_rgbPhaseDeg);
                RgbColor secondary = ThemeManager.GetEffectiveSecondary(_rgbPhaseDeg);
                RgbColor text = ThemeManager.GetEffectiveText();
                RgbColor bg = ThemeManager.GetEffectiveBackground();
                RgbColor green = new RgbColor(87, 242, 135);
                RgbColor yellow = new RgbColor(255, 209, 102);
                RgbColor red = new RgbColor(242, 63, 66);

                int w = GetBoxWidth();
                int inner = w - 2;
                var sb = new StringBuilder(6144);
                AppendBorderLine(sb, w, '╔', '═', '╗', accent, bg, cfg.RgbMode);
                AppendCenteredRow(sb, w, "CHANGELOG  •  ADICIONADO, ALTERADO E REMOVIDO", accent, text, bg, cfg.RgbMode);

                if (entries != null)
                {
                    int limit = Math.Min(3, entries.Length);
                    for (int i = 0; i < limit; i++)
                    {
                        var e = entries[i];
                        AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
                        string headerText = e.BigUpdate
                            ? string.Format(" {0}  ★ BIG UPDATE!  ({1})", e.Version, e.Date)
                            : string.Format(" {0}  ({1})", e.Version, e.Date);
                        AppendRow(sb, w, headerText, accent, e.BigUpdate ? yellow : secondary, bg, cfg.RgbMode);

                        if (e.Added != null)
                        {
                            foreach (string item in e.Added)
                            {
                                AppendRow(sb, w, "  [+] " + Truncate(item, inner - 7), accent, green, bg, cfg.RgbMode);
                            }
                        }
                        if (e.Changed != null)
                        {
                            foreach (string item in e.Changed)
                            {
                                AppendRow(sb, w, "  [~] " + Truncate(item, inner - 7), accent, yellow, bg, cfg.RgbMode);
                            }
                        }
                        if (e.Removed != null)
                        {
                            foreach (string item in e.Removed)
                            {
                                AppendRow(sb, w, "  [-] " + Truncate(item, inner - 7), accent, red, bg, cfg.RgbMode);
                            }
                        }
                    }
                }

                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
                AppendRow(sb, w, " Log de erros salvo em: %APPDATA%\\EchoStatus\\errors.log", accent, secondary, bg, cfg.RgbMode);
                AppendRow(sb, w, " Historico completo no arquivo CHANGELOG.md do projeto.", accent, text, bg, cfg.RgbMode);
                AppendBorderLine(sb, w, '╚', '═', '╝', accent, bg, cfg.RgbMode);
                sb.AppendLine();
                Console.Write(sb.ToString());
        }

        public static void StartDashboard()
        {
            lock (_uiLock)
            {
                if (_plainMode) return;
                _dashboardActive = true;
                _activeMenuDrawer = null;
                _promptPrefixLine = null;
                _lastWidth = -1;
                _lastHeight = -1;
                ApplyChromeAndPalette(_rgbPhaseDeg);
                try
                {
                    Console.CursorVisible = false;
                    ClearScreenCleanly();
                }
                catch
                {
                }
                RenderInternal();
                _renderDirty = false;
            }
        }

        public static void StopDashboard()
        {
            lock (_uiLock)
            {
                if (_dashboardActive && !_plainMode)
                {
                    _dashboardActive = false;
                    try
                    {
                        if (_vtEnabled) Console.Write("\x1b[0m");
                        Console.ResetColor();
                        Console.CursorVisible = true;
                        Console.SetCursorPosition(0, Math.Min(Console.BufferHeight - 1, 26));
                        Console.WriteLine();
                    }
                    catch
                    {
                    }
                }
            }
        }

        public static void Log(string message)
        {
            string entry = string.Format("[{0}] {1}", DateTime.Now.ToString("HH:mm:ss"), SecretSanitizer.Redact(message ?? ""));
            lock (_uiLock)
            {
                _logs.Enqueue(entry);
                while (_logs.Count > MaxLogs)
                {
                    _logs.Dequeue();
                }

                _guiLogs.Enqueue(entry);
                while (_guiLogs.Count > MaxGuiLogs)
                {
                    _guiLogs.Dequeue();
                }

                if (!_dashboardActive || _plainMode)
                {
                    Console.WriteLine(entry);
                }
                else
                {
                    _renderDirty = true;
                }
            }
        }

        public static void UpdateState(Action<DashboardState> mutator)
        {
            if (mutator == null) return;
            lock (_uiLock)
            {
                mutator(_state);
                if (_dashboardActive && !_plainMode)
                {
                    _renderDirty = true;
                }
            }
        }

        public static void Refresh()
        {
            lock (_uiLock)
            {
                if (_dashboardActive && !_plainMode)
                {
                    RenderInternal();
                    _renderDirty = false;
                }
            }
        }

        public static TrayHost.TraySnapshot GetTraySnapshot()
        {
            lock (_uiLock)
            {
                string acc = string.IsNullOrEmpty(_state.AccountName) ? "-" : _state.AccountName;
                string track = string.IsNullOrEmpty(_state.TrackName)
                    ? "Nenhuma musica tocando"
                    : string.Format("{0} - {1}", _state.TrackName, _state.ArtistName ?? "");
                string lyric = _state.IsPaused
                    ? "PAUSADO"
                    : (!string.IsNullOrEmpty(_state.CurrentLyric) ? "♪ " + _state.CurrentLyric : (_state.LyricSourceNote ?? "Aguardando musica..."));

                return new TrayHost.TraySnapshot
                {
                    AccountLabel = acc,
                    TrackLabel = track,
                    LyricLabel = lyric,
                    IsPlaying = _state.IsPlaying && !_state.IsPaused
                };
            }
        }

        public static DashboardState GetDashboardSnapshot()
        {
            lock (_uiLock)
            {
                return new DashboardState
                {
                    AccountName = _state.AccountName,
                    DiscordState = _state.DiscordState,
                    DiscordConnected = _state.DiscordConnected,
                    UpdatesSent = _state.UpdatesSent,
                    IsPaused = _state.IsPaused,
                    PauseNote = _state.PauseNote,
                    AutoPauseRemainingSec = _state.AutoPauseRemainingSec,
                    IsPlaying = _state.IsPlaying,
                    TrackPlayCount = _state.TrackPlayCount,
                    SourceApp = _state.SourceApp,
                    TrackName = _state.TrackName,
                    ArtistName = _state.ArtistName,
                    AlbumName = _state.AlbumName,
                    ProgressMs = _state.ProgressMs,
                    DurationMs = _state.DurationMs,
                    PrevLyric = _state.PrevLyric,
                    CurrentLyric = _state.CurrentLyric,
                    NextLyric = _state.NextLyric,
                    TotalLyricLines = _state.TotalLyricLines,
                    LyricSourceNote = _state.LyricSourceNote
                };
            }
        }

        public static string[] GetGuiLogs()
        {
            lock (_uiLock)
            {
                return _guiLogs.ToArray();
            }
        }

        public static string BuildProgressBar(long progressMs, long durationMs, int barWidth)
        {
            if (barWidth < 8) barWidth = 8;
            double ratio = 0.0;
            if (durationMs > 0)
            {
                ratio = Math.Max(0.0, Math.Min(1.0, (double)progressMs / durationMs));
            }
            int filled = (int)Math.Round(ratio * barWidth);
            if (filled < 0) filled = 0;
            if (filled > barWidth) filled = barWidth;
            return new string('█', filled) + new string('░', barWidth - filled);
        }

        public static string FormatTime(long ms)
        {
            if (ms < 0) ms = 0;
            long totalSec = ms / 1000;
            long mins = totalSec / 60;
            long secs = totalSec % 60;
            return string.Format("{0:00}:{1:00}", mins, secs);
        }

        public static string Truncate(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (char.IsControl(ch))
                {
                    sb.Append(' ');
                }
                else if (char.IsSurrogate(ch))
                {
                    if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    {
                        i++;
                    }
                    sb.Append('♪');
                }
                else
                {
                    sb.Append(ch);
                }
            }
            string clean = sb.ToString().Trim();
            if (maxLen <= 3) return clean.Length <= maxLen ? clean : clean.Substring(0, maxLen);
            if (clean.Length <= maxLen) return clean;
            return clean.Substring(0, maxLen - 3) + "...";
        }

        public static int ComputeBoxWidthForConsole(int consoleWindowWidth)
        {
            if (consoleWindowWidth <= 0) return 78;
            return Math.Max(38, Math.Min(88, consoleWindowWidth - 2));
        }

        private static int GetBoxWidth()
        {
            try
            {
                return ComputeBoxWidthForConsole(Console.WindowWidth);
            }
            catch
            {
                return 78;
            }
        }

        private static void RenderInternal()
        {
            try
            {
                int w = GetBoxWidth();
                int h = 0;
                try { h = Console.WindowHeight; } catch { }
                if (_lastWidth != w || _lastHeight != h)
                {
                    _lastWidth = w;
                    _lastHeight = h;
                    ClearScreenCleanly();
                }

                int inner = w - 2;
                var cfg = ThemeManager.Current;
                RgbColor accent = ThemeManager.GetEffectiveAccent(_rgbPhaseDeg);
                RgbColor secondary = ThemeManager.GetEffectiveSecondary(_rgbPhaseDeg);
                RgbColor bg = ThemeManager.GetEffectiveBackground();
                RgbColor text = ThemeManager.GetEffectiveText();
                RgbColor muted = BlendColor(text, bg, 0.48);
                RgbColor green = new RgbColor(87, 242, 135);
                RgbColor yellow = new RgbColor(255, 209, 102);

                var sb = new StringBuilder(8192);
                if (_vtEnabled)
                {
                    sb.Append("\x1b[H");
                }
                else
                {
                    Console.SetCursorPosition(0, 0);
                }

                // Cabecalho
                AppendBorderLine(sb, w, '╔', '═', '╗', accent, bg, cfg.RgbMode);
                string titleLine = string.Format("♪  ECHOSTATUS  •  {0}  •  {1}",
                    cfg.RgbMode ? "MODO RGB" : (cfg.PresetName ?? cfg.AccentHex),
                    DateTime.Now.ToString("HH:mm:ss"));
                AppendCenteredRow(sb, w, titleLine, accent, text, bg, cfg.RgbMode);
                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);

                // Conta, Discord e Midia
                string accLabel = string.IsNullOrEmpty(_state.AccountName) ? "-" : _state.AccountName;
                string timerPart = _state.AutoPauseRemainingSec > 0
                    ? string.Format("  |  Auto-pausa: {0}", FormatTime(_state.AutoPauseRemainingSec * 1000L))
                    : "";
                AppendKvRow(sb, w, "Conta", accLabel + timerPart, accent, muted, green, bg, cfg.RgbMode);

                string discText = _state.IsPaused
                    ? string.Format("‖ PAUSADO ({0})  |  Enviados: {1}", _state.PauseNote ?? "aperte P", _state.UpdatesSent)
                    : string.Format("{0}  |  Status enviados: {1}", _state.DiscordState ?? "-", _state.UpdatesSent);
                AppendKvRow(sb, w, "Discord", discText, accent, muted,
                    _state.IsPaused ? yellow : (_state.DiscordConnected ? green : yellow), bg, cfg.RgbMode);

                string eq = (_state.IsPlaying && !_state.IsPaused) ? EqualizerFrames[_animTick % EqualizerFrames.Length] + " " : "";
                string playCountTag = _state.TrackPlayCount > 0 ? string.Format("  |  Ouvida: {0}x", _state.TrackPlayCount) : "";
                string mediaLabel = _state.IsPlaying
                    ? string.Format("{0}► Tocando ({1}){2}", eq, string.IsNullOrEmpty(_state.SourceApp) ? "SMTC" : _state.SourceApp, playCountTag)
                    : "‖ Pausado / Aguardando Spotify ou midia";
                AppendKvRow(sb, w, "Midia", mediaLabel, accent, muted,
                    _state.IsPlaying ? secondary : yellow, bg, cfg.RgbMode);

                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);

                // Musica & Barra de Progresso
                string trackText = string.IsNullOrEmpty(_state.TrackName) ? "(Nenhuma faixa em reproducao)" : _state.TrackName;
                string artistText = string.IsNullOrEmpty(_state.ArtistName) ? "-" : _state.ArtistName;
                if (!string.IsNullOrEmpty(_state.AlbumName))
                {
                    artistText = artistText + "  •  " + _state.AlbumName;
                }

                AppendKvRow(sb, w, "Musica", trackText, accent, muted, text, bg, cfg.RgbMode);
                AppendKvRow(sb, w, "Artista", artistText, accent, muted, muted, bg, cfg.RgbMode);

                int barLen = Math.Max(8, inner - 36);
                int pct = _state.DurationMs > 0
                    ? (int)Math.Max(0, Math.Min(100, Math.Round((double)_state.ProgressMs * 100.0 / _state.DurationMs)))
                    : 0;
                AppendProgressRow(sb, w, barLen, _state.ProgressMs, _state.DurationMs, pct, accent, secondary, muted, text, bg, cfg.RgbMode);

                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);

                // Letras
                string lyricsTitle = _state.TotalLyricLines > 0
                    ? string.Format("LETRA SINCRONIZADA ({0} versos{1})", _state.TotalLyricLines, cfg.AutoTranslateLyrics ? " • PT" : "")
                    : (_state.LyricsNotFound ? "AVISO — LETRA NAO ENCONTRADA" : "LETRA NO STATUS");
                AppendRow(sb, w, " " + lyricsTitle, accent, _state.LyricsNotFound && _state.TotalLyricLines == 0 ? yellow : secondary, bg, cfg.RgbMode);

                if (_state.IsPaused)
                {
                    AppendRow(sb, w, "   " + Truncate(_state.PauseNote ?? "Envio pausado. Pressione [P] para retomar.", inner - 5), accent, yellow, bg, cfg.RgbMode);
                    AppendRow(sb, w, "", accent, text, bg, cfg.RgbMode);
                    AppendRow(sb, w, "", accent, text, bg, cfg.RgbMode);
                }
                else if (_state.TotalLyricLines > 0)
                {
                    AppendRow(sb, w, "   " + Truncate(_state.PrevLyric, inner - 5), accent, muted, bg, cfg.RgbMode);
                    string active = string.IsNullOrEmpty(_state.CurrentLyric) ? "(aguardando proximo verso...)" : "► " + _state.CurrentLyric;
                    AppendRow(sb, w, "   " + Truncate(active, inner - 5), accent, cfg.RgbMode ? secondary : green, bg, cfg.RgbMode);
                    AppendRow(sb, w, "   " + Truncate(_state.NextLyric, inner - 5), accent, text, bg, cfg.RgbMode);
                }
                else if (_state.LyricsNotFound)
                {
                    AppendRow(sb, w, "   [!] Nao encontrei a letra em nenhuma fonte automatica.", accent, yellow, bg, cfg.RgbMode);
                    AppendRow(sb, w, "   Voce vai ter que achar manualmente ou tentar outro nome.", accent, text, bg, cfg.RgbMode);
                    AppendRow(sb, w, "   Aperte [L] para Buscar em Fontes ou Colar Letra Manual.", accent, green, bg, cfg.RgbMode);
                }
                else
                {
                    AppendRow(sb, w, "   " + Truncate(_state.LyricSourceNote ?? "Aguardando musica...", inner - 5), accent, muted, bg, cfg.RgbMode);
                    AppendRow(sb, w, "", accent, text, bg, cfg.RgbMode);
                    AppendRow(sb, w, "", accent, text, bg, cfg.RgbMode);
                }

                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);

                // Logs recentes
                AppendRow(sb, w, " ATIVIDADE RECENTE", accent, secondary, bg, cfg.RgbMode);
                string[] logItems = _logs.ToArray();
                for (int i = 0; i < MaxLogs; i++)
                {
                    string line = i < logItems.Length ? logItems[i] : "";
                    AppendRow(sb, w, "   " + Truncate(line, inner - 5), accent, muted, bg, cfg.RgbMode);
                }

                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
                string chatLine = _state.ChatUnreadCount > 0
                    ? string.Format(" CHAT #{0} ({1} nova(s)): {2}", string.IsNullOrEmpty(_state.ChatRoom) ? "geral" : _state.ChatRoom, _state.ChatUnreadCount, _state.ChatLastPreview ?? "")
                    : string.Format(" CHAT #{0} ({1}) — aperte [M] para conversar com outros usuarios", string.IsNullOrEmpty(_state.ChatRoom) ? "geral" : _state.ChatRoom, _state.ChatConnected ? "Online" : "Conectando");
                AppendRow(sb, w, Truncate(chatLine, inner), accent, _state.ChatUnreadCount > 0 ? green : muted, bg, cfg.RgbMode);

                AppendBorderLine(sb, w, '╠', '═', '╣', accent, bg, cfg.RgbMode);
                AppendRow(sb, w, " [P] Pausar | [L] Letra | [M] Chat | [B] 2o plano | [T] Conta | [C] Config | [0] Sair", accent, secondary, bg, cfg.RgbMode);
                AppendBorderLine(sb, w, '╚', '═', '╝', accent, bg, cfg.RgbMode);

                if (_vtEnabled)
                {
                    sb.Append("\x1b[J");
                    Console.Write(sb.ToString());
                }
            }
            catch
            {
            }
        }

        private static RgbColor BlendColor(RgbColor a, RgbColor b, double t)
        {
            return new RgbColor(
                (byte)Math.Round(a.R * (1.0 - t) + b.R * t),
                (byte)Math.Round(a.G * (1.0 - t) + b.G * t),
                (byte)Math.Round(a.B * (1.0 - t) + b.B * t));
        }

        private static string Fg(RgbColor c)
        {
            return string.Format("\x1b[38;2;{0};{1};{2}m", c.R, c.G, c.B);
        }

        private static string Bg(RgbColor c)
        {
            return string.Format("\x1b[48;2;{0};{1};{2}m", c.R, c.G, c.B);
        }

        private static void AppendBorderLine(StringBuilder sb, int w, char left, char fill, char right, RgbColor border, RgbColor bg, bool rgbGradient)
        {
            if (!_vtEnabled)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine(left + new string(fill, w - 2) + right);
                Console.ResetColor();
                return;
            }

            if (!rgbGradient)
            {
                sb.Append(Bg(bg)).Append(Fg(border)).Append(left).Append(fill, w - 2).Append(right).Append("\x1b[0m\n");
                return;
            }

            sb.Append(Bg(bg));
            // Agrupa de 2 em 2 caracteres na borda para metade dos escapes ANSI e RGB muito mais fluido
            for (int i = 0; i < w; i += 2)
            {
                RgbColor col = ThemeManager.FromHsv(_rgbPhaseDeg + i * 3.5, 0.88, 1.0);
                sb.Append(Fg(col));
                char c1 = i == 0 ? left : (i == w - 1 ? right : fill);
                sb.Append(c1);
                if (i + 1 < w)
                {
                    char c2 = (i + 1) == w - 1 ? right : fill;
                    sb.Append(c2);
                }
            }
            sb.Append("\x1b[0m\n");
        }

        private static void AppendCenteredRow(StringBuilder sb, int w, string text, RgbColor border, RgbColor fg, RgbColor bg, bool rgbBorder)
        {
            int inner = w - 2;
            string t = Truncate(text, inner - 2);
            int leftPad = Math.Max(0, (inner - t.Length) / 2);
            int rightPad = Math.Max(0, inner - leftPad - t.Length);

            if (!_vtEnabled)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.Write("║");
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write(new string(' ', leftPad) + t + new string(' ', rightPad));
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("║");
                Console.ResetColor();
                return;
            }

            RgbColor leftB = rgbBorder ? ThemeManager.FromHsv(_rgbPhaseDeg, 0.88, 1.0) : border;
            RgbColor rightB = rgbBorder ? ThemeManager.FromHsv(_rgbPhaseDeg + w * 3.5, 0.88, 1.0) : border;

            sb.Append(Bg(bg)).Append(Fg(leftB)).Append('║')
              .Append(Fg(fg)).Append(' ', leftPad).Append(t).Append(' ', rightPad)
              .Append(Fg(rightB)).Append("║\x1b[0m\n");
        }

        private static void AppendRow(StringBuilder sb, int w, string text, RgbColor border, RgbColor fg, RgbColor bg, bool rgbBorder)
        {
            int inner = w - 2;
            string t = text ?? "";
            if (t.Length > inner) t = t.Substring(0, inner);
            int pad = Math.Max(0, inner - t.Length);

            if (!_vtEnabled)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.Write("║");
                Console.ForegroundColor = ConsoleColor.Gray;
                Console.Write(t + new string(' ', pad));
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("║");
                Console.ResetColor();
                return;
            }

            RgbColor leftB = rgbBorder ? ThemeManager.FromHsv(_rgbPhaseDeg, 0.88, 1.0) : border;
            RgbColor rightB = rgbBorder ? ThemeManager.FromHsv(_rgbPhaseDeg + w * 3.5, 0.88, 1.0) : border;

            sb.Append(Bg(bg)).Append(Fg(leftB)).Append('║')
              .Append(Fg(fg)).Append(t).Append(' ', pad)
              .Append(Fg(rightB)).Append("║\x1b[0m\n");
        }

        private static void AppendKvRow(StringBuilder sb, int w, string key, string value, RgbColor border, RgbColor keyColor, RgbColor valColor, RgbColor bg, bool rgbBorder)
        {
            int inner = w - 2;
            string prefix = string.Format(" {0,-8}: ", key);
            string val = Truncate(value, Math.Max(1, inner - prefix.Length - 1));
            int pad = Math.Max(0, inner - prefix.Length - val.Length);

            if (!_vtEnabled)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.Write("║");
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.Write(prefix);
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write(val + new string(' ', pad));
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("║");
                Console.ResetColor();
                return;
            }

            RgbColor leftB = rgbBorder ? ThemeManager.FromHsv(_rgbPhaseDeg, 0.88, 1.0) : border;
            RgbColor rightB = rgbBorder ? ThemeManager.FromHsv(_rgbPhaseDeg + w * 3.5, 0.88, 1.0) : border;

            sb.Append(Bg(bg)).Append(Fg(leftB)).Append('║')
              .Append(Fg(keyColor)).Append(prefix)
              .Append(Fg(valColor)).Append(val).Append(' ', pad)
              .Append(Fg(rightB)).Append("║\x1b[0m\n");
        }

        public static void ComputeProgressParts(
            int inner, int barHint, long progressMs, long durationMs, int pct,
            out string prefix, out string bar, out string suffix, out int pad)
        {
            prefix = " Tempo   : [";
            suffix = string.Format("] {0} / {1} ({2,3}%)", FormatTime(progressMs), FormatTime(durationMs), pct);
            int maxBar = Math.Max(8, inner - prefix.Length - suffix.Length - 2);
            int targetBar = barHint > 0 ? Math.Min(barHint, maxBar) : maxBar;
            bar = BuildProgressBar(progressMs, durationMs, targetBar);
            int used = prefix.Length + bar.Length + suffix.Length;
            pad = Math.Max(0, inner - used);
        }

        private static void AppendProgressRow(
            StringBuilder sb, int w, int barLen, long progressMs, long durationMs, int pct,
            RgbColor border, RgbColor secondary, RgbColor muted, RgbColor text, RgbColor bg, bool rgbMode)
        {
            int inner = w - 2;
            string prefix;
            string bar;
            string suffix;
            int pad;
            ComputeProgressParts(inner, barLen, progressMs, durationMs, pct, out prefix, out bar, out suffix, out pad);

            if (!_vtEnabled)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.Write("║");
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.Write(prefix);
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.Write(bar);
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write(suffix + new string(' ', pad));
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("║");
                Console.ResetColor();
                return;
            }

            RgbColor leftB = rgbMode ? ThemeManager.FromHsv(_rgbPhaseDeg, 0.88, 1.0) : border;
            RgbColor rightB = rgbMode ? ThemeManager.FromHsv(_rgbPhaseDeg + w * 3.5, 0.88, 1.0) : border;

            sb.Append(Bg(bg)).Append(Fg(leftB)).Append('║');
            sb.Append(Fg(muted)).Append(prefix);

            int i = 0;
            while (i < bar.Length)
            {
                if (bar[i] == '█')
                {
                    RgbColor barColor = rgbMode
                        ? ThemeManager.FromHsv(_rgbPhaseDeg + i * 7.0, 0.90, 1.0)
                        : BlendColor(border, secondary, (double)i / Math.Max(1, bar.Length - 1));
                    sb.Append(Fg(barColor)).Append('█');
                    if (i + 1 < bar.Length && bar[i + 1] == '█')
                    {
                        sb.Append('█');
                        i += 2;
                        continue;
                    }
                    i++;
                }
                else
                {
                    int rem = bar.Length - i;
                    sb.Append(Fg(muted)).Append('░', rem);
                    break;
                }
            }

            sb.Append(Fg(text)).Append(suffix).Append(' ', pad);
            sb.Append(Fg(rightB)).Append("║\x1b[0m\n");
        }
    }
}
