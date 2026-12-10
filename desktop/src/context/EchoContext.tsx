import React, { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react'
import { api } from '@/lib/api'
import { applyCloudSyncBundle, collectCloudSyncBundle } from '@/lib/cloudSync'
import { type Lang, loadSavedLang, saveLang, STRINGS, type TranslationTree } from '@/lib/i18n'
import { loadPerfMode, type PerfMode } from '@/lib/performance'
import { setCallAudioDuck } from '@/lib/soundboard'
import { applyEchoThemeToDocument } from '@/lib/theme-presets'
import type { EchoState, RpcConfig, RpcStatusView, SyncConfigView, UpdateState } from '@/types/echo'

interface ToastItem {
  id: number
  text: string
  tone: 'ok' | 'error' | 'info'
}

interface EchoContextValue {
  booting: boolean
  authenticated: boolean
  state: EchoState | null
  showAccountPicker: boolean
  setShowAccountPicker: (open: boolean) => void
  lang: Lang
  setLang: (lang: Lang) => void
  t: TranslationTree
  toasts: ToastItem[]
  notify: (text: string, tone?: 'ok' | 'error' | 'info') => void
  refreshState: () => Promise<void>
  handleLoginSuccess: () => Promise<void>
  lockSession: () => Promise<void>
  logoutAccount: () => Promise<void>
  updateState: UpdateState | null
  saveUpdateConfig: (patch: { repo?: string; autoCheck?: boolean }) => Promise<UpdateState | null>
  checkUpdateNow: () => Promise<UpdateState | null>
  applyAndRestartUpdate: () => Promise<boolean>
  syncConfig: SyncConfigView | null
  syncBusy: boolean
  refreshSyncConfig: () => Promise<void>
  configureSync: (patch: { folder?: string; password?: string; autoSync?: boolean }) => Promise<boolean>
  forgetSync: () => Promise<void>
  pushSyncNow: (silent?: boolean) => Promise<boolean>
  pullSyncNow: (silent?: boolean) => Promise<boolean>
  rpcStatus: RpcStatusView | null
  toggleRpc: () => Promise<RpcStatusView | null>
  saveRpcConfig: (patch: Partial<RpcConfig>) => Promise<RpcStatusView | null>
  restartRpc: () => Promise<RpcStatusView | null>
  streamerMode: boolean
  setStreamerMode: (enabled: boolean) => void
  toggleStreamerMode: () => void
  panicHideToTray: boolean
  setPanicHideToTray: (enabled: boolean) => void
  autoLockMinutes: number
  setAutoLockMinutes: (mins: number) => void
}

const EchoContext = createContext<EchoContextValue | null>(null)

export function EchoProvider({ children }: { children: React.ReactNode }) {
  const [booting, setBooting] = useState(true)
  const [authenticated, setAuthenticated] = useState(false)
  const [state, setState] = useState<EchoState | null>(null)
  const [showAccountPicker, setShowAccountPicker] = useState(false)
  const [toasts, setToasts] = useState<ToastItem[]>([])
  const [lang, setLangState] = useState<Lang>(() => loadSavedLang())
  const [updateState, setUpdateState] = useState<UpdateState | null>(null)
  const [syncConfig, setSyncConfig] = useState<SyncConfigView | null>(null)
  const [syncBusy, setSyncBusy] = useState(false)
  const [rpcStatus, setRpcStatus] = useState<RpcStatusView | null>(null)
  const [prefsTick, setPrefsTick] = useState(0)
  const [perfMode, setPerfMode] = useState<PerfMode>(() => loadPerfMode())
  const [streamerMode, setStreamerModeState] = useState<boolean>(() => {
    try {
      return localStorage.getItem('echo.streamerMode') === '1'
    } catch {
      return false
    }
  })
  const [panicHideToTray, setPanicHideToTrayState] = useState<boolean>(() => {
    try {
      return localStorage.getItem('echo.panicHideToTray') === '1'
    } catch {
      return false
    }
  })
  const [autoLockMinutes, setAutoLockMinutesState] = useState<number>(() => {
    try {
      const n = Number(localStorage.getItem('echo.autoLockMinutes') || 0)
      return Number.isFinite(n) && n > 0 ? n : 0
    } catch {
      return 0
    }
  })
  const panicHideRef = useRef(panicHideToTray)
  panicHideRef.current = panicHideToTray
  const lastActivityRef = useRef(Date.now())
  const promptedPickerOnce = useRef(false)
  const rgbDegRef = useRef(0)
  const lastThemeSigRef = useRef('')
  const initialPullDoneRef = useRef(false)
  const syncingLockRef = useRef(false)
  const stateRef = useRef<EchoState | null>(null)
  stateRef.current = state
  const langRef = useRef<Lang>(lang)
  langRef.current = lang

  const setLang = useCallback((nextLang: Lang) => {
    setLangState(nextLang)
    saveLang(nextLang)
    window.electronAPI?.app?.setLanguage?.(nextLang)
  }, [])

  useEffect(() => {
    window.electronAPI?.app?.setLanguage?.(lang)
  }, [lang])

  const t = STRINGS[lang]

  useEffect(() => {
    void window.electronAPI?.update?.getState().then((s) => {
      if (s) setUpdateState(s)
    })
    return window.electronAPI?.update?.onState((s) => {
      setUpdateState(s)
    })
  }, [])

  useEffect(() => {
    void window.electronAPI?.rpc?.getStatus().then((s) => {
      if (s) setRpcStatus(s)
    })
    return window.electronAPI?.rpc?.onStatus((s) => {
      setRpcStatus(s)
    })
  }, [])

  useEffect(() => {
    const bump = () => setPrefsTick((n) => n + 1)
    const onPerfChanged = () => setPerfMode(loadPerfMode())
    window.addEventListener('echostatus-prefs-changed', bump)
    window.addEventListener('echostatus-perf-changed', onPerfChanged)
    window.addEventListener('focus', bump)
    return () => {
      window.removeEventListener('echostatus-prefs-changed', bump)
      window.removeEventListener('echostatus-perf-changed', onPerfChanged)
      window.removeEventListener('focus', bump)
    }
  }, [])

  const notify = useCallback((text: string, tone: 'ok' | 'error' | 'info' = 'ok') => {
    const id = Date.now() + Math.floor(Math.random() * 1000)
    setToasts((prev) => [...prev.slice(-3), { id, text, tone }])
    setTimeout(() => {
      setToasts((prev) => prev.filter((t) => t.id !== id))
    }, 3400)
  }, [])

  const refreshState = useCallback(async () => {
    const res = await api.getState()
    if (res.status === 401) {
      setAuthenticated(false)
      setState(null)
      return
    }
    if (res.ok && res.data && res.data.ok) {
      setState(res.data)
      if (!res.data.config?.RgbMode) {
        const cfg = res.data.config
        const sig = cfg
          ? `${cfg.PresetName}|${cfg.AccentHex}|${cfg.SecondaryHex}|${cfg.BackgroundHex}|${cfg.RgbMode}`
          : ''
        if (sig !== lastThemeSigRef.current) {
          lastThemeSigRef.current = sig
          applyEchoThemeToDocument(cfg, 0)
        }
      }
      if (
        !promptedPickerOnce.current &&
        res.data.accountCount >= 2 &&
        !res.data.activeAccount
      ) {
        promptedPickerOnce.current = true
        setShowAccountPicker(true)
      }
    }
  }, [])

  const checkInitialAuth = useCallback(async () => {
    try {
      const res = await api.authStatus()
      if (res.ok && res.data.authenticated) {
        setAuthenticated(true)
        void refreshState()
      } else {
        setAuthenticated(false)
      }
    } finally {
      setBooting(false)
    }
  }, [refreshState])

  useEffect(() => {
    void checkInitialAuth()
  }, [checkInitialAuth])

  useEffect(() => {
    if (!authenticated) return
    let active = true
    let timer: ReturnType<typeof setTimeout> | null = null

    const getPollDelay = () => {
      if (typeof document !== 'undefined' && document.hidden) return 5500
      if (perfMode === 'game') return 2600
      return state?.isPlaying && !state?.paused ? 1200 : 2400
    }

    const tick = async () => {
      if (!active) return
      await refreshState()
      if (!active) return
      timer = setTimeout(() => {
        void tick()
      }, getPollDelay())
    }

    const onVisibility = () => {
      if (typeof document !== 'undefined' && !document.hidden && active) {
        if (timer) clearTimeout(timer)
        void tick()
      }
    }

    timer = setTimeout(() => {
      void tick()
    }, 800)
    if (typeof document !== 'undefined') {
      document.addEventListener('visibilitychange', onVisibility)
    }

    return () => {
      active = false
      if (timer) clearTimeout(timer)
      if (typeof document !== 'undefined') {
        document.removeEventListener('visibilitychange', onVisibility)
      }
    }
  }, [authenticated, perfMode, refreshState, state?.isPlaying, state?.paused])

  useEffect(() => {
    if (!state?.config?.RgbMode || perfMode === 'game') return
    const speed = state.config.RgbSpeed || 4
    const id = setInterval(() => {
      if (typeof document !== 'undefined' && document.hidden) return
      rgbDegRef.current = (rgbDegRef.current + speed * 2.1) % 360
      applyEchoThemeToDocument(state.config, rgbDegRef.current)
    }, 110)
    return () => clearInterval(id)
  }, [perfMode, state?.config])

  useEffect(() => {
    setCallAudioDuck(Boolean(authenticated && state?.callAutoMuted), state?.config.CallDuckPercent ?? 0)
  }, [authenticated, state?.callAutoMuted, state?.config.CallDuckPercent])

  const handleLoginSuccess = useCallback(async () => {
    promptedPickerOnce.current = false
    setAuthenticated(true)
    await refreshState()
  }, [refreshState])

  const lockSession = useCallback(async () => {
    await api.lock()
    setAuthenticated(false)
    setState(null)
    promptedPickerOnce.current = false
    initialPullDoneRef.current = false
    setShowAccountPicker(false)
  }, [])

  const logoutAccount = useCallback(async () => {
    await api.logout()
    setAuthenticated(false)
    setState(null)
    promptedPickerOnce.current = false
    initialPullDoneRef.current = false
    setShowAccountPicker(false)
  }, [])

  const setStreamerMode = useCallback((enabled: boolean) => {
    setStreamerModeState(enabled)
    try {
      localStorage.setItem('echo.streamerMode', enabled ? '1' : '0')
    } catch {
      // ignore
    }
  }, [])

  const toggleStreamerMode = useCallback(() => {
    setStreamerModeState((prev) => {
      const next = !prev
      try {
        localStorage.setItem('echo.streamerMode', next ? '1' : '0')
      } catch {
        // ignore
      }
      return next
    })
  }, [])

  const setPanicHideToTray = useCallback((enabled: boolean) => {
    setPanicHideToTrayState(enabled)
    try {
      localStorage.setItem('echo.panicHideToTray', enabled ? '1' : '0')
    } catch {
      // ignore
    }
  }, [])

  const setAutoLockMinutes = useCallback((mins: number) => {
    const clean = Number.isFinite(mins) && mins > 0 ? Math.min(240, Math.floor(mins)) : 0
    setAutoLockMinutesState(clean)
    try {
      localStorage.setItem('echo.autoLockMinutes', String(clean))
    } catch {
      // ignore
    }
  }, [])

  useEffect(() => {
    document.documentElement.dataset.streamer = streamerMode ? 'on' : 'off'
  }, [streamerMode])

  useEffect(() => {
    const offPanic = window.electronAPI?.hotkeys?.onPanicLock?.(() => {
      void (async () => {
        await lockSession()
        if (panicHideRef.current) {
          await window.electronAPI?.window?.hideToTray?.()
        }
      })()
    })
    return () => {
      offPanic?.()
    }
  }, [lockSession])

  useEffect(() => {
    if (!authenticated || autoLockMinutes <= 0) return
    lastActivityRef.current = Date.now()
    const bump = () => {
      lastActivityRef.current = Date.now()
    }
    window.addEventListener('pointerdown', bump, true)
    window.addEventListener('keydown', bump, true)
    window.addEventListener('wheel', bump, true)
    const timer = window.setInterval(() => {
      if (Date.now() - lastActivityRef.current >= autoLockMinutes * 60_000) {
        void lockSession()
      }
    }, 15_000)
    return () => {
      window.removeEventListener('pointerdown', bump, true)
      window.removeEventListener('keydown', bump, true)
      window.removeEventListener('wheel', bump, true)
      window.clearInterval(timer)
    }
  }, [authenticated, autoLockMinutes, lockSession])

  const refreshSyncConfig = useCallback(async () => {
    const cfg = await window.electronAPI?.sync?.getConfig()
    if (cfg) setSyncConfig(cfg)
  }, [])

  const pullSyncNow = useCallback(
    async (silent = false): Promise<boolean> => {
      if (syncingLockRef.current) return false
      syncingLockRef.current = true
      setSyncBusy(true)
      try {
        const res = await window.electronAPI.sync.pull()
        if (!res.ok || !res.bundleJson) {
          if (!silent) notify(res.error || STRINGS[langRef.current].toasts.configError, 'error')
          return false
        }
        const applied = await applyCloudSyncBundle(res.bundleJson, { setLang })
        const fresh = await api.getState()
        if (fresh.ok && fresh.data?.ok) {
          const normalized = await collectCloudSyncBundle(fresh.data, applied.lang)
          const marked = await window.electronAPI.sync.markSynced(
            res.updatedAtMs ?? Date.now(),
            normalized.json,
          )
          if (marked.config) setSyncConfig(marked.config)
        } else if (res.config) {
          setSyncConfig(res.config)
        }
        await refreshState()
        notify(
          silent ? STRINGS[applied.lang].toasts.syncAutoPulled : STRINGS[applied.lang].toasts.syncPulled,
          silent ? 'info' : 'ok',
        )
        return true
      } catch (err) {
        if (!silent) notify(err instanceof Error ? err.message : STRINGS[langRef.current].toasts.configError, 'error')
        return false
      } finally {
        syncingLockRef.current = false
        setSyncBusy(false)
      }
    },
    [notify, refreshState, setLang],
  )

  const pushSyncNow = useCallback(
    async (silent = false): Promise<boolean> => {
      const snap = stateRef.current
      if (!snap || syncingLockRef.current) return false
      syncingLockRef.current = true
      if (!silent) setSyncBusy(true)
      try {
        const { json } = await collectCloudSyncBundle(snap, langRef.current)
        const res = await window.electronAPI.sync.push(json)
        if (!res.ok) {
          if (!silent) notify(res.error || STRINGS[langRef.current].toasts.configError, 'error')
          return false
        }
        if (res.config) setSyncConfig(res.config)
        if (!silent) notify(STRINGS[langRef.current].toasts.syncPushed, 'ok')
        return true
      } catch (err) {
        if (!silent) notify(err instanceof Error ? err.message : STRINGS[langRef.current].toasts.configError, 'error')
        return false
      } finally {
        syncingLockRef.current = false
        if (!silent) setSyncBusy(false)
      }
    },
    [notify],
  )

  const configureSync = useCallback(
    async (patch: { folder?: string; password?: string; autoSync?: boolean }): Promise<boolean> => {
      setSyncBusy(true)
      try {
        const res = await window.electronAPI.sync.configure(patch)
        if (!res.ok || !res.config) {
          notify(res.error || STRINGS[langRef.current].toasts.configError, 'error')
          return false
        }
        setSyncConfig(res.config)
        return true
      } finally {
        setSyncBusy(false)
      }
    },
    [notify],
  )

  const forgetSync = useCallback(async () => {
    setSyncBusy(true)
    try {
      const res = await window.electronAPI.sync.forget()
      if (res.ok && res.config) {
        setSyncConfig(res.config)
        notify(STRINGS[langRef.current].toasts.syncForgotten, 'info')
      }
    } finally {
      setSyncBusy(false)
    }
  }, [notify])

  const saveUpdateConfig = useCallback(async (patch: { repo?: string; autoCheck?: boolean }) => {
    const next = await window.electronAPI.update.setConfig(patch)
    if (next) setUpdateState(next)
    return next
  }, [])

  const checkUpdateNow = useCallback(async () => {
    const next = await window.electronAPI.update.checkNow()
    if (next) setUpdateState(next)
    return next
  }, [])

  const applyAndRestartUpdate = useCallback(async () => {
    return window.electronAPI.update.applyAndRestart()
  }, [])

  const toggleRpc = useCallback(async () => {
    const next = await window.electronAPI.rpc.toggle()
    if (next) {
      setRpcStatus(next)
      window.dispatchEvent(new Event('echostatus-prefs-changed'))
    }
    return next
  }, [])

  const saveRpcConfig = useCallback(async (patch: Partial<RpcConfig>) => {
    const next = await window.electronAPI.rpc.updateConfig(patch)
    if (next) {
      setRpcStatus(next)
      window.dispatchEvent(new Event('echostatus-prefs-changed'))
    }
    return next
  }, [])

  const restartRpc = useCallback(async () => {
    const next = await window.electronAPI.rpc.restart()
    if (next) setRpcStatus(next)
    return next
  }, [])

  useEffect(() => {
    if (!authenticated || !state || initialPullDoneRef.current) return
    initialPullDoneRef.current = true
    void (async () => {
      const cfg = await window.electronAPI?.sync?.getConfig()
      if (!cfg) return
      setSyncConfig(cfg)
      if (
        cfg.folder &&
        cfg.hasPassword &&
        cfg.autoSync &&
        cfg.fileExists &&
        cfg.remoteUpdatedAtMs > cfg.lastSyncedAtMs
      ) {
        await pullSyncNow(true)
      }
    })()
  }, [authenticated, Boolean(state), pullSyncNow])

  const syncWatchKey = state
    ? JSON.stringify([
        lang,
        state.config,
        state.chat?.roomCode || '',
        state.chat?.relayBaseUrl || '',
        state.chat?.nickname || '',
        Boolean(state.chat?.shareNowPlaying),
        prefsTick,
      ])
    : ''

  useEffect(() => {
    if (!authenticated || !syncWatchKey || !syncConfig?.autoSync || !syncConfig?.folder || !syncConfig?.hasPassword) {
      return
    }
    const id = setTimeout(() => {
      void (async () => {
        const snap = stateRef.current
        if (!snap || syncingLockRef.current) return
        try {
          const cfg = await window.electronAPI.sync.getConfig()
          if (!cfg || !cfg.folder || !cfg.hasPassword || !cfg.autoSync) return
          if (cfg.fileExists && cfg.remoteUpdatedAtMs > cfg.lastSyncedAtMs) return
          const { json } = await collectCloudSyncBundle(snap, langRef.current)
          const hash = await window.electronAPI.sync.hash(json)
          if (hash && hash !== cfg.lastPushedHash) {
            await pushSyncNow(true)
          }
        } catch {
          // ignore silent background sync errors
        }
      })()
    }, 2500)
    return () => clearTimeout(id)
  }, [authenticated, syncWatchKey, syncConfig?.autoSync, syncConfig?.folder, syncConfig?.hasPassword, pushSyncNow])

  return (
    <EchoContext.Provider
      value={{
        booting,
        authenticated,
        state,
        showAccountPicker,
        setShowAccountPicker,
        lang,
        setLang,
        t,
        toasts,
        notify,
        refreshState,
        handleLoginSuccess,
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
        rpcStatus,
        toggleRpc,
        saveRpcConfig,
        restartRpc,
        streamerMode,
        setStreamerMode,
        toggleStreamerMode,
        panicHideToTray,
        setPanicHideToTray,
        autoLockMinutes,
        setAutoLockMinutes,
      }}
    >
      {children}
      {toasts.length > 0 && (
        <div className="fixed bottom-4 right-4 z-[9999] flex flex-col gap-2 pointer-events-none">
          {toasts.map((t) => (
            <div
              key={t.id}
              className={`rounded-xl border px-4 py-2.5 text-xs font-medium shadow-xl backdrop-blur-md animate-in fade-in-0 slide-in-from-bottom-2 ${
                t.tone === 'error'
                  ? 'border-red-500/40 bg-red-950/85 text-red-200'
                  : t.tone === 'info'
                    ? 'border-white/15 bg-neutral-900/90 text-neutral-100'
                    : 'border-emerald-500/35 bg-neutral-950/95 text-emerald-200'
              }`}
            >
              {t.text}
            </div>
          ))}
        </div>
      )}
    </EchoContext.Provider>
  )
}

export function useEcho() {
  const ctx = useContext(EchoContext)
  if (!ctx) throw new Error('useEcho deve ser usado dentro de EchoProvider')
  return ctx
}
