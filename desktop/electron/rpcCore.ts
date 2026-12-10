import * as crypto from 'crypto'
import * as fs from 'fs'
import * as http from 'http'
import * as https from 'https'
import * as net from 'net'
import * as path from 'path'

// ---------------------------------------------------------------------------
// Cliente Discord Rich Presence via IPC local (\\?\pipe\discord-ipc-0..9)
// Baseado no fluxo do BrunnoClear-V2 + modos dinamicos de musica/letras/paginas.
// ---------------------------------------------------------------------------

export const DEFAULT_APP_ID = '1486120560617324644'
export const DEFAULT_IMAGE = 'https://i.imgur.com/piwT2gz.jpeg'

const OP_HANDSHAKE = 0
const OP_FRAME = 1
const OP_CLOSE = 2
const OP_PING = 3
const OP_PONG = 4

export type RpcMode = 'music' | 'custom' | 'pages'

export interface RpcButton {
  label: string
  url: string
}

export interface RpcConfig {
  enabled: boolean
  mode: RpcMode
  applicationId: string
  nome: string
  detalhes: string
  estado: string
  imagemUrl: string
  imagemTexto: string
  smallImagemUrl: string
  smallImagemTexto: string
  showAvatarSmallImage: boolean
  showElapsed: boolean
  showMusicProgress: boolean
  useTrackArtwork: boolean
  botoes: RpcButton[]
}

export interface RpcPlaybackContext {
  isPlaying: boolean
  paused: boolean
  trackName?: string
  artistName?: string
  albumName?: string
  currentLyric?: string
  progressMs?: number
  durationMs?: number
  currentPage?: string
  avatarUrl?: string
  username?: string
  useGameRpc?: boolean
  activeGame?: {
    detected: boolean
    displayName: string
    rpcDetails?: string
    rpcState?: string
  } | null
}

export interface RpcAppInfo {
  name: string
  icon: string | null
}

export interface RpcIpcUser {
  id: string
  username: string
  avatarUrl: string
}

export interface RpcStatusView {
  connected: boolean
  connecting: boolean
  enabled: boolean
  startedAtMs: number | null
  lastError: string
  ipcUser: RpcIpcUser | null
  appInfo: RpcAppInfo | null
  currentArtworkUrl: string
  resolvedImagemUrl?: string
  resolvedSmallImagemUrl?: string
  config: RpcConfig
}

