export interface SoundPadItem {
  id: string
  label: string
  emoji: string
  builtin?: boolean
  customAudioData?: string
}

export const BUILTIN_SOUNDS: SoundPadItem[] = [
  { id: 'airhorn', label: 'Buzina', emoji: '📢', builtin: true },
  { id: 'boom', label: 'Vine Boom', emoji: '💥', builtin: true },
  { id: 'rimshot', label: 'Ba-Dum-Tss', emoji: '🥁', builtin: true },
  { id: 'levelup', label: 'GG / Vitória', emoji: '✨', builtin: true },
  { id: 'fail', label: 'Fail', emoji: '📉', builtin: true },
  { id: 'alert', label: 'Alerta', emoji: '🔔', builtin: true },
  { id: 'laser', label: 'Laser', emoji: '⚡', builtin: true },
  { id: 'clap', label: 'Palmas', emoji: '👏', builtin: true },
]

const STORAGE_CUSTOM_KEY = 'echostatus.soundboard.custom'
const STORAGE_VOL_KEY = 'echostatus.soundboard.volume'
const STORAGE_MUTE_KEY = 'echostatus.soundboard.muted'

let sharedAudioCtx: AudioContext | null = null

function getCtx(): AudioContext | null {
  try {
    if (!sharedAudioCtx) {
      sharedAudioCtx = new AudioContext()
    }
    if (sharedAudioCtx.state === 'suspended') {
      void sharedAudioCtx.resume().catch(() => {})
    }
    return sharedAudioCtx
  } catch {
    return null
  }
}

export function getSoundVolume(): number {
  try {
    const v = Number(localStorage.getItem(STORAGE_VOL_KEY))
    return Number.isFinite(v) ? Math.max(0, Math.min(1, v)) : 0.65
  } catch {
    return 0.65
  }
}

export function setSoundVolume(vol: number): void {
  try {
    localStorage.setItem(STORAGE_VOL_KEY, String(Math.max(0, Math.min(1, vol))))
    window.dispatchEvent(new Event('echostatus-prefs-changed'))
  } catch {
    // ignore
  }
}

export function isSoundMuted(): boolean {
  try {
    return localStorage.getItem(STORAGE_MUTE_KEY) === '1'
  } catch {
    return false
  }
}

export function setSoundMuted(muted: boolean): void {
  try {
    localStorage.setItem(STORAGE_MUTE_KEY, muted ? '1' : '0')
    window.dispatchEvent(new Event('echostatus-prefs-changed'))
  } catch {
    // ignore
  }
}

export function loadCustomSounds(): SoundPadItem[] {
  try {
    const raw = localStorage.getItem(STORAGE_CUSTOM_KEY)
    if (!raw) return []
    const parsed = JSON.parse(raw) as unknown
    if (!Array.isArray(parsed)) return []
    return parsed
      .filter(
        (x): x is SoundPadItem =>
          !!x &&
          typeof x === 'object' &&
          typeof (x as SoundPadItem).id === 'string' &&
          typeof (x as SoundPadItem).customAudioData === 'string',
      )
      .slice(0, 8)
  } catch {
    return []
  }
}

export function addCustomSound(label: string, customAudioData: string): SoundPadItem[] {
  const existing = loadCustomSounds()
  const cleanLabel = label.trim().slice(0, 24) || 'Som Custom'
  const item: SoundPadItem = {
    id: `custom_${Date.now().toString(36)}`,
    label: cleanLabel,
    emoji: '🔊',
    builtin: false,
    customAudioData,
  }
  const next = [item, ...existing].slice(0, 8)
  try {
    localStorage.setItem(STORAGE_CUSTOM_KEY, JSON.stringify(next))
    window.dispatchEvent(new Event('echostatus-prefs-changed'))
  } catch {
    // ignore quota error
  }
  return next
}

export function removeCustomSound(id: string): SoundPadItem[] {
  const next = loadCustomSounds().filter((x) => x.id !== id)
  try {
    localStorage.setItem(STORAGE_CUSTOM_KEY, JSON.stringify(next))
    window.dispatchEvent(new Event('echostatus-prefs-changed'))
  } catch {
    // ignore
  }
  return next
}

