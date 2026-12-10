export type WorldLyricsMode = 'floating' | 'billboard' | 'skyarc'
export type LyricsFontMode = 'antique' | 'script' | 'italic' | 'default'

export interface LyricLineInput {
  timeMs: number
  text: string
}

export interface MusicOverlayConfig {
  autoOpenOnGame: boolean
  showHudCard: boolean
  showFloatingLyrics: boolean
  clickThrough: boolean
  hudX: number
  hudY: number
  hudScale: number
  worldMode: WorldLyricsMode
  fontMode: LyricsFontMode
  lyricsSizePct: number
  lyricsTopPct: number
  lyricsGlow: boolean
  useAccentColor: boolean
}

export const DEFAULT_MUSIC_OVERLAY_CONFIG: MusicOverlayConfig = {
  autoOpenOnGame: false,
  showHudCard: true,
  showFloatingLyrics: true,
  clickThrough: false,
  hudX: 18,
  hudY: 24,
  hudScale: 110,
  worldMode: 'floating',
  fontMode: 'antique',
  lyricsSizePct: 115,
  lyricsTopPct: 16,
  lyricsGlow: true,
  useAccentColor: true,
}

function clampNum(v: unknown, min: number, max: number, fallback: number): number {
  const n = typeof v === 'number' ? v : Number(v)
  if (!Number.isFinite(n)) return fallback
  return Math.max(min, Math.min(max, Math.round(n)))
}

export function sanitizeMusicOverlayConfig(
  patch: Partial<MusicOverlayConfig> | null | undefined,
  prev: MusicOverlayConfig = DEFAULT_MUSIC_OVERLAY_CONFIG,
): MusicOverlayConfig {
  const p = patch || {}
  const worldMode: WorldLyricsMode =
    p.worldMode === 'floating' || p.worldMode === 'billboard' || p.worldMode === 'skyarc'
      ? p.worldMode
      : prev.worldMode
  const fontMode: LyricsFontMode =
    p.fontMode === 'antique' || p.fontMode === 'script' || p.fontMode === 'italic' || p.fontMode === 'default'
      ? p.fontMode
      : prev.fontMode

  return {
    autoOpenOnGame: typeof p.autoOpenOnGame === 'boolean' ? p.autoOpenOnGame : prev.autoOpenOnGame,
    showHudCard: typeof p.showHudCard === 'boolean' ? p.showHudCard : prev.showHudCard,
    showFloatingLyrics:
      typeof p.showFloatingLyrics === 'boolean' ? p.showFloatingLyrics : prev.showFloatingLyrics,
    clickThrough: typeof p.clickThrough === 'boolean' ? p.clickThrough : prev.clickThrough,
    hudX: clampNum(p.hudX, 0, 7680, prev.hudX),
    hudY: clampNum(p.hudY, 0, 4320, prev.hudY),
    hudScale: clampNum(p.hudScale, 70, 160, prev.hudScale),
    worldMode,
    fontMode,
    lyricsSizePct: clampNum(p.lyricsSizePct, 60, 200, prev.lyricsSizePct),
    lyricsTopPct: clampNum(p.lyricsTopPct, 6, 45, prev.lyricsTopPct),
    lyricsGlow: typeof p.lyricsGlow === 'boolean' ? p.lyricsGlow : prev.lyricsGlow,
    useAccentColor: typeof p.useAccentColor === 'boolean' ? p.useAccentColor : prev.useAccentColor,
  }
}

export function formatMediaAppLabel(rawSourceApp: string): string {
  const s = String(rawSourceApp || '').trim()
  if (!s) return 'Media Player'
  const low = s.toLowerCase()
  if (low.includes('spotify')) return 'Spotify'
  if (low.includes('apple') || low.includes('itunes')) return 'Apple Music'
  if (low.includes('tidal')) return 'Tidal'
  if (low.includes('deezer')) return 'Deezer'
  if (low.includes('youtube') || low.includes('ytmusic')) return 'YouTube Music'
  if (low.includes('msedge')) return 'Edge'
  if (low.includes('chrome')) return 'Chrome'
  if (low.includes('firefox')) return 'Firefox'
  if (low.includes('brave')) return 'Brave'
  if (low.includes('opera')) return 'Opera'
  if (low.includes('vlc')) return 'VLC'
  const base = s.split('!').pop() || s
  return base.replace(/\.exe$/i, '').slice(0, 24) || 'Media Player'
}

export function formatTrackClock(ms: number): string {
  const totalSec = Math.max(0, Math.floor((Number(ms) || 0) / 1000))
  const m = String(Math.floor(totalSec / 60)).padStart(2, '0')
  const s = String(totalSec % 60).padStart(2, '0')
  return `${m}:${s}`
}

export function interpolatePlaybackMs(
  progressMs: number,
  durationMs: number,
  isPlaying: boolean,
  capturedAtMs: number,
  nowMs: number,
): number {
  const base = Math.max(0, Number(progressMs) || 0)
  const dur = Math.max(0, Number(durationMs) || 0)
  if (!isPlaying) {
    return dur > 0 ? Math.min(base, dur) : base
  }
  const dt = Math.max(0, Math.min(2500, (Number(nowMs) || 0) - (Number(capturedAtMs) || 0)))
  const raw = base + dt
  return dur > 0 ? Math.min(raw, dur) : raw
}

