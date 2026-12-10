import type { ThemeConfig } from '@/types/echo'

export interface PresetDescriptor {
  key: string
  name: string
  description: string
  accentHex: string
  secondaryHex: string
  backgroundHex: string
  rgbMode?: boolean
}

export const ECHO_PRESETS: PresetDescriptor[] = [
  {
    key: 'obsidian',
    name: 'Obsidian Dark',
    description: 'Preto puro #000000 estilizado com brilho esmeralda sutil.',
    accentHex: '#FFFFFF',
    secondaryHex: '#22C55E',
    backgroundHex: '#000000',
  },
  {
    key: 'discord',
    name: 'Discord Dark',
    description: 'Azul blurple classico integrado ao tema escuro.',
    accentHex: '#5865F2',
    secondaryHex: '#00D4AA',
    backgroundHex: '#090A10',
  },
  {
    key: 'spotify',
    name: 'Spotify Neon',
    description: 'Verde vibrante focado em musica ao vivo.',
    accentHex: '#1DB954',
    secondaryHex: '#1ED760',
    backgroundHex: '#040B06',
  },
  {
    key: 'cyberpunk',
    name: 'Cyberpunk',
    description: 'Magenta neon com ciano eletrico de alto contraste.',
    accentHex: '#FF2E93',
    secondaryHex: '#00F5D4',
    backgroundHex: '#070212',
  },
  {
    key: 'crimson',
    name: 'Crimson Dark',
    description: 'Carmesim intenso com detalhes ambar.',
    accentHex: '#FF3B5C',
    secondaryHex: '#FF9E00',
    backgroundHex: '#0C0406',
  },
  {
    key: 'rgb',
    name: 'Gamer RGB (Arco-iris)',
    description: 'Ciclo continuo em espectros neon dinamicos.',
    accentHex: '#00E5FF',
    secondaryHex: '#FF4DFF',
    backgroundHex: '#05070B',
    rgbMode: true,
  },
]

function hexToRgbTuple(hex: string): [number, number, number] {
  const clean = (hex || '#22C55E').replace('#', '').trim()
  const full = clean.length === 3
    ? clean.split('').map((c) => c + c).join('')
    : clean.padEnd(6, '0').slice(0, 6)
  const n = parseInt(full, 16)
  if (Number.isNaN(n)) return [34, 197, 94]
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255]
}

function hslToRgb(h: number, s: number, l: number): [number, number, number] {
  const c = (1 - Math.abs(2 * l - 1)) * s
  const x = c * (1 - Math.abs(((h / 60) % 2) - 1))
  const m = l - c / 2
  let r = 0
  let g = 0
  let b = 0
  if (h < 60) [r, g, b] = [c, x, 0]
  else if (h < 120) [r, g, b] = [x, c, 0]
  else if (h < 180) [r, g, b] = [0, c, x]
  else if (h < 240) [r, g, b] = [0, x, c]
  else if (h < 300) [r, g, b] = [x, 0, c]
  else [r, g, b] = [c, 0, x]
  return [
    Math.round((r + m) * 255),
    Math.round((g + m) * 255),
    Math.round((b + m) * 255),
  ]
}

export function applyEchoThemeToDocument(cfg: ThemeConfig | undefined, rgbDeg = 0) {
  if (!cfg || typeof document === 'undefined') return
  const root = document.documentElement

  let rgb: [number, number, number]
  let secondaryHex = cfg.SecondaryHex || '#22C55E'
  if (cfg.RgbMode) {
    rgb = hslToRgb(((rgbDeg % 360) + 360) % 360, 0.9, 0.56)
    secondaryHex = `rgb(${rgb[0]}, ${rgb[1]}, ${rgb[2]})`
  } else {
    const candidate =
      cfg.AccentHex && cfg.AccentHex.toUpperCase() !== '#FFFFFF'
        ? cfg.AccentHex
        : cfg.SecondaryHex || '#22C55E'
    rgb = hexToRgbTuple(candidate)
    secondaryHex = candidate
  }

  root.style.setProperty('--echo-accent', cfg.AccentHex || '#FFFFFF')
  root.style.setProperty('--echo-secondary', secondaryHex)
  root.style.setProperty('--echo-neon-rgb', `${rgb[0]}, ${rgb[1]}, ${rgb[2]}`)
  root.style.setProperty('--echo-bloom-1', `rgba(${rgb[0]}, ${rgb[1]}, ${rgb[2]}, 0.16)`)
  root.style.setProperty('--echo-bloom-3', `rgba(${rgb[0]}, ${rgb[1]}, ${rgb[2]}, 0.08)`)
  root.style.setProperty('--background', '#000000')
}
