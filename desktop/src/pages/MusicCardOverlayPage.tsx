import { useEffect, useMemo, useRef, useState } from 'react'
import { Lock, Minus, Pause, Play, Plus, SkipBack, SkipForward, X } from 'lucide-react'
import { api } from '@/lib/api'
import {
  DEFAULT_MUSIC_OVERLAY_CONFIG,
  computeWordChunkIndex,
  findActiveLyricState,
  formatMediaAppLabel,
  formatTrackClock,
  interpolatePlaybackMs,
  parseHexRgb,
  resolveFontStyle,
  splitLyricWords,
  type LyricLineInput,
  type MusicOverlayConfig,
} from '@/lib/musicOverlay'

interface MusicHudState {
  trackId?: string
  isPlaying?: boolean
  trackName?: string
  artistName?: string
  albumName?: string
  sourceApp?: string
  artworkUrl?: string
  currentLyric?: string
  nextLyric?: string
  lyrics?: LyricLineInput[]
  progressMs?: number
  durationMs?: number
  capturedAtMs?: number
  accentHex?: string
  gameDetected?: boolean
  activeGameName?: string
}

type PulseLevels = {
  beat: number
  bass: number
  mid: number
  vocal: number
  flux: number
  silent: boolean
}

const ZERO_PULSE: PulseLevels = {
  beat: 0,
  bass: 0,
  mid: 0,
  vocal: 0,
  flux: 0,
  silent: true,
}

