export type PerfMode = 'game' | 'balanced' | 'quality'

export interface StreamEncodeProfile {
  maxWidth?: number
  maxHeight?: number
  maxFramerate: number
  maxBitrateBps: number
  degradationPreference: 'maintain-framerate' | 'balanced' | 'maintain-resolution'
}

export interface PttKeyOption {
  code: string
  vk: number
  label: string
}

export const PTT_KEY_OPTIONS: PttKeyOption[] = [
  { code: 'KeyV', vk: 0x56, label: 'V' },
  { code: 'KeyT', vk: 0x54, label: 'T' },
  { code: 'KeyB', vk: 0x42, label: 'B' },
  { code: 'KeyG', vk: 0x47, label: 'G' },
  { code: 'CapsLock', vk: 0x14, label: 'Caps Lock' },
  { code: 'F9', vk: 0x78, label: 'F9' },
  { code: 'F10', vk: 0x79, label: 'F10' },
  { code: 'Mouse4', vk: 0x05, label: 'Mouse Lateral 4' },
  { code: 'Mouse5', vk: 0x06, label: 'Mouse Lateral 5' },
  { code: 'AltLeft', vk: 0xa4, label: 'Alt Esquerdo' },
]

export function getPttVirtualKey(code: string): number {
  const found = PTT_KEY_OPTIONS.find((k) => k.code === code)
  return found ? found.vk : 0x56
}

export function clampMicGain(val: number): number {
  if (!Number.isFinite(val)) return 1
  return Math.round(Math.max(0, Math.min(2, val)) * 100) / 100
}

export function formatCallDuration(sec: number): string {
  const total = Math.max(0, Math.floor(sec))
  const h = Math.floor(total / 3600)
  const m = Math.floor((total % 3600) / 60)
  const s = total % 60
  if (h > 0) {
    return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
  }
  return `${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
}

const ROOM_CODE_ALPHABET = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789'

export function generateCallRoomCode(): string {
  let suffix = ''
  for (let i = 0; i < 6; i++) {
    const idx = Math.floor(Math.random() * ROOM_CODE_ALPHABET.length)
    suffix += ROOM_CODE_ALPHABET[idx]
  }
  return `echo-${suffix.toLowerCase()}`
}

export function formatRoomDisplayCode(roomCode: string): string {
  return String(roomCode || 'geral')
    .trim()
    .replace(/^#/, '')
    .toUpperCase()
}

export function normalizeRoomCodeInput(raw: string): string {
  return String(raw || '')
    .trim()
    .toLowerCase()
    .replace(/^#/, '')
    .replace(/[^a-z0-9_-]/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 40)
}

export function computeStreamEncodeProfile(
  perfMode: PerfMode,
  requestedQuality: '720p' | '1080p' | 'native',
  requestedFps: 30 | 60,
): StreamEncodeProfile {
  if (perfMode === 'game') {
    return {
      maxWidth: 1280,
      maxHeight: 720,
      maxFramerate: 30,
      maxBitrateBps: 1_500_000,
      degradationPreference: 'maintain-framerate',
    }
  }
  if (perfMode === 'balanced') {
    const maxFramerate = requestedFps === 60 ? 45 : 30
    const dims =
      requestedQuality === '720p'
        ? { maxWidth: 1280, maxHeight: 720 }
        : { maxWidth: 1920, maxHeight: 1080 }
    return {
      ...dims,
      maxFramerate,
      maxBitrateBps: requestedQuality === '720p' ? 2_000_000 : 2_800_000,
      degradationPreference: 'balanced',
    }
  }
  const dims =
    requestedQuality === '720p'
      ? { maxWidth: 1280, maxHeight: 720 }
      : requestedQuality === '1080p'
        ? { maxWidth: 1920, maxHeight: 1080 }
        : {}
  return {
    ...dims,
    maxFramerate: requestedFps,
    maxBitrateBps: requestedFps === 60 ? 5_000_000 : 3_200_000,
    degradationPreference: 'maintain-resolution',
  }
}