export const DEFAULT_RPC_CONFIG: RpcConfig = {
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

export const PAGE_PRESENCE_LABELS: Record<string, { details: string; state: string }> = {
  '/': { details: 'Visão Geral', state: 'No painel principal' },
  '/letras': { details: 'Letras & Tradutor', state: 'Sincronizando letras' },
  '/chat': { details: 'Chat da Comunidade', state: 'Conversando na sala' },
  '/tela': { details: 'Tela & Gravação', state: 'Gravador & Transmissão' },
  '/perfil': { details: 'Meu Perfil', state: 'Personalizando perfil' },
  '/aparencia': { details: 'Aparência & Temas', state: 'Ajustando visual' },
  '/rpc': { details: 'Rich Presence', state: 'Configurando RPC' },
  '/contas': { details: 'Contas Discord', state: 'Gerenciando contas' },
  '/configuracoes': { details: 'Configurações', state: 'Ajustando sistema' },
  '/logs': { details: 'Changelog & Logs', state: 'Vendo novidades' },
}

export function encodeIpcFrame(op: number, data: unknown): Buffer {
  const json = JSON.stringify(data)
  const len = Buffer.byteLength(json, 'utf8')
  const packet = Buffer.alloc(8 + len)
  packet.writeInt32LE(op, 0)
  packet.writeInt32LE(len, 4)
  packet.write(json, 8, len, 'utf8')
  return packet
}

export class IpcFrameParser {
  private buf: Buffer = Buffer.alloc(0)

  push(chunk: Buffer): Array<{ op: number; data: Record<string, unknown> }> {
    this.buf = Buffer.concat([this.buf, chunk])
    const out: Array<{ op: number; data: Record<string, unknown> }> = []
    while (this.buf.length >= 8) {
      const op = this.buf.readInt32LE(0)
      const len = this.buf.readInt32LE(4)
      if (len < 0 || len > 1024 * 1024) {
        this.buf = Buffer.alloc(0)
        break
      }
      if (this.buf.length < 8 + len) break
      const slice = this.buf.subarray(8, 8 + len).toString('utf8')
      this.buf = this.buf.subarray(8 + len)
      try {
        const parsed = JSON.parse(slice) as Record<string, unknown>
        out.push({ op, data: parsed })
      } catch {
        // ignora frame malformado
      }
    }
    return out
  }
}

export function sanitizeAppId(raw: string): string {
  const clean = String(raw || '').trim()
  return /^\d{17,20}$/.test(clean) ? clean : DEFAULT_APP_ID
}

export function sanitizeRpcConfig(raw: Partial<RpcConfig>): RpcConfig {
  const buttons = Array.isArray(raw.botoes)
    ? raw.botoes
        .filter((b): b is RpcButton => Boolean(b && typeof b.label === 'string' && typeof b.url === 'string'))
        .map((b) => ({ label: b.label.trim().slice(0, 32), url: b.url.trim().slice(0, 512) }))
        .filter((b) => b.label.length > 0 && /^https?:\/\/.+/i.test(b.url))
        .slice(0, 2)
    : DEFAULT_RPC_CONFIG.botoes

  const mode: RpcMode =
    raw.mode === 'custom' || raw.mode === 'pages' || raw.mode === 'music' ? raw.mode : 'music'

  return {
    enabled: typeof raw.enabled === 'boolean' ? raw.enabled : DEFAULT_RPC_CONFIG.enabled,
    mode,
    applicationId: typeof raw.applicationId === 'string' ? raw.applicationId.trim() || DEFAULT_APP_ID : DEFAULT_APP_ID,
    nome: typeof raw.nome === 'string' ? raw.nome.trim().slice(0, 128) || 'EchoStatus' : 'EchoStatus',
    detalhes: typeof raw.detalhes === 'string' ? raw.detalhes.slice(0, 128) : DEFAULT_RPC_CONFIG.detalhes,
    estado: typeof raw.estado === 'string' ? raw.estado.slice(0, 128) : DEFAULT_RPC_CONFIG.estado,
    imagemUrl: typeof raw.imagemUrl === 'string' ? raw.imagemUrl.trim().slice(0, 512) : DEFAULT_RPC_CONFIG.imagemUrl,
    imagemTexto: typeof raw.imagemTexto === 'string' ? raw.imagemTexto.trim().slice(0, 128) : DEFAULT_RPC_CONFIG.imagemTexto,
    smallImagemUrl: typeof raw.smallImagemUrl === 'string' ? raw.smallImagemUrl.trim().slice(0, 512) : '',
    smallImagemTexto: typeof raw.smallImagemTexto === 'string' ? raw.smallImagemTexto.trim().slice(0, 128) : '',
    showAvatarSmallImage:
      typeof raw.showAvatarSmallImage === 'boolean' ? raw.showAvatarSmallImage : DEFAULT_RPC_CONFIG.showAvatarSmallImage,
    showElapsed: typeof raw.showElapsed === 'boolean' ? raw.showElapsed : DEFAULT_RPC_CONFIG.showElapsed,
    showMusicProgress:
      typeof raw.showMusicProgress === 'boolean' ? raw.showMusicProgress : DEFAULT_RPC_CONFIG.showMusicProgress,
    useTrackArtwork:
      typeof raw.useTrackArtwork === 'boolean' ? raw.useTrackArtwork : DEFAULT_RPC_CONFIG.useTrackArtwork,
    botoes: buttons,
  }
}

export function resolveRpcPlaceholders(
  text: string,
  version: string,
  ctx?: RpcPlaybackContext | null,
): string {
  const pageInfo = PAGE_PRESENCE_LABELS[ctx?.currentPage || '/'] || PAGE_PRESENCE_LABELS['/']
  return String(text || '')
    .replace(/\{\{versao\}\}/gi, version || '2.3.0')
    .replace(/\{\{musica\}\}/gi, ctx?.trackName || '')
    .replace(/\{\{artista\}\}/gi, ctx?.artistName || '')
    .replace(/\{\{album\}\}/gi, ctx?.albumName || '')
    .replace(/\{\{letra\}\}/gi, ctx?.currentLyric || '')
    .replace(/\{\{pagina\}\}/gi, pageInfo.details)
    .trim()
}

function clipField(val: string | undefined): string | undefined {
  const s = (val || '').trim()
  if (!s) return undefined
  // Discord IPC exige pelo menos 2 caracteres nos campos de texto da atividade
  if (s.length === 1) return s + ' '
  return s.slice(0, 128)
}

export function buildActivityPayload(opts: {
  config: RpcConfig
  version: string
  ctx?: RpcPlaybackContext | null
  ipcUser?: RpcIpcUser | null
  appInfo?: RpcAppInfo | null
  trackArtworkUrl?: string
  startedAtMs?: number | null
  nowMs?: number
}): {
  activity: Record<string, unknown>
  signature: string
} {
  const now = opts.nowMs ?? Date.now()
  const { config, ctx, version } = opts
  const pageInfo = PAGE_PRESENCE_LABELS[ctx?.currentPage || '/'] || PAGE_PRESENCE_LABELS['/']

  let detailsRaw = ''
  let stateRaw = ''
  let timestamps: { start?: number; end?: number } | undefined

  if (ctx?.useGameRpc && ctx.activeGame?.detected) {
    detailsRaw = ctx.activeGame.rpcDetails || `Jogando ${ctx.activeGame.displayName}`
    stateRaw = ctx.activeGame.rpcState || 'Modo Jogo Ativo'
    if (config.showElapsed && opts.startedAtMs) {
      timestamps = { start: Math.round(opts.startedAtMs) }
    }
  } else if (config.mode === 'music' && ctx?.isPlaying && !ctx.paused && ctx.trackName) {
    detailsRaw = ctx.artistName ? `${ctx.trackName} — ${ctx.artistName}` : ctx.trackName
    stateRaw = ctx.currentLyric || ctx.albumName || resolveRpcPlaceholders(config.estado, version, ctx) || 'EchoStatus'
    if (
      config.showMusicProgress &&
      typeof ctx.durationMs === 'number' &&
      ctx.durationMs > 0 &&
      typeof ctx.progressMs === 'number' &&
      ctx.progressMs >= 0 &&
      ctx.progressMs < ctx.durationMs
    ) {
      const start = Math.round(now - ctx.progressMs)
      const end = Math.round(start + ctx.durationMs)
      timestamps = { start, end }
    } else if (config.showElapsed && opts.startedAtMs) {
      timestamps = { start: Math.round(opts.startedAtMs) }
    }
  } else if (config.mode === 'pages') {
    detailsRaw = pageInfo.details
    stateRaw = pageInfo.state
    if (config.showElapsed && opts.startedAtMs) {
      timestamps = { start: Math.round(opts.startedAtMs) }
    }
  } else {
    detailsRaw = resolveRpcPlaceholders(config.detalhes, version, ctx) || pageInfo.details
    stateRaw = resolveRpcPlaceholders(config.estado, version, ctx)
    if (config.showElapsed && opts.startedAtMs) {
      timestamps = { start: Math.round(opts.startedAtMs) }
    }
  }

  const useDynamicCover =
    config.mode === 'music' &&
    Boolean(ctx?.isPlaying && !ctx.paused && ctx.trackName) &&
    config.useTrackArtwork &&
    Boolean(opts.trackArtworkUrl)

  const largeImg = useDynamicCover
    ? opts.trackArtworkUrl!
    : config.imagemUrl.trim() || opts.appInfo?.icon || DEFAULT_IMAGE
  const largeTxt = clipField(
    useDynamicCover
      ? ctx?.albumName || ctx?.trackName || 'EchoStatus'
      : resolveRpcPlaceholders(config.imagemTexto || config.nome || opts.appInfo?.name || 'EchoStatus', version, ctx),
  )

  let smallImg = config.smallImagemUrl.trim()
  let smallTxt = resolveRpcPlaceholders(config.smallImagemTexto, version, ctx)
  if (!smallImg && config.showAvatarSmallImage) {
    smallImg = ctx?.avatarUrl || opts.ipcUser?.avatarUrl || ''
    if (!smallTxt) smallTxt = ctx?.username || opts.ipcUser?.username || ''
  }

  const assets: Record<string, string> = {}
  if (largeImg) assets.large_image = largeImg
  if (largeTxt) assets.large_text = largeTxt
  if (smallImg) assets.small_image = smallImg
  const clippedSmall = clipField(smallTxt)
  if (smallImg && clippedSmall) assets.small_text = clippedSmall

  const validButtons = config.botoes
    .filter((b) => b.label.trim().length > 0 && /^https?:\/\/.+/i.test(b.url.trim()))
    .slice(0, 2)
    .map((b) => ({ label: b.label.trim().slice(0, 32), url: b.url.trim().slice(0, 512) }))

  const activity: Record<string, unknown> = {
    details: clipField(detailsRaw),
    state: clipField(stateRaw),
    timestamps,
    assets: Object.keys(assets).length > 0 ? assets : undefined,
    buttons: validButtons.length > 0 ? validButtons : undefined,
    instance: false,
  }

  const sigBucket = timestamps?.end ? Math.round(timestamps.start! / 4000) : timestamps?.start || 0
  const signature = JSON.stringify({
    d: activity.details || '',
    s: activity.state || '',
    a: assets,
    b: validButtons,
    t: sigBucket,
  })

  return { activity, signature }
}

export function fetchDiscordAppInfo(appId: string): Promise<RpcAppInfo> {
  const cleanId = String(appId || '').trim()
  if (!/^\d{17,20}$/.test(cleanId)) {
    return Promise.resolve({ name: 'EchoStatus', icon: null })
  }
  return new Promise((resolve) => {
    const req = https.get(
      `https://discord.com/api/v10/applications/${cleanId}/rpc`,
      { headers: { 'User-Agent': 'EchoStatus-RPC/2.3' }, timeout: 4500 },
      (res) => {
        let data = ''
        res.on('data', (chunk) => (data += chunk))
        res.on('end', () => {
          try {
            if (res.statusCode === 200) {
              const appData = JSON.parse(data) as { name?: string; icon?: string }
              resolve({
                name: appData.name || 'EchoStatus',
                icon: appData.icon
                  ? `https://cdn.discordapp.com/app-icons/${cleanId}/${appData.icon}.png`
                  : null,
              })
              return
            }
          } catch {
            // ignore
          }
          resolve({ name: 'Unknown', icon: null })
        })
      },
    )
    req.on('error', () => resolve({ name: 'Unknown', icon: null }))
    req.on('timeout', () => {
      req.destroy()
      resolve({ name: 'Unknown', icon: null })
    })
  })
}

export function cleanTrackQueryPart(raw: string): string {
  return String(raw || '')
    .replace(/\s*[\[(](?:official|lyrics|lyric video|audio|visualizer|hd|4k|explicit|remastered)[^\])]*[\])]/gi, '')
    .replace(/\s+/g, ' ')
    .trim()
}

