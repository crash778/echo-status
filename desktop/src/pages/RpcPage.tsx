import { useEffect, useState } from 'react'
import {
  Disc3,
  ExternalLink,
  Eye,
  Gamepad2,
  Image as ImageIcon,
  Info,
  Layers,
  Link2,
  Loader2,
  Music2,
  Plus,
  PowerOff,
  RefreshCw,
  Save,
  Search,
  Sparkles,
  Trash2,
  Type,
  Upload,
  Zap,
} from 'lucide-react'
import { useEcho } from '@/context/EchoContext'
import { api } from '@/lib/api'
import type { GameDetectorStatus, RpcAppInfo, RpcConfig, RpcMode } from '@/types/echo'

const DEFAULT_APP_ID = '1486120560617324644'
const DEFAULT_IMAGE = 'https://i.imgur.com/piwT2gz.jpeg'

const DEFAULT_CONFIG: RpcConfig = {
  enabled: false,
  mode: 'music',
  applicationId: DEFAULT_APP_ID,
  nome: 'EchoStatus',
  detalhes: '>.<',
  estado: '/v{{versao}}',
  imagemUrl: DEFAULT_IMAGE,
  imagemTexto: 'EchoStatus',
  smallImagemUrl: '',
  smallImagemTexto: '',
  showAvatarSmallImage: true,
  showElapsed: true,
  showMusicProgress: true,
  useTrackArtwork: true,
  botoes: [],
}

function fmtElapsed(ms: number): string {
  const totalSec = Math.max(0, Math.floor(ms / 1000))
  const h = Math.floor(totalSec / 3600)
  const m = Math.floor((totalSec % 3600) / 60)
  const s = totalSec % 60
  if (h > 0) {
    return `${h.toString().padStart(2, '0')}:${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`
  }
  return `${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`
}

