export interface KeywordAlertsConfig {
  enabled: boolean
  keywords: string[]
  wholeWord: boolean
  caseSensitive: boolean
  sound: boolean
}

export interface KeywordAlertHit {
  id: string
  keyword: string
  author: string
  text: string
  ts: number
}

const KEY_CFG = 'echostatus.keywordAlerts.cfg'
const KEY_HITS = 'echostatus.keywordAlerts.hits'

const DEFAULT_CFG: KeywordAlertsConfig = {
  enabled: false,
  keywords: [],
  wholeWord: false,
  caseSensitive: false,
  sound: true,
}

export function loadKeywordAlertsConfig(): KeywordAlertsConfig {
  try {
    const raw = localStorage.getItem(KEY_CFG)
    if (!raw) return { ...DEFAULT_CFG }
    const parsed = JSON.parse(raw) as Partial<KeywordAlertsConfig>
    return {
      enabled: Boolean(parsed.enabled),
      keywords: Array.isArray(parsed.keywords)
        ? parsed.keywords.map((s) => String(s || '').trim()).filter(Boolean).slice(0, 30)
        : [],
      wholeWord: Boolean(parsed.wholeWord),
      caseSensitive: Boolean(parsed.caseSensitive),
      sound: parsed.sound !== false,
    }
  } catch {
    return { ...DEFAULT_CFG }
  }
}

export function saveKeywordAlertsConfig(cfg: KeywordAlertsConfig): KeywordAlertsConfig {
  const clean: KeywordAlertsConfig = {
    enabled: Boolean(cfg.enabled),
    keywords: Array.from(new Set(cfg.keywords.map((s) => s.trim()).filter(Boolean))).slice(0, 30),
    wholeWord: Boolean(cfg.wholeWord),
    caseSensitive: Boolean(cfg.caseSensitive),
    sound: cfg.sound !== false,
  }
  try {
    localStorage.setItem(KEY_CFG, JSON.stringify(clean))
    window.dispatchEvent(new Event('echostatus-prefs-changed'))
  } catch {
    // ignore
  }
  return clean
}

export function loadKeywordAlertHits(): KeywordAlertHit[] {
  try {
    const raw = localStorage.getItem(KEY_HITS)
    if (!raw) return []
    const arr = JSON.parse(raw) as unknown
    return Array.isArray(arr) ? (arr as KeywordAlertHit[]).slice(0, 40) : []
  } catch {
    return []
  }
}

export function appendKeywordAlertHit(hit: KeywordAlertHit): KeywordAlertHit[] {
  const prev = loadKeywordAlertHits().filter((h) => h.id !== hit.id)
  const next = [hit, ...prev].slice(0, 40)
  try {
    localStorage.setItem(KEY_HITS, JSON.stringify(next))
  } catch {
    // ignore
  }
  return next
}

export function clearKeywordAlertHits(): void {
  try {
    localStorage.removeItem(KEY_HITS)
  } catch {
    // ignore
  }
}

function escapeReg(s: string): string {
  return s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
}

export function findMatchedKeyword(text: string, cfg: KeywordAlertsConfig): string | null {
  if (!cfg.enabled || !text || cfg.keywords.length === 0) return null
  for (const kwRaw of cfg.keywords) {
    const kw = kwRaw.trim()
    if (!kw) continue
    if (cfg.wholeWord) {
      try {
        const re = new RegExp(`(^|[^\\p{L}\\p{N}_])${escapeReg(kw)}($|[^\\p{L}\\p{N}_])`, cfg.caseSensitive ? 'u' : 'iu')
        if (re.test(text)) return kw
      } catch {
        // fallback simples
      }
    }
    const hay = cfg.caseSensitive ? text : text.toLowerCase()
    const needle = cfg.caseSensitive ? kw : kw.toLowerCase()
    if (hay.includes(needle)) return kw
  }
  return null
}
