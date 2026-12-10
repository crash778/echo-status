import { useEffect, useState } from 'react'
import {
  Cloud,
  Cpu,
  DownloadCloud,
  Eye,
  EyeOff,
  FolderOpen,
  KeyRound,
  Languages,
  Lock,
  MonitorPlay,
  Music2,
  PhoneOff,
  Power,
  RefreshCw,
  ShieldAlert,
  ShieldCheck,
  Terminal,
  Timer,
  Trash2,
  Unlock,
  UploadCloud,
} from 'lucide-react'
import { api } from '@/lib/api'
import { DEFAULT_MUSIC_OVERLAY_CONFIG, type MusicOverlayConfig } from '@/lib/musicOverlay'
import { useEcho } from '@/context/EchoContext'

export function SettingsPage() {
  const {
    state,
    lang,
    t,
    refreshState,
    notify,
    lockSession,
    logoutAccount,
    updateState,
    saveUpdateConfig,
    checkUpdateNow,
    applyAndRestartUpdate,
    syncConfig,
    syncBusy,
    refreshSyncConfig,
    configureSync,
    forgetSync,
    pushSyncNow,
    pullSyncNow,
    streamerMode,
    setStreamerMode,
    panicHideToTray,
    setPanicHideToTray,
    autoLockMinutes,
    setAutoLockMinutes,
  } = useEcho()
  const [customMinutes, setCustomMinutes] = useState('')
  const [repoInput, setRepoInput] = useState('')
  const [repoDirty, setRepoDirty] = useState(false)
  const [syncFolder, setSyncFolder] = useState('')
  const [syncPassword, setSyncPassword] = useState('')
  const [musicOverlayOpen, setMusicOverlayOpen] = useState(false)
  const [musicCfg, setMusicCfg] = useState<MusicOverlayConfig>(DEFAULT_MUSIC_OVERLAY_CONFIG)
  const [panicKey, setPanicKey] = useState('Alt+Shift+P')
  const [savingPanicKey, setSavingPanicKey] = useState(false)

  useEffect(() => {
    void window.electronAPI?.hotkeys?.get?.().then((hk) => {
      if (hk?.panicKey) setPanicKey(hk.panicKey)
    })
  }, [])

  useEffect(() => {
    void window.electronAPI?.musicOverlay?.getStatus().then((st) => {
      if (!st) return
      setMusicOverlayOpen(Boolean(st.open))
      if (st.config) setMusicCfg(st.config as MusicOverlayConfig)
    })
    const offM = window.electronAPI?.musicOverlay?.onStatus((st) => {
      if (typeof st?.open === 'boolean') setMusicOverlayOpen(st.open)
      if (st?.config) setMusicCfg(st.config as MusicOverlayConfig)
    })
    return () => {
      offM?.()
    }
  }, [])

  useEffect(() => {
    if (!repoDirty && typeof updateState?.repo === 'string') {
      setRepoInput(updateState.repo)
    }
  }, [updateState?.repo, repoDirty])

  useEffect(() => {
    void refreshSyncConfig()
  }, [refreshSyncConfig])

  useEffect(() => {
    if (syncConfig?.folder) {
      setSyncFolder(syncConfig.folder)
    } else if (syncConfig && !syncConfig.folder) {
      setSyncFolder('')
    }
  }, [syncConfig])

  const fmtStamp = (ms: number) =>
    ms > 0
      ? new Date(ms).toLocaleString(lang === 'en' ? 'en-US' : 'pt-BR', {
          dateStyle: 'short',
          timeStyle: 'short',
        })
      : ''

  const saveToggle = async (
    patch: {
      startupEnabled?: boolean
      EcoMode?: boolean
      StealthMode?: boolean
      AutoPauseMinutes?: number
      AutoTranslateChat?: boolean
      ChatTranslateLang?: 'pt' | 'en'
      AutoMuteInCall?: boolean
      AutoPauseStatusInCall?: boolean
      CallDuckPercent?: number
    },
    okMessage: string,
  ) => {
    const res = await api.updateConfig(patch)
    if (res.ok) {
      notify(okMessage, 'ok')
      await refreshState()
    } else {
      notify(res.data?.error || t.toasts.configError, 'error')
    }
  }

  const openCmd = async () => {
    const res = await api.openCmd()
    if (res.ok) {
      notify(t.toasts.openCmdDone, 'info')
      await refreshState()
    }
  }

  return (
    <div className="space-y-5">
      <div>
        <h1 className="text-lg font-bold text-white">{t.settings.title}</h1>
        <p className="text-xs text-neutral-400">{t.settings.subtitle}</p>
      </div>

      {/* Sistema & Desempenho */}
      <div className="grid gap-4 md:grid-cols-3">
        <button
          type="button"
          onClick={() =>
            void saveToggle(
              { startupEnabled: !state?.startupEnabled },
              !state?.startupEnabled ? t.toasts.startupEnabled : t.toasts.startupDisabled,
            )
          }
          data-help={t.help.setStartup}
          className="echo-card rounded-2xl p-4 text-left space-y-3"
        >
          <div className="flex items-center justify-between">
            <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <MonitorPlay size={16} className="texto-neon" />
            </div>
            <span
              className={`rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${
                state?.startupEnabled
                  ? 'border border-emerald-500/30 bg-emerald-500/15 text-emerald-300'
                  : 'border border-white/10 bg-white/5 text-neutral-500'
              }`}
            >
              {state?.startupEnabled ? t.settings.startupOn : t.settings.startupOff}
            </span>
          </div>
          <div>
            <div className="text-sm font-semibold text-white">{t.settings.startupTitle}</div>
            <p className="mt-1 text-xs text-neutral-400">{t.settings.startupDesc}</p>
          </div>
        </button>

        <button
          type="button"
          onClick={() =>
            void saveToggle(
              { EcoMode: !state?.config.EcoMode },
              !state?.config.EcoMode ? t.toasts.ecoOn : t.toasts.ecoOff,
            )
          }
          data-help={t.help.setEco}
          className="echo-card rounded-2xl p-4 text-left space-y-3"
        >
          <div className="flex items-center justify-between">
            <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <Cpu size={16} className="texto-neon" />
            </div>
            <span
              className={`rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${
                state?.config.EcoMode
                  ? 'border border-emerald-500/30 bg-emerald-500/15 text-emerald-300'
                  : 'border border-white/10 bg-white/5 text-neutral-500'
              }`}
            >
              {state?.config.EcoMode ? t.settings.ecoOn : t.settings.ecoOff}
            </span>
          </div>
          <div>
            <div className="text-sm font-semibold text-white">{t.settings.ecoTitle}</div>
            <p className="mt-1 text-xs text-neutral-400">{t.settings.ecoDesc}</p>
          </div>
        </button>

        <button
          type="button"
          onClick={() =>
            void saveToggle(
              { StealthMode: !state?.config.StealthMode },
              !state?.config.StealthMode ? t.toasts.stealthOn : t.toasts.stealthOff,
            )
          }
          data-help={t.help.setStealth}
          className="echo-card rounded-2xl p-4 text-left space-y-3"
        >
          <div className="flex items-center justify-between">
            <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <EyeOff size={16} className="texto-neon" />
            </div>
            <span
              className={`rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${
                state?.config.StealthMode
                  ? 'border border-emerald-500/30 bg-emerald-500/15 text-emerald-300'
                  : 'border border-white/10 bg-white/5 text-neutral-500'
              }`}
            >
              {state?.config.StealthMode ? t.settings.stealthOn : t.settings.stealthOff}
            </span>
          </div>
          <div>
            <div className="text-sm font-semibold text-white">{t.settings.stealthTitle}</div>
            <p className="mt-1 text-xs text-neutral-400">{t.settings.stealthDesc}</p>
          </div>
        </button>
      </div>

      {/* Tradução Automática no Chat */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-start gap-3">
            <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <Languages size={16} className="texto-neon" />
            </div>
            <div>
              <div className="text-sm font-semibold text-white">{t.settings.chatTranslateTitle}</div>
              <p className="mt-1 text-xs text-neutral-400">{t.settings.chatTranslateDesc}</p>
            </div>
          </div>

          <button
            type="button"
            onClick={() =>
              void saveToggle(
                { AutoTranslateChat: !(state?.config.AutoTranslateChat ?? true) },
                !(state?.config.AutoTranslateChat ?? true) ? t.toasts.chatTransOn : t.toasts.chatTransOff,
              )
            }
            data-help={t.help.setChatTranslate}
            className={`shrink-0 rounded-xl border px-4 py-2 text-xs font-semibold transition-all ${
              (state?.config.AutoTranslateChat ?? true)
                ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                : 'border-white/10 bg-white/5 text-neutral-400 hover:bg-white/10 hover:text-white'
            }`}
          >
            {(state?.config.AutoTranslateChat ?? true)
              ? t.settings.chatTranslateOn
              : t.settings.chatTranslateOff}
          </button>
        </div>

        <div className="flex flex-wrap items-center justify-between gap-3 border-t border-white/10 pt-3">
          <span className="text-xs text-neutral-400">{t.settings.chatLangLabel}</span>
          <div className="inline-flex rounded-xl border border-white/10 bg-black/60 p-1">
            {(['pt', 'en'] as const).map((code) => {
              const currentLang =
                state?.config.ChatTranslateLang?.toLowerCase() === 'en' ? 'en' : 'pt'
              const active = currentLang === code
              return (
                <button
                  key={code}
                  type="button"
                  onClick={() =>
                    void saveToggle(
                      { ChatTranslateLang: code },
                      t.toasts.chatTransLangSet(code),
                    )
                  }
                  data-help={t.help.setChatTranslateLang}
                  className={`rounded-lg px-3 py-1 text-xs font-semibold uppercase transition-all ${
                    active
                      ? 'bg-emerald-500/20 text-emerald-300 border border-emerald-500/40'
                      : 'text-neutral-400 hover:text-white border border-transparent'
                  }`}
                >
                  {code.toUpperCase()}
                </button>
              )
            })}
          </div>
        </div>
      </section>

      {/* Auto-Mute em Call (Discord Desktop & Chat) */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="flex items-start gap-3">
            <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <PhoneOff size={16} className="texto-neon" />
            </div>
            <div>
              <div className="text-sm font-semibold text-white">{t.settings.callSectionTitle}</div>
              <p className="mt-1 text-xs text-neutral-400">{t.settings.callSectionDesc}</p>
            </div>
          </div>

          <span
            className={`shrink-0 rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${
              state?.voiceCallActive
                ? 'border border-amber-500/40 bg-amber-500/15 text-amber-300'
                : 'border border-white/10 bg-white/5 text-neutral-400'
            }`}
          >
            {state?.voiceCallActive
              ? t.settings.callActiveBadge(state.voiceCallSource || 'Discord')
              : t.settings.callIdleBadge}
          </span>
        </div>

        <div className="grid gap-3 sm:grid-cols-2">
          <button
            type="button"
            onClick={() =>
              void saveToggle(
                { AutoMuteInCall: !(state?.config.AutoMuteInCall ?? true) },
                t.toasts.callSaved,
              )
            }
            data-help={t.help.setCallMute}
            className={`flex items-center justify-between rounded-xl border px-3.5 py-2.5 text-left text-xs font-medium transition-all ${
              (state?.config.AutoMuteInCall ?? true)
                ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-200'
                : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
            }`}
          >
            <span>{t.settings.callSoundboardToggle}</span>
            <span className="ml-2 font-mono-geist text-[11px] font-bold">
              {(state?.config.AutoMuteInCall ?? true) ? t.settings.startupOn : t.settings.startupOff}
            </span>
          </button>

          <button
            type="button"
            onClick={() =>
              void saveToggle(
                { AutoPauseStatusInCall: !(state?.config.AutoPauseStatusInCall ?? false) },
                t.toasts.callSaved,
              )
            }
            data-help={t.help.setCallPause}
            className={`flex items-center justify-between rounded-xl border px-3.5 py-2.5 text-left text-xs font-medium transition-all ${
              (state?.config.AutoPauseStatusInCall ?? false)
                ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-200'
                : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
            }`}
          >
            <span>{t.settings.callStatusPauseToggle}</span>
            <span className="ml-2 font-mono-geist text-[11px] font-bold">
              {(state?.config.AutoPauseStatusInCall ?? false) ? t.settings.startupOn : t.settings.startupOff}
            </span>
          </button>
        </div>

        <div className="flex flex-wrap items-center justify-between gap-3 border-t border-white/10 pt-3">
          <span className="text-xs text-neutral-400">{t.settings.callVolumeLabel}</span>
          <div className="flex flex-wrap gap-1.5" data-help={t.help.setCallVolume}>
            {[0, 10, 20, 35].map((pct) => {
              const active = (state?.config.CallDuckPercent ?? 0) === pct
              return (
                <button
                  key={pct}
                  type="button"
                  onClick={() => void saveToggle({ CallDuckPercent: pct }, t.toasts.callSaved)}
                  className={`rounded-lg border px-2.5 py-1 text-[11px] font-semibold transition-all ${
                    active
                      ? 'border-emerald-500/40 bg-emerald-500/20 text-emerald-300'
                      : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
                  }`}
                >
                  {pct === 0 ? t.settings.callMuteZero : `${pct}%`}
                </button>
              )
            })}
          </div>
        </div>
      </section>

      {/* Media Player In-Game & Sobreposição (Opcional) */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="flex items-start gap-3">
            <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <Music2 size={16} className="texto-neon" />
            </div>
            <div>
              <div className="text-sm font-semibold text-white">
                {lang === 'en'
                  ? 'Media Player & Game Overlays (Optional Lock)'
                  : 'Media Player & Sobreposição em Jogos (Opcional)'}
              </div>
              <p className="mt-1 text-xs text-neutral-400">
                {lang === 'en'
                  ? 'By default you can drag and close [X] any overlay freely. Enable Click-Through below ONLY if you want clicks to pass straight through into games.'
                  : 'Por padrão você consegue arrastar e fechar [X] o Media Player e a HUD livremente. Só ative "Travar Cliques" se quiser que os cliques passem direto para o jogo.'}
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={() => void window.electronAPI?.musicOverlay?.toggle()}
            className={`shrink-0 rounded-xl border px-3 py-1.5 text-xs font-semibold transition-all ${
              musicOverlayOpen
                ? 'border-emerald-500/45 bg-emerald-500/20 text-emerald-200'
                : 'border-white/10 bg-white/5 text-neutral-300 hover:bg-white/10'
            }`}
          >
            {musicOverlayOpen
              ? lang === 'en'
                ? 'Close Media Player'
                : 'Fechar Media Player'
              : lang === 'en'
                ? 'Open Media Player'
                : 'Abrir Media Player'}
          </button>
        </div>

        <div className="grid gap-3 sm:grid-cols-2">
          <button
            type="button"
            onClick={() => {
              const next = !musicCfg.clickThrough
              setMusicCfg((prev) => ({ ...prev, clickThrough: next }))
              void window.electronAPI?.musicOverlay?.setClickThrough(next)
              notify(
                next
                  ? lang === 'en'
                    ? 'Media Player clicks locked (use Settings or Alt+Shift+U to unlock).'
                    : 'Cliques travados no Media Player (destrave aqui ou com Alt+Shift+U).'
                  : lang === 'en'
                    ? 'Media Player unlocked: drag & close [X] enabled!'
                    : 'Media Player destravado: agora dá para mover e fechar no [X]!',
                next ? 'info' : 'ok',
              )
            }}
            className={`flex items-center justify-between rounded-xl border px-3.5 py-2.5 text-left text-xs font-medium transition-all ${
              musicCfg.clickThrough
                ? 'border-amber-500/45 bg-amber-500/15 text-amber-200'
                : 'border-white/10 bg-white/5 text-neutral-300 hover:text-white'
            }`}
          >
            <div className="flex items-center gap-2 min-w-0">
              {musicCfg.clickThrough ? <Lock size={13} className="shrink-0" /> : <Unlock size={13} className="shrink-0 text-emerald-300" />}
              <div className="min-w-0">
                <div className="truncate font-semibold">
                  {lang === 'en' ? 'Lock Media Player Clicks' : 'Travar Cliques no Media Player'}
                </div>
                <div className="text-[10px] opacity-75 truncate">Alt+Shift+U</div>
              </div>
            </div>
            <span className="ml-2 font-mono-geist text-[11px] font-bold">
              {musicCfg.clickThrough ? t.settings.startupOn : t.settings.startupOff}
            </span>
          </button>

          <button
            type="button"
            onClick={() => {
              const next = !musicCfg.autoOpenOnGame
              setMusicCfg((prev) => ({ ...prev, autoOpenOnGame: next }))
              void window.electronAPI?.musicOverlay?.updateConfig({ autoOpenOnGame: next })
              notify(
                next
                  ? lang === 'en'
                    ? 'Media Player will auto-open when a game launches.'
                    : 'Media Player abrirá automaticamente ao detectar jogos.'
                  : lang === 'en'
                    ? 'Auto-open Media Player on games disabled.'
                    : 'Auto-abrir Media Player em jogos desativado.',
                'info',
              )
            }}
            className={`flex items-center justify-between rounded-xl border px-3.5 py-2.5 text-left text-xs font-medium transition-all ${
              musicCfg.autoOpenOnGame
                ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-200'
                : 'border-white/10 bg-white/5 text-neutral-300 hover:text-white'
            }`}
          >
            <div className="min-w-0">
              <div className="truncate font-semibold">
                {lang === 'en' ? 'Auto-Open Player in Games' : 'Auto-Abrir Media Player em Jogos'}
              </div>
              <div className="text-[10px] opacity-75 truncate">
                {lang === 'en' ? 'Only if enabled' : 'Opcional ao abrir jogos'}
              </div>
            </div>
            <span className="ml-2 font-mono-geist text-[11px] font-bold">
              {musicCfg.autoOpenOnGame ? t.settings.startupOn : t.settings.startupOff}
            </span>
          </button>
        </div>
      </section>

      {/* Temporizador de Auto-Pausa */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2">
            <Timer size={16} className="texto-neon" />
            <h2 className="text-sm font-semibold text-white">{t.settings.autoPauseTitle}</h2>
          </div>
          <span className="font-mono-geist text-xs text-neutral-400">
            {t.settings.currentLabel}{' '}
            {state?.config.AutoPauseMinutes ? `${state.config.AutoPauseMinutes} min` : t.settings.disabled}
          </span>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {[0, 15, 30, 60, 120].map((mins) => {
            const active = (state?.config.AutoPauseMinutes ?? 0) === mins
            return (
              <button
                key={mins}
                type="button"
                onClick={() =>
                  void saveToggle(
                    { AutoPauseMinutes: mins },
                    mins === 0 ? t.toasts.autoPauseOff : t.toasts.autoPauseSet(mins),
                  )
                }
                data-help={t.help.setAutoPausePreset}
                className={`rounded-xl border px-3.5 py-2 text-xs font-medium transition-colors ${
                  active
                    ? 'border-white/30 bg-white text-black font-semibold'
                    : 'border-white/10 bg-black/50 text-neutral-300 hover:bg-white/10'
                }`}
              >
                {mins === 0 ? t.settings.disabled : `${mins} min`}
              </button>
            )
          })}

          <div data-help={t.help.setAutoPauseCustom} className="flex items-center gap-1.5 ml-auto">
            <input
              type="number"
              min={0}
              max={1440}
              placeholder={t.settings.customPlaceholder}
              value={customMinutes}
              onChange={(e) => setCustomMinutes(e.target.value)}
              className="h-9 w-28 rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-emerald-500/50"
            />
            <button
              type="button"
              onClick={() => {
                const n = Number(customMinutes)
                if (!Number.isFinite(n) || n < 0) return
                void saveToggle({ AutoPauseMinutes: Math.min(1440, Math.floor(n)) }, t.toasts.timerSaved)
                setCustomMinutes('')
              }}
              className="h-9 rounded-xl border border-white/15 bg-white/10 px-3 text-xs font-medium text-white hover:bg-white/20"
            >
              {t.settings.setBtn}
            </button>
          </div>
        </div>
      </section>

      {/* Auto-Update & Sincronização na Nuvem */}
      <div className="grid gap-4 lg:grid-cols-2">
        {/* Atualizações Automáticas */}
        <section className="echo-card rounded-2xl p-5 flex flex-col justify-between gap-4">
          <div className="space-y-4">
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div className="flex items-start gap-3">
                <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                  <DownloadCloud size={18} className="texto-neon" />
                </div>
                <div>
                  <div className="flex items-center gap-2">
                    <span className="text-sm font-semibold text-white">
                      {t.settings.updateSectionTitle}
                    </span>
                    <span className="rounded-md border border-white/10 bg-white/5 px-1.5 py-0.5 font-mono-geist text-[10px] text-neutral-300">
                      v{updateState?.currentVersion || '2.3.0'}
                    </span>
                  </div>
                  <p className="mt-1 text-xs text-neutral-400">{t.settings.updateSectionDesc}</p>
                </div>
              </div>

              <span
                className={`shrink-0 rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${
                  updateState?.phase === 'ready'
                    ? 'border border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                    : updateState?.phase === 'error'
                      ? 'border border-red-500/40 bg-red-500/15 text-red-300'
                      : updateState?.phase === 'downloading' || updateState?.phase === 'checking'
                        ? 'border border-sky-500/40 bg-sky-500/15 text-sky-300'
                        : 'border border-white/10 bg-white/5 text-neutral-400'
                }`}
              >
                {updateState?.phase === 'disabled'
                  ? t.settings.updatePhaseDisabled
                  : updateState?.phase === 'checking'
                    ? t.settings.updatePhaseChecking
                    : updateState?.phase === 'uptodate'
                      ? `${t.settings.updatePhaseUptodate} (v${updateState.latestVersion || updateState.currentVersion})`
                      : updateState?.phase === 'downloading'
                        ? `${t.settings.updatePhaseDownloading} ${updateState.progress}%`
                        : updateState?.phase === 'ready'
                          ? `${t.settings.updatePhaseReady}: v${updateState.latestVersion}`
                          : updateState?.phase === 'error'
                            ? t.settings.updatePhaseError
                            : t.settings.updatePhaseIdle}
              </span>
            </div>

            <div className="space-y-1.5">
              <label className="text-[11px] font-medium text-neutral-400">
                {t.settings.updateRepoLabel}
              </label>
              <div className="flex flex-wrap gap-2">
                <input
                  type="text"
                  value={repoInput}
                  onChange={(e) => {
                    setRepoDirty(true)
                    setRepoInput(e.target.value)
                  }}
                  placeholder={t.settings.updateRepoPlaceholder}
                  data-help={t.help.setUpdateRepo}
                  className="h-9 flex-1 min-w-[180px] rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-xs text-white outline-none focus:border-emerald-500/50"
                />
                <button
                  type="button"
                  onClick={async () => {
                    const clean = repoInput.trim()
                    const next = await saveUpdateConfig({ repo: clean })
                    setRepoDirty(false)
                    if (clean && next?.phase === 'disabled') {
                      notify(t.toasts.updateInvalidRepo, 'error')
                    } else {
                      notify(t.toasts.updateConfigSaved, 'ok')
                    }
                  }}
                  className="h-9 rounded-xl border border-white/15 bg-white/10 px-3 text-xs font-medium text-white hover:bg-white/20"
                >
                  {t.settings.updateSaveRepoBtn}
                </button>
                <button
                  type="button"
                  disabled={updateState?.phase === 'checking' || updateState?.phase === 'downloading'}
                  onClick={async () => {
                    if (repoDirty) {
                      await saveUpdateConfig({ repo: repoInput.trim() })
                      setRepoDirty(false)
                    }
                    const next = await checkUpdateNow()
                    if (!next) return
                    if (next.phase === 'disabled') {
                      notify(t.toasts.updateInvalidRepo, 'error')
                    } else if (next.phase === 'uptodate') {
                      notify(t.toasts.updateUpToDate(next.currentVersion), 'info')
                    } else if (next.phase === 'ready') {
                      notify(t.toasts.updateReady(next.latestVersion), 'ok')
                    } else if (next.phase === 'error') {
                      notify(next.error || t.toasts.updateErrorToast, 'error')
                    }
                  }}
                  data-help={t.help.setUpdateCheck}
                  className="flex h-9 items-center gap-1.5 rounded-xl border border-emerald-500/35 bg-emerald-500/15 px-3 text-xs font-medium text-emerald-300 hover:bg-emerald-500/25 disabled:opacity-50"
                >
                  <RefreshCw
                    size={13}
                    className={updateState?.phase === 'checking' ? 'animate-spin' : ''}
                  />
                  <span>{t.settings.updateCheckBtn}</span>
                </button>
              </div>
            </div>

            {updateState?.phase === 'downloading' && (
              <div className="space-y-1">
                <div className="h-1.5 w-full overflow-hidden rounded-full bg-white/10">
                  <div
                    className="h-full bg-emerald-400 transition-all duration-300"
                    style={{ width: `${Math.max(4, updateState.progress)}%` }}
                  />
                </div>
              </div>
            )}

            {updateState?.phase === 'error' && updateState.error && (
              <div className="rounded-xl border border-red-500/30 bg-red-950/40 px-3 py-2 text-[11px] text-red-200">
                {updateState.error}
              </div>
            )}

            {updateState?.phase === 'ready' && (
              <div className="rounded-xl border border-emerald-500/35 bg-emerald-500/10 p-3 space-y-2">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="text-xs font-medium text-emerald-200">
                    {t.settings.updateReadyBanner(updateState.latestVersion)}
                  </span>
                  {updateState.canApply && (
                    <button
                      type="button"
                      onClick={() => void applyAndRestartUpdate()}
                      data-help={t.help.setUpdateApply}
                      className="rounded-lg border border-emerald-400/50 bg-emerald-500/25 px-3 py-1.5 text-[11px] font-semibold text-white hover:bg-emerald-500/40"
                    >
                      {t.settings.updateApplyBtn}
                    </button>
                  )}
                </div>
                {updateState.notes && (
                  <p className="max-h-20 overflow-y-auto whitespace-pre-wrap text-[11px] text-neutral-300">
                    {updateState.notes}
                  </p>
                )}
              </div>
            )}
          </div>

          <div className="space-y-2 border-t border-white/10 pt-3">
            <div className="flex items-center justify-between">
              <span className="text-xs text-neutral-300">{t.settings.updateAutoCheckLabel}</span>
              <button
                type="button"
                onClick={async () => {
                  const next = await saveUpdateConfig({ autoCheck: !(updateState?.autoCheck ?? true) })
                  if (next) notify(t.toasts.updateConfigSaved, 'ok')
                }}
                data-help={t.help.setUpdateAuto}
                className={`rounded-lg border px-3 py-1 text-[11px] font-semibold transition-all ${
                  (updateState?.autoCheck ?? true)
                    ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                    : 'border-white/10 bg-white/5 text-neutral-400'
                }`}
              >
                {(updateState?.autoCheck ?? true) ? t.settings.startupOn : t.settings.startupOff}
              </button>
            </div>
            <p className="text-[11px] text-neutral-500">{t.settings.updateSecurityNote}</p>
          </div>
        </section>

        {/* Sincronização na Nuvem (Pasta Criptografada) */}
        <section className="echo-card rounded-2xl p-5 flex flex-col justify-between gap-4">
          <div className="space-y-3.5">
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div className="flex items-start gap-3">
                <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                  <Cloud size={18} className="texto-neon" />
                </div>
                <div>
                  <div className="text-sm font-semibold text-white">{t.settings.syncSectionTitle}</div>
                  <p className="mt-1 text-xs text-neutral-400">{t.settings.syncSectionDesc}</p>
                </div>
              </div>
              <span
                className={`shrink-0 rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${
                  syncConfig?.folder && syncConfig?.hasPassword
                    ? 'border border-emerald-500/35 bg-emerald-500/15 text-emerald-300'
                    : 'border border-white/10 bg-white/5 text-neutral-400'
                }`}
              >
                {syncConfig?.folder && syncConfig?.hasPassword
                  ? t.settings.syncStatusReady
                  : t.settings.syncStatusPending}
              </span>
            </div>

            <div className="flex items-center gap-2 rounded-xl border border-emerald-500/25 bg-emerald-500/[0.07] px-3 py-2 text-[11px] text-emerald-200">
              <ShieldCheck size={14} className="shrink-0 text-emerald-400" />
              <span>{t.settings.syncPrivacyBadge}</span>
            </div>

            <div className="space-y-1.5">
              <label className="text-[11px] font-medium text-neutral-400">
                {t.settings.syncFolderLabel}
              </label>
              <div className="flex gap-2">
                <input
                  type="text"
                  readOnly
                  value={syncFolder}
                  placeholder={t.settings.syncNoFolder}
                  className="h-9 flex-1 rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-[11px] text-neutral-300 outline-none"
                />
                <button
                  type="button"
                  disabled={syncBusy}
                  onClick={async () => {
                    const res = await window.electronAPI.sync.pickFolder()
                    if (!res.canceled && res.folder) {
                      setSyncFolder(res.folder)
                    }
                  }}
                  data-help={t.help.setSyncFolder}
                  className="flex h-9 shrink-0 items-center gap-1.5 rounded-xl border border-white/15 bg-white/10 px-3 text-xs font-medium text-white hover:bg-white/20"
                >
                  <FolderOpen size={13} />
                  <span>{t.settings.syncPickFolderBtn}</span>
                </button>
              </div>
            </div>

            <div className="space-y-1.5">
              <label className="text-[11px] font-medium text-neutral-400">
                {t.settings.syncPasswordLabel}
              </label>
              <div className="flex gap-2">
                <input
                  type="password"
                  value={syncPassword}
                  onChange={(e) => setSyncPassword(e.target.value)}
                  placeholder={
                    syncConfig?.hasPassword
                      ? t.settings.syncPasswordPlaceholderSaved
                      : t.settings.syncPasswordPlaceholderNew
                  }
                  className="h-9 flex-1 rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-emerald-500/50"
                />
                <button
                  type="button"
                  disabled={syncBusy}
                  onClick={async () => {
                    const folder = syncFolder.trim()
                    const hasSavedPw = Boolean(syncConfig?.hasPassword)
                    if (!folder || (!syncPassword && !hasSavedPw)) {
                      notify(t.toasts.syncMissingFields, 'error')
                      return
                    }
                    const ok = await configureSync({
                      folder,
                      ...(syncPassword ? { password: syncPassword } : {}),
                    })
                    if (ok) {
                      setSyncPassword('')
                      notify(t.toasts.syncConfigured, 'ok')
                    }
                  }}
                  data-help={t.help.setSyncSave}
                  className="h-9 shrink-0 rounded-xl border border-emerald-500/35 bg-emerald-500/15 px-3 text-xs font-medium text-emerald-300 hover:bg-emerald-500/25 disabled:opacity-50"
                >
                  {t.settings.syncSaveBtn}
                </button>
              </div>
            </div>
          </div>

          <div className="space-y-3 border-t border-white/10 pt-3">
            <div className="flex flex-wrap items-center justify-between gap-2 text-[11px] text-neutral-400">
              <span>
                {syncConfig?.fileExists && syncConfig.remoteUpdatedAtMs > 0
                  ? t.settings.syncRemoteStamp(fmtStamp(syncConfig.remoteUpdatedAtMs))
                  : t.settings.syncNoRemoteFile}
              </span>
              {syncConfig && syncConfig.lastSyncedAtMs > 0 && (
                <span>{t.settings.syncLocalStamp(fmtStamp(syncConfig.lastSyncedAtMs))}</span>
              )}
            </div>

            <div className="flex flex-wrap items-center justify-between gap-2">
              <button
                type="button"
                disabled={syncBusy || !syncConfig?.folder}
                onClick={() => void configureSync({ autoSync: !(syncConfig?.autoSync ?? true) })}
                data-help={t.help.setSyncAuto}
                className={`rounded-lg border px-2.5 py-1.5 text-[11px] font-semibold transition-all disabled:opacity-40 ${
                  (syncConfig?.autoSync ?? true)
                    ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                    : 'border-white/10 bg-white/5 text-neutral-400'
                }`}
              >
                {t.settings.syncAutoLabel}:{' '}
                {(syncConfig?.autoSync ?? true) ? t.settings.startupOn : t.settings.startupOff}
              </button>

              <div className="flex flex-wrap items-center gap-2">
                <button
                  type="button"
                  disabled={syncBusy || !syncConfig?.folder || !syncConfig?.hasPassword}
                  onClick={() => void pushSyncNow(false)}
                  data-help={t.help.setSyncPush}
                  className="flex items-center gap-1.5 rounded-lg border border-white/15 bg-white/10 px-2.5 py-1.5 text-[11px] font-medium text-white hover:bg-white/20 disabled:opacity-40"
                >
                  <UploadCloud size={13} />
                  <span>{t.settings.syncPushBtn}</span>
                </button>
                <button
                  type="button"
                  disabled={syncBusy || !syncConfig?.folder || !syncConfig?.hasPassword || !syncConfig?.fileExists}
                  onClick={() => void pullSyncNow(false)}
                  data-help={t.help.setSyncPull}
                  className="flex items-center gap-1.5 rounded-lg border border-sky-500/35 bg-sky-500/15 px-2.5 py-1.5 text-[11px] font-medium text-sky-300 hover:bg-sky-500/25 disabled:opacity-40"
                >
                  <DownloadCloud size={13} />
                  <span>{t.settings.syncPullBtn}</span>
                </button>
                {syncConfig?.folder && (
                  <button
                    type="button"
                    disabled={syncBusy}
                    onClick={() => void forgetSync()}
                    data-help={t.help.setSyncForget}
                    className="flex items-center gap-1 rounded-lg border border-red-500/30 bg-red-500/10 px-2.5 py-1.5 text-[11px] font-medium text-red-300 hover:bg-red-500/20 disabled:opacity-40"
                  >
                    <Trash2 size={12} />
                    <span>{t.settings.syncForgetBtn}</span>
                  </button>
                )}
              </div>
            </div>
          </div>
        </section>
      </div>

      {/* Privacidade: Modo Streamer, Tecla de Pânico & Auto-Trava */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="flex items-start gap-3">
            <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl border border-amber-500/30 bg-amber-500/10">
              <ShieldAlert size={18} className="text-amber-300" />
            </div>
            <div>
              <div className="text-sm font-semibold text-white">
                {lang === 'en'
                  ? 'Privacy: Streamer Mode, Panic Key & Auto-Lock'
                  : 'Privacidade: Modo Streamer, Tecla de Pânico & Auto-Trava'}
              </div>
              <p className="mt-1 text-xs text-neutral-400">
                {lang === 'en'
                  ? 'Blur handles, user IDs, tokens and accounts while streaming, or lock the session instantly with one global hotkey.'
                  : 'Borre @usuários, IDs, tokens e nomes de contas durante lives/prints, ou trave a sessão inteira com uma tecla global.'}
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={() => {
              const next = !streamerMode
              setStreamerMode(next)
              notify(
                next
                  ? lang === 'en'
                    ? 'Streamer Mode enabled: sensitive data blurred.'
                    : 'Modo Streamer ativado: dados sensíveis borrados.'
                  : lang === 'en'
                    ? 'Streamer Mode disabled.'
                    : 'Modo Streamer desativado.',
                'info',
              )
            }}
            className={`flex shrink-0 items-center gap-1.5 rounded-xl border px-3 py-1.5 text-xs font-semibold transition-all ${
              streamerMode
                ? 'border-amber-400/50 bg-amber-500/20 text-amber-200'
                : 'border-white/15 bg-white/5 text-neutral-300 hover:bg-white/10'
            }`}
          >
            {streamerMode ? <EyeOff size={14} /> : <Eye size={14} />}
            <span>
              {streamerMode
                ? lang === 'en'
                  ? 'Streamer Mode: ON'
                  : 'Modo Streamer: ATIVO'
                : lang === 'en'
                  ? 'Streamer Mode: OFF'
                  : 'Modo Streamer: OFF'}
            </span>
          </button>
        </div>

        <div className="grid gap-4 lg:grid-cols-3">
          <div className="rounded-xl border border-white/10 bg-black/50 p-3.5 space-y-2">
            <div className="flex items-center gap-1.5 text-xs font-semibold text-white">
              <KeyRound size={13} className="text-amber-300" />
              <span>{lang === 'en' ? 'Global Panic Hotkey' : 'Tecla de Pânico Global'}</span>
            </div>
            <p className="text-[11px] text-neutral-400">
              {lang === 'en'
                ? 'Works anywhere in Windows to lock the EchoStatus screen immediately.'
                : 'Funciona em qualquer janela do Windows para travar a tela na hora.'}
            </p>
            <div className="flex flex-wrap gap-1.5 pt-1">
              {['Alt+Shift+P', 'Ctrl+Shift+L', 'Ctrl+Alt+P', 'F9'].map((acc) => {
                const active = panicKey.toLowerCase() === acc.toLowerCase()
                return (
                  <button
                    key={acc}
                    type="button"
                    disabled={savingPanicKey}
                    onClick={async () => {
                      setSavingPanicKey(true)
                      try {
                        const updated = await window.electronAPI?.hotkeys?.update?.({ panicKey: acc })
                        if (updated?.panicKey) {
                          setPanicKey(updated.panicKey)
                          notify(
                            lang === 'en'
                              ? `Panic key set to ${updated.panicKey}`
                              : `Tecla de Pânico alterada para ${updated.panicKey}`,
                            'ok',
                          )
                        } else {
                          notify(
                            lang === 'en' ? 'Failed to update hotkey.' : 'Falha ao salvar atalho global.',
                            'error',
                          )
                        }
                      } finally {
                        setSavingPanicKey(false)
                      }
                    }}
                    className={`rounded-lg border px-2.5 py-1 font-mono-geist text-[11px] font-semibold transition-all ${
                      active
                        ? 'border-amber-400/55 bg-amber-500/20 text-amber-200'
                        : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
                    }`}
                  >
                    {acc}
                  </button>
                )
              })}
            </div>
          </div>

          <div className="rounded-xl border border-white/10 bg-black/50 p-3.5 flex flex-col justify-between gap-2">
            <div>
              <div className="text-xs font-semibold text-white">
                {lang === 'en' ? 'Hide Window on Panic' : 'Minimizar para Bandeja no Pânico'}
              </div>
              <p className="mt-1 text-[11px] text-neutral-400">
                {lang === 'en'
                  ? 'Also minimizes EchoStatus window right after locking on Panic Key.'
                  : 'Além de travar a sessão, minimiza/oculta a janela ao pressionar a tecla.'}
              </p>
            </div>
            <button
              type="button"
              onClick={() => setPanicHideToTray(!panicHideToTray)}
              className={`flex items-center justify-between rounded-lg border px-3 py-1.5 text-xs font-semibold transition-colors ${
                panicHideToTray
                  ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-200'
                  : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
              }`}
            >
              <span>{panicHideToTray ? (lang === 'en' ? 'Hide + Lock' : 'Travar + Ocultar') : (lang === 'en' ? 'Lock Screen Only' : 'Só Travar Tela')}</span>
              <span className="font-mono-geist text-[10px]">
                {panicHideToTray ? t.settings.startupOn : t.settings.startupOff}
              </span>
            </button>
          </div>

          <div className="rounded-xl border border-white/10 bg-black/50 p-3.5 space-y-2">
            <div className="flex items-center gap-1.5 text-xs font-semibold text-white">
              <Timer size={13} className="texto-neon" />
              <span>{lang === 'en' ? 'Inactivity Auto-Lock' : 'Auto-Trava por Inatividade'}</span>
            </div>
            <p className="text-[11px] text-neutral-400">
              {lang === 'en'
                ? 'Locks EchoStatus automatically if you step away from the PC.'
                : 'Trava o EchoStatus sozinho se ficar sem mexer no aplicativo.'}
            </p>
            <div className="flex flex-wrap gap-1.5 pt-1">
              {[0, 5, 15, 30, 60].map((min) => (
                <button
                  key={min}
                  type="button"
                  onClick={() => {
                    setAutoLockMinutes(min)
                    notify(
                      min === 0
                        ? lang === 'en'
                          ? 'Inactivity auto-lock disabled.'
                          : 'Auto-trava por inatividade desligada.'
                        : lang === 'en'
                          ? `Auto-lock set to ${min} min.`
                          : `Auto-trava definida para ${min} min.`,
                      'ok',
                    )
                  }}
                  className={`rounded-lg border px-2.5 py-1 font-mono-geist text-[11px] font-semibold transition-all ${
                    autoLockMinutes === min
                      ? 'border-emerald-500/45 bg-emerald-500/20 text-emerald-200'
                      : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
                  }`}
                >
                  {min === 0 ? 'OFF' : `${min}m`}
                </button>
              ))}
            </div>
          </div>
        </div>
      </section>

      {/* Atalho para CMD + Acoes de Sessao */}
      <div className="grid gap-4 md:grid-cols-2">
        <section className="echo-card rounded-2xl p-5 flex items-center justify-between gap-4">
          <div className="flex items-start gap-3">
            <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <Terminal size={18} className="texto-neon" />
            </div>
            <div>
              <div className="text-sm font-semibold text-white">{t.settings.cmdTitle}</div>
              <p className="mt-1 text-xs text-neutral-400">{t.settings.cmdDesc}</p>
            </div>
          </div>
          <button
            type="button"
            onClick={() => void openCmd()}
            data-help={t.help.setOpenCmd}
            className="shrink-0 rounded-xl bg-white px-3.5 py-2 text-xs font-semibold text-black hover:bg-neutral-200"
          >
            {t.settings.cmdBtn}
          </button>
        </section>

        <section className="echo-card rounded-2xl p-5 flex items-center justify-between gap-3">
          <div>
            <div className="text-sm font-semibold text-white">{t.settings.sessionTitle}</div>
            <p className="mt-1 text-xs text-neutral-400">{t.settings.sessionDesc}</p>
          </div>
          <div className="flex items-center gap-2 shrink-0">
            <button
              type="button"
              onClick={() => void lockSession()}
              data-help={t.help.setLock}
              className="flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3 py-2 text-xs font-medium text-neutral-200 hover:bg-white/10"
            >
              <Lock size={13} />
              <span>{t.settings.lockBtn}</span>
            </button>
            <button
              type="button"
              onClick={() => void logoutAccount()}
              className="flex items-center gap-1.5 rounded-xl border border-amber-400/35 bg-amber-500/15 px-3 py-2 text-xs font-medium text-amber-200 hover:bg-amber-500/25"
            >
              <span>{lang === 'en' ? 'Sign Out' : 'Desconectar'}</span>
            </button>
            <button
              type="button"
              onClick={() => void window.electronAPI.window.close()}
              data-help={t.help.setQuit}
              className="flex items-center gap-1.5 rounded-xl border border-red-500/35 bg-red-500/15 px-3 py-2 text-xs font-semibold text-red-300 hover:bg-red-500/25"
            >
              <Power size={13} />
              <span>{t.settings.quitBtn}</span>
            </button>
          </div>
        </section>
      </div>
    </div>
  )
}
