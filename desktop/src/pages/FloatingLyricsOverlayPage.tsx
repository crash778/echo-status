import { useEffect, useMemo, useRef, useState } from 'react'
import {
  DEFAULT_MUSIC_OVERLAY_CONFIG,
  buildLyricWordChunks,
  computeWordChunkIndex,
  findActiveLyricState,
  interpolatePlaybackMs,
  parseHexRgb,
  resolveFontStyle,
  type LyricLineInput,
  type MusicOverlayConfig,
} from '@/lib/musicOverlay'

interface FloatingHudState {
  trackId?: string
  isPlaying?: boolean
  trackName?: string
  currentLyric?: string
  nextLyric?: string
  lyrics?: LyricLineInput[]
  progressMs?: number
  durationMs?: number
  capturedAtMs?: number
  accentHex?: string
}

interface FloatingWordToken {
  id: number
  text: string
  bornAtMs: number
  goneAtMs: number
  xPct: number
  yOffsetPx: number
  scaleMul: number
}

interface RenderWordFrame {
  id: number
  text: string
  xPct: number
  topPx: number
  opacity: number
  scale: number
  active: boolean
}

// Slots horizontais equilibrados no terco superior da tela para evitar sobreposicao
const WORD_LANES_X = [48, 36, 61, 43, 56, 32, 65, 50]
const WORD_LANES_Y = [-8, 18, -22, 8, -14, 24, -4, 14]