export interface ActiveLyricState {
  index: number
  line: LyricLineInput | null
  nextIndex: number
  nextLine: LyricLineInput | null
  endMs: number
  lineProgress: number
}

export function findActiveLyricState(lines: LyricLineInput[], progMs: number): ActiveLyricState {
  if (!Array.isArray(lines) || lines.length === 0) {
    return { index: -1, line: null, nextIndex: -1, nextLine: null, endMs: 0, lineProgress: 0 }
  }

  const p = Math.max(0, Number(progMs) || 0)
  let lo = 0
  let hi = lines.length - 1
  let found = -1
  while (lo <= hi) {
    const mid = (lo + hi) >> 1
    if ((lines[mid]?.timeMs ?? 0) <= p) {
      found = mid
      lo = mid + 1
    } else {
      hi = mid - 1
    }
  }

  if (found < 0) {
    return {
      index: -1,
      line: null,
      nextIndex: 0,
      nextLine: lines[0] || null,
      endMs: lines[0]?.timeMs ?? 0,
      lineProgress: 0,
    }
  }

  const cur = lines[found]
  const next = found + 1 < lines.length ? lines[found + 1] : null
  const startMs = Math.max(0, cur.timeMs || 0)
  const endMs = next ? Math.max(startMs + 250, next.timeMs) : startMs + 4200
  const span = Math.max(250, endMs - startMs)
  const lineProgress = Math.max(0, Math.min(1, (p - startMs) / span))

  return {
    index: found,
    line: cur,
    nextIndex: next ? found + 1 : -1,
    nextLine: next,
    endMs,
    lineProgress,
  }
}

const SHORT_JOIN_WORDS = new Set([
  'a',
  'o',
  'e',
  'i',
  'u',
  'de',
  'do',
  'da',
  'no',
  'na',
  'em',
  'me',
  'te',
  'se',
  'que',
  'to',
  'in',
  'on',
  'at',
  'of',
  'it',
  'is',
  'be',
  'my',
  'ya',
  'yo',
  'tu',
  'la',
  'el',
  'lo',
  'en',
  'y',
])

export function buildLyricWordChunks(rawText: string): string[] {
  const cleaned = String(rawText || '')
    .replace(/♪/g, ' ')
    .replace(/\s+/g, ' ')
    .trim()
  if (!cleaned) return []

  const words = cleaned.split(' ').filter(Boolean)
  if (words.length <= 2) return words.length === 2 && cleaned.length <= 13 ? [cleaned] : words

  const chunks: string[] = []
  let buf: string[] = []
  for (let i = 0; i < words.length; i++) {
    const w = words[i]
    const prev = buf.join(' ')
    const candidate = prev ? `${prev} ${w}` : w
    const prevShort = buf.length > 0 && SHORT_JOIN_WORDS.has(buf[buf.length - 1].toLowerCase())

    if (buf.length === 0) {
      buf.push(w)
    } else if (
      buf.length < 2 ||
      prevShort ||
      (buf.length < 3 && candidate.length <= 13)
    ) {
      if (candidate.length <= 15) {
        buf.push(w)
      } else {
        chunks.push(prev)
        buf = [w]
      }
    } else {
      chunks.push(prev)
      buf = [w]
    }
  }
  if (buf.length > 0) chunks.push(buf.join(' '))
  return chunks
}

export function computeWordChunkIndex(
  chunkCount: number,
  lineStartMs: number,
  lineEndMs: number,
  progMs: number,
): number {
  if (chunkCount <= 0) return -1
  if (chunkCount === 1) return 0
  const dur = Math.max(250, lineEndMs - lineStartMs)
  const frac = Math.max(0, Math.min(0.9999, (progMs - lineStartMs) / dur))
  return Math.min(chunkCount - 1, Math.floor(frac * chunkCount))
}

export function splitLyricWords(rawText: string): string[] {
  return String(rawText || '')
    .replace(/♪/g, ' ')
    .replace(/\s+/g, ' ')
    .trim()
    .split(' ')
    .filter(Boolean)
}

export function parseHexRgb(hex: string | undefined): [number, number, number] {
  const clean = String(hex || '')
    .trim()
    .replace(/^#/, '')
  if (/^[0-9a-fA-F]{6}$/.test(clean)) {
    return [
      parseInt(clean.slice(0, 2), 16),
      parseInt(clean.slice(2, 4), 16),
      parseInt(clean.slice(4, 6), 16),
    ]
  }
  return [16, 185, 129]
}

export function resolveFontStyle(mode: LyricsFontMode): {
  fontFamily: string
  fontStyle: 'normal' | 'italic'
  fontWeight: number
} {
  if (mode === 'antique') {
    return {
      fontFamily: '"Palatino Linotype", "Book Antiqua", Georgia, serif',
      fontStyle: 'normal',
      fontWeight: 500,
    }
  }
  if (mode === 'script') {
    return {
      fontFamily: '"Gabriola", "Segoe Script", "Brush Script MT", Georgia, cursive',
      fontStyle: 'normal',
      fontWeight: 600,
    }
  }
  if (mode === 'italic') {
    return {
      fontFamily: 'Georgia, "Times New Roman", serif',
      fontStyle: 'italic',
      fontWeight: 500,
    }
  }
  return {
    fontFamily: '"Geist", "Segoe UI", system-ui, sans-serif',
    fontStyle: 'normal',
    fontWeight: 700,
  }
}
