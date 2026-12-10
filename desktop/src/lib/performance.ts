export {
  PTT_KEY_OPTIONS,
  clampMicGain,
  computeStreamEncodeProfile,
  formatCallDuration,
  formatRoomDisplayCode,
  generateCallRoomCode,
  getPttVirtualKey,
  normalizeRoomCodeInput,
  type PerfMode,
  type PttKeyOption,
  type StreamEncodeProfile,
} from '../../electron/perfCore'
import { clampMicGain, type PerfMode } from '../../electron/perfCore'

const PERF_MODE_KEY = 'echostatus.perf.mode'
const HIDE_PREVIEW_SHARE_KEY = 'echostatus.perf.hidePreviewOnShare'
const PTT_ENABLED_KEY = 'echostatus.voice.pttEnabled'
const PTT_KEY_KEY = 'echostatus.voice.pttKey'
const MIC_GAIN_KEY = 'echostatus.voice.micGain'

export function loadPerfMode(): PerfMode {
  try {
    const raw = localStorage.getItem(PERF_MODE_KEY)
    if (raw === 'game' || raw === 'balanced' || raw === 'quality') return raw
  } catch {
    // ignore storage errors
  }
  return 'balanced'
}

export function savePerfMode(mode: PerfMode): PerfMode {
  try {
    localStorage.setItem(PERF_MODE_KEY, mode)
    applyPerfModeToDocument(mode)
    window.dispatchEvent(new CustomEvent('echostatus-perf-changed', { detail: mode }))
  } catch {
    // ignore storage errors
  }
  return mode
}

export function applyPerfModeToDocument(mode: PerfMode): void {
  if (typeof document !== 'undefined' && document.documentElement) {
    document.documentElement.dataset.perf = mode
  }
}

export function loadHidePreviewOnShare(): boolean {
  try {
    const raw = localStorage.getItem(HIDE_PREVIEW_SHARE_KEY)
    if (raw === '0') return false
    if (raw === '1') return true
  } catch {
    // ignore
  }
  return true
}

export function saveHidePreviewOnShare(hide: boolean): boolean {
  try {
    localStorage.setItem(HIDE_PREVIEW_SHARE_KEY, hide ? '1' : '0')
    window.dispatchEvent(new Event('echostatus-perf-changed'))
  } catch {
    // ignore
  }
  return hide
}

export function loadPttSettings(): { enabled: boolean; keyCode: string; micGain: number } {
  let enabled = false
  let keyCode = 'KeyV'
  let micGain = 1
  try {
    enabled = localStorage.getItem(PTT_ENABLED_KEY) === '1'
    keyCode = localStorage.getItem(PTT_KEY_KEY) || 'KeyV'
    const g = Number(localStorage.getItem(MIC_GAIN_KEY))
    if (Number.isFinite(g)) micGain = clampMicGain(g)
  } catch {
    // ignore
  }
  return { enabled, keyCode, micGain }
}

export function savePttSettings(patch: { enabled?: boolean; keyCode?: string; micGain?: number }): void {
  try {
    if (typeof patch.enabled === 'boolean') {
      localStorage.setItem(PTT_ENABLED_KEY, patch.enabled ? '1' : '0')
    }
    if (typeof patch.keyCode === 'string' && patch.keyCode.trim()) {
      localStorage.setItem(PTT_KEY_KEY, patch.keyCode.trim())
    }
    if (typeof patch.micGain === 'number') {
      localStorage.setItem(MIC_GAIN_KEY, String(clampMicGain(patch.micGain)))
    }
  } catch {
    // ignore
  }
}