export function FloatingLyricsOverlayPage() {
  const [cfg, setCfg] = useState<MusicOverlayConfig>(DEFAULT_MUSIC_OVERLAY_CONFIG)
  const [hud, setHud] = useState<FloatingHudState>({})
  const [beat, setBeat] = useState(0)
  const [renderWords, setRenderWords] = useState<RenderWordFrame[]>([])
  const [billboardText, setBillboardText] = useState('')
  const [nextArcText, setNextArcText] = useState('')
  const [billboardOpacity, setBillboardOpacity] = useState(0)

  const hudRef = useRef<FloatingHudState>({})
  const cfgRef = useRef<MusicOverlayConfig>(DEFAULT_MUSIC_OVERLAY_CONFIG)
  const wordsRef = useRef<FloatingWordToken[]>([])
  const lastTrackRef = useRef('')
  const lastLineRef = useRef(-1)
  const lastChunkRef = useRef(-1)
  const chunksRef = useRef<string[]>([])
  const laneCursorRef = useRef(0)
  const nextTokenIdRef = useRef(1)
  const lastLineTextRef = useRef('')
  const lineSwitchAtRef = useRef(0)

  useEffect(() => {
    document.documentElement.style.background = 'transparent'
    document.body.style.background = 'transparent'

    void window.electronAPI.musicOverlay.getStatus().then((st) => {
      if (st?.config) {
        cfgRef.current = st.config
        setCfg(st.config)
      }
      if (st?.state) {
        const s = st.state as FloatingHudState
        hudRef.current = s
        setHud(s)
      }
    })

    const offState = window.electronAPI.musicOverlay.onState((payload) => {
      const s = (payload || {}) as FloatingHudState
      hudRef.current = s
      setHud(s)
    })
    const offStatus = window.electronAPI.musicOverlay.onStatus((payload) => {
      if (payload?.config) {
        const c = payload.config as MusicOverlayConfig
        cfgRef.current = c
        setCfg(c)
      }
    })
    const offPulse = window.electronAPI.musicOverlay.onPulse((payload) => {
      setBeat(Math.max(0, Math.min(1, Number(payload?.beat || 0))))
    })

    return () => {
      offState()
      offStatus()
      offPulse()
    }
  }, [])

  useEffect(() => {
    const isPlaying = Boolean(hud.isPlaying && hud.trackName)
    if (!isPlaying) {
      wordsRef.current = []
      lastLineRef.current = -1
      lastChunkRef.current = -1
      setRenderWords([])
      setBillboardText('')
      setNextArcText('')
      setBillboardOpacity(0)
      return
    }

    let rafId = 0
    let active = true

    const frame = () => {
      if (!active) return
      const now = Date.now()
      const curHud = hudRef.current
      const curCfg = cfgRef.current
      const lines = Array.isArray(curHud.lyrics) ? curHud.lyrics : []
      const progMs = interpolatePlaybackMs(
        Number(curHud.progressMs || 0),
        Number(curHud.durationMs || 0),
        Boolean(curHud.isPlaying),
        Number(curHud.capturedAtMs || now),
        now,
      )

      const trackKey = String(curHud.trackId || curHud.trackName || '')
      if (trackKey !== lastTrackRef.current) {
        lastTrackRef.current = trackKey
        wordsRef.current = []
        lastLineRef.current = -1
        lastChunkRef.current = -1
        chunksRef.current = []
      }

      const lyrState = findActiveLyricState(lines, progMs)
      const fallbackText = (curHud.currentLyric || '').trim()
      const activeText = (lyrState.line?.text || (lines.length === 0 ? fallbackText : '')).trim()
      const nextText = (lyrState.nextLine?.text || (lines.length === 0 ? curHud.nextLyric || '' : '')).trim()

      if (curCfg.worldMode === 'floating') {
        if (activeText) {
          const lineIdx = lines.length > 0 ? lyrState.index : activeText.length
          if (lineIdx !== lastLineRef.current) {
            lastLineRef.current = lineIdx
            lastChunkRef.current = -1
            chunksRef.current = buildLyricWordChunks(activeText)
          }

          const chunks = chunksRef.current
          if (chunks.length > 0) {
            const startMs = lyrState.line?.timeMs ?? progMs
            const endMs = lyrState.line ? lyrState.endMs : progMs + 3200
            const activeChunk = computeWordChunkIndex(chunks.length, startMs, endMs, progMs)
            if (activeChunk > lastChunkRef.current) {
              if (activeChunk - lastChunkRef.current > 2) {
                lastChunkRef.current = activeChunk - 1
              }
              lastChunkRef.current += 1
              const chunkTxt = chunks[lastChunkRef.current] || ''
              if (chunkTxt) {
                for (const tok of wordsRef.current) {
                  if (tok.goneAtMs === 0) tok.goneAtMs = now
                }
                const lane = laneCursorRef.current % WORD_LANES_X.length
                laneCursorRef.current += 1
                wordsRef.current.push({
                  id: nextTokenIdRef.current++,
                  text: chunkTxt,
                  bornAtMs: now,
                  goneAtMs: 0,
                  xPct: WORD_LANES_X[lane],
                  yOffsetPx: WORD_LANES_Y[lane],
                  scaleMul: 0.96 + (lane % 3) * 0.05,
                })
                if (wordsRef.current.length > 10) {
                  wordsRef.current.shift()
                }
              }
            }
          }
        } else {
          for (const tok of wordsRef.current) {
            if (tok.goneAtMs === 0) tok.goneAtMs = now
          }
        }

        const nextFrames: RenderWordFrame[] = []
        const kept: FloatingWordToken[] = []
        for (const tok of wordsRef.current) {
          const ageSec = Math.max(0, (now - tok.bornAtMs) / 1000)
          const isCur = tok.goneAtMs === 0
          let alpha = Math.min(1, ageSec / 0.08)
          if (!isCur) {
            const k = (now - tok.goneAtMs) / 1350
            if (k >= 1) continue
            alpha *= 1 - k * k
          }
          kept.push(tok)

          const charRatio = Math.min(1, ageSec / 0.065)
          const charCount = Math.max(1, Math.ceil(tok.text.length * charRatio))
          const shown = tok.text.slice(0, charCount)
          const pop = 1 + 0.16 * Math.max(0, 1 - ageSec / 0.095)
          const driftUp = Math.min(ageSec * 14, 40)

          nextFrames.push({
            id: tok.id,
            text: shown,
            xPct: tok.xPct,
            topPx: tok.yOffsetPx - driftUp,
            opacity: Math.max(0, Math.min(1, alpha)),
            scale: tok.scaleMul * pop,
            active: isCur,
          })
        }
        wordsRef.current = kept
        setRenderWords(nextFrames)
      } else {
        if (activeText !== lastLineTextRef.current) {
          lastLineTextRef.current = activeText
          lineSwitchAtRef.current = now
        }
        const ageSec = Math.max(0, (now - lineSwitchAtRef.current) / 1000)
        setBillboardText(activeText)
        setNextArcText(nextText)
        setBillboardOpacity(activeText ? Math.min(1, ageSec / 0.14) : 0)
      }

      rafId = requestAnimationFrame(frame)
    }

    rafId = requestAnimationFrame(frame)
    return () => {
      active = false
      cancelAnimationFrame(rafId)
    }
  }, [hud.isPlaying, hud.trackName])

  const fontStyle = useMemo(() => resolveFontStyle(cfg.fontMode), [cfg.fontMode])
  const [ar, ag, ab] = useMemo(
    () => (cfg.useAccentColor ? parseHexRgb(hud.accentHex) : [16, 185, 129]),
    [cfg.useAccentColor, hud.accentHex],
  )
  const sizeMul = Math.max(0.6, Math.min(2, (cfg.lyricsSizePct || 115) / 100))
  const screenTopPct = Math.max(6, Math.min(45, cfg.lyricsTopPct || 16))
  // Janela cobre os 44% superiores da tela -> converte % da tela para % da faixa
  const topPct = Math.max(8, Math.min(76, Math.round((screenTopPct / 44) * 100)))
  const basePx = Math.round(30 * sizeMul)

  if (!hud.isPlaying || !hud.trackName) {
    return <div className="h-screen w-screen bg-transparent pointer-events-none select-none" />
  }

  return (
    <div className="relative h-screen w-screen overflow-hidden bg-transparent pointer-events-none select-none">
      {cfg.worldMode === 'floating' &&
        renderWords.map((w) => {
          const glowOpacity = cfg.lyricsGlow && w.active ? Math.min(0.85, 0.35 + beat * 0.48) : 0.25
          return (
            <div
              key={w.id}
              className="absolute whitespace-nowrap will-change-transform"
              style={{
                left: `${w.xPct}%`,
                top: `${topPct}%`,
                opacity: w.opacity,
                transform: `translate3d(-50%, ${w.topPx}px, 0) scale(${w.scale.toFixed(3)})`,
                fontFamily: fontStyle.fontFamily,
                fontStyle: fontStyle.fontStyle,
                fontWeight: fontStyle.fontWeight,
                fontSize: `${basePx}px`,
                color: w.active ? '#f9fafb' : '#b8bcc9',
                textShadow: w.active
                  ? `0 2px 10px rgba(0,0,0,0.92), 0 0 ${Math.round(14 + beat * 16)}px rgba(${ar},${ag},${ab},${glowOpacity})`
                  : '0 2px 8px rgba(0,0,0,0.85)',
              }}
            >
              {w.text}
            </div>
          )
        })}

      {cfg.worldMode !== 'floating' && billboardText && (
        <div
          className="absolute left-1/2 flex max-w-[78vw] flex-col items-center text-center transition-opacity duration-150"
          style={{
            top: `${topPct}%`,
            transform: 'translate3d(-50%, 0, 0)',
            opacity: billboardOpacity,
          }}
        >
          <div
            className="rounded-xl px-5 py-2.5"
            style={{
              backgroundColor: 'rgba(10, 12, 18, 0.72)',
              border: `1px solid rgba(${ar},${ag},${ab},${cfg.lyricsGlow ? 0.36 + beat * 0.42 : 0.32})`,
              boxShadow: cfg.lyricsGlow
                ? `0 6px 22px rgba(0,0,0,0.55), 0 0 ${Math.round(10 + beat * 14)}px rgba(${ar},${ag},${ab},0.28)`
                : '0 6px 20px rgba(0,0,0,0.55)',
              fontFamily: fontStyle.fontFamily,
              fontStyle: fontStyle.fontStyle,
              fontWeight: fontStyle.fontWeight,
              fontSize: `${Math.round(basePx * 0.85)}px`,
              color: '#f8fafc',
            }}
          >
            {billboardText}
          </div>

          {cfg.worldMode === 'skyarc' && nextArcText && (
            <div
              className="mt-2 truncate max-w-[68vw] text-neutral-300/80"
              style={{
                fontFamily: fontStyle.fontFamily,
                fontStyle: fontStyle.fontStyle,
                fontSize: `${Math.round(basePx * 0.62)}px`,
                textShadow: '0 2px 8px rgba(0,0,0,0.9)',
              }}
            >
              {nextArcText}
            </div>
          )}
        </div>
      )}
    </div>
  )
}
