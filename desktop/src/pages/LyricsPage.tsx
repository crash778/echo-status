import { useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import {
  Brain,
  Check,
  Clock,
  Copy,
  Download,
  ExternalLink,
  FileText,
  Gamepad2,
  Globe,
  Headphones,
  Languages,
  Lock,
  Monitor,
  Music2,
  Pause,
  Play,
  RefreshCw,
  Search,
  SlidersHorizontal,
  Sparkles,
  Square,
  Trash2,
  Unlock,
} from 'lucide-react'
import { api } from '@/lib/api'
import { localizeBackendText } from '@/lib/i18n'
import {
  DEFAULT_MUSIC_OVERLAY_CONFIG,
  type LyricsFontMode,
  type MusicOverlayConfig,
  type WorldLyricsMode,
} from '@/lib/musicOverlay'
import { useEcho } from '@/context/EchoContext'
import type { LyricSearchCandidate } from '@/types/echo'

function fmtStamp(ms: number): string {
  const safe = Math.max(0, ms)
  const mins = Math.floor(safe / 60000)
  const secs = Math.floor((safe % 60000) / 1000)
  const tenths = Math.floor((safe % 1000) / 100)
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}.${tenths}`
}

function fmtLrcStamp(ms: number): string {
  const safe = Math.max(0, ms)
  const mins = Math.floor(safe / 60000)
  const secs = Math.floor((safe % 60000) / 1000)
  const centis = Math.floor((safe % 1000) / 10)
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}.${String(centis).padStart(2, '0')}`
}