const artworkCache = new Map<string, string>()
const resolvedImageCache = new Map<string, string>()

const DIRECT_IMAGE_CDN_HOSTS = [
  'i.pinimg.com',
  'i.imgur.com',
  'cdn.discordapp.com',
  'media.discordapp.net',
  'media.tenor.com',
  'c.tenor.com',
  'media.giphy.com',
  'i.giphy.com',
  'i.ibb.co',
]

const PAGE_WRAPPER_HOSTS = [
  'pinterest.com',
  'pin.it',
  'imgur.com',
  'tenor.com',
  'giphy.com',
  'prnt.sc',
  'ibb.co',
  'unsplash.com',
  'flickr.com',
  'deviantart.com',
  'tumblr.com',
]

function decodeHtmlEntities(raw: string): string {
  return String(raw || '')
    .replace(/&amp;/gi, '&')
    .replace(/&#38;/gi, '&')
    .replace(/&#x2f;/gi, '/')
    .replace(/&quot;/gi, '"')
    .replace(/&#39;/gi, "'")
    .trim()
}

function normalizeImageCandidateUrl(raw: string, baseUrl: string): string {
  const cleaned = decodeHtmlEntities(raw)
  if (!cleaned || cleaned.startsWith('data:')) return ''
  try {
    const resolved = new URL(cleaned, baseUrl)
    if (resolved.protocol !== 'http:' && resolved.protocol !== 'https:') return ''
    const host = resolved.hostname.toLowerCase()
    if (
      resolved.protocol === 'http:' &&
      DIRECT_IMAGE_CDN_HOSTS.some((h) => host === h || host.endsWith('.' + h))
    ) {
      resolved.protocol = 'https:'
    }
    return resolved.toString()
  } catch {
    return ''
  }
}

function isUsefulExtractedImage(url: string): boolean {
  const low = url.toLowerCase()
  if (!low.startsWith('http://') && !low.startsWith('https://')) return false
  if (
    low.includes('favicon') ||
    low.includes('/webapp/style/images/') ||
    low.includes('pinterest-logo') ||
    low.includes('default_open_graph')
  ) {
    return false
  }
  return true
}

export function isDirectImageCdnUrl(rawUrl: string): boolean {
  const s = String(rawUrl || '').trim()
  if (!/^https?:\/\//i.test(s)) return true // Discord developer portal asset key
  try {
    const u = new URL(s)
    const host = u.hostname.toLowerCase()
    if (DIRECT_IMAGE_CDN_HOSTS.some((h) => host === h || host.endsWith('.' + h))) {
      return true
    }
    const isWrapper = PAGE_WRAPPER_HOSTS.some((h) => host === h || host.endsWith('.' + h))
    if (!isWrapper && /\.(png|jpe?g|gif|webp|avif)(\?.*)?$/i.test(u.pathname)) {
      return true
    }
    return false
  } catch {
    return true
  }
}

export function extractImageFromHtml(html: string, baseUrl: string): string {
  const body = String(html || '')
  if (!body) return ''

  const metaMatches: Array<{ key: string; content: string }> = []
  const metaTagRe = /<meta\s+[^>]*>/gi
  let m: RegExpExecArray | null
  while ((m = metaTagRe.exec(body)) !== null) {
    const tag = m[0]
    const propMatch = /(?:property|name)\s*=\s*["']([^"']+)["']/i.exec(tag)
    const contentMatch = /content\s*=\s*["']([^"']+)["']/i.exec(tag)
    if (propMatch && contentMatch) {
      metaMatches.push({
        key: propMatch[1].trim().toLowerCase(),
        content: contentMatch[1].trim(),
      })
    }
  }

  for (const preferred of ['og:image:secure_url', 'og:image', 'twitter:image:src', 'twitter:image']) {
    for (const item of metaMatches) {
      if (item.key !== preferred) continue
      const candidate = normalizeImageCandidateUrl(item.content, baseUrl)
      if (candidate && isUsefulExtractedImage(candidate)) {
        return candidate
      }
    }
  }

  const linkRe = /<link\s+[^>]*rel\s*=\s*["']image_src["'][^>]*href\s*=\s*["']([^"']+)["'][^>]*>/i
  const linkMatch = linkRe.exec(body)
  if (linkMatch) {
    const candidate = normalizeImageCandidateUrl(linkMatch[1], baseUrl)
    if (candidate && isUsefulExtractedImage(candidate)) {
      return candidate
    }
  }

  const pinMatches = body.match(
    /https:\/\/i\.pinimg\.com\/(?:originals|736x|564x|474x|236x)\/[a-zA-Z0-9/_.-]+\.(?:jpe?g|png|webp|gif)/gi,
  )
  if (pinMatches && pinMatches.length > 0) {
    const ranked = [...pinMatches].sort((a, b) => {
      const rank = (u: string) =>
        u.includes('/originals/') ? 0 : u.includes('/736x/') ? 1 : u.includes('/564x/') ? 2 : u.includes('/474x/') ? 3 : 4
      return rank(a) - rank(b)
    })
    for (const rawPin of ranked) {
      if (isUsefulExtractedImage(rawPin)) return rawPin
    }
  }

  return ''
}

function fetchUrlFollowRedirects(
  rawUrl: string,
  opts: { timeoutMs?: number; maxBytes?: number; allowLocalHttp?: boolean } = {},
  redirectsLeft = 6,
): Promise<{ finalUrl: string; contentType: string; body: string }> {
  return new Promise((resolve, reject) => {
    let parsed: URL
    try {
      parsed = new URL(rawUrl)
    } catch {
      reject(new Error('URL invalida'))
      return
    }
    const isLocal = parsed.hostname === '127.0.0.1' || parsed.hostname === 'localhost'
    if (parsed.protocol === 'http:' && !opts.allowLocalHttp && !isLocal) {
      parsed.protocol = 'https:'
    } else if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
      reject(new Error('Protocolo nao suportado'))
      return
    }

    const client = parsed.protocol === 'http:' ? http : https
    const maxBytes = opts.maxBytes ?? 409600
    const timeoutMs = opts.timeoutMs ?? 6000
    const req = client.get(
      parsed.toString(),
      {
        headers: {
          'User-Agent':
            'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36',
          Accept: 'text/html,application/xhtml+xml,image/*,*/*;q=0.8',
          'Accept-Language': 'pt-BR,pt;q=0.9,en;q=0.8',
        },
        timeout: timeoutMs,
      },
      (res) => {
        const code = res.statusCode || 0
        if ([301, 302, 303, 307, 308].includes(code) && res.headers.location && redirectsLeft > 0) {
          const nextUrl = new URL(res.headers.location, parsed.toString()).toString()
          res.resume()
          resolve(fetchUrlFollowRedirects(nextUrl, opts, redirectsLeft - 1))
          return
        }
        if (code < 200 || code >= 300) {
          res.resume()
          reject(new Error(`HTTP ${code}`))
          return
        }
        const ctype = String(res.headers['content-type'] || '').toLowerCase()
        if (ctype.startsWith('image/')) {
          res.resume()
          resolve({ finalUrl: parsed.toString(), contentType: ctype, body: '' })
          return
        }
        const chunks: Buffer[] = []
        let total = 0
        res.on('data', (c: Buffer) => {
          total += c.length
          if (total <= maxBytes) {
            chunks.push(c)
          } else {
            chunks.push(c.subarray(0, Math.max(0, maxBytes - (total - c.length))))
            req.destroy()
          }
        })
        res.on('end', () => {
          resolve({
            finalUrl: parsed.toString(),
            contentType: ctype,
            body: Buffer.concat(chunks).toString('utf8'),
          })
        })
        res.on('close', () => {
          resolve({
            finalUrl: parsed.toString(),
            contentType: ctype,
            body: Buffer.concat(chunks).toString('utf8'),
          })
        })
      },
    )
    req.on('error', (err) => reject(err))
    req.on('timeout', () => {
      req.destroy()
      reject(new Error('Timeout'))
    })
  })
}

export async function resolveRpcImageUrl(
  rawUrl: string,
  opts: { timeoutMs?: number; allowLocalHttp?: boolean } = {},
): Promise<string> {
  const trimmed = String(rawUrl || '').trim()
  if (!trimmed || !/^https?:\/\//i.test(trimmed)) return trimmed
  if (isDirectImageCdnUrl(trimmed)) {
    return trimmed.replace(/^http:\/\/(i\.pinimg\.com|i\.imgur\.com|media\.tenor\.com)\//i, 'https://$1/')
  }
  if (resolvedImageCache.has(trimmed)) {
    return resolvedImageCache.get(trimmed) || trimmed
  }

  let resolved = trimmed
  try {
    const resp = await fetchUrlFollowRedirects(trimmed, opts)
    if (resp.contentType.startsWith('image/')) {
      resolved = resp.finalUrl
    } else if (resp.body) {
      const extracted = extractImageFromHtml(resp.body, resp.finalUrl)
      if (extracted) resolved = extracted
    }
  } catch {
    resolved = trimmed
  }

  if (resolved !== trimmed) {
    if (resolvedImageCache.size >= 150) {
      const first = resolvedImageCache.keys().next().value
      if (first !== undefined) resolvedImageCache.delete(first)
    }
    resolvedImageCache.set(trimmed, resolved)
  }
  return resolved
}

function httpGetJson(url: string, timeoutMs = 4000): Promise<unknown> {
  return new Promise((resolve, reject) => {
    let parsed: URL
    try {
      parsed = new URL(url)
    } catch {
      reject(new Error('URL invalida'))
      return
    }
    const client = parsed.protocol === 'http:' ? http : https
    const req = client.get(
      url,
      { headers: { 'User-Agent': 'EchoStatus-RPC/2.3', Accept: 'application/json' }, timeout: timeoutMs },
      (res) => {
        if (res.statusCode !== 200) {
          res.resume()
          reject(new Error(`HTTP ${res.statusCode}`))
          return
        }
        let body = ''
        res.on('data', (c) => {
          body += c
          if (body.length > 512000) req.destroy()
        })
        res.on('end', () => {
          try {
            resolve(JSON.parse(body))
          } catch {
            reject(new Error('JSON invalido'))
          }
        })
      },
    )
    req.on('error', reject)
    req.on('timeout', () => {
      req.destroy()
      reject(new Error('Timeout'))
    })
  })
}

export async function fetchTrackArtwork(
  trackName: string,
  artistName = '',
  opts: { itunesBase?: string; deezerBase?: string } = {},
): Promise<string> {
  const cleanTrack = cleanTrackQueryPart(trackName)
  const cleanArtist = cleanTrackQueryPart(artistName)
  if (!cleanTrack) return ''

  const cacheKey = `${cleanArtist.toLowerCase()}::${cleanTrack.toLowerCase()}`
  if (artworkCache.has(cacheKey)) {
    return artworkCache.get(cacheKey) || ''
  }

  const term = cleanArtist ? `${cleanArtist} ${cleanTrack}` : cleanTrack
  let found = ''

  // 1. Apple iTunes Search API (sem chave, retorna capa em 600x600 HTTPS)
  try {
    const itunesBase = opts.itunesBase || 'https://itunes.apple.com'
    const json = (await httpGetJson(
      `${itunesBase}/search?term=${encodeURIComponent(term)}&media=music&entity=song&limit=3`,
    )) as { results?: Array<{ artworkUrl100?: string; artworkUrl60?: string }> }
    const hit = json?.results?.find((r) => r.artworkUrl100 || r.artworkUrl60)
    const rawUrl = hit?.artworkUrl100 || hit?.artworkUrl60 || ''
    if (rawUrl) {
      found = rawUrl.replace(/^http:\/\//i, 'https://').replace(/\/100x100bb\./i, '/600x600bb.')
    }
  } catch {
    // tenta Deezer abaixo
  }

  // 2. Fallback: Deezer Public API
  if (!found) {
    try {
      const deezerBase = opts.deezerBase || 'https://api.deezer.com'
      const json = (await httpGetJson(
        `${deezerBase}/search?q=${encodeURIComponent(term)}&limit=2`,
      )) as { data?: Array<{ album?: { cover_big?: string; cover_medium?: string; cover?: string } }> }
      const hit = json?.data?.find((d) => d.album?.cover_big || d.album?.cover_medium || d.album?.cover)
      const rawUrl = hit?.album?.cover_big || hit?.album?.cover_medium || hit?.album?.cover || ''
      if (rawUrl) {
        found = rawUrl.replace(/^http:\/\//i, 'https://')
      }
    } catch {
      // ignora erro de rede
    }
  }

  if (artworkCache.size >= 120) {
    const first = artworkCache.keys().next().value
    if (first !== undefined) artworkCache.delete(first)
  }
  artworkCache.set(cacheKey, found)
  return found
}

export interface RpcManagerOptions {
  dataDir: string
  currentVersion: string
  emit: (status: RpcStatusView) => void
  pipePaths?: string[]
  fetchAppInfo?: (appId: string) => Promise<RpcAppInfo>
  fetchArtwork?: (trackName: string, artistName?: string) => Promise<string>
}

export class RpcManager {
  private readonly cfgPath: string
  private readonly opts: RpcManagerOptions
  private config: RpcConfig
  private socket: net.Socket | null = null
  private connected = false
  private connecting = false
  private startedAtMs: number | null = null
  private lastError = ''
  private ipcUser: RpcIpcUser | null = null
  private appInfo: RpcAppInfo | null = null
  private lastContext: RpcPlaybackContext | null = null
  private currentTrackKey = ''
  private currentArtworkUrl = ''
  private resolvedLargeRaw = ''
  private resolvedLargeUrl = ''
  private resolvedSmallRaw = ''
  private resolvedSmallUrl = ''
  private localArtCache = new Map<string, string>()
  private lastSentSig = ''
  private lastConnectAttemptMs = 0
  private pendingConnect: Promise<boolean> | null = null
  private disposed = false

  constructor(opts: RpcManagerOptions) {
    this.opts = opts
    this.cfgPath = path.join(opts.dataDir, 'rpc_config.json')
    fs.mkdirSync(opts.dataDir, { recursive: true })
    this.config = { ...DEFAULT_RPC_CONFIG }
    try {
      const raw = JSON.parse(fs.readFileSync(this.cfgPath, 'utf8')) as Partial<RpcConfig>
      this.config = sanitizeRpcConfig(raw)
    } catch {
      // primeira execucao
    }
  }

  private saveConfig(): void {
    try {
      fs.writeFileSync(this.cfgPath, JSON.stringify(this.config, null, 2), 'utf8')
    } catch {
      // ignore
    }
  }

  getStatus(): RpcStatusView {
    return {
      connected: this.connected,
      connecting: this.connecting,
      enabled: this.config.enabled,
      startedAtMs: this.startedAtMs,
      lastError: this.lastError,
      ipcUser: this.ipcUser ? { ...this.ipcUser } : null,
      appInfo: this.appInfo ? { ...this.appInfo } : null,
      currentArtworkUrl: this.currentArtworkUrl,
      resolvedImagemUrl: this.resolvedLargeUrl || this.config.imagemUrl,
      resolvedSmallImagemUrl: this.resolvedSmallUrl || this.config.smallImagemUrl,
      config: { ...this.config, botoes: this.config.botoes.map((b) => ({ ...b })) },
    }
  }

  private notify(): void {
    this.opts.emit(this.getStatus())
  }

  private getCandidatePipes(): string[] {
    if (this.opts.pipePaths && this.opts.pipePaths.length > 0) return this.opts.pipePaths
    const out: string[] = []
    for (let i = 0; i < 10; i++) {
      if (process.platform === 'win32') {
        out.push(`\\\\?\\pipe\\discord-ipc-${i}`)
      } else {
        const prefix = process.env.XDG_RUNTIME_DIR || process.env.TMPDIR || process.env.TMP || '/tmp'
        out.push(path.join(prefix, `discord-ipc-${i}`))
      }
    }
    return out
  }

  private async connectToSinglePipe(pipePath: string, appId: string): Promise<net.Socket> {
    return new Promise((resolve, reject) => {
      const sock = net.createConnection(pipePath)
      const parser = new IpcFrameParser()
      let settled = false
      const timer = setTimeout(() => {
        if (settled) return
        settled = true
        sock.destroy()
        reject(new Error('Timeout conectando ao Discord IPC'))
      }, 2800)

      const fail = (err: Error) => {
        if (settled) return
        settled = true
        clearTimeout(timer)
        sock.destroy()
        reject(err)
      }

      sock.once('error', (err) => fail(err))
      sock.once('close', () => fail(new Error('Pipe fechado pelo Discord')))

      const onData = (chunk: Buffer) => {
        const frames = parser.push(chunk)
        for (const frame of frames) {
          if (frame.op === OP_PING) {
            sock.write(encodeIpcFrame(OP_PONG, frame.data))
            continue
          }
          if (frame.op === OP_CLOSE) {
            const msg = String((frame.data as { message?: string }).message || 'Conexao fechada')
            fail(new Error(msg))
            return
          }
          if (frame.op === OP_FRAME && frame.data.cmd === 'DISPATCH' && frame.data.evt === 'READY') {
            if (settled) return
            settled = true
            clearTimeout(timer)
            sock.removeListener('data', onData)
            const userRaw = (frame.data.data as { user?: { id?: string; username?: string; avatar?: string } })?.user
            if (userRaw && userRaw.id) {
              const av = userRaw.avatar || ''
              const ext = av.startsWith('a_') ? 'gif' : 'png'
              this.ipcUser = {
                id: String(userRaw.id),
                username: String(userRaw.username || ''),
                avatarUrl: av ? `https://cdn.discordapp.com/avatars/${userRaw.id}/${av}.${ext}?size=128` : '',
              }
            }
            resolve(sock)
            return
          }
        }
      }

      sock.on('data', onData)
      sock.once('connect', () => {
        sock.write(encodeIpcFrame(OP_HANDSHAKE, { v: 1, client_id: appId }))
      })
    })
  }

  async connect(force = false): Promise<boolean> {
    if (this.disposed || !this.config.enabled) return false
    if (this.connected && this.socket && !this.socket.destroyed) return true
    if (this.pendingConnect) return this.pendingConnect
    const now = Date.now()
    if (!force && now - this.lastConnectAttemptMs < 15000) return false
    this.lastConnectAttemptMs = now

    this.pendingConnect = (async () => {
      this.connecting = true
      this.notify()
      const appId = sanitizeAppId(this.config.applicationId)
      const pipes = this.getCandidatePipes()
      let sock: net.Socket | null = null
      let lastMsg = 'Discord Desktop não encontrado.'

      for (const p of pipes) {
        try {
          sock = await this.connectToSinglePipe(p, appId)
          break
        } catch (err) {
          lastMsg = err instanceof Error ? err.message : String(err)
        }
      }

      if (!sock) {
        this.connected = false
        this.connecting = false
        this.lastError = lastMsg
        this.notify()
        return false
      }

      this.socket = sock
      this.connected = true
      this.connecting = false
      this.startedAtMs = Date.now()
      this.lastError = ''
      this.lastSentSig = ''

      const parser = new IpcFrameParser()
      sock.on('data', (chunk: Buffer) => {
        for (const f of parser.push(chunk)) {
          if (f.op === OP_PING && this.socket === sock) {
            sock.write(encodeIpcFrame(OP_PONG, f.data))
          } else if (f.op === OP_CLOSE && this.socket === sock) {
            this.handleDisconnect()
          }
        }
      })
      sock.on('close', () => {
        if (this.socket === sock) this.handleDisconnect()
      })
      sock.on('error', () => {
        if (this.socket === sock) this.handleDisconnect()
      })

      if (!this.appInfo || !this.config.imagemUrl) {
        const loader = this.opts.fetchAppInfo || fetchDiscordAppInfo
        void loader(appId)
          .then((info) => {
            this.appInfo = info
            if (info.icon && !this.config.imagemUrl) {
              void this.pushActivity(true)
            }
            this.notify()
          })
          .catch(() => {})
      }

      this.notify()
      await this.pushActivity(true)
      return true
    })().finally(() => {
      this.pendingConnect = null
    })

    return this.pendingConnect
  }

  private handleDisconnect(): void {
    this.socket = null
    this.connected = false
    this.connecting = false
    this.startedAtMs = null
    this.lastSentSig = ''
    this.notify()
  }

  private async ensureResolvedCustomImages(): Promise<void> {
    const rawLarge = this.config.imagemUrl.trim()
    if (rawLarge !== this.resolvedLargeRaw) {
      this.resolvedLargeRaw = rawLarge
      this.resolvedLargeUrl = rawLarge ? await resolveRpcImageUrl(rawLarge) : ''
    }
    const rawSmall = this.config.smallImagemUrl.trim()
    if (rawSmall !== this.resolvedSmallRaw) {
      this.resolvedSmallRaw = rawSmall
      this.resolvedSmallUrl = rawSmall ? await resolveRpcImageUrl(rawSmall) : ''
    }
  }

  async pushActivity(force = false): Promise<boolean> {
    if (this.disposed || !this.config.enabled) return false
    if (!this.connected || !this.socket || this.socket.destroyed) {
      const ok = await this.connect(force)
      if (!ok) return false
    }

    await this.ensureResolvedCustomImages()
    const effectiveConfig: RpcConfig = {
      ...this.config,
      imagemUrl: this.resolvedLargeUrl || this.config.imagemUrl,
      smallImagemUrl: this.resolvedSmallUrl || this.config.smallImagemUrl,
    }

    const { activity, signature } = buildActivityPayload({
      config: effectiveConfig,
      version: this.opts.currentVersion,
      ctx: this.lastContext,
      ipcUser: this.ipcUser,
      appInfo: this.appInfo,
      trackArtworkUrl: this.currentArtworkUrl,
      startedAtMs: this.startedAtMs,
    })

    if (!force && signature === this.lastSentSig) return true
    this.lastSentSig = signature

    try {
      const frame = encodeIpcFrame(OP_FRAME, {
        cmd: 'SET_ACTIVITY',
        args: { pid: process.pid, activity },
        nonce: crypto.randomUUID(),
      })
      this.socket?.write(frame)
      return true
    } catch (err) {
      this.lastError = err instanceof Error ? err.message : String(err)
      this.handleDisconnect()
      return false
    }
  }

  async clearAndDisconnect(): Promise<void> {
    const sock = this.socket
    this.socket = null
    this.connected = false
    this.connecting = false
    this.startedAtMs = null
    this.lastSentSig = ''
    if (sock && !sock.destroyed) {
      try {
        sock.write(
          encodeIpcFrame(OP_FRAME, {
            cmd: 'SET_ACTIVITY',
            args: { pid: process.pid },
            nonce: crypto.randomUUID(),
          }),
        )
        sock.write(encodeIpcFrame(OP_CLOSE, { v: 1, client_id: sanitizeAppId(this.config.applicationId) }))
        sock.end()
      } catch {
        // ignore
      }
      setTimeout(() => {
        try {
          sock.destroy()
        } catch {
          // ignore
        }
      }, 80)
    }
    this.notify()
  }

  async setEnabled(enabled: boolean): Promise<RpcStatusView> {
    this.config.enabled = Boolean(enabled)
    this.saveConfig()
    if (!this.config.enabled) {
      this.lastError = ''
      await this.clearAndDisconnect()
    } else {
      await this.connect(true)
    }
    return this.getStatus()
  }

  async updateConfig(patch: Partial<RpcConfig>): Promise<RpcStatusView> {
    const prevAppId = sanitizeAppId(this.config.applicationId)
    this.config = sanitizeRpcConfig({ ...this.config, ...patch })
    this.saveConfig()
    const nextAppId = sanitizeAppId(this.config.applicationId)
    await this.ensureResolvedCustomImages()

    if (!this.config.enabled) {
      await this.clearAndDisconnect()
      this.notify()
      return this.getStatus()
    }

    if (prevAppId !== nextAppId) {
      this.appInfo = null
      await this.clearAndDisconnect()
      await this.connect(true)
    } else if (!this.connected) {
      await this.connect(true)
    } else {
      await this.pushActivity(true)
      this.notify()
    }
    return this.getStatus()
  }

  async restart(): Promise<RpcStatusView> {
    this.config.enabled = true
    this.saveConfig()
    await this.clearAndDisconnect()
    await this.connect(true)
    return this.getStatus()
  }

  updateContext(ctx: RpcPlaybackContext): void {
    this.lastContext = ctx
    if (this.disposed) return

    const hasSong = Boolean(ctx.isPlaying && !ctx.paused && ctx.trackName?.trim())
    if (this.config.useTrackArtwork && hasSong) {
      const key = `${(ctx.artistName || '').trim().toLowerCase()}::${ctx.trackName!.trim().toLowerCase()}`
      if (key !== this.currentTrackKey) {
        this.currentTrackKey = key
        if (this.localArtCache.has(key)) {
          this.currentArtworkUrl = this.localArtCache.get(key) || ''
          this.notify()
        } else {
          this.currentArtworkUrl = ''
          this.notify()
          const loader = this.opts.fetchArtwork || ((tr: string, ar?: string) => fetchTrackArtwork(tr, ar || ''))
          void loader(ctx.trackName!, ctx.artistName || '')
            .then((url) => {
              this.localArtCache.set(key, url || '')
              if (this.currentTrackKey === key && !this.disposed) {
                this.currentArtworkUrl = url || ''
                this.notify()
                if (this.config.enabled) void this.pushActivity(true)
              }
            })
            .catch(() => {})
        }
      }
    } else if (!hasSong && (this.currentTrackKey || this.currentArtworkUrl)) {
      this.currentTrackKey = ''
      this.currentArtworkUrl = ''
      this.notify()
    }

    if (!this.config.enabled) return
    void this.pushActivity(false)
  }

  async destroy(): Promise<void> {
    this.disposed = true
    await this.clearAndDisconnect()
  }
}
