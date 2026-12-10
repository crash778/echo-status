using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DiscordLyricsStatus
{
    public sealed class TrayExitInfo
    {
        public bool ClearDiscordStatus { get; set; }
    }

    /// <summary>
    /// Host de segundo plano do EchoStatus (bandeja do sistema ou modo stealth totalmente oculto).
    /// </summary>
    public sealed class TrayHost : ApplicationContext
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly Icon _trayIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _accountItem;
        private readonly ToolStripMenuItem _trackItem;
        private readonly ToolStripMenuItem _lyricItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly EventWaitHandle _handoffEvent;
        private readonly EventWaitHandle _stopEvent;

        private readonly string _accountName;
        private readonly bool _stealthMode;
        private readonly Action<bool> _onTogglePause;
        private readonly Func<TraySnapshot> _snapshotProvider;

        private bool _paused;
        private bool _exiting;
        private bool _balloonShown;

        public TrayExitInfo ExitInfo { get; private set; }

        public sealed class TraySnapshot
        {
            public string AccountLabel { get; set; }
            public string TrackLabel { get; set; }
            public string LyricLabel { get; set; }
            public bool IsPlaying { get; set; }
        }

        public TrayHost(string accountName, bool stealthMode, Func<TraySnapshot> snapshotProvider, Action<bool> onTogglePause)
        {
            _accountName = accountName;
            _stealthMode = stealthMode;
            _snapshotProvider = snapshotProvider;
            _onTogglePause = onTogglePause;
            ExitInfo = new TrayExitInfo { ClearDiscordStatus = true };

            bool createdHandoff;
            bool createdStop;
            _handoffEvent = new EventWaitHandle(false, EventResetMode.AutoReset, BackgroundLauncher.HandoffEventName, out createdHandoff);
            _stopEvent = new EventWaitHandle(false, EventResetMode.AutoReset, BackgroundLauncher.StopEventName, out createdStop);
            if (!createdHandoff) _handoffEvent.Reset();
            if (!createdStop) _stopEvent.Reset();

            if (!_stealthMode)
            {
                _trayIcon = IconFactory.CreateTrayIcon(32);

                _accountItem = new ToolStripMenuItem("Conta: " + (string.IsNullOrEmpty(accountName) ? "-" : accountName)) { Enabled = false };
                _trackItem = new ToolStripMenuItem("Midia: Aguardando...") { Enabled = false };
                _lyricItem = new ToolStripMenuItem("Status: Iniciando...") { Enabled = false };

                var openCmdItem = new ToolStripMenuItem("Abrir painel no CMD");
                openCmdItem.Font = new Font(openCmdItem.Font, FontStyle.Bold);
                openCmdItem.Click += delegate { ReopenConsole(true); };

                var switchItem = new ToolStripMenuItem("Trocar de conta (Menu CMD)");
                switchItem.Click += delegate { ReopenConsole(false); };

                _pauseItem = new ToolStripMenuItem("Pausar atualizacoes");
                _pauseItem.Click += delegate { TogglePause(); };

                var exitItem = new ToolStripMenuItem("Encerrar e limpar status");
                exitItem.Click += delegate { StopAndExit(true); };

                _menu = new ContextMenuStrip();
                _menu.Items.Add(_accountItem);
                _menu.Items.Add(_trackItem);
                _menu.Items.Add(_lyricItem);
                _menu.Items.Add(new ToolStripSeparator());
                _menu.Items.Add(openCmdItem);
                _menu.Items.Add(switchItem);
                _menu.Items.Add(_pauseItem);
                _menu.Items.Add(new ToolStripSeparator());
                _menu.Items.Add(exitItem);

                _notifyIcon = new NotifyIcon();
                _notifyIcon.Icon = _trayIcon;
                _notifyIcon.Text = "EchoStatus";
                _notifyIcon.ContextMenuStrip = _menu;
                _notifyIcon.Visible = true;
                _notifyIcon.DoubleClick += delegate { ReopenConsole(true); };
            }

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 300;
            _pollTimer.Tick += OnTimerTick;
            _pollTimer.Start();
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            if (_exiting) return;

            try
            {
                int targetInterval = ThemeManager.Current.EcoMode ? 1000 : 300;
                if (_pollTimer != null && _pollTimer.Interval != targetInterval)
                {
                    _pollTimer.Interval = targetInterval;
                }

                if (_stopEvent.WaitOne(0))
                {
                    StopAndExit(true);
                    return;
                }
                if (_handoffEvent.WaitOne(0))
                {
                    StopAndExit(false);
                    return;
                }

                if (!_stealthMode && _notifyIcon != null && !_balloonShown)
                {
                    _balloonShown = true;
                    try
                    {
                        _notifyIcon.ShowBalloonTip(
                            4000,
                            "EchoStatus",
                            "EchoStatus rodando em segundo plano! Confira o icone perto do relogio.",
                            ToolTipIcon.Info);
                    }
                    catch
                    {
                    }
                }

                if (!_stealthMode && _notifyIcon != null && _snapshotProvider != null)
                {
                    TraySnapshot snap = _snapshotProvider();
                    if (snap != null)
                    {
                        _accountItem.Text = ConsoleUi.Truncate("Conta: " + (snap.AccountLabel ?? "-"), 55);
                        _trackItem.Text = ConsoleUi.Truncate(snap.TrackLabel ?? "Midia: Aguardando...", 55);
                        _lyricItem.Text = ConsoleUi.Truncate(snap.LyricLabel ?? "Status: Aguardando...", 55);

                        string tip = _paused
                            ? "EchoStatus (Pausado)"
                            : (snap.IsPlaying ? ("EchoStatus: " + (snap.TrackLabel ?? "")) : "EchoStatus (Ativo)");
                        _notifyIcon.Text = ConsoleUi.Truncate(tip, 60);
                    }
                }
            }
            catch
            {
            }
        }

        private void TogglePause()
        {
            _paused = !_paused;
            if (_pauseItem != null)
            {
                _pauseItem.Text = _paused ? "Retomar atualizacoes" : "Pausar atualizacoes";
            }
            if (_onTogglePause != null)
            {
                _onTogglePause(_paused);
            }
        }

        private void ReopenConsole(bool keepAccount)
        {
            if (_exiting) return;
            AuthGate.IssueOneTimeHandoffToken();
            string args = keepAccount ? BackgroundLauncher.BuildForegroundArgs(_accountName) : "--from-handoff";
            BackgroundLauncher.SpawnNewConsoleWindow(args);
            StopAndExit(!keepAccount);
        }

        public void StopAndExit(bool clearDiscordStatus)
        {
            if (_exiting) return;
            _exiting = true;
            ExitInfo.ClearDiscordStatus = clearDiscordStatus;

            try { if (_pollTimer != null) _pollTimer.Stop(); } catch { }
            try
            {
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                }
            }
            catch { }
            try { if (_menu != null) _menu.Dispose(); } catch { }
            try { if (_trayIcon != null) _trayIcon.Dispose(); } catch { }
            try { _handoffEvent.Dispose(); } catch { }
            try { _stopEvent.Dispose(); } catch { }

            ExitThread();
        }
    }
}