export function RpcPage() {
  const { state, lang, t, notify, rpcStatus, toggleRpc, saveRpcConfig, restartRpc } = useEcho()
  const isEn = lang === 'en'
  const [form, setForm] = useState<RpcConfig>(DEFAULT_CONFIG)
  const [appInfo, setAppInfo] = useState<RpcAppInfo | null>(null)
  const [saving, setSaving] = useState(false)
  const [busyToggle, setBusyToggle] = useState(false)
  const [lookingUp, setLookingUp] = useState(false)
  const [nowTick, setNowTick] = useState(() => Date.now())
  const [syncedInitial, setSyncedInitial] = useState(false)
  const [gamesCfg, setGamesCfg] = useState<GameDetectorStatus | null>(null)
  const [newGameProc, setNewGameProc] = useState('')
  const [newGameTitle, setNewGameTitle] = useState('')
  const [newGameDetails, setNewGameDetails] = useState('')
  const [savingGames, setSavingGames] = useState(false)
  const [musicOvOpen, setMusicOvOpen] = useState(false)
  const [resolvedLargePreview, setResolvedLargePreview] = useState('')
  const [resolvedSmallPreview, setResolvedSmallPreview] = useState('')
  const [largeMetaState, setLargeMetaState] = useState<{ resolving: boolean; isDirect: boolean; reason: string }>({
    resolving: false,
    isDirect: true,
    reason: '',
  })
  const [smallMetaState, setSmallMetaState] = useState<{ resolving: boolean; isDirect: boolean; reason: string }>({
    resolving: false,
    isDirect: true,
    reason: '',
  })
  const [uploadingTarget, setUploadingTarget] = useState<'large' | 'small' | null>(null)

  useEffect(() => {
    const raw = form.imagemUrl.trim()
    if (!raw || !/^https?:\/\//i.test(raw)) {
      setResolvedLargePreview('')
      setLargeMetaState({ resolving: false, isDirect: true, reason: '' })
      return
    }
    let cancelled = false
    setLargeMetaState((prev) => ({ ...prev, resolving: true, reason: '' }))
    const timer = window.setTimeout(() => {
      const detailedFn = window.electronAPI?.rpc?.resolveImageUrlDetailed
      if (detailedFn) {
        void detailedFn(raw)
          .then((res) => {
            if (cancelled) return
            setResolvedLargePreview(res?.url && res.url !== raw ? res.url : '')
            setLargeMetaState({
              resolving: false,
              isDirect: Boolean(res?.isDirectImage ?? true),
              reason: res?.reason || '',
            })
          })
          .catch(() => {
            if (!cancelled) setLargeMetaState({ resolving: false, isDirect: true, reason: '' })
          })
      } else {
        void window.electronAPI?.rpc
          ?.resolveImageUrl?.(raw)
          .then((res) => {
            if (cancelled) return
            setResolvedLargePreview(res && res !== raw ? res : '')
            setLargeMetaState({ resolving: false, isDirect: true, reason: '' })
          })
          .catch(() => {
            if (!cancelled) setLargeMetaState({ resolving: false, isDirect: true, reason: '' })
          })
      }
    }, 350)
    return () => {
      cancelled = true
      window.clearTimeout(timer)
    }
  }, [form.imagemUrl])

  useEffect(() => {
    const raw = form.smallImagemUrl.trim()
    if (!raw || !/^https?:\/\//i.test(raw)) {
      setResolvedSmallPreview('')
      setSmallMetaState({ resolving: false, isDirect: true, reason: '' })
      return
    }
    let cancelled = false
    setSmallMetaState((prev) => ({ ...prev, resolving: true, reason: '' }))
    const timer = window.setTimeout(() => {
      const detailedFn = window.electronAPI?.rpc?.resolveImageUrlDetailed
      if (detailedFn) {
        void detailedFn(raw)
          .then((res) => {
            if (cancelled) return
            setResolvedSmallPreview(res?.url && res.url !== raw ? res.url : '')
            setSmallMetaState({
              resolving: false,
              isDirect: Boolean(res?.isDirectImage ?? true),
              reason: res?.reason || '',
            })
          })
          .catch(() => {
            if (!cancelled) setSmallMetaState({ resolving: false, isDirect: true, reason: '' })
          })
      } else {
        void window.electronAPI?.rpc
          ?.resolveImageUrl?.(raw)
          .then((res) => {
            if (cancelled) return
            setResolvedSmallPreview(res && res !== raw ? res : '')
            setSmallMetaState({ resolving: false, isDirect: true, reason: '' })
          })
          .catch(() => {
            if (!cancelled) setSmallMetaState({ resolving: false, isDirect: true, reason: '' })
          })
      }
    }, 350)
    return () => {
      cancelled = true
      window.clearTimeout(timer)
    }
  }, [form.smallImagemUrl])

  const handlePickLocalImage = async (target: 'large' | 'small') => {
    const picker = window.electronAPI?.rpc?.pickAndUploadImage
    if (!picker) return
    setUploadingTarget(target)
    try {
      const res = await picker()
      if (!res || res.canceled) return
      if (!res.ok || !res.url) {
        notify(
          res.error || (isEn ? 'Failed to upload image from PC.' : 'Não foi possível enviar a imagem do PC.'),
          'error',
        )
        return
      }
      const nextForm: RpcConfig =
        target === 'large'
          ? { ...form, imagemUrl: res.url }
          : { ...form, smallImagemUrl: res.url }
      setForm(nextForm)
      const saved = await saveRpcConfig(nextForm)
      if (saved) setForm(saved.config)
      notify(
        isEn ? 'PC image uploaded and applied to Rich Presence!' : 'Imagem do PC enviada e aplicada no Rich Presence!',
        'ok',
      )
    } finally {
      setUploadingTarget(null)
    }
  }

  useEffect(() => {
    void api.getGamesConfig().then((res) => {
      if (res.ok && res.data?.ok) setGamesCfg(res.data)
    })
  }, [state?.activeGame?.detected])

  useEffect(() => {
    void window.electronAPI?.musicOverlay?.getStatus().then((st) => {
      if (typeof st?.open === 'boolean') setMusicOvOpen(st.open)
    })
    const off = window.electronAPI?.musicOverlay?.onStatus((st) => {
      if (typeof st?.open === 'boolean') setMusicOvOpen(st.open)
    })
    return () => off?.()
  }, [])

  const updateGameFlags = async (patch: { enabled?: boolean; autoGameMode?: boolean; autoRpcSwitch?: boolean }) => {
    setSavingGames(true)
    try {
      const res = await api.saveGamesConfig(patch)
      if (res.ok && res.data?.ok) {
        const fresh = await api.getGamesConfig()
        if (fresh.ok && fresh.data?.ok) setGamesCfg(fresh.data)
        notify(isEn ? 'Game detector updated!' : 'Detecção de jogos atualizada!', 'ok')
      }
    } finally {
      setSavingGames(false)
    }
  }

  const addCustomGameRule = async () => {
    if (!newGameProc.trim()) return
    setSavingGames(true)
    try {
      const res = await api.saveGamesConfig({
        addProcessName: newGameProc.trim(),
        addDisplayName: newGameTitle.trim() || newGameProc.trim(),
        addRpcDetails: newGameDetails.trim(),
      })
      if (res.ok && res.data?.ok) {
        setNewGameProc('')
        setNewGameTitle('')
        setNewGameDetails('')
        const fresh = await api.getGamesConfig()
        if (fresh.ok && fresh.data?.ok) setGamesCfg(fresh.data)
        notify(isEn ? 'Game rule saved!' : 'Regra de jogo adicionada!', 'ok')
      }
    } finally {
      setSavingGames(false)
    }
  }

  const removeCustomGameRule = async (processName: string) => {
    const res = await api.saveGamesConfig({ removeProcessName: processName })
    if (res.ok && res.data?.ok) {
      const fresh = await api.getGamesConfig()
      if (fresh.ok && fresh.data?.ok) setGamesCfg(fresh.data)
    }
  }

  useEffect(() => {
    if (rpcStatus?.config && !syncedInitial) {
      setForm(rpcStatus.config)
      setSyncedInitial(true)
      if (rpcStatus.appInfo) setAppInfo(rpcStatus.appInfo)
    }
  }, [rpcStatus, syncedInitial])

  useEffect(() => {
    const id = setInterval(() => setNowTick(Date.now()), 1000)
    return () => clearInterval(id)
  }, [])

  const activeAccount = state?.accounts.find(
    (a) => state.activeAccount && a.name.toLowerCase() === state.activeAccount.toLowerCase(),
  )

  const handleLookupApp = async () => {
    const id = form.applicationId.trim()
    if (!/^\d{17,20}$/.test(id)) return
    setLookingUp(true)
    try {
      const info = await window.electronAPI.rpc.fetchAppInfo(id)
      setAppInfo(info)
      if (info.name && info.name !== 'Unknown') {
        setForm((prev) => ({ ...prev, nome: info.name }))
      }
    } finally {
      setLookingUp(false)
    }
  }

  const handleToggle = async () => {
    setBusyToggle(true)
    try {
      const next = await toggleRpc()
      if (next) {
        setForm(next.config)
        if (next.enabled) {
          if (next.connected) {
            notify(t.toasts.rpcEnabled, 'ok')
          } else {
            notify(next.lastError || t.toasts.rpcError, 'info')
          }
        } else {
          notify(t.toasts.rpcDisabled, 'info')
        }
      }
    } finally {
      setBusyToggle(false)
    }
  }

  const handleSave = async () => {
    setSaving(true)
    try {
      const next = await saveRpcConfig(form)
      if (next) {
        setForm(next.config)
        notify(t.toasts.rpcSaved, next.enabled && !next.connected ? 'info' : 'ok')
      }
    } finally {
      setSaving(false)
    }
  }

  const handleRestart = async () => {
    setBusyToggle(true)
    try {
      const next = await restartRpc()
      if (next) {
        setForm(next.config)
        if (next.connected) {
          notify(t.toasts.rpcRestarted, 'ok')
        } else {
          notify(next.lastError || t.toasts.rpcError, 'error')
        }
      }
    } finally {
      setBusyToggle(false)
    }
  }

  const resolvePreviewText = (raw: string) =>
    String(raw || '')
      .replace(/\{\{versao\}\}/gi, '2.8.3')
      .replace(/\{\{musica\}\}/gi, state?.trackName || (isEn ? 'Track Name' : 'Nome da Música'))
      .replace(/\{\{artista\}\}/gi, state?.artistName || (isEn ? 'Artist' : 'Artista'))
      .replace(/\{\{album\}\}/gi, state?.albumName || (isEn ? 'Album' : 'Álbum'))
      .replace(/\{\{letra\}\}/gi, state?.currentLyric || (isEn ? 'Synced lyric line' : 'Verso sincronizado'))
      .replace(/\{\{pagina\}\}/gi, 'Rich Presence')
      .trim()

  const isConnected = rpcStatus?.connected ?? false
  const isEnabled = rpcStatus?.enabled ?? form.enabled
  const playingMusic = form.mode === 'music' && state?.isPlaying && !state.paused && state.trackName
  const effectiveLargeCustom =
    resolvedLargePreview ||
    (rpcStatus?.resolvedImagemUrl && rpcStatus.config.imagemUrl === form.imagemUrl
      ? rpcStatus.resolvedImagemUrl
      : form.imagemUrl.trim())
  const effectiveSmallCustom =
    resolvedSmallPreview ||
    (rpcStatus?.resolvedSmallImagemUrl && rpcStatus.config.smallImagemUrl === form.smallImagemUrl
      ? rpcStatus.resolvedSmallImagemUrl
      : form.smallImagemUrl.trim())
  const previewLarge =
    (playingMusic && (form.useTrackArtwork ?? true) && rpcStatus?.currentArtworkUrl) ||
    effectiveLargeCustom ||
    appInfo?.icon ||
    DEFAULT_IMAGE
  const previewSmall =
    effectiveSmallCustom ||
    (form.showAvatarSmallImage
      ? activeAccount?.avatarUrl || activeAccount?.discordAvatarUrl || rpcStatus?.ipcUser?.avatarUrl || ''
      : '')

  const previewTitle = form.nome || appInfo?.name || 'EchoStatus'
  const previewLine1 = playingMusic
    ? state.artistName
      ? `${state.trackName} — ${state.artistName}`
      : state.trackName
    : form.mode === 'pages'
      ? 'Rich Presence'
      : resolvePreviewText(form.detalhes) || 'EchoStatus'
  const previewLine2 = playingMusic
    ? state.currentLyric || state.albumName || resolvePreviewText(form.estado)
    : form.mode === 'pages'
      ? isEn
        ? 'Configuring RPC'
        : 'Configurando RPC'
      : resolvePreviewText(form.estado)

  const elapsedLabel =
    playingMusic && form.showMusicProgress && state?.durationMs > 0
      ? `${fmtElapsed(state.progressMs)} / ${fmtElapsed(state.durationMs)}`
      : form.showElapsed
        ? `${fmtElapsed(rpcStatus?.startedAtMs ? nowTick - rpcStatus.startedAtMs : 0)} ${isEn ? 'elapsed' : 'decorrido'}`
        : ''

  const addButton = () => {
    if (form.botoes.length >= 2) return
    setForm((c) => ({ ...c, botoes: [...c.botoes, { label: '', url: 'https://' }] }))
  }

  const updateButton = (idx: number, field: 'label' | 'url', val: string) => {
    setForm((c) => ({
      ...c,
      botoes: c.botoes.map((b, i) => (i === idx ? { ...b, [field]: val } : b)),
    }))
  }

  const removeButton = (idx: number) => {
    setForm((c) => ({ ...c, botoes: c.botoes.filter((_, i) => i !== idx) }))
  }

  const placeholders = ['{{versao}}', '{{musica}}', '{{artista}}', '{{album}}', '{{letra}}', '{{pagina}}']

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-lg font-bold text-white">Discord Rich Presence</h1>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            disabled={busyToggle || !isEnabled}
            onClick={() => void handleRestart()}
            data-help={t.help.rpcRestart}
            className="flex h-9 items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3 text-xs font-medium text-neutral-200 hover:bg-white/15 disabled:opacity-40"
          >
            <RefreshCw size={13} className={busyToggle ? 'animate-spin' : ''} />
            <span>{isEn ? 'Reconnect' : 'Reconectar'}</span>
          </button>
          <button
            type="button"
            disabled={saving}
            onClick={() => void handleSave()}
            data-help={t.help.rpcSave}
            className="flex h-9 items-center gap-1.5 rounded-xl border border-emerald-500/40 bg-emerald-500/15 px-3.5 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/25 disabled:opacity-50"
          >
            {saving ? <Loader2 size={13} className="animate-spin" /> : <Save size={13} />}
            <span>{isEn ? 'Save' : 'Salvar'}</span>
          </button>
        </div>
      </div>

      <div className="grid grid-cols-1 xl:grid-cols-[1fr_340px] gap-5">
        {/* Coluna Esquerda */}
        <div className="space-y-4">
          {/* Card Ligar/Desligar */}
          <section className="echo-card rounded-2xl p-5">
            <div className="flex items-center justify-between gap-4">
              <div className="flex items-center gap-3">
                <div
                  className={`flex h-10 w-10 items-center justify-center rounded-xl border ${
                    isConnected
                      ? 'border-emerald-500/35 bg-emerald-500/15'
                      : isEnabled
                        ? 'border-amber-500/35 bg-amber-500/15'
                        : 'border-red-500/25 bg-red-500/10'
                  }`}
                >
                  {isEnabled ? (
                    <Zap size={18} className={isConnected ? 'text-emerald-400' : 'text-amber-300'} />
                  ) : (
                    <PowerOff size={18} className="text-red-400" />
                  )}
                </div>
                <div>
                  <div className="flex items-center gap-2">
                    <h2 className="text-sm font-semibold text-white">
                      {isConnected
                        ? isEn
                          ? 'Presence Connected'
                          : 'Presence Ativo'
                        : isEnabled
                          ? isEn
                            ? 'Waiting for Discord Desktop'
                            : 'Aguardando Discord Desktop'
                          : isEn
                            ? 'Presence Disabled'
                            : 'Presence Desativado'}
                    </h2>
                    {rpcStatus?.ipcUser?.username && (
                      <span className="rounded-full border border-white/10 bg-white/5 px-2 py-0.5 text-[10px] font-mono-geist text-neutral-300">
                        @{rpcStatus.ipcUser.username}
                      </span>
                    )}
                  </div>
                  <p className="text-xs text-neutral-400">
                    {isConnected && rpcStatus?.startedAtMs
                      ? `${isEn ? 'Active since' : 'Conectado desde'} ${new Date(rpcStatus.startedAtMs).toLocaleTimeString()}`
                      : rpcStatus?.lastError && isEnabled
                        ? rpcStatus.lastError
                        : isEn
                          ? 'Enable to show your activity card on Discord Desktop.'
                          : 'Ative para mostrar seu card de atividade no Discord Desktop.'}
                  </p>
                </div>
              </div>

              <button
                type="button"
                onClick={() => void handleToggle()}
                disabled={busyToggle}
                data-help={t.help.rpcToggle}
                className={`relative h-6 w-11 shrink-0 rounded-full transition-colors ${
                  isEnabled ? 'bg-emerald-500' : 'bg-neutral-700'
                }`}
              >
                <span
                  className={`absolute left-0.5 top-0.5 h-5 w-5 rounded-full bg-white transition-transform ${
                    isEnabled ? 'translate-x-5' : 'translate-x-0'
                  }`}
                />
              </button>
            </div>
          </section>

          {/* Modo do Rich Presence */}
          <section className="echo-card rounded-2xl p-5 space-y-4">
            <div className="flex items-center gap-3">
              <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                <Sparkles size={16} className="texto-neon" />
              </div>
              <div>
                <h2 className="text-sm font-semibold text-white">
                  {isEn ? 'Display Mode' : 'Modo de Exibição'}
                </h2>
                <p className="text-xs text-neutral-400">
                  {isEn
                    ? 'Choose automatic live music/lyrics, static custom text, or menu pages.'
                    : 'Escolha música+letras ao vivo, texto personalizado fixo ou páginas abertas no EchoStatus.'}
                </p>
              </div>
            </div>

            <div className="grid gap-2 sm:grid-cols-3">
              {[
                {
                  id: 'music' as RpcMode,
                  icon: Music2,
                  title: isEn ? 'Music + Lyrics' : 'Música + Letras',
                  desc: isEn ? 'Live track & current verse' : 'Música tocando e verso atual',
                },
                {
                  id: 'custom' as RpcMode,
                  icon: Type,
                  title: isEn ? 'Custom (Static)' : 'Personalizado',
                  desc: isEn ? 'Fixed details & state' : 'Textos fixos estilo BrunnoClear',
                },
                {
                  id: 'pages' as RpcMode,
                  icon: Layers,
                  title: isEn ? 'Menu Pages' : 'Páginas do App',
                  desc: isEn ? 'Updates per visited tab' : 'Muda conforme a aba aberta',
                },
              ].map((m) => {
                const Icon = m.icon
                const active = form.mode === m.id
                return (
                  <button
                    key={m.id}
                    type="button"
                    onClick={() => setForm((c) => ({ ...c, mode: m.id }))}
                    className={`rounded-xl border p-3 text-left transition-all ${
                      active
                        ? 'border-emerald-500/45 bg-emerald-500/15 text-white'
                        : 'border-white/10 bg-white/[0.03] text-neutral-300 hover:bg-white/[0.07]'
                    }`}
                  >
                    <div className="flex items-center gap-2 text-xs font-semibold">
                      <Icon size={14} className={active ? 'text-emerald-300' : 'text-neutral-400'} />
                      <span>{m.title}</span>
                    </div>
                    <p className="mt-1 text-[11px] text-neutral-400">{m.desc}</p>
                  </button>
                )
              })}
            </div>

            <div className="flex flex-wrap gap-2 pt-1">
              {[
                {
                  key: 'useTrackArtwork' as const,
                  label: isEn ? 'Auto-fetch album cover' : 'Capa real do álbum',
                  active: form.useTrackArtwork ?? true,
                },
                {
                  key: 'showAvatarSmallImage' as const,
                  label: isEn ? 'Show Discord avatar icon' : 'Avatar no ícone pequeno',
                  active: form.showAvatarSmallImage,
                },
                {
                  key: 'showElapsed' as const,
                  label: isEn ? 'Show elapsed timer' : 'Mostrar tempo decorrido',
                  active: form.showElapsed,
                },
                {
                  key: 'showMusicProgress' as const,
                  label: isEn ? 'Show song time bar' : 'Barra de progresso da música',
                  active: form.showMusicProgress,
                },
              ].map((opt) => (
                <button
                  key={opt.key}
                  type="button"
                  onClick={() => setForm((c) => ({ ...c, [opt.key]: !(opt.key === 'useTrackArtwork' ? (c.useTrackArtwork ?? true) : c[opt.key]) }))}
                  className={`rounded-lg border px-3 py-1.5 text-[11px] font-medium transition-colors ${
                    opt.active
                      ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                      : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
                  }`}
                >
                  {opt.label}
                </button>
              ))}
            </div>
          </section>

          {/* Aplicação Discord */}
          <section className="echo-card rounded-2xl p-5 space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-3">
                <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                  <Gamepad2 size={16} className="texto-neon" />
                </div>
                <div>
                  <h2 className="text-sm font-semibold text-white">
                    {isEn ? 'Discord Application' : 'Aplicação Discord'}
                  </h2>
                  <p className="text-xs text-neutral-400">
                    {isEn ? 'Manage custom App IDs in' : 'Crie ou edite sua App no'}{' '}
                    <button
                      type="button"
                      onClick={() =>
                        void window.electronAPI?.app?.openExternal?.('https://discord.com/developers/applications')
                      }
                      className="inline-flex items-center gap-1 text-emerald-400 hover:underline"
                    >
                      <span>Developer Portal</span>
                      <ExternalLink size={10} />
                    </button>
                  </p>
                </div>
              </div>
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">Application ID</label>
                <div className="flex gap-2">
                  <input
                    type="text"
                    value={form.applicationId}
                    onChange={(e) => setForm((c) => ({ ...c, applicationId: e.target.value }))}
                    placeholder={DEFAULT_APP_ID}
                    className="h-9 flex-1 rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-xs text-white outline-none focus:border-emerald-500/50"
                  />
                  <button
                    type="button"
                    onClick={() => void handleLookupApp()}
                    disabled={lookingUp}
                    data-help={t.help.rpcLookupApp}
                    className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/15 bg-white/10 text-white hover:bg-white/20"
                  >
                    {lookingUp ? <Loader2 size={14} className="animate-spin" /> : <Search size={14} />}
                  </button>
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">
                  {isEn ? 'Display Name (Fallback)' : 'Nome de Exibição'}
                </label>
                <input
                  type="text"
                  value={form.nome}
                  onChange={(e) => setForm((c) => ({ ...c, nome: e.target.value }))}
                  placeholder="EchoStatus"
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-emerald-500/50"
                />
              </div>
            </div>

            {appInfo?.icon && (
              <div className="flex items-center gap-3 rounded-xl border border-white/10 bg-white/[0.03] p-2.5">
                <img src={appInfo.icon} alt={appInfo.name} className="h-9 w-9 rounded-lg object-cover" />
                <div className="min-w-0">
                  <p className="truncate text-xs font-medium text-white">{appInfo.name}</p>
                  <p className="truncate font-mono-geist text-[10px] text-neutral-400">{form.applicationId}</p>
                </div>
              </div>
            )}
          </section>

          {/* Conteúdo */}
          <section className="echo-card rounded-2xl p-5 space-y-3">
            <div className="flex items-center gap-3">
              <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                <Type size={16} className="texto-neon" />
              </div>
              <div>
                <h2 className="text-sm font-semibold text-white">{isEn ? 'Text Content' : 'Conteúdo'}</h2>
                <p className="text-xs text-neutral-400">
                  {isEn
                    ? 'Shown directly in Custom mode or as fallback when music is paused.'
                    : 'Exibido no modo Personalizado ou quando nenhuma música estiver tocando.'}
                </p>
              </div>
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">
                  {isEn ? 'Details (Line 1)' : 'Detalhes (linha 1)'}
                </label>
                <input
                  type="text"
                  value={form.detalhes}
                  onChange={(e) => setForm((c) => ({ ...c, detalhes: e.target.value }))}
                  placeholder=">.<"
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-emerald-500/50"
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">
                  {isEn ? 'State (Line 2)' : 'Estado (linha 2)'}
                </label>
                <input
                  type="text"
                  value={form.estado}
                  onChange={(e) => setForm((c) => ({ ...c, estado: e.target.value }))}
                  placeholder="/v{{versao}}"
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-emerald-500/50"
                />
              </div>
            </div>

            <div className="flex flex-wrap items-center gap-1.5 rounded-xl border border-white/10 bg-black/40 p-2.5 text-[11px] text-neutral-400">
              <Info size={13} className="text-emerald-400 shrink-0" />
              <span className="mr-1">{isEn ? 'Variables:' : 'Variáveis:'}</span>
              {placeholders.map((ph) => (
                <button
                  key={ph}
                  type="button"
                  onClick={() => setForm((c) => ({ ...c, estado: `${c.estado ? c.estado + ' ' : ''}${ph}` }))}
                  className="rounded border border-white/10 bg-white/5 px-1.5 py-0.5 font-mono-geist text-[10px] text-neutral-200 hover:bg-white/15"
                >
                  {ph}
                </button>
              ))}
            </div>
          </section>

          {/* Imagens */}
          <section className="echo-card rounded-2xl p-5 space-y-3">
            <div className="flex items-center gap-3">
              <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                <ImageIcon size={16} className="texto-neon" />
              </div>
              <div>
                <h2 className="text-sm font-semibold text-white">{isEn ? 'Images' : 'Imagens'}</h2>
                <p className="text-xs text-neutral-400">
                  {isEn
                    ? 'Paste ANY image website link (Pinterest, Google Images, Imgur, X, Tenor, etc.), direct URL, or upload from your PC.'
                    : 'Cole link de qualquer site de imagem (Pinterest, Google Imagens, Imgur, X, Tenor, blogs, etc.), URL direta ou escolha uma imagem do PC.'}
                </p>
              </div>
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">
                  {isEn ? 'Large Image URL or PC File' : 'Imagem Grande (URL ou do PC)'}
                </label>
                <div className="flex items-center gap-1.5">
                  <input
                    type="text"
                    value={form.imagemUrl}
                    onChange={(e) => setForm((c) => ({ ...c, imagemUrl: e.target.value }))}
                    placeholder={DEFAULT_IMAGE}
                    className="h-9 min-w-0 flex-1 rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-[11px] text-white outline-none focus:border-emerald-500/50"
                  />
                  <button
                    type="button"
                    disabled={uploadingTarget !== null}
                    onClick={() => void handlePickLocalImage('large')}
                    className="flex h-9 shrink-0 items-center gap-1.5 rounded-xl border border-emerald-500/35 bg-emerald-500/15 px-3 text-[11px] font-semibold text-emerald-200 transition hover:bg-emerald-500/25 disabled:opacity-50"
                    title={isEn ? 'Pick image from PC' : 'Escolher imagem do PC'}
                  >
                    {uploadingTarget === 'large' ? (
                      <Loader2 size={13} className="animate-spin" />
                    ) : (
                      <Upload size={13} />
                    )}
                    <span>{uploadingTarget === 'large' ? (isEn ? 'Sending' : 'Enviando') : isEn ? 'From PC' : 'Do PC'}</span>
                  </button>
                </div>
                {largeMetaState.resolving && (
                  <p className="font-mono-geist text-[10px] text-neutral-400">
                    {isEn ? 'Resolving image from link...' : 'Buscando imagem no link...'}
                  </p>
                )}
                {!largeMetaState.resolving && resolvedLargePreview && (
                  <p className="truncate font-mono-geist text-[10px] text-emerald-300">
                    ✓ {isEn ? 'Extracted automatically:' : 'Imagem extraída automaticamente:'} {resolvedLargePreview}
                  </p>
                )}
                {!largeMetaState.resolving && !largeMetaState.isDirect && largeMetaState.reason && (
                  <p className="font-mono-geist text-[10px] text-amber-300">
                    ! {largeMetaState.reason}
                  </p>
                )}
              </div>
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">
                  {isEn ? 'Large Image Tooltip' : 'Texto ao passar mouse'}
                </label>
                <input
                  type="text"
                  value={form.imagemTexto}
                  onChange={(e) => setForm((c) => ({ ...c, imagemTexto: e.target.value }))}
                  placeholder="EchoStatus"
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-emerald-500/50"
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">
                  {isEn ? 'Small Image URL or PC File (optional)' : 'Imagem Pequena (URL, do PC ou vazio)'}
                </label>
                <div className="flex items-center gap-1.5">
                  <input
                    type="text"
                    value={form.smallImagemUrl}
                    onChange={(e) => setForm((c) => ({ ...c, smallImagemUrl: e.target.value }))}
                    placeholder={isEn ? 'Blank = your Discord avatar' : 'Vazio = avatar do Discord'}
                    className="h-9 min-w-0 flex-1 rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-[11px] text-white outline-none focus:border-emerald-500/50"
                  />
                  <button
                    type="button"
                    disabled={uploadingTarget !== null}
                    onClick={() => void handlePickLocalImage('small')}
                    className="flex h-9 shrink-0 items-center gap-1.5 rounded-xl border border-emerald-500/35 bg-emerald-500/15 px-3 text-[11px] font-semibold text-emerald-200 transition hover:bg-emerald-500/25 disabled:opacity-50"
                    title={isEn ? 'Pick small image from PC' : 'Escolher imagem pequena do PC'}
                  >
                    {uploadingTarget === 'small' ? (
                      <Loader2 size={13} className="animate-spin" />
                    ) : (
                      <Upload size={13} />
                    )}
                    <span>{uploadingTarget === 'small' ? (isEn ? 'Sending' : 'Enviando') : isEn ? 'From PC' : 'Do PC'}</span>
                  </button>
                </div>
                {smallMetaState.resolving && (
                  <p className="font-mono-geist text-[10px] text-neutral-400">
                    {isEn ? 'Resolving image from link...' : 'Buscando imagem no link...'}
                  </p>
                )}
                {!smallMetaState.resolving && resolvedSmallPreview && (
                  <p className="truncate font-mono-geist text-[10px] text-emerald-300">
                    ✓ {isEn ? 'Extracted automatically:' : 'Imagem extraída automaticamente:'} {resolvedSmallPreview}
                  </p>
                )}
                {!smallMetaState.resolving && !smallMetaState.isDirect && smallMetaState.reason && (
                  <p className="font-mono-geist text-[10px] text-amber-300">
                    ! {smallMetaState.reason}
                  </p>
                )}
              </div>
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">
                  {isEn ? 'Small Image Tooltip' : 'Texto da imagem pequena'}
                </label>
                <input
                  type="text"
                  value={form.smallImagemTexto}
                  onChange={(e) => setForm((c) => ({ ...c, smallImagemTexto: e.target.value }))}
                  placeholder={rpcStatus?.ipcUser?.username || 'EchoUser'}
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-emerald-500/50"
                />
              </div>
            </div>
          </section>

          {/* Botões */}
          <section className="echo-card rounded-2xl p-5 space-y-3">
            <div className="flex items-center justify-between gap-2">
              <div className="flex items-center gap-3">
                <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                  <Link2 size={16} className="texto-neon" />
                </div>
                <div>
                  <h2 className="text-sm font-semibold text-white">{isEn ? 'Buttons' : 'Botões'}</h2>
                  <p className="text-xs text-neutral-400">
                    {isEn ? 'Up to 2 clickable buttons on Discord profile' : 'Até 2 botões clicáveis no perfil'}
                  </p>
                </div>
              </div>
              {form.botoes.length < 2 && (
                <button
                  type="button"
                  onClick={addButton}
                  className="flex h-8 items-center gap-1 rounded-lg border border-white/15 bg-white/10 px-2.5 text-xs font-medium text-white hover:bg-white/20"
                >
                  <Plus size={13} />
                  <span>{isEn ? 'Add' : 'Adicionar'}</span>
                </button>
              )}
            </div>

            {form.botoes.length === 0 ? (
              <div className="flex flex-col items-center justify-center rounded-xl border border-dashed border-white/10 py-6 text-xs text-neutral-500">
                <Link2 size={18} className="mb-1.5 opacity-40" />
                <span>{isEn ? 'No buttons configured' : 'Nenhum botão configurado'}</span>
              </div>
            ) : (
              <div className="space-y-2.5">
                {form.botoes.map((btn, idx) => (
                  <div
                    key={idx}
                    className="flex items-start gap-2 rounded-xl border border-white/10 bg-black/40 p-3"
                  >
                    <div className="flex-1 grid gap-2 sm:grid-cols-2">
                      <input
                        type="text"
                        value={btn.label}
                        onChange={(e) => updateButton(idx, 'label', e.target.value)}
                        placeholder={isEn ? 'Button text' : 'Texto do botão'}
                        className="h-8 rounded-lg border border-white/10 bg-black/70 px-2.5 text-xs text-white outline-none focus:border-emerald-500/50"
                      />
                      <input
                        type="text"
                        value={btn.url}
                        onChange={(e) => updateButton(idx, 'url', e.target.value)}
                        placeholder="https://github.com/..."
                        className="h-8 rounded-lg border border-white/10 bg-black/70 px-2.5 font-mono-geist text-xs text-white outline-none focus:border-emerald-500/50"
                      />
                    </div>
                    <button
                      type="button"
                      onClick={() => removeButton(idx)}
                      className="flex h-8 w-8 items-center justify-center rounded-lg border border-red-500/25 bg-red-500/10 text-red-300 hover:bg-red-500/20"
                    >
                      <Trash2 size={13} />
                    </button>
                  </div>
                ))}
              </div>
            )}
          </section>
        </div>

        {/* Coluna Direita: Preview ao Vivo estilo Discord */}
        <div className="xl:sticky xl:top-5 h-fit">
          <div className="echo-card overflow-hidden rounded-2xl">
            <div className="flex items-center gap-2 border-b border-white/10 px-4 py-3">
              <Eye size={14} className="texto-neon" />
              <h3 className="text-xs font-semibold text-white">
                {isEn ? 'Live Discord Preview' : 'Preview ao Vivo'}
              </h3>
            </div>

            <div className="p-4">
              <div className="rounded-xl bg-[#111214] p-3.5 border border-white/5">
                <p className="mb-2.5 text-[10px] font-bold uppercase tracking-wider text-[#b5bac1]">
                  {isEn ? 'Playing' : 'Jogando'}
                </p>

                <div className="flex gap-3">
                  <div className="relative shrink-0">
                    <div className="h-[64px] w-[64px] overflow-hidden rounded-xl bg-[#2b2d31]">
                      <img
                        src={previewLarge}
                        alt=""
                        className="h-full w-full object-cover"
                        onError={(e) => {
                          ;(e.target as HTMLImageElement).src = DEFAULT_IMAGE
                        }}
                      />
                    </div>
                    {previewSmall ? (
                      <div className="absolute -bottom-1.5 -right-1.5 h-6 w-6 overflow-hidden rounded-full border-2 border-[#111214] bg-[#2b2d31]">
                        <img src={previewSmall} alt="" className="h-full w-full object-cover" />
                      </div>
                    ) : playingMusic ? (
                      <div className="absolute -bottom-1.5 -right-1.5 flex h-6 w-6 items-center justify-center rounded-full border-2 border-[#111214] bg-emerald-500 text-black">
                        <Disc3 size={12} className="animate-spin" style={{ animationDuration: '3s' }} />
                      </div>
                    ) : null}
                  </div>

                  <div className="min-w-0 flex-1 pt-0.5">
                    <p className="truncate text-sm font-semibold text-white leading-tight">{previewTitle}</p>
                    {previewLine1 && (
                      <p className="mt-0.5 truncate text-xs text-[#dbdee1]">{previewLine1}</p>
                    )}
                    {previewLine2 && (
                      <p className="mt-0.5 truncate text-xs text-[#dbdee1]">{previewLine2}</p>
                    )}
                    {elapsedLabel && (
                      <p className="mt-0.5 font-mono-geist text-[11px] text-[#a3a6aa]">{elapsedLabel}</p>
                    )}
                  </div>
                </div>

                {form.botoes.filter((b) => b.label.trim()).length > 0 && (
                  <div className="mt-3 space-y-1.5">
                    {form.botoes
                      .filter((b) => b.label.trim())
                      .slice(0, 2)
                      .map((b, i) => (
                        <div
                          key={i}
                          className="flex h-[30px] items-center justify-center rounded-md bg-[#4e5058]/60 text-xs font-medium text-white"
                        >
                          {b.label}
                        </div>
                      ))}
                  </div>
                )}
              </div>
            </div>

            <div className="flex items-center gap-2 border-t border-white/10 px-4 py-2.5 text-xs text-neutral-400">
              <span
                className={`h-2 w-2 rounded-full ${
                  isConnected ? 'bg-emerald-500 animate-pulse' : isEnabled ? 'bg-amber-400' : 'bg-neutral-600'
                }`}
              />
              <span>
                {isConnected
                  ? isEn
                    ? 'Connected to Discord'
                    : 'Conectado ao Discord'
                  : isEnabled
                    ? isEn
                      ? 'Waiting Discord IPC'
                      : 'Aguardando Discord IPC'
                    : isEn
                      ? 'Disconnected'
                      : 'Desconectado'}
              </span>
            </div>
          </div>
        </div>
      </div>

      {/* Auto-Deteccao de Jogos (Modo Jogo Anti-Lag + Rich Presence Automatico) */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <div className="flex items-center gap-2">
              <Gamepad2 size={17} className="texto-neon" />
              <h2 className="text-sm font-bold text-white">
                {isEn ? 'Windows Game Auto-Detection' : 'Auto-Detecção de Jogos no Windows'}
              </h2>
              <span
                className={`rounded-full border px-2.5 py-0.5 text-[10px] font-bold ${
                  state?.activeGame?.detected
                    ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-300'
                    : 'border-white/10 bg-black/50 text-neutral-400'
                }`}
              >
                {state?.activeGame?.detected
                  ? `${isEn ? 'Playing:' : 'Detectado:'} ${state.activeGame.displayName}`
                  : isEn
                    ? 'No game running'
                    : 'Nenhum jogo aberto agora'}
              </span>
            </div>
            <p className="mt-1 text-xs text-neutral-400">
              {isEn
                ? 'Automatically switches to Anti-Lag Game Mode and updates Rich Presence when a game executable opens.'
                : 'Ativa o Modo Jogo (Anti-Lag) e alterna seu Rich Presence automaticamente ao abrir qualquer jogo da lista.'}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              disabled={savingGames}
              onClick={() => void updateGameFlags({ autoGameMode: !(gamesCfg?.autoGameMode ?? true) })}
              className={`rounded-xl border px-3 py-1.5 text-xs font-semibold ${
                gamesCfg?.autoGameMode ?? true
                  ? 'border-amber-400/55 bg-amber-500/20 text-amber-200'
                  : 'border-white/10 bg-white/5 text-neutral-400'
              }`}
            >
              {isEn ? 'Auto Anti-Lag Game Mode' : 'Auto Modo Jogo (Anti-Lag)'}:{' '}
              {(gamesCfg?.autoGameMode ?? true) ? 'ON' : 'OFF'}
            </button>
            <button
              type="button"
              disabled={savingGames}
              onClick={() => void updateGameFlags({ autoRpcSwitch: !(gamesCfg?.autoRpcSwitch ?? false) })}
              className={`rounded-xl border px-3 py-1.5 text-xs font-semibold ${
                gamesCfg?.autoRpcSwitch
                  ? 'border-emerald-500/50 bg-emerald-500/20 text-emerald-200'
                  : 'border-white/10 bg-white/5 text-neutral-400'
              }`}
            >
              {isEn ? 'Auto Game RPC' : 'Auto Perfil RPC do Jogo'}:{' '}
              {gamesCfg?.autoRpcSwitch ? 'ON' : 'OFF'}
            </button>
            <button
              type="button"
              onClick={() => void window.electronAPI.musicOverlay.toggle()}
              className={`rounded-xl border px-3 py-1.5 text-xs font-semibold ${
                musicOvOpen
                  ? 'border-emerald-500/50 bg-emerald-500/20 text-emerald-200'
                  : 'border-white/10 bg-white/5 text-neutral-300 hover:bg-white/10'
              }`}
              title={isEn ? 'Open In-Game Music HUD + Floating Lyrics (Alt+Shift+K)' : 'Abrir Music Player In-Game sobre CS2 e jogos (Alt+Shift+K)'}
            >
              {isEn ? 'In-Game Music Player' : 'Music Player In-Game'}: {musicOvOpen ? 'ON' : 'OFF'}
            </button>
          </div>
        </div>

        <div className="grid grid-cols-1 gap-2 sm:grid-cols-[1fr_1fr_1fr_auto] border-t border-white/10 pt-3">
          <input
            type="text"
            value={newGameProc}
            onChange={(e) => setNewGameProc(e.target.value)}
            placeholder={isEn ? 'Process (e.g. minecraft.exe)' : 'Executável (ex: gta5.exe)'}
            className="rounded-xl border border-white/10 bg-black/70 px-3 py-2 font-mono-geist text-xs text-white placeholder-neutral-500 focus:border-emerald-400/50 focus:outline-none"
          />
          <input
            type="text"
            value={newGameTitle}
            onChange={(e) => setNewGameTitle(e.target.value)}
            placeholder={isEn ? 'Game title' : 'Nome do jogo'}
            className="rounded-xl border border-white/10 bg-black/70 px-3 py-2 text-xs text-white placeholder-neutral-500 focus:border-emerald-400/50 focus:outline-none"
          />
          <input
            type="text"
            value={newGameDetails}
            onChange={(e) => setNewGameDetails(e.target.value)}
            placeholder={isEn ? 'RPC text (optional)' : 'Texto no Discord (opcional)'}
            className="rounded-xl border border-white/10 bg-black/70 px-3 py-2 text-xs text-white placeholder-neutral-500 focus:border-emerald-400/50 focus:outline-none"
          />
          <button
            type="button"
            disabled={savingGames || !newGameProc.trim()}
            onClick={() => void addCustomGameRule()}
            className="flex items-center justify-center gap-1.5 rounded-xl border border-emerald-500/45 bg-emerald-500/20 px-4 py-2 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/30 disabled:opacity-45"
          >
            <Plus size={13} />
            <span>{isEn ? 'Add Game' : 'Adicionar'}</span>
          </button>
        </div>

        {(gamesCfg?.customRules?.length || 0) > 0 && (
          <div className="flex flex-wrap gap-2">
            {gamesCfg!.customRules.map((r) => (
              <span
                key={r.processName}
                className="inline-flex items-center gap-2 rounded-xl border border-white/10 bg-black/60 px-3 py-1 text-xs text-neutral-200"
              >
                <span className="font-semibold text-white">{r.displayName}</span>
                <span className="font-mono-geist text-[10px] text-neutral-400">{r.processName}.exe</span>
                <button
                  type="button"
                  onClick={() => void removeCustomGameRule(r.processName)}
                  className="text-red-300 hover:text-red-200"
                >
                  <Trash2 size={11} />
                </button>
              </span>
            ))}
          </div>
        )}
      </section>
    </div>
  )
}