export function replaceCustomSounds(items: SoundPadItem[]): SoundPadItem[] {
  const clean = (Array.isArray(items) ? items : [])
    .filter(
      (x): x is SoundPadItem =>
        !!x &&
        typeof x === 'object' &&
        typeof x.id === 'string' &&
        typeof x.customAudioData === 'string',
    )
    .slice(0, 8)
  try {
    localStorage.setItem(STORAGE_CUSTOM_KEY, JSON.stringify(clean))
    window.dispatchEvent(new Event('echostatus-soundboard-updated'))
  } catch {
    // ignore quota error
  }
  return clean
}

function makeNoiseBuffer(ctx: AudioContext, durationSec: number): AudioBuffer {
  const len = Math.max(1, Math.floor(ctx.sampleRate * durationSec))
  const buf = ctx.createBuffer(1, len, ctx.sampleRate)
  const data = buf.getChannelData(0)
  for (let i = 0; i < len; i++) {
    data[i] = Math.random() * 2 - 1
  }
  return buf
}

let callAutoMuteActive = false
let callDuckScale = 0

export function setCallAudioDuck(active: boolean, duckPercent = 0): void {
  callAutoMuteActive = Boolean(active)
  const pct = Math.max(0, Math.min(50, Number(duckPercent) || 0))
  callDuckScale = pct / 100
}

export function getCallAudioDuckState(): { active: boolean; scale: number } {
  return { active: callAutoMuteActive, scale: callDuckScale }
}