export function MusicCardOverlayPage() {
  const [cfg, setCfg] = useState<MusicOverlayConfig>(DEFAULT_MUSIC_OVERLAY_CONFIG)
  const [hud, setHud] = useState<MusicHudState>({})
  const [pulse, setPulse] = useState<PulseLevels>(ZERO_PULSE)
  const [liveProgMs, setLiveProgMs] = useState(0)
  const [marqueeOffsetPx, setMarqueeOffsetPx] = useState(0)

  const titleOuterRef = useRef<HTMLDivElement | null>(null)
  const titleTextRef = useRef<HTMLSpanElement | null>(null)
  const marqueeClockRef = useRef<number>(Date.now())
  const lyricStripRef = useRef<HTMLDivElement | null>(null)
  const activeWordRef = useRef<HTMLSpanElement | null>(null)

  useEffect(() => {
    document.documentElement.style.background = 'transparent'
    document.body.style.background = 'transparent'

    void window.electronAPI.musicOverlay.getStatus().then((st) => {
      if (st?.config) setCfg(st.config)
      if (st?.state) setHud(st.state as MusicHudState)
    })

    const offState = window.electronAPI.musicOverlay.onState((payload) => {
      setHud((payload || {}) as MusicHudState)
    })
    const offStatus = window.electronAPI.musicOverlay.onStatus((payload) => {
      if (payload?.config) {
        setCfg(payload.config as MusicOverlayConfig)
      }
    })
    return () => {
      offState()
      offStatus()
    }
  }, [])

  useEffect(() => {
    marqueeClockRef.current = Date.now()
    setMarqueeOffsetPx(0)
  }, [hud.trackName])

  useEffect(() => {
    if (!hud.isPlaying || !hud.trackName) {
      setLiveProgMs(Math.max(0, Number(hud.progressMs || 0)))
      setPulse(ZERO_PULSE)
      window.electronAPI.musicOverlay.syncPulse(ZERO_PULSE)
      return
    }

    let cancelled = false
    const pollPulse = async () => {
      try {
        const res = await api.getMediaPulse()
        if (!cancelled && res.ok) {
          const next: PulseLevels = {
            beat: res.data.beat || 0,
            bass: res.data.bass || 0,
            mid: res.data.mid || 0,
            vocal: res.data.vocal || 0,
            flux: res.data.flux || 0,
            silent: Boolean(res.data.silent),
          }
          setPulse(next)
          window.electronAPI.musicOverlay.syncPulse(next)
        }
      } catch {
        // ignore transient bridge error
      }
    }
    void pollPulse()
    const pulseTimer = setInterval(() => void pollPulse(), 55)

    let rafId = 0
    const tick = () => {
      if (cancelled) return
      const now = Date.now()
      const nextMs = interpolatePlaybackMs(
        Number(hud.progressMs || 0),
        Number(hud.durationMs || 0),
        Boolean(hud.isPlaying),
        Number(hud.capturedAtMs || now),
        now,
      )
      setLiveProgMs(nextMs)

      const outerW = titleOuterRef.current?.clientWidth || 0
      const textW = titleTextRef.current?.scrollWidth || 0
      if (textW > outerW + 4 && outerW > 20) {
        const over = textW - outerW + 6
        const holdS = 1.5
        const holdE = 1.15
        const moveD = Math.max(1.2, over / 26)
        const cyc = holdS + moveD + holdE
        const elapsed = ((now - marqueeClockRef.current) / 1000) % cyc
        if (elapsed < holdS) setMarqueeOffsetPx(0)
        else if (elapsed < holdS + moveD) setMarqueeOffsetPx(over * ((elapsed - holdS) / moveD))
        else setMarqueeOffsetPx(over)
      } else {
        setMarqueeOffsetPx(0)
      }

      rafId = requestAnimationFrame(tick)
    }
    rafId = requestAnimationFrame(tick)

    return () => {
      cancelled = true
      clearInterval(pulseTimer)
      cancelAnimationFrame(rafId)
    }
  }, [hud.isPlaying, hud.trackName, hud.progressMs, hud.durationMs, hud.capturedAtMs])

  const sc = Math.max(0.65, Math.min(1.6, (cfg.hudScale || 110) / 100))
  const hasTrack = Boolean(hud.trackName)
  const durationMs = Math.max(0, Number(hud.durationMs || 0))
  const progressPct = durationMs > 0 ? Math.max(0, Math.min(100, (liveProgMs / durationMs) * 100)) : 0

  const lyricState = useMemo(
    () => findActiveLyricState(hud.lyrics || [], liveProgMs),
    [hud.lyrics, liveProgMs],
  )
  const lyricText = (lyricState.line?.text || (hud.lyrics?.length ? '' : hud.currentLyric) || '').trim()
  const lyricWords = useMemo(() => splitLyricWords(lyricText), [lyricText])
  const activeWordIdx = useMemo(() => {
    if (lyricWords.length === 0) return -1
    const startMs = lyricState.line?.timeMs ?? Math.max(0, liveProgMs - 1000)
    const endMs = lyricState.line ? lyricState.endMs : startMs + 3200
    return computeWordChunkIndex(lyricWords.length, startMs, endMs, liveProgMs)
  }, [lyricWords.length, lyricState.line, lyricState.endMs, liveProgMs])

  useEffect(() => {
    const strip = lyricStripRef.current
    const wordEl = activeWordRef.current
    if (!strip || !wordEl) return
    if (strip.scrollWidth <= strip.clientWidth + 2) {
      strip.scrollLeft = 0
      return
    }
    const target = Math.max(
      0,
      Math.min(
        strip.scrollWidth - strip.clientWidth,
        wordEl.offsetLeft + wordEl.offsetWidth * 0.5 - strip.clientWidth * 0.55,
      ),
    )
    strip.scrollLeft = target
  }, [activeWordIdx, lyricText])

  const lyricFont = useMemo(() => resolveFontStyle(cfg.fontMode), [cfg.fontMode])
  const [ar, ag, ab] = useMemo(
    () => (cfg.useAccentColor ? parseHexRgb(hud.accentHex) : [16, 185, 129]),
    [cfg.useAccentColor, hud.accentHex],
  )
  const borderAlpha = !cfg.clickThrough
    ? 0.85
    : hasTrack
      ? Math.min(0.75, 0.29 + pulse.beat * 0.32)
      : 0.22
  const glowPx = Math.round((7 + pulse.beat * 10) * sc)

  const bands = useMemo(() => {
    const raw = [pulse.bass, pulse.mid, pulse.vocal, pulse.flux]
    const active = hasTrack && hud.isPlaying
    if (!active) return [0.18, 0.18, 0.18, 0.18]
    if (pulse.silent || raw.every((v) => v < 0.02)) {
      const t = liveProgMs / 320
      return [
        0.24 + 0.36 * Math.abs(Math.sin(t)),
        0.24 + 0.44 * Math.abs(Math.sin(t + 1.1)),
        0.24 + 0.40 * Math.abs(Math.sin(t + 2.2)),
        0.22 + 0.35 * Math.abs(Math.sin(t + 3.1)),
      ]
    }
    return raw.map((v) => Math.max(0.18, Math.min(1, 0.2 + v * 0.85)))
  }, [hasTrack, hud.isPlaying, liveProgMs, pulse.bass, pulse.flux, pulse.mid, pulse.silent, pulse.vocal])

  const sendMedia = (cmd: 'prev' | 'playpause' | 'next') => {
    void api.sendMediaControl(cmd)
  }

  const pad = Math.round(10 * sc)
  const covSz = Math.round(48 * sc)
  const rad = Math.round(12 * sc)
  const eqH = Math.round(16 * sc)
  const btnSz = Math.round(19 * sc)
  const subLabel = hasTrack
    ? `${hud.artistName ? `${hud.artistName}  ·  ` : ''}${formatMediaAppLabel(hud.sourceApp || '')}`
    : 'Toque uma musica para iniciar'
  const fallbackBottomInfo = hasTrack
    ? `${hud.trackName}${hud.artistName ? `  ·  ${hud.artistName}` : ''}`
    : 'Aguardando reproducao...'

  return (
    <div className="h-screen w-screen overflow-hidden select-none bg-transparent p-[3px]">
      <div
        className={`${!cfg.clickThrough ? 'app-drag' : ''} relative flex h-full w-full flex-col justify-between overflow-hidden text-white`}
        style={{
          borderRadius: `${rad}px`,
          backgroundColor: 'rgba(14, 15, 22, 0.86)',
          backdropFilter: 'blur(12px)',
          WebkitBackdropFilter: 'blur(12px)',
          border: `${!cfg.clickThrough ? '1.5px' : '1px'} solid rgba(${ar}, ${ag}, ${ab}, ${borderAlpha})`,
          boxShadow: `0 ${Math.round(5 * sc)}px ${glowPx + 10}px rgba(0, 0, 0, 0.65)`,
          padding: `${pad}px ${pad}px ${Math.round(5 * sc)}px ${pad}px`,
        }}
      >
        {!cfg.clickThrough && (
          <div className="app-no-drag absolute right-1.5 top-1 z-20 flex items-center gap-0.5 rounded-md border border-white/15 bg-black/85 px-1 py-0.5 text-[9px] text-neutral-300 shadow">
            <span
              className="app-drag cursor-grab active:cursor-grabbing px-1 text-[8px] font-semibold uppercase tracking-wider text-emerald-300/90 select-none"
              title="Arraste qualquer área livre do card para mover"
            >
              ⋮⋮ Mover
            </span>
            <button
              type="button"
              onClick={() =>
                void window.electronAPI.musicOverlay.updateConfig({ hudScale: Math.max(70, cfg.hudScale - 10) })
              }
              className="rounded p-0.5 hover:bg-white/15 hover:text-white"
              title="Diminuir card"
            >
              <Minus size={10} />
            </button>
            <span className="px-0.5 font-mono-geist text-[8px] text-neutral-300">{cfg.hudScale}%</span>
            <button
              type="button"
              onClick={() =>
                void window.electronAPI.musicOverlay.updateConfig({ hudScale: Math.min(160, cfg.hudScale + 10) })
              }
              className="rounded p-0.5 hover:bg-white/15 hover:text-white"
              title="Aumentar card"
            >
              <Plus size={10} />
            </button>
            <button
              type="button"
              onClick={() => void window.electronAPI.musicOverlay.setClickThrough(true)}
              className="rounded p-0.5 text-amber-300 hover:bg-amber-500/20"
              title="Travar cliques no jogo (Alt+Shift+U)"
            >
              <Lock size={10} />
            </button>
            <button
              type="button"
              onClick={() => void window.electronAPI.musicOverlay.toggle(false)}
              className="rounded p-0.5 text-red-300 hover:bg-red-500/30 hover:text-white"
              title="Fechar Media Player (Alt+Shift+K)"
            >
              <X size={11} />
            </button>
          </div>
        )}

        {/* Bloco superior identico ao render_hud_card do Irineu Hub */}
        <div className="flex items-start" style={{ gap: `${pad}px` }}>
          <div
            className="shrink-0 overflow-hidden flex items-center justify-center"
            style={{
              width: `${covSz}px`,
              height: `${covSz}px`,
              borderRadius: `${Math.round(7 * sc)}px`,
              border: '1px solid rgba(255,255,255,0.12)',
              backgroundColor: 'rgba(18, 20, 30, 0.95)',
            }}
          >
            {hud.artworkUrl ? (
              <img src={hud.artworkUrl} alt="" className="h-full w-full object-cover" draggable={false} />
            ) : (
              <svg
                viewBox="0 0 48 48"
                className={hasTrack && hud.isPlaying ? 'h-full w-full animate-spin' : 'h-full w-full'}
                style={{ animationDuration: '4.5s' }}
              >
                <circle
                  cx="24"
                  cy="24"
                  r="20"
                  fill="rgb(24,26,36)"
                  stroke={`rgba(${ar},${ag},${ab},0.55)`}
                  strokeWidth="1.4"
                />
                <circle cx="24" cy="24" r="14" fill="none" stroke="rgba(255,255,255,0.08)" strokeWidth="1" />
                <circle cx="24" cy="24" r="6" fill={`rgba(${ar},${ag},${ab},0.9)`} />
                <circle cx="24" cy="24" r="2.2" fill="rgb(14,15,22)" />
              </svg>
            )}
          </div>

          <div className="min-w-0 flex-1 flex flex-col justify-between" style={{ height: `${covSz}px` }}>
            <div className="flex items-center justify-between" style={{ gap: `${Math.round(8 * sc)}px` }}>
              <div ref={titleOuterRef} className="min-w-0 flex-1 overflow-hidden">
                <span
                  ref={titleTextRef}
                  className="inline-block whitespace-nowrap font-semibold"
                  style={{
                    color: 'rgb(244, 246, 252)',
                    fontSize: `${Math.max(12, Math.round(15.5 * sc))}px`,
                    lineHeight: 1.15,
                    transform: `translate3d(-${marqueeOffsetPx}px, 0, 0)`,
                  }}
                >
                  {hasTrack ? hud.trackName : 'Media Player'}
                </span>
              </div>

              <div
                className="flex shrink-0 items-center"
                style={{ height: `${eqH}px`, gap: `${Math.max(1.5, 1.7 * sc)}px` }}
              >
                {bands.map((val, idx) => (
                  <span
                    key={idx}
                    className="block rounded-full transition-[height] duration-75"
                    style={{
                      width: `${Math.max(2, 2.5 * sc)}px`,
                      height: `${Math.max(3, val * eqH)}px`,
                      backgroundColor: `rgb(${ar},${ag},${ab})`,
                    }}
                  />
                ))}
              </div>
            </div>

            <div className="flex items-center justify-between" style={{ gap: `${Math.round(6 * sc)}px` }}>
              <div
                className="min-w-0 flex-1 truncate"
                style={{
                  color: 'rgba(170, 176, 192, 0.92)',
                  fontSize: `${Math.max(10, Math.round(12.5 * sc))}px`,
                  lineHeight: 1.15,
                }}
              >
                {subLabel}
              </div>

              {!cfg.clickThrough ? (
                <div className="app-no-drag flex shrink-0 items-center" style={{ gap: `${Math.round(4 * sc)}px` }}>
                  <button
                    type="button"
                    onClick={() => sendMedia('prev')}
                    className="flex items-center justify-center text-neutral-100 transition-colors hover:brightness-125"
                    style={{
                      width: `${btnSz}px`,
                      height: `${btnSz}px`,
                      borderRadius: `${Math.round(5 * sc)}px`,
                      backgroundColor: 'rgba(34, 36, 48, 0.85)',
                    }}
                    title="Anterior"
                  >
                    <SkipBack size={Math.round(11 * sc)} />
                  </button>
                  <button
                    type="button"
                    onClick={() => sendMedia('playpause')}
                    className="flex items-center justify-center text-white transition-colors hover:brightness-110"
                    style={{
                      width: `${btnSz}px`,
                      height: `${btnSz}px`,
                      borderRadius: `${Math.round(5 * sc)}px`,
                      backgroundColor: `rgba(${ar}, ${ag}, ${ab}, 0.78)`,
                    }}
                    title="Play / Pause"
                  >
                    {hud.isPlaying ? <Pause size={Math.round(12 * sc)} /> : <Play size={Math.round(12 * sc)} />}
                  </button>
                  <button
                    type="button"
                    onClick={() => sendMedia('next')}
                    className="flex items-center justify-center text-neutral-100 transition-colors hover:brightness-125"
                    style={{
                      width: `${btnSz}px`,
                      height: `${btnSz}px`,
                      borderRadius: `${Math.round(5 * sc)}px`,
                      backgroundColor: 'rgba(34, 36, 48, 0.85)',
                    }}
                    title="Proxima"
                  >
                    <SkipForward size={Math.round(11 * sc)} />
                  </button>
                </div>
              ) : (
                hasTrack &&
                durationMs > 0 && (
                  <span
                    className="shrink-0 font-mono-geist"
                    style={{
                      color: 'rgba(155, 162, 180, 0.88)',
                      fontSize: `${Math.max(9, Math.round(11 * sc))}px`,
                      lineHeight: 1.1,
                    }}
                  >
                    {formatTrackClock(liveProgMs)} / {formatTrackClock(durationMs)}
                  </span>
                )
              )}
            </div>
          </div>
        </div>

        {/* Faixa de Letra Karaoke completa com destaque em pilula na palavra ativa */}
        <div
          ref={lyricStripRef}
          className="w-full overflow-hidden whitespace-nowrap flex items-center"
          style={{
            height: `${Math.round(24 * sc)}px`,
            marginTop: `${Math.round(2 * sc)}px`,
          }}
        >
          {lyricWords.length > 0 ? (
            <div className="inline-flex items-center" style={{ gap: `${Math.round(5 * sc)}px` }}>
              {lyricWords.map((word, idx) => {
                const isActive = idx === activeWordIdx
                const isSung = idx <= activeWordIdx
                return (
                  <span
                    key={`${idx}-${word}`}
                    ref={isActive ? activeWordRef : undefined}
                    className="inline-block transition-colors duration-100"
                    style={{
                      fontFamily: lyricFont.fontFamily,
                      fontStyle: lyricFont.fontStyle,
                      fontWeight: lyricFont.fontWeight,
                      fontSize: `${Math.max(13, Math.round(16 * sc))}px`,
                      lineHeight: 1.15,
                      color: isSung ? 'rgba(246, 244, 240, 1)' : 'rgba(246, 244, 240, 0.48)',
                      backgroundColor: isActive ? `rgba(${ar}, ${ag}, ${ab}, 0.35)` : 'transparent',
                      borderRadius: `${Math.round(5 * sc)}px`,
                      padding: isActive ? `0 ${Math.round(4 * sc)}px` : '0 1px',
                      textShadow: '0 1px 4px rgba(0, 0, 0, 0.9)',
                    }}
                  >
                    {word}
                  </span>
                )
              })}
            </div>
          ) : (
            <span
              className="truncate"
              style={{
                fontFamily: lyricFont.fontFamily,
                fontStyle: lyricFont.fontStyle,
                color: 'rgba(162, 168, 184, 0.74)',
                fontSize: `${Math.max(11, Math.round(13.5 * sc))}px`,
              }}
            >
              {fallbackBottomInfo}
            </span>
          )}
        </div>

        {/* Barra de progresso recuada */}
        <div
          className="w-full overflow-hidden"
          style={{
            height: `${Math.max(2, Math.round(2.8 * sc))}px`,
            borderRadius: `${Math.round(2 * sc)}px`,
            backgroundColor: 'rgba(52, 56, 70, 0.47)',
            marginTop: `${Math.round(3 * sc)}px`,
          }}
        >
          <div
            className="h-full transition-[width] duration-100"
            style={{
              width: `${progressPct}%`,
              borderRadius: `${Math.round(2 * sc)}px`,
              backgroundColor: `rgba(${ar}, ${ag}, ${ab}, 0.96)`,
            }}
          />
        </div>
      </div>
    </div>
  )
}