function fmtDurationMs(ms: number): string {
  if (!ms || ms <= 0) return ''
  const totalSec = Math.round(ms / 1000)
  const mins = Math.floor(totalSec / 60)
  const secs = totalSec % 60
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`
}

export function LyricsPage() {
  const { state, lang, t, refreshState, notify } = useEcho()
  const [searchParams, setSearchParams] = useSearchParams()
  const [offsetDraft, setOffsetDraft] = useState(state?.config.LyricOffsetMs ?? 0)
  const [saving, setSaving] = useState(false)

  const initialTab = searchParams.get('tab') === 'custom' ? 'custom' : 'search'
  const [finderTab, setFinderTab] = useState<'search' | 'custom'>(initialTab)
  const [searchTitle, setSearchTitle] = useState(state?.trackName ?? '')
  const [searchArtist, setSearchArtist] = useState(state?.artistName ?? '')
  const [syncedTrackKey, setSyncedTrackKey] = useState(state?.currentTrackId ?? '')
  const [searching, setSearching] = useState(false)
  const [searchedOnce, setSearchedOnce] = useState(false)
  const [candidates, setCandidates] = useState<LyricSearchCandidate[]>([])
  const [applyingId, setApplyingId] = useState<string | null>(null)
  const [removingCustom, setRemovingCustom] = useState(false)
  const [customText, setCustomText] = useState('')
  const [savingCustom, setSavingCustom] = useState(false)

  // Tap-Sync ao vivo & pausas instrumentais para letras coladas manualmente
  const [tapActive, setTapActive] = useState(false)
  const [tapSourceLines, setTapSourceLines] = useState<string[]>([])
  const [tapIndex, setTapIndex] = useState(0)
  const [liveTapMs, setLiveTapMs] = useState(0)
  const tapSessionRef = useRef<{ sourceLines: string[]; stamped: string[]; index: number }>({
    sourceLines: [],
    stamped: [],
    index: 0,
  })
  const progressAnchorRef = useRef({ baseMs: 0, at: Date.now(), playing: false })

  useEffect(() => {
    const baseMs = Math.max(0, state?.progressMs ?? 0)
    const playing = Boolean(state?.isPlaying)
    progressAnchorRef.current = { baseMs, at: Date.now(), playing }
    setLiveTapMs(baseMs)
  }, [state?.progressMs, state?.isPlaying])

  useEffect(() => {
    if (!tapActive) return
    const tick = () => {
      const a = progressAnchorRef.current
      const elapsed = a.playing ? Math.max(0, Date.now() - a.at) : 0
      setLiveTapMs(Math.max(0, a.baseMs + elapsed))
    }
    tick()
    const timer = window.setInterval(tick, 120)
    return () => window.clearInterval(timer)
  }, [tapActive])

  const getCurrentTapMs = () => {
    const a = progressAnchorRef.current
    const elapsed = a.playing ? Math.max(0, Date.now() - a.at) : 0
    return Math.max(0, Math.round(a.baseMs + elapsed))
  }

  const formatLrcTimestamp = (ms: number) => {
    const clamped = Math.max(0, Math.round(ms))
    const totalCs = Math.floor(clamped / 10)
    const cs = totalCs % 100
    const totalSec = Math.floor(totalCs / 100)
    const sec = totalSec % 60
    const min = Math.floor(totalSec / 60)
    return `${String(min).padStart(2, '0')}:${String(sec).padStart(2, '0')}.${String(cs).padStart(2, '0')}`
  }

  const openExternalUrl = (url: string) => {
    if (window.electronAPI?.app?.openExternal) {
      void window.electronAPI.app.openExternal(url)
    } else {
      window.open(url, '_blank', 'noopener,noreferrer')
    }
  }

  const openLetrasSearch = (titleArg?: string, artistArg?: string) => {
    const q = [titleArg ?? searchTitle, artistArg ?? searchArtist].map((s) => s.trim()).filter(Boolean).join(' ')
    const targetUrl = q
      ? `https://www.letras.mus.br/?q=${encodeURIComponent(q)}`
      : 'https://www.letras.mus.br/'
    openExternalUrl(targetUrl)
  }

  const applyIntroDirective = (seconds: number) => {
    const cleaned = customText
      .split(/\r?\n/)
      .filter((line) => !/^\[\s*intro\s*:\s*\d+\s*(?:s|sec)?\s*\]$/i.test(line.trim()))
      .join('\n')
      .trim()
    setCustomText(seconds > 0 ? `[intro:${seconds}]\n${cleaned}`.trim() : cleaned)
    notify(
      seconds > 0
        ? lang === 'en'
          ? `Intro delay set to ${seconds}s ([intro:${seconds}]).`
          : `Intro configurada para ${seconds}s ([intro:${seconds}]).`
        : lang === 'en'
          ? 'Intro delay directive removed.'
          : 'Atraso de intro removido.',
      'ok',
    )
  }

  const hasStaticDirective = /^\[\s*(?:sem-?tempo|static|instrumental-only|so-?musica)\s*\]/im.test(customText)

  const toggleStaticOnlyMode = () => {
    const linesArr = customText.split(/\r?\n/)
    const staticRegex = /^\[\s*(?:sem-?tempo|static|instrumental-only|so-?musica)\s*\]$/i
    if (linesArr.some((l) => staticRegex.test(l.trim()))) {
      setCustomText(linesArr.filter((l) => !staticRegex.test(l.trim())).join('\n').trim())
      notify(
        lang === 'en'
          ? 'Static-only mode removed; lines will alternate again.'
          : 'Modo fixo removido; os versos voltarao a alternar.',
        'ok',
      )
    } else {
      const body = customText.trim()
      setCustomText(body ? `[sem-tempo]\n${body}` : '[sem-tempo]')
      notify(
        lang === 'en'
          ? 'Added [sem-tempo]: status stays fixed on ♪ Track — Artist without cycling guessed lines.'
          : 'Adicionado [sem-tempo]: o status fica fixo em ♪ Musica — Artista sem ficar trocando versos no fundo.',
        'ok',
      )
    }
  }

  const startTapSync = () => {
    const cleaned = customText
      .split(/\r?\n/)
      .map((l) =>
        l
          .replace(/^(?:\[\d{1,2}:\d{2}(?:[.:]\d{1,3})?\]\s*)+/, '')
          .trim(),
      )
      .filter(
        (l) =>
          l.length > 0 &&
          !/^\[\s*intro\s*:\s*\d+\s*(?:s|sec)?\s*\]$/i.test(l) &&
          !/^\[\s*(?:sem-?tempo|static|instrumental-only|so-?musica)\s*\]$/i.test(l),
      )

    if (cleaned.length === 0) {
      notify(
        lang === 'en'
          ? 'Paste at least 1 lyric line before starting live Tap-Sync.'
          : 'Cole pelo menos 1 verso da musica antes de iniciar o Tap-Sync ao vivo.',
        'error',
      )
      return
    }
    tapSessionRef.current = { sourceLines: cleaned, stamped: [], index: 0 }
    setTapSourceLines(cleaned)
    setTapIndex(0)
    setTapActive(true)
  }

  const stampNextTapVerse = () => {
    const sess = tapSessionRef.current
    if (!tapActive || sess.index >= sess.sourceLines.length) return
    const ts = formatLrcTimestamp(getCurrentTapMs())
    const line = sess.sourceLines[sess.index]
    const nextStamped = [...sess.stamped, `[${ts}] ${line}`]
    const nextIdx = sess.index + 1
    sess.stamped = nextStamped
    sess.index = nextIdx
    const remaining = sess.sourceLines.slice(nextIdx)
    setTapIndex(nextIdx)
    setCustomText([...nextStamped, ...remaining].join('\n'))
    if (nextIdx >= sess.sourceLines.length) {
      setTapActive(false)
      notify(
        lang === 'en'
          ? 'All lines timestamped! Click Save Lyrics to apply.'
          : 'Todos os versos foram marcados! Clique em Salvar Letra para aplicar.',
        'ok',
      )
    }
  }

  const insertInstrumentalBreak = () => {
    if (tapActive) {
      const sess = tapSessionRef.current
      const ts = formatLrcTimestamp(getCurrentTapMs())
      const nextStamped = [...sess.stamped, `[${ts}] [instrumental]`]
      sess.stamped = nextStamped
      const remaining = sess.sourceLines.slice(sess.index)
      setCustomText([...nextStamped, ...remaining].join('\n'))
      notify(
        lang === 'en'
          ? `Inserted instrumental pause at [${ts}].`
          : `Pausa instrumental marcada em [${ts}].`,
        'ok',
      )
      return
    }

    const hasTimestamps = /\[\d{1,2}:\d{2}(?:[.:]\d{1,3})?\]/.test(customText)
    const tag = hasTimestamps ? `[${formatLrcTimestamp(getCurrentTapMs())}] [instrumental]` : '[instrumental]'
    setCustomText((prev) => (prev.trim() ? `${prev.trimEnd()}\n${tag}` : tag))
  }
  const [musicOverlayOpen, setMusicOverlayOpen] = useState(false)
  const [musicCfg, setMusicCfg] = useState<MusicOverlayConfig>(DEFAULT_MUSIC_OVERLAY_CONFIG)

  useEffect(() => {
    void window.electronAPI?.musicOverlay?.getStatus().then((st) => {
      if (st) {
        setMusicOverlayOpen(Boolean(st.open))
        if (st.config) setMusicCfg(st.config)
      }
    })
    const off = window.electronAPI?.musicOverlay?.onStatus((st) => {
      if (typeof st?.open === 'boolean') setMusicOverlayOpen(st.open)
      if (st?.config) setMusicCfg(st.config as MusicOverlayConfig)
    })
    return () => off?.()
  }, [])

  const patchMusicOverlay = (patch: Partial<MusicOverlayConfig>) => {
    setMusicCfg((prev) => ({ ...prev, ...patch }))
    void window.electronAPI?.musicOverlay?.updateConfig(patch)
  }

  useEffect(() => {
    if (state?.config) {
      setOffsetDraft(state.config.LyricOffsetMs)
    }
  }, [state?.config?.LyricOffsetMs])

  useEffect(() => {
    const requestedTab = searchParams.get('tab')
    if (requestedTab === 'custom' || requestedTab === 'search') {
      setFinderTab(requestedTab)
    }
  }, [searchParams])

  useEffect(() => {
    const key = state?.currentTrackId || `${state?.trackName ?? ''}::${state?.artistName ?? ''}`
    if (key && key !== syncedTrackKey) {
      setSyncedTrackKey(key)
      setSearchTitle(state?.trackName ?? '')
      setSearchArtist(state?.artistName ?? '')
      setCandidates([])
      setSearchedOnce(false)
    }
  }, [state?.currentTrackId, state?.trackName, state?.artistName, syncedTrackKey])

  const commitOffset = async (val: number) => {
    const clamped = Math.max(-10000, Math.min(10000, val))
    setOffsetDraft(clamped)
    setSaving(true)
    try {
      const res = await api.updateConfig({ LyricOffsetMs: clamped })
      if (res.ok) {
        notify(t.toasts.offsetSaved(clamped), 'ok')
        await refreshState()
      }
    } finally {
      setSaving(false)
    }
  }

  const toggleTranslator = async () => {
    if (!state) return
    const next = !state.config.AutoTranslateLyrics
    const res = await api.updateConfig({ AutoTranslateLyrics: next })
    if (res.ok) {
      notify(next ? t.toasts.transOn : t.toasts.transOff, 'ok')
      await refreshState()
    }
  }

  const toggleChineseTranslator = async () => {
    if (!state) return
    const current = state.config.AutoTranslateChineseOnly !== false
    const next = !current
    const res = await api.updateConfig({ AutoTranslateChineseOnly: next })
    if (res.ok) {
      notify(
        next
          ? lang === 'en'
            ? 'Auto-translate enabled for Chinese lyrics (PT).'
            : 'Tradutor automático SÓ para músicas em Chinês ATIVADO.'
          : lang === 'en'
            ? 'Chinese-only auto-translate turned OFF.'
            : 'Tradutor automático só Chinês DESATIVADO.',
        'ok',
      )
      await refreshState()
    }
  }

  const lines = state?.lyrics ?? []
  const activeIdx = state?.currentLyricIndex ?? -1
  const localizedNote = localizeBackendText(state?.lyricSourceNote, lang)
  const canBindTrack = Boolean(state?.currentTrackId || state?.trackName)
  const ai = state?.aiStatus
  const [aiBusy, setAiBusy] = useState(false)
  const [showAiOpts, setShowAiOpts] = useState(false)
  const [cloudKeyDraft, setCloudKeyDraft] = useState('')

  const fmtShortSec = (ms?: number) => {
    const totalSec = Math.max(0, Math.floor((ms ?? 0) / 1000))
    const m = Math.floor(totalSec / 60)
    const s = totalSec % 60
    return `${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
  }

  const handleInstallWhisper = async (modelSize?: string) => {
    setAiBusy(true)
    try {
      const res = await api.installAiWhisper(modelSize)
      if (res.ok) {
        notify(
          lang === 'en'
            ? 'Downloading local Whisper AI engine in the background...'
            : 'Baixando motor Whisper IA local em segundo plano...',
          'ok',
        )
        await refreshState()
      }
    } finally {
      setAiBusy(false)
    }
  }

  const handleStartAiListen = async () => {
    if (!canBindTrack) {
      notify(lang === 'en' ? 'Play a track first.' : 'Dê play em uma música primeiro.', 'error')
      return
    }
    setAiBusy(true)
    try {
      const res = await api.startAiListen({
        trackId: state?.currentTrackId || undefined,
        trackName: state?.trackName || undefined,
        artistName: state?.artistName || undefined,
        durationMs: state?.durationMs || undefined,
      })
      if (res.ok) {
        notify(
          lang === 'en'
            ? 'AI started deep research & full-track audio listening!'
            : 'IA iniciou Pesquisa Profunda + escuta completa da música!',
          'ok',
        )
        await refreshState()
      }
    } finally {
      setAiBusy(false)
    }
  }

  const handleAnalyzeAiNow = async () => {
    setAiBusy(true)
    try {
      await api.analyzeAiNow()
      notify(
        lang === 'en'
          ? 'Analyzing captured song audio now...'
          : 'Analisando o áudio gravado até aqui agora...',
        'ok',
      )
      await refreshState()
    } finally {
      setAiBusy(false)
    }
  }

  const handleStopAiListen = async () => {
    setAiBusy(true)
    try {
      await api.stopAiListen()
      await refreshState()
    } finally {
      setAiBusy(false)
    }
  }

  const updateAiPrefs = async (patch: {
    autoListenMissingLyrics?: boolean
    modelSize?: string
    languageHint?: string
    engineMode?: string
    cloudProvider?: string
    cloudApiKey?: string
    clearCloudKey?: boolean
  }) => {
    setAiBusy(true)
    try {
      const res = await api.updateAiConfig(patch)
      if (res.ok) {
        if (patch.cloudApiKey) setCloudKeyDraft('')
        notify(lang === 'en' ? 'AI settings updated.' : 'Configurações da IA auditiva atualizadas.', 'ok')
        await refreshState()
      }
    } finally {
      setAiBusy(false)
    }
  }

  const showBridgeError = (msg?: string) => {
    notify(msg ? localizeBackendText(msg, lang) : t.toasts.lyricsActionFail, 'error')
  }

  const handleSearch = async () => {
    const title = searchTitle.trim()
    if (!title) {
      notify(t.toasts.lyricsSearchEmpty, 'error')
      return
    }
    setSearching(true)
    try {
      const res = await api.searchLyrics(title, searchArtist.trim(), state?.durationMs)
      if (res.ok && res.data.ok) {
        setCandidates(res.data.candidates ?? [])
        setSearchedOnce(true)
      } else {
        showBridgeError(res.data?.error)
      }
    } catch {
      showBridgeError()
    } finally {
      setSearching(false)
    }
  }

  const applyLyricsPayload = async (
    sourceLabel: string,
    payload: Parameters<typeof api.saveCustomLyrics>[0],
  ) => {
    try {
      const res = await api.saveCustomLyrics(payload)
      if (res.ok && res.data.ok) {
        notify(t.toasts.lyricsApplied(sourceLabel, res.data.lineCount ?? 0), 'ok')
        await refreshState()
      } else {
        showBridgeError(res.data?.error)
      }
    } catch {
      showBridgeError()
    }
  }

  const handleApplyCandidate = async (cand: LyricSearchCandidate) => {
    setApplyingId(cand.id)
    try {
      await applyLyricsPayload(cand.source, {
        trackId: state?.currentTrackId || undefined,
        trackName: state?.trackName || searchTitle.trim(),
        artistName: state?.artistName || searchArtist.trim(),
        source: cand.source,
        syncedLyrics: cand.syncedLyrics,
        plainLyrics: cand.plainLyrics,
      })
    } finally {
      setApplyingId(null)
    }
  }

  const handleSaveCustom = async () => {
    const raw = customText.trim()
    if (!raw) {
      notify(t.toasts.lyricsPasteEmpty, 'error')
      return
    }
    setSavingCustom(true)
    try {
      await applyLyricsPayload('Manual', {
        trackId: state?.currentTrackId || undefined,
        trackName: state?.trackName || searchTitle.trim(),
        artistName: state?.artistName || searchArtist.trim(),
        source: 'Manual',
        rawText: raw,
      })
    } finally {
      setSavingCustom(false)
    }
  }

  const handleRemoveCustom = async () => {
    setRemovingCustom(true)
    try {
      const res = await api.saveCustomLyrics({
        trackId: state?.currentTrackId || undefined,
        trackName: state?.trackName,
        artistName: state?.artistName,
        remove: true,
      })
      if (res.ok && res.data.ok) {
        notify(t.toasts.lyricsRemoved, 'ok')
        await refreshState()
      } else {
        showBridgeError(res.data?.error)
      }
    } catch {
      showBridgeError()
    } finally {
      setRemovingCustom(false)
    }
  }

  const loadCurrentLyricsToEditor = () => {
    if (lines.length === 0) return
    const formatted = lines.map((l) => `[${fmtLrcStamp(l.timeMs)}] ${l.text}`).join('\n')
    setCustomText(formatted)
    setFinderTab('custom')
    notify(t.toasts.lyricsLoadedToEditor, 'ok')
  }

  return (
    <div className="space-y-5">
      {/* Controles de Letra */}
      <section className="echo-card rounded-2xl p-5 space-y-5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h1 className="text-lg font-bold text-white">{t.lyrics.title}</h1>
            <p className="text-xs text-neutral-400">{t.lyrics.subtitle}</p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={() => void toggleChineseTranslator()}
              title={
                lang === 'en'
                  ? 'Automatically translate to Portuguese ONLY when the song lyrics are in Chinese'
                  : 'Traduz automaticamente para Português SOMENTE quando a música for em Chinês'
              }
              className={`flex items-center gap-2 rounded-xl border px-3 py-2 text-xs font-semibold transition-all ${
                state?.config.AutoTranslateChineseOnly !== false
                  ? 'border-cyan-500/40 bg-cyan-500/15 text-cyan-300'
                  : 'border-white/10 bg-white/5 text-neutral-300 hover:bg-white/10'
              }`}
            >
              <Languages size={14} />
              <span>
                {lang === 'en'
                  ? `Chinese Only: ${state?.config.AutoTranslateChineseOnly !== false ? 'AUTO' : 'OFF'}`
                  : `Só Chinês: ${state?.config.AutoTranslateChineseOnly !== false ? 'AUTO' : 'OFF'}`}
              </span>
            </button>
            <button
              type="button"
              onClick={() => void toggleTranslator()}
              data-help={t.help.lyrTranslatorBtn}
              className={`flex items-center gap-2 rounded-xl border px-3.5 py-2 text-xs font-semibold transition-all ${
                state?.config.AutoTranslateLyrics
                  ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                  : 'border-white/10 bg-white/5 text-neutral-300 hover:bg-white/10'
              }`}
            >
              <Languages size={14} />
              <span>{t.lyrics.translationBadge(!!state?.config.AutoTranslateLyrics)}</span>
            </button>
            <button
              type="button"
              onClick={() => {
                void api.resync().then(() => {
                  notify(t.toasts.resyncDone, 'ok')
                  void refreshState()
                })
              }}
              data-help={t.help.lyrResync}
              className="flex items-center gap-1.5 rounded-xl border border-white/10 bg-white/5 px-3.5 py-2 text-xs font-medium text-neutral-200 hover:bg-white/10"
            >
              <RefreshCw size={13} />
              <span>{t.lyrics.resync}</span>
            </button>
          </div>
        </div>

        {/* Controle de Offset ms */}
        <div className="rounded-xl border border-white/10 bg-black/50 p-4 space-y-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="flex items-center gap-2 text-xs font-medium text-neutral-300">
              <SlidersHorizontal size={14} className="texto-neon" />
              <span>{t.lyrics.offsetTitle}</span>
            </div>
            <span className="font-mono-geist text-xs font-semibold text-white">
              {offsetDraft >= 0 ? `+${offsetDraft}` : offsetDraft} ms
              {saving ? ` ${t.lyrics.saving}` : ''}
            </span>
          </div>

          <input
            type="range"
            min={-5000}
            max={5000}
            step={50}
            value={Math.max(-5000, Math.min(5000, offsetDraft))}
            onChange={(e) => setOffsetDraft(Number(e.target.value))}
            onMouseUp={() => void commitOffset(offsetDraft)}
            onTouchEnd={() => void commitOffset(offsetDraft)}
            data-help={t.help.lyrOffsetSlider}
            className="w-full accent-emerald-400 cursor-pointer"
          />

          <div className="flex flex-wrap items-center justify-between gap-2 text-[11px]">
            <span className="text-neutral-500">{t.lyrics.offsetHint}</span>
            <div className="flex flex-wrap gap-1.5">
              {[-500, -100, 0, 100, 500].map((delta) => (
                <button
                  key={delta}
                  type="button"
                  onClick={() => void commitOffset(delta === 0 ? 0 : offsetDraft + delta)}
                  data-help={t.help.lyrOffsetStep}
                  className="rounded-lg border border-white/10 bg-white/[0.04] px-2.5 py-1 font-mono-geist text-neutral-300 hover:bg-white/10 hover:text-white"
                >
                  {delta === 0 ? t.lyrics.resetOffset : delta > 0 ? `+${delta}ms` : `${delta}ms`}
                </button>
              ))}
            </div>
          </div>
        </div>
      </section>

      {/* Music Player In-Game (Estilo Irineu Hub 100% Legitimo no CS2 e outros jogos) */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <Gamepad2 size={16} className="texto-neon" />
              <h2 className="text-sm font-bold text-white">
                {lang === 'en'
                  ? 'In-Game Music Player (CS2 & Borderless Games)'
                  : 'Music Player In-Game (CS2 & Jogos · 100% Legítimo)'}
              </h2>
              <span
                className={`rounded-full border px-2.5 py-0.5 text-[10px] font-bold ${
                  musicOverlayOpen
                    ? 'border-emerald-500/50 bg-emerald-500/20 text-emerald-300'
                    : 'border-white/10 bg-black/50 text-neutral-400'
                }`}
              >
                {musicOverlayOpen ? 'ATIVO' : 'OCULTO'}
              </span>
            </div>
            <p className="mt-1 text-xs text-neutral-400">
              {lang === 'en'
                ? 'Dynamic Island HUD Card + Floating calligraphic lyrics without Lua/injection. Use Fullscreen Windowed in CS2.'
                : 'HUD Card (capa + equalizador WASAPI + controles) e Letras Flutuantes acima da mira sem Lua nem leitura de memória. Deixe o CS2/jogo em Tela Cheia em Janela.'}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={() => void window.electronAPI.musicOverlay.toggle()}
              className={`flex items-center gap-1.5 rounded-xl border px-3.5 py-2 text-xs font-semibold transition-all ${
                musicOverlayOpen
                  ? 'border-emerald-400/60 bg-emerald-500/20 text-emerald-200'
                  : 'border-white/10 bg-white/5 text-neutral-200 hover:bg-white/10'
              }`}
            >
              <Monitor size={13} />
              <span>
                {musicOverlayOpen
                  ? lang === 'en'
                    ? 'Hide Player (Alt+Shift+K)'
                    : 'Ocultar Player (Alt+Shift+K)'
                  : lang === 'en'
                    ? 'Show Player (Alt+Shift+K)'
                    : 'Abrir Player (Alt+Shift+K)'}
              </span>
            </button>

            <button
              type="button"
              onClick={() => void window.electronAPI.musicOverlay.setClickThrough(!musicCfg.clickThrough)}
              className={`flex items-center gap-1.5 rounded-xl border px-3 py-2 text-xs font-semibold transition-all ${
                !musicCfg.clickThrough
                  ? 'border-amber-400/60 bg-amber-500/20 text-amber-200'
                  : 'border-white/10 bg-white/5 text-neutral-300 hover:bg-white/10'
              }`}
              title={
                lang === 'en'
                  ? 'Unlock to drag card above radar and use Prev/Play/Next'
                  : 'Destrava o card para arrastar acima do radar, escalar e clicar Prev/Play/Next'
              }
            >
              {musicCfg.clickThrough ? <Lock size={13} /> : <Unlock size={13} />}
              <span>
                {musicCfg.clickThrough
                  ? lang === 'en'
                    ? 'Unlock Card (Alt+Shift+U)'
                    : 'Mover/Controlar (Alt+Shift+U)'
                  : lang === 'en'
                    ? 'Lock Clicks (Alt+Shift+U)'
                    : 'Travar Cliques (Alt+Shift+U)'}
              </span>
            </button>
          </div>
        </div>

        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4 border-t border-white/10 pt-3">
          <button
            type="button"
            onClick={() => patchMusicOverlay({ autoOpenOnGame: !musicCfg.autoOpenOnGame })}
            className={`rounded-xl border px-3 py-2 text-left text-xs transition-all ${
              musicCfg.autoOpenOnGame
                ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-200'
                : 'border-white/10 bg-black/50 text-neutral-400'
            }`}
          >
            <div className="font-semibold">
              {lang === 'en' ? 'Auto-Open with Game' : 'Auto-Abrir ao Jogar'}:{' '}
              {musicCfg.autoOpenOnGame ? 'ON' : 'OFF'}
            </div>
            <div className="mt-0.5 text-[10px] opacity-75">
              {lang === 'en' ? 'CS2 & GameDetector games' : 'Abre só quando CS2/jogo estiver aberto'}
            </div>
          </button>

          <button
            type="button"
            onClick={() => patchMusicOverlay({ showHudCard: !musicCfg.showHudCard })}
            className={`rounded-xl border px-3 py-2 text-left text-xs transition-all ${
              musicCfg.showHudCard
                ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-200'
                : 'border-white/10 bg-black/50 text-neutral-400'
            }`}
          >
            <div className="font-semibold">HUD Card (Capa/EQ): {musicCfg.showHudCard ? 'ON' : 'OFF'}</div>
            <div className="mt-0.5 text-[10px] opacity-75">
              {lang === 'en' ? 'Dynamic Island card at top-left' : 'Card compacto no canto do radar'}
            </div>
          </button>

          <button
            type="button"
            onClick={() => patchMusicOverlay({ showFloatingLyrics: !musicCfg.showFloatingLyrics })}
            className={`rounded-xl border px-3 py-2 text-left text-xs transition-all ${
              musicCfg.showFloatingLyrics
                ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-200'
                : 'border-white/10 bg-black/50 text-neutral-400'
            }`}
          >
            <div className="font-semibold">
              {lang === 'en' ? 'Floating Lyrics' : 'Letras no Topo'}: {musicCfg.showFloatingLyrics ? 'ON' : 'OFF'}
            </div>
            <div className="mt-0.5 text-[10px] opacity-75">
              {lang === 'en' ? '100% click-through above crosshair' : 'Click-through acima da mira'}
            </div>
          </button>

          <button
            type="button"
            onClick={() => patchMusicOverlay({ lyricsGlow: !musicCfg.lyricsGlow })}
            className={`rounded-xl border px-3 py-2 text-left text-xs transition-all ${
              musicCfg.lyricsGlow
                ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-200'
                : 'border-white/10 bg-black/50 text-neutral-400'
            }`}
          >
            <div className="font-semibold">
              {lang === 'en' ? 'Beat Glow Pulse' : 'Brilho no Beat'}: {musicCfg.lyricsGlow ? 'ON' : 'OFF'}
            </div>
            <div className="mt-0.5 text-[10px] opacity-75">
              {lang === 'en' ? 'Pulses with system WASAPI audio' : 'Pulsa junto com o áudio WASAPI'}
            </div>
          </button>
        </div>

        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4 border-t border-white/10 pt-3 text-xs">
          <label className="space-y-1">
            <span className="text-[11px] font-medium text-neutral-400">
              {lang === 'en' ? 'Lyrics Style' : 'Estilo das Letras'}
            </span>
            <select
              value={musicCfg.worldMode}
              onChange={(e) => patchMusicOverlay({ worldMode: e.target.value as WorldLyricsMode })}
              className="w-full rounded-xl border border-white/15 bg-black/75 px-3 py-2 text-xs text-white outline-none focus:border-emerald-400"
            >
              <option value="floating">Floating Words (Irineu Style)</option>
              <option value="billboard">Billboard Line (Box Central)</option>
              <option value="skyarc">Sky Arc (Atual + Próxima)</option>
            </select>
          </label>

          <label className="space-y-1">
            <span className="text-[11px] font-medium text-neutral-400">
              {lang === 'en' ? 'Calligraphic Font' : 'Fonte das Letras'}
            </span>
            <select
              value={musicCfg.fontMode}
              onChange={(e) => patchMusicOverlay({ fontMode: e.target.value as LyricsFontMode })}
              className="w-full rounded-xl border border-white/15 bg-black/75 px-3 py-2 text-xs text-white outline-none focus:border-emerald-400"
            >
              <option value="antique">Antique Quill (Serifada Clássica)</option>
              <option value="script">Quill Script (Caligráfica)</option>
              <option value="italic">Parchment Italic (Itálico)</option>
              <option value="default">EchoStatus Sans (Limpa)</option>
            </select>
          </label>

          <label className="space-y-1">
            <div className="flex items-center justify-between text-[11px] text-neutral-400">
              <span>{lang === 'en' ? 'Card Scale' : 'Escala do Card'}</span>
              <span className="font-mono-geist text-neutral-200">{musicCfg.hudScale}%</span>
            </div>
            <input
              type="range"
              min={70}
              max={160}
              step={5}
              value={musicCfg.hudScale}
              onChange={(e) => patchMusicOverlay({ hudScale: Number(e.target.value) })}
              className="w-full accent-emerald-400"
            />
          </label>

          <label className="space-y-1">
            <div className="flex items-center justify-between text-[11px] text-neutral-400">
              <span>
                {lang === 'en' ? 'Lyrics Size / Top %' : 'Tamanho / Altura'}: {musicCfg.lyricsSizePct}% · {musicCfg.lyricsTopPct}%
              </span>
            </div>
            <div className="flex items-center gap-2">
              <input
                type="range"
                min={60}
                max={200}
                step={5}
                value={musicCfg.lyricsSizePct}
                onChange={(e) => patchMusicOverlay({ lyricsSizePct: Number(e.target.value) })}
                className="w-1/2 accent-emerald-400"
                title="Tamanho das letras"
              />
              <input
                type="range"
                min={6}
                max={45}
                step={1}
                value={musicCfg.lyricsTopPct}
                onChange={(e) => patchMusicOverlay({ lyricsTopPct: Number(e.target.value) })}
                className="w-1/2 accent-emerald-400"
                title="Altura no topo da tela (%)"
              />
            </div>
          </label>
        </div>
      </section>

      {/* IA Auditiva & Pesquisa Profunda (Ouvir Musica Inteira + Transcricao) */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <Brain size={16} className="texto-neon" />
              <h2 className="text-sm font-bold text-white">
                {lang === 'en'
                  ? 'Audio AI & Deep Research (Full-Song Listener)'
                  : 'IA Auditiva & Pesquisa Profunda (Ouvir Música Completa)'}
              </h2>
              <span
                className={`rounded-full border px-2.5 py-0.5 text-[10px] font-bold ${
                  ai?.active
                    ? 'border-emerald-500/45 bg-emerald-500/20 text-emerald-300'
                    : ai?.installed || (ai?.engineMode === 'cloud' && ai?.hasCloudKey)
                      ? 'border-cyan-500/35 bg-cyan-500/15 text-cyan-200'
                      : 'border-amber-400/40 bg-amber-500/15 text-amber-200'
                }`}
              >
                {ai?.active
                  ? (ai.phase || 'ACTIVE').toUpperCase()
                  : ai?.engineMode === 'cloud' && ai?.hasCloudKey
                    ? `CLOUD (${String(ai.cloudProvider || 'groq').toUpperCase()})`
                    : ai?.installed
                      ? `WHISPER ${(ai.modelSize || 'base').toUpperCase()} PRONTO`
                      : lang === 'en'
                        ? 'LOCAL MODEL NOT INSTALLED'
                        : 'MODELO LOCAL NÃO INSTALADO'}
              </span>
            </div>
            <p className="mt-1 text-xs text-neutral-400">
              {lang === 'en'
                ? 'Researches Deezer, iTunes, Letras & LRCLIB deeply; if missing or unsynced, listens to the full song via system audio (WASAPI), aligns or transcribes every line and alerts you in a Chat Box.'
                : 'Pesquisa Deezer, iTunes, Letras e todas as fontes; se não achar letra sincronizada, ouve a música inteira pelo áudio do PC, transcreve/sincroniza os versos e avisa num Chat Box.'}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              disabled={aiBusy}
              onClick={() => void updateAiPrefs({ autoListenMissingLyrics: !(ai?.autoListenMissingLyrics !== false) })}
              className={`flex items-center gap-1.5 rounded-xl border px-3 py-1.5 text-xs font-semibold transition-all ${
                ai?.autoListenMissingLyrics !== false
                  ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                  : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
              }`}
            >
              <Headphones size={13} />
              <span>
                {lang === 'en'
                  ? `Auto AI: ${ai?.autoListenMissingLyrics !== false ? 'ON' : 'OFF'}`
                  : `Escuta Auto: ${ai?.autoListenMissingLyrics !== false ? 'ATIVA' : 'DESLIGADA'}`}
              </span>
            </button>
            <button
              type="button"
              onClick={() => setShowAiOpts((v) => !v)}
              className="rounded-xl border border-white/10 bg-white/5 px-3 py-1.5 text-xs font-medium text-neutral-300 hover:bg-white/10 hover:text-white"
            >
              {lang === 'en' ? 'Model / Key' : 'Modelo / Chave'}
            </button>
          </div>
        </div>

        {/* Progresso da instalacao ou escuta ao vivo */}
        {ai?.installing && (
          <div className="rounded-xl border border-cyan-500/35 bg-cyan-500/[0.07] p-3 space-y-2">
            <div className="flex items-center justify-between text-xs text-cyan-200">
              <span>{ai.installNote || (lang === 'en' ? 'Installing Whisper AI...' : 'Instalando Whisper IA...')}</span>
              <span className="font-mono-geist font-bold">{ai.installProgressPct}%</span>
            </div>
            <div className="h-2 overflow-hidden rounded-full bg-black/70">
              <div
                className="h-full rounded-full bg-cyan-400 transition-all duration-300"
                style={{ width: `${Math.min(100, Math.max(2, ai.installProgressPct || 2))}%` }}
              />
            </div>
          </div>
        )}

        {(ai?.active || ai?.message || ai?.researchSummary || ai?.liveTranscript) && (
          <div className="rounded-xl border border-white/10 bg-black/50 p-3.5 space-y-2 text-xs">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="font-medium text-neutral-200">
                {ai.message || (lang === 'en' ? 'Idle' : 'Aguardando faixa...')}
              </span>
              {(ai.active || (ai.recordedMs ?? 0) > 0) && (
                <div className="flex items-center gap-2 font-mono-geist text-[11px]">
                  <span
                    className={`rounded-md border px-2 py-0.5 ${
                      ai.vocalDetected
                        ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-300'
                        : 'border-white/10 bg-white/5 text-neutral-400'
                    }`}
                  >
                    {ai.vocalDetected
                      ? lang === 'en'
                        ? 'Vocal ON'
                        : 'Voz detectada'
                      : lang === 'en'
                        ? 'Instrumental / Wait'
                        : 'Só fundo / silêncio'}
                  </span>
                  <span className="text-neutral-300">
                    {fmtShortSec(ai.recordedMs)}
                    {(ai.targetDurationMs ?? 0) > 0 ? ` / ${fmtShortSec(ai.targetDurationMs)}` : ''}
                  </span>
                </div>
              )}
            </div>
            {ai.researchSummary && (
              <div className="text-[11px] text-neutral-400">
                <span className="font-semibold text-neutral-300">
                  {lang === 'en' ? 'Deep Research:' : 'Pesquisa Profunda:'}
                </span>{' '}
                {ai.researchSummary}
              </div>
            )}
            {ai.liveTranscript && (
              <div className="rounded-lg border border-emerald-500/25 bg-emerald-500/[0.07] px-2.5 py-1.5 font-mono-geist text-[11px] text-emerald-200">
                “{ai.liveTranscript}”
              </div>
            )}
            {ai.errorMessage && (
              <div className="text-[11px] text-rose-400">{ai.errorMessage}</div>
            )}
          </div>
        )}

        {/* Acoes principais */}
        <div className="flex flex-wrap items-center gap-2">
          {!ai?.installed && ai?.engineMode !== 'cloud' && (
            <button
              type="button"
              disabled={aiBusy || ai?.installing}
              onClick={() => void handleInstallWhisper(ai?.modelSize || 'base')}
              className="flex items-center gap-1.5 rounded-xl border border-cyan-400/45 bg-cyan-500/15 px-3.5 py-2 text-xs font-semibold text-cyan-200 hover:bg-cyan-500/25 disabled:opacity-50"
            >
              <Download size={13} />
              <span>
                {lang === 'en'
                  ? `Install Local AI (${ai?.modelSize === 'tiny' ? '74 MB' : ai?.modelSize === 'small' ? '465 MB' : '141 MB'})`
                  : `Instalar IA Local (${ai?.modelSize === 'tiny' ? '74 MB' : ai?.modelSize === 'small' ? '465 MB' : '141 MB'})`}
              </span>
            </button>
          )}
          <button
            type="button"
            disabled={aiBusy || !canBindTrack}
            onClick={() => void handleStartAiListen()}
            className="flex items-center gap-1.5 rounded-xl border border-emerald-500/45 bg-emerald-500/15 px-3.5 py-2 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/25 disabled:opacity-45"
          >
            <Headphones size={13} />
            <span>
              {lang === 'en' ? 'Research + Listen Full Song (AI)' : 'Pesquisar + Ouvir Música Inteira (IA)'}
            </span>
          </button>
          {ai?.active && ai?.phase === 'listening' && (
            <button
              type="button"
              disabled={aiBusy}
              onClick={() => void handleAnalyzeAiNow()}
              className="flex items-center gap-1.5 rounded-xl border border-amber-400/45 bg-amber-400/15 px-3 py-2 text-xs font-semibold text-amber-200 hover:bg-amber-400/25"
            >
              <Sparkles size={13} />
              <span>{lang === 'en' ? 'Analyze Captured Now' : 'Analisar Trecho Ouvido Agora'}</span>
            </button>
          )}
          {ai?.active && (
            <button
              type="button"
              disabled={aiBusy}
              onClick={() => void handleStopAiListen()}
              className="flex items-center gap-1.5 rounded-xl border border-rose-500/40 bg-rose-500/15 px-3 py-2 text-xs font-semibold text-rose-300 hover:bg-rose-500/25"
            >
              <Square size={12} />
              <span>{lang === 'en' ? 'Stop' : 'Parar'}</span>
            </button>
          )}
        </div>

        {showAiOpts && (
          <div className="grid grid-cols-1 gap-3 rounded-xl border border-white/10 bg-black/50 p-3.5 text-xs sm:grid-cols-3">
            <label className="space-y-1">
              <span className="text-[11px] text-neutral-400">
                {lang === 'en' ? 'Whisper Model (Local)' : 'Modelo Whisper Local'}
              </span>
              <select
                value={ai?.modelSize || 'base'}
                onChange={(e) => void updateAiPrefs({ modelSize: e.target.value, engineMode: 'local' })}
                className="w-full rounded-lg border border-white/10 bg-neutral-950 px-2.5 py-1.5 text-white"
              >
                <option value="tiny">Tiny (~74 MB · Rápido)</option>
                <option value="base">Base (~141 MB · Recomendado)</option>
                <option value="small">Small (~465 MB · Alta precisão)</option>
              </select>
            </label>
            <label className="space-y-1">
              <span className="text-[11px] text-neutral-400">
                {lang === 'en' ? 'Engine & Cloud Provider' : 'Motor (Local vs Nuvem)'}
              </span>
              <select
                value={ai?.engineMode === 'cloud' ? (ai.cloudProvider || 'groq') : 'local'}
                onChange={(e) => {
                  const val = e.target.value
                  if (val === 'local') {
                    void updateAiPrefs({ engineMode: 'local' })
                  } else {
                    void updateAiPrefs({ engineMode: 'cloud', cloudProvider: val })
                  }
                }}
                className="w-full rounded-lg border border-white/10 bg-neutral-950 px-2.5 py-1.5 text-white"
              >
                <option value="local">Local PC (Whisper.cpp · Sem chave)</option>
                <option value="groq">Cloud: Groq Whisper v3</option>
                <option value="openai">Cloud: OpenAI Whisper</option>
                <option value="gemini">Cloud: Gemini 2.5 Flash Audio</option>
              </select>
            </label>
            <div className="space-y-1">
              <span className="text-[11px] text-neutral-400">
                {lang === 'en' ? 'Optional Cloud API Key (DPAPI)' : 'Chave Cloud opcional (DPAPI)'}
              </span>
              <div className="flex gap-1.5">
                <input
                  type="password"
                  value={cloudKeyDraft}
                  onChange={(e) => setCloudKeyDraft(e.target.value)}
                  placeholder={ai?.hasCloudKey ? '•••••••• (salva)' : 'Cole sua API key...'}
                  className="min-w-0 flex-1 rounded-lg border border-white/10 bg-neutral-950 px-2.5 py-1.5 text-white placeholder-neutral-600"
                />
                <button
                  type="button"
                  onClick={() =>
                    void updateAiPrefs(
                      cloudKeyDraft.trim()
                        ? { cloudApiKey: cloudKeyDraft.trim(), engineMode: 'cloud' }
                        : { clearCloudKey: true, engineMode: 'local' },
                    )
                  }
                  className="rounded-lg border border-emerald-500/40 bg-emerald-500/15 px-2.5 py-1 text-[11px] font-semibold text-emerald-300 hover:bg-emerald-500/25"
                >
                  {cloudKeyDraft.trim() ? 'Salvar' : 'Limpar'}
                </button>
              </div>
            </div>
          </div>
        )}
      </section>

      {/* Busca Multi-Fonte & Letra Manual */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <div className="flex items-center gap-2">
              <Globe size={15} className="texto-neon" />
              <h2 className="text-sm font-semibold text-white">{t.lyrics.finderTitle}</h2>
            </div>
            <p className="mt-1 text-xs text-neutral-400">{t.lyrics.finderSubtitle}</p>
          </div>

          <div className="inline-flex rounded-xl border border-white/10 bg-black/60 p-1">
            <button
              type="button"
              onClick={() => {
                setFinderTab('search')
                setSearchParams({})
              }}
              data-help={t.help.lyrTabSearch}
              className={`flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-xs font-medium transition-all ${
                finderTab === 'search'
                  ? 'bg-white/12 text-white shadow-sm'
                  : 'text-neutral-400 hover:text-neutral-200'
              }`}
            >
              <Search size={13} />
              <span>{t.lyrics.tabSearch}</span>
            </button>
            <button
              type="button"
              onClick={() => {
                setFinderTab('custom')
                setSearchParams({ tab: 'custom' })
              }}
              data-help={t.help.lyrTabCustom}
              className={`flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-xs font-medium transition-all ${
                finderTab === 'custom'
                  ? 'bg-white/12 text-white shadow-sm'
                  : 'text-neutral-400 hover:text-neutral-200'
              }`}
            >
              <FileText size={13} />
              <span>{t.lyrics.tabCustom}</span>
            </button>
          </div>
        </div>

        {finderTab === 'search' ? (
          <div className="space-y-4">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-[1fr_1fr_auto] sm:items-end">
              <label className="block space-y-1.5">
                <span className="text-[11px] font-medium text-neutral-400">
                  {t.lyrics.searchTrackLabel}
                </span>
                <input
                  type="text"
                  value={searchTitle}
                  onChange={(e) => setSearchTitle(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter') void handleSearch()
                  }}
                  placeholder={t.lyrics.searchTrackPlaceholder}
                  data-help={t.help.lyrSearchTitle}
                  className="w-full rounded-xl border border-white/10 bg-black/60 px-3 py-2 text-xs text-white placeholder-neutral-600 focus:border-emerald-400/50 focus:outline-none"
                />
              </label>

              <label className="block space-y-1.5">
                <span className="text-[11px] font-medium text-neutral-400">
                  {t.lyrics.searchArtistLabel}
                </span>
                <input
                  type="text"
                  value={searchArtist}
                  onChange={(e) => setSearchArtist(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter') void handleSearch()
                  }}
                  placeholder={t.lyrics.searchArtistPlaceholder}
                  data-help={t.help.lyrSearchArtist}
                  className="w-full rounded-xl border border-white/10 bg-black/60 px-3 py-2 text-xs text-white placeholder-neutral-600 focus:border-emerald-400/50 focus:outline-none"
                />
              </label>

              <div className="flex flex-wrap items-center gap-2">
                <button
                  type="button"
                  disabled={searching}
                  onClick={() => void handleSearch()}
                  data-help={t.help.lyrSearchBtn}
                  className="flex items-center justify-center gap-2 rounded-xl border border-emerald-500/40 bg-emerald-500/15 px-4 py-2 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/25 disabled:opacity-50"
                >
                  <Search size={13} className={searching ? 'animate-spin' : ''} />
                  <span>{searching ? t.lyrics.searchingBtn : t.lyrics.searchBtn}</span>
                </button>
                <button
                  type="button"
                  onClick={() => openLetrasSearch()}
                  title={lang === 'en' ? 'Open search on letras.mus.br' : 'Buscar esta musica direto no site letras.mus.br'}
                  className="flex items-center justify-center gap-1.5 rounded-xl border border-amber-400/35 bg-amber-500/10 px-3 py-2 text-xs font-semibold text-amber-300 hover:bg-amber-500/20"
                >
                  <ExternalLink size={13} />
                  <span>Letras.mus.br</span>
                </button>
              </div>
            </div>

            {candidates.length === 0 ? (
              <div
                className={`rounded-xl border px-4 py-5 text-center text-xs space-y-2.5 ${
                  searchedOnce
                    ? 'border-amber-400/35 bg-amber-500/[0.07] text-amber-200'
                    : 'border-dashed border-white/10 bg-black/40 text-neutral-500'
                }`}
              >
                <div>{searchedOnce ? t.lyrics.searchNoResults : t.lyrics.searchEmptyHint}</div>
                {searchedOnce && (
                  <div className="flex flex-wrap items-center justify-center gap-2">
                    <button
                      type="button"
                      onClick={() => openLetrasSearch()}
                      className="inline-flex items-center gap-1.5 rounded-xl border border-amber-400/40 bg-amber-400/15 px-3 py-1.5 text-xs font-semibold text-amber-200 hover:bg-amber-400/25"
                    >
                      <ExternalLink size={12} />
                      <span>{lang === 'en' ? 'Search on Letras.mus.br' : 'Buscar no Letras.mus.br'}</span>
                    </button>
                    <button
                      type="button"
                      onClick={() => {
                        setFinderTab('custom')
                        setSearchParams({ tab: 'custom' })
                      }}
                      data-help={t.help.notFoundPaste}
                      className="inline-flex items-center gap-1.5 rounded-xl border border-amber-400/40 bg-amber-400 px-3 py-1.5 text-[11px] font-semibold text-black hover:bg-amber-300"
                    >
                      <FileText size={12} />
                      <span>{t.lyrics.notFoundAlert.pasteBtn}</span>
                    </button>
                  </div>
                )}
              </div>
            ) : (
              <div className="max-h-[300px] space-y-2.5 overflow-y-auto pr-1">
                {candidates.map((cand) => {
                  const durLabel = fmtDurationMs(cand.durationMs)
                  const isApplying = applyingId === cand.id
                  return (
                    <div
                      key={cand.id}
                      className="rounded-xl border border-white/10 bg-black/50 p-3.5 transition-colors hover:border-white/20"
                    >
                      <div className="flex flex-wrap items-start justify-between gap-2">
                        <div className="space-y-1 min-w-0 flex-1">
                          <div className="flex flex-wrap items-center gap-1.5">
                            <span className="rounded-md border border-white/15 bg-white/10 px-2 py-0.5 font-mono-geist text-[10px] font-semibold text-white">
                              {cand.source}
                            </span>
                            <span
                              className={`rounded-md border px-2 py-0.5 text-[10px] font-medium ${
                                cand.isSynced
                                  ? 'border-emerald-500/35 bg-emerald-500/15 text-emerald-300'
                                  : 'border-amber-500/35 bg-amber-500/15 text-amber-300'
                              }`}
                            >
                              {cand.isSynced ? t.lyrics.syncedTag : t.lyrics.autoSyncTag}
                            </span>
                            {durLabel && (
                              <span className="font-mono-geist text-[10px] text-neutral-500">
                                {durLabel}
                              </span>
                            )}
                          </div>
                          <div className="truncate text-xs font-semibold text-white">
                            {cand.title}
                            {cand.artist ? ` — ${cand.artist}` : ''}
                          </div>
                          {cand.album && (
                            <div className="truncate text-[11px] text-neutral-500">{cand.album}</div>
                          )}
                        </div>

                      <div className="flex shrink-0 items-center gap-1.5">
                        {cand.externalUrl && (
                          <button
                            type="button"
                            onClick={() => openExternalUrl(cand.externalUrl!)}
                            className={`flex shrink-0 items-center gap-1.5 rounded-xl border px-3 py-1.5 text-xs font-semibold transition-all ${
                              !cand.syncedLyrics && !cand.plainLyrics
                                ? 'border-amber-400/45 bg-amber-400/15 text-amber-200 hover:bg-amber-400/25'
                                : 'border-white/10 bg-white/[0.04] text-neutral-300 hover:bg-white/10 hover:text-white'
                            }`}
                            title={lang === 'en' ? 'Open on letras.mus.br' : 'Abrir pagina no letras.mus.br'}
                          >
                            <ExternalLink size={12} />
                            {!cand.syncedLyrics && !cand.plainLyrics && (
                              <span>{lang === 'en' ? 'Open on Site' : 'Abrir no Letras'}</span>
                            )}
                          </button>
                        )}
                        {(cand.syncedLyrics || cand.plainLyrics || !cand.externalUrl) && (
                          <button
                            type="button"
                            disabled={!canBindTrack || isApplying}
                            onClick={() => void handleApplyCandidate(cand)}
                            data-help={t.help.lyrApplyCandidate}
                            className="flex shrink-0 items-center gap-1.5 rounded-xl border border-emerald-500/40 bg-emerald-500/15 px-3 py-1.5 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/25 disabled:cursor-not-allowed disabled:opacity-45"
                          >
                            {isApplying ? <RefreshCw size={12} className="animate-spin" /> : <Check size={12} />}
                            <span>{isApplying ? t.lyrics.applying : t.lyrics.applyToProfile}</span>
                          </button>
                        )}
                      </div>
                      </div>

                      {cand.preview && (
                        <pre className="mt-2.5 whitespace-pre-wrap rounded-lg border border-white/5 bg-black/40 px-2.5 py-2 font-sans text-[11px] leading-relaxed text-neutral-400">
                          {cand.preview}
                        </pre>
                      )}
                    </div>
                  )
                })}
              </div>
            )}

            {!canBindTrack && (
              <p className="text-[11px] text-amber-300/80">{t.lyrics.customNoTrackHint}</p>
            )}
          </div>
        ) : (
          <div className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="text-xs text-neutral-300">
                {canBindTrack ? (
                  <span>
                    {t.lyrics.customTargetLabel(
                      `${state?.trackName || searchTitle}${
                        state?.artistName || searchArtist
                          ? ` — ${state?.artistName || searchArtist}`
                          : ''
                      }`
                    )}
                  </span>
                ) : (
                  <span className="text-amber-300/90">{t.lyrics.customNoTrackHint}</span>
                )}
              </div>

              {lines.length > 0 && (
                <button
                  type="button"
                  onClick={loadCurrentLyricsToEditor}
                  data-help={t.help.lyrLoadCurrent}
                  className="flex items-center gap-1.5 rounded-lg border border-white/10 bg-white/5 px-2.5 py-1 text-[11px] text-neutral-300 hover:bg-white/10 hover:text-white"
                >
                  <Copy size={12} />
                  <span>{t.lyrics.customLoadCurrent}</span>
                </button>
              )}
            </div>

            {/* Controles rapidos para musicas com intro longa, pausas de beat e Tap-Sync */}
            <div className="rounded-xl border border-white/10 bg-black/45 p-3 space-y-2.5">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="text-[11px] font-medium text-neutral-300">
                  {lang === 'en'
                    ? 'Timing & Instrumental Break Tools'
                    : 'Ferramentas de Tempo & Só Fundo (Sem Letra)'}
                </span>
                <div className="flex flex-wrap items-center gap-1.5">
                  <button
                    type="button"
                    onClick={() => (tapActive ? setTapActive(false) : startTapSync())}
                    className={`flex items-center gap-1.5 rounded-lg border px-2.5 py-1 text-[11px] font-semibold transition-all ${
                      tapActive
                        ? 'border-rose-500/45 bg-rose-500/15 text-rose-300 hover:bg-rose-500/25'
                        : 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300 hover:bg-emerald-500/25'
                    }`}
                  >
                    {tapActive ? <Pause size={11} /> : <Play size={11} />}
                    <span>
                      {tapActive
                        ? lang === 'en'
                          ? 'Stop Tap-Sync'
                          : 'Parar Tap-Sync'
                        : lang === 'en'
                          ? 'Live Tap-Sync'
                          : 'Sincronizar ao Vivo'}
                    </span>
                  </button>
                  <button
                    type="button"
                    onClick={() => applyIntroDirective(15)}
                    className="flex items-center gap-1 rounded-lg border border-white/10 bg-white/[0.04] px-2 py-1 text-[11px] text-neutral-300 hover:bg-white/10 hover:text-white"
                    title="[intro:15]"
                  >
                    <Clock size={11} />
                    <span>Intro +15s</span>
                  </button>
                  <button
                    type="button"
                    onClick={() => applyIntroDirective(25)}
                    className="flex items-center gap-1 rounded-lg border border-white/10 bg-white/[0.04] px-2 py-1 text-[11px] text-neutral-300 hover:bg-white/10 hover:text-white"
                    title="[intro:25]"
                  >
                    <Clock size={11} />
                    <span>Intro +25s</span>
                  </button>
                  <button
                    type="button"
                    onClick={insertInstrumentalBreak}
                    className="flex items-center gap-1 rounded-lg border border-cyan-400/30 bg-cyan-500/10 px-2.5 py-1 text-[11px] font-medium text-cyan-200 hover:bg-cyan-500/20"
                  >
                    <Music2 size={11} />
                    <span>{lang === 'en' ? 'Instrumental Pause' : 'Pausa / Só Fundo'}</span>
                  </button>
                  <button
                    type="button"
                    onClick={toggleStaticOnlyMode}
                    className={`flex items-center gap-1 rounded-lg border px-2.5 py-1 text-[11px] font-medium transition-all ${
                      hasStaticDirective
                        ? 'border-amber-400/50 bg-amber-500/20 text-amber-200'
                        : 'border-white/10 bg-white/[0.04] text-neutral-300 hover:bg-white/10 hover:text-white'
                    }`}
                  >
                    <span>
                      {lang === 'en'
                        ? hasStaticDirective
                          ? 'Static Mode ON'
                          : 'Do Not Cycle'
                        : hasStaticDirective
                          ? 'Sem Troca ATIVO'
                          : 'Não Trocar Versos'}
                    </span>
                  </button>
                </div>
              </div>

              {tapActive && (
                <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-emerald-500/35 bg-emerald-500/[0.08] px-3 py-2">
                  <div className="min-w-0 flex-1 space-y-0.5">
                    <div className="flex items-center gap-2 text-[10px] font-semibold uppercase tracking-wide text-emerald-300">
                      <span className="font-mono-geist">[{formatLrcTimestamp(liveTapMs)}]</span>
                      <span>
                        {lang === 'en'
                          ? `Next line (${Math.min(tapIndex + 1, tapSourceLines.length)}/${tapSourceLines.length})`
                          : `Próximo verso (${Math.min(tapIndex + 1, tapSourceLines.length)}/${tapSourceLines.length})`}
                      </span>
                    </div>
                    <p className="truncate text-xs font-medium text-white">
                      {tapSourceLines[tapIndex] ?? (lang === 'en' ? 'Done!' : 'Concluído!')}
                    </p>
                  </div>
                  <div className="flex items-center gap-1.5">
                    <button
                      type="button"
                      onClick={insertInstrumentalBreak}
                      className="rounded-lg border border-cyan-400/40 bg-cyan-500/15 px-2.5 py-1.5 text-xs font-semibold text-cyan-200 hover:bg-cyan-500/25"
                    >
                      {lang === 'en' ? 'Mark Instrumental' : 'Marcar Só Fundo'}
                    </button>
                    <button
                      type="button"
                      disabled={tapIndex >= tapSourceLines.length}
                      onClick={stampNextTapVerse}
                      className="rounded-lg border border-emerald-400/50 bg-emerald-500 px-3 py-1.5 text-xs font-bold text-black hover:bg-emerald-400 disabled:opacity-45"
                    >
                      {lang === 'en' ? 'Stamp Line' : 'Marcar Verso'}
                    </button>
                  </div>
                </div>
              )}
            </div>

            <textarea
              rows={7}
              value={customText}
              onChange={(e) => setCustomText(e.target.value)}
              placeholder={t.lyrics.customPlaceholder}
              data-help={t.help.lyrCustomTextarea}
              className="w-full rounded-xl border border-white/10 bg-black/60 p-3 font-mono-geist text-xs leading-relaxed text-neutral-200 placeholder-neutral-600 focus:border-emerald-400/50 focus:outline-none"
            />

            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="text-[11px] text-neutral-500">{t.lyrics.customHint}</span>
              <div className="flex items-center gap-2">
                {state?.hasCustomLyrics && (
                  <button
                    type="button"
                    disabled={removingCustom}
                    onClick={() => void handleRemoveCustom()}
                    data-help={t.help.lyrRemoveCustom}
                    className="flex items-center gap-1.5 rounded-xl border border-rose-500/35 bg-rose-500/10 px-3 py-2 text-xs font-medium text-rose-300 hover:bg-rose-500/20 disabled:opacity-50"
                  >
                    <Trash2 size={13} />
                    <span>{t.lyrics.removeCustomBtn}</span>
                  </button>
                )}

                <button
                  type="button"
                  disabled={!canBindTrack || savingCustom}
                  onClick={() => void handleSaveCustom()}
                  data-help={t.help.lyrSaveCustom}
                  className="flex items-center gap-1.5 rounded-xl border border-emerald-500/40 bg-emerald-500/15 px-4 py-2 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/25 disabled:cursor-not-allowed disabled:opacity-45"
                >
                  <Sparkles size={13} />
                  <span>{savingCustom ? t.lyrics.applying : t.lyrics.customSaveBtn}</span>
                </button>
              </div>
            </div>
          </div>
        )}
      </section>

      {/* Lista completa de versos */}
      <section className="echo-card rounded-2xl p-5">
        <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
          <div className="flex flex-wrap items-center gap-2">
            <Music2 size={15} className="texto-neon" />
            <h2 className="text-sm font-semibold text-white">
              {state?.trackName
                ? `${state.trackName} — ${state.artistName || ''}`
                : t.lyrics.timelineFallback}
            </h2>
            {state?.lyricsProvider && (
              <span className="rounded-lg border border-white/15 bg-white/10 px-2 py-0.5 text-[10px] font-semibold text-neutral-200">
                {t.lyrics.sourceBadge(state.lyricsProvider)}
              </span>
            )}
            {state?.hasCustomLyrics && (
              <span className="rounded-lg border border-emerald-500/35 bg-emerald-500/15 px-2 py-0.5 text-[10px] font-semibold text-emerald-300">
                {t.lyrics.customSavedBadge}
              </span>
            )}
          </div>
          <div className="flex items-center gap-2">
            {state?.hasCustomLyrics && (
              <button
                type="button"
                disabled={removingCustom}
                onClick={() => void handleRemoveCustom()}
                data-help={t.help.lyrRemoveCustom}
                className="flex items-center gap-1 rounded-lg border border-rose-500/30 bg-rose-500/10 px-2 py-1 text-[11px] text-rose-300 hover:bg-rose-500/20 disabled:opacity-50"
              >
                <Trash2 size={11} />
                <span>{t.lyrics.removeCustomBtn}</span>
              </button>
            )}
            <span className="font-mono-geist text-xs text-neutral-500">
              {lines.length} {lines.length === 1 ? t.lyrics.lineSingular : t.lyrics.linePlural}
            </span>
          </div>
        </div>

        {lines.length === 0 ? (
          <div
            className={`flex flex-col items-center justify-center rounded-xl border py-12 px-4 text-center ${
              state?.lyricsNotFound
                ? 'border-amber-400/35 bg-amber-500/[0.06]'
                : 'border-dashed border-white/10 bg-black/40'
            }`}
          >
            <Music2
              size={28}
              className={`mb-2 ${state?.lyricsNotFound ? 'text-amber-300' : 'text-neutral-600'}`}
            />
            <div
              className={`text-sm font-medium ${
                state?.lyricsNotFound ? 'text-amber-200' : 'text-neutral-400'
              }`}
            >
              {localizedNote || t.lyrics.emptyTitle}
            </div>
            <div className="mt-1 text-xs text-neutral-500">{t.lyrics.emptyHint}</div>
            {state?.lyricsNotFound && (
              <div className="mt-4 flex flex-wrap items-center gap-2">
                <button
                  type="button"
                  onClick={() => openLetrasSearch(state?.trackName, state?.artistName)}
                  className="flex items-center gap-1.5 rounded-xl border border-amber-400/45 bg-amber-400/15 px-3.5 py-2 text-xs font-semibold text-amber-200 hover:bg-amber-400/25"
                >
                  <ExternalLink size={13} />
                  <span>{lang === 'en' ? 'Search on Letras.mus.br' : 'Buscar no Letras.mus.br'}</span>
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setFinderTab('custom')
                    setSearchParams({ tab: 'custom' })
                  }}
                  data-help={t.help.notFoundPaste}
                  className="flex items-center gap-1.5 rounded-xl border border-amber-400/45 bg-amber-400 px-3.5 py-2 text-xs font-semibold text-black hover:bg-amber-300"
                >
                  <FileText size={13} />
                  <span>{t.lyrics.notFoundAlert.pasteBtn}</span>
                </button>
              </div>
            )}
          </div>
        ) : (
          <div className="max-h-[420px] space-y-1.5 overflow-y-auto pr-1">
            {lines.map((line, idx) => {
              const isCurrent = idx === activeIdx
              const isPast = activeIdx >= 0 && idx < activeIdx
              return (
                <div
                  key={`${idx}-${line.timeMs}`}
                  className={`flex items-center gap-3 rounded-xl px-3.5 py-2.5 transition-all duration-200 ${
                    isCurrent
                      ? 'border border-white/15 bg-white/[0.08] borda-neon'
                      : 'border border-transparent hover:bg-white/[0.03]'
                  }`}
                >
                  <span
                    className={`font-mono-geist text-xs shrink-0 ${
                      isCurrent ? 'texto-neon font-semibold' : 'text-neutral-600'
                    }`}
                  >
                    {fmtStamp(line.timeMs)}
                  </span>
                  <span
                    className={`text-sm ${
                      isCurrent
                        ? 'font-semibold text-white'
                        : isPast
                          ? 'text-neutral-500'
                          : 'text-neutral-300'
                    }`}
                  >
                    {line.text || '♪'}
                  </span>
                </div>
              )
            })}
          </div>
        )}
      </section>
    </div>
  )
}