export function playSoundEffect(soundIdOrDataUrl: string, forceUnmuted = false): void {
  if (!soundIdOrDataUrl) return
  if (!forceUnmuted && isSoundMuted()) return

  let vol = getSoundVolume()
  if (callAutoMuteActive && !forceUnmuted) {
    if (callDuckScale <= 0.005) return
    vol = vol * callDuckScale
  }
  if (vol <= 0.005) return

  if (soundIdOrDataUrl.startsWith('data:audio/')) {
    try {
      const a = new Audio(soundIdOrDataUrl)
      a.volume = vol
      void a.play().catch(() => {})
    } catch {
      // ignore invalid clip
    }
    return
  }

  const ctx = getCtx()
  if (!ctx) return
  const master = ctx.createGain()
  master.gain.value = vol
  master.connect(ctx.destination)
  const now = ctx.currentTime
  const id = soundIdOrDataUrl.toLowerCase()

  if (id === 'airhorn') {
    for (const freq of [392, 493.88, 587.33]) {
      const osc = ctx.createOscillator()
      const g = ctx.createGain()
      osc.type = 'sawtooth'
      osc.frequency.setValueAtTime(freq, now)
      g.gain.setValueAtTime(0.001, now)
      g.gain.exponentialRampToValueAtTime(0.18, now + 0.03)
      g.gain.setValueAtTime(0.18, now + 0.36)
      g.gain.exponentialRampToValueAtTime(0.001, now + 0.55)
      osc.connect(g).connect(master)
      osc.start(now)
      osc.stop(now + 0.56)
    }
    return
  }

  if (id === 'boom') {
    const osc = ctx.createOscillator()
    const g = ctx.createGain()
    osc.type = 'sine'
    osc.frequency.setValueAtTime(140, now)
    osc.frequency.exponentialRampToValueAtTime(34, now + 0.45)
    g.gain.setValueAtTime(0.7, now)
    g.gain.exponentialRampToValueAtTime(0.001, now + 0.72)
    osc.connect(g).connect(master)
    osc.start(now)
    osc.stop(now + 0.75)

    const noise = ctx.createBufferSource()
    noise.buffer = makeNoiseBuffer(ctx, 0.28)
    const ng = ctx.createGain()
    ng.gain.setValueAtTime(0.28, now)
    ng.gain.exponentialRampToValueAtTime(0.001, now + 0.25)
    noise.connect(ng).connect(master)
    noise.start(now)
    return
  }

  if (id === 'rimshot') {
    const hitSnare = (at: number, dur: number) => {
      const n = ctx.createBufferSource()
      n.buffer = makeNoiseBuffer(ctx, dur)
      const g = ctx.createGain()
      g.gain.setValueAtTime(0.32, at)
      g.gain.exponentialRampToValueAtTime(0.001, at + dur)
      n.connect(g).connect(master)
      n.start(at)
    }
    hitSnare(now, 0.1)
    hitSnare(now + 0.14, 0.1)
    const cym = ctx.createBufferSource()
    cym.buffer = makeNoiseBuffer(ctx, 0.48)
    const f = ctx.createBiquadFilter()
    f.type = 'highpass'
    f.frequency.value = 3200
    const cg = ctx.createGain()
    cg.gain.setValueAtTime(0.38, now + 0.29)
    cg.gain.exponentialRampToValueAtTime(0.001, now + 0.76)
    cym.connect(f).connect(cg).connect(master)
    cym.start(now + 0.29)
    return
  }

  if (id === 'levelup') {
    const notes = [523.25, 659.25, 783.99, 1046.5]
    notes.forEach((f, idx) => {
      const t0 = now + idx * 0.08
      const osc = ctx.createOscillator()
      const g = ctx.createGain()
      osc.type = 'triangle'
      osc.frequency.setValueAtTime(f, t0)
      g.gain.setValueAtTime(0.26, t0)
      g.gain.exponentialRampToValueAtTime(0.001, t0 + 0.22)
      osc.connect(g).connect(master)
      osc.start(t0)
      osc.stop(t0 + 0.24)
    })
    return
  }

  if (id === 'fail') {
    const notes = [349.23, 329.63, 311.13, 277.18]
    notes.forEach((f, idx) => {
      const t0 = now + idx * 0.22
      const osc = ctx.createOscillator()
      const g = ctx.createGain()
      osc.type = 'sawtooth'
      osc.frequency.setValueAtTime(f, t0)
      if (idx === 3) osc.frequency.linearRampToValueAtTime(245, t0 + 0.4)
      g.gain.setValueAtTime(0.2, t0)
      g.gain.exponentialRampToValueAtTime(0.001, t0 + (idx === 3 ? 0.46 : 0.2))
      osc.connect(g).connect(master)
      osc.start(t0)
      osc.stop(t0 + 0.48)
    })
    return
  }

  if (id === 'laser') {
    const osc = ctx.createOscillator()
    const g = ctx.createGain()
    osc.type = 'sawtooth'
    osc.frequency.setValueAtTime(1400, now)
    osc.frequency.exponentialRampToValueAtTime(150, now + 0.26)
    g.gain.setValueAtTime(0.25, now)
    g.gain.exponentialRampToValueAtTime(0.001, now + 0.27)
    osc.connect(g).connect(master)
    osc.start(now)
    osc.stop(now + 0.28)
    return
  }

  if (id === 'clap') {
    for (let i = 0; i < 6; i++) {
      const t0 = now + i * 0.085 + (i % 2) * 0.015
      const n = ctx.createBufferSource()
      n.buffer = makeNoiseBuffer(ctx, 0.07)
      const f = ctx.createBiquadFilter()
      f.type = 'bandpass'
      f.frequency.value = 1450
      const g = ctx.createGain()
      g.gain.setValueAtTime(0.32, t0)
      g.gain.exponentialRampToValueAtTime(0.001, t0 + 0.07)
      n.connect(f).connect(g).connect(master)
      n.start(t0)
    }
    return
  }

  // alert (padrao)
  for (const [offset, freq] of [
    [0, 880],
    [0.12, 1174.66],
  ]) {
    const osc = ctx.createOscillator()
    const g = ctx.createGain()
    osc.type = 'sine'
    osc.frequency.setValueAtTime(freq, now + offset)
    g.gain.setValueAtTime(0.25, now + offset)
    g.gain.exponentialRampToValueAtTime(0.001, now + offset + 0.16)
    osc.connect(g).connect(master)
    osc.start(now + offset)
    osc.stop(now + offset + 0.18)
  }
}
