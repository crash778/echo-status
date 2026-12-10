import * as crypto from 'crypto'
import * as fs from 'fs'
import * as http from 'http'
import * as https from 'https'
import * as path from 'path'
import { spawn } from 'child_process'

// ---------------------------------------------------------------------------
// Auto-update do EchoStatus portatil via GitHub Releases.
// Segurança: somente HTTPS em hosts do GitHub, SHA-256 obrigatorio e verificado,
// cabecalho "MZ" de executavel Windows conferido antes de aplicar.
// ---------------------------------------------------------------------------

export interface ReleaseInfo {
  version: string
  tag: string
  assetName: string
  assetUrl: string
  assetKind: 'exe' | 'zip'
  size: number
  sha256: string
  sha256AssetUrl: string
  notes: string
}

export interface NetOptions {
  allowLocalHttp?: boolean
  extraAllowedOrigins?: string[]
  timeoutMs?: number
}

const ALLOWED_HOST_SUFFIXES = ['github.com', 'githubusercontent.com']
const REPO_SEGMENT = /^[A-Za-z0-9_-](?:[A-Za-z0-9_.-]*[A-Za-z0-9_-])?$/

export function isValidRepo(repo: string): boolean {
  const clean = (repo || '').trim()
  const parts = clean.split('/')
  if (parts.length !== 2) return false
  const [owner, name] = parts
  return (
    REPO_SEGMENT.test(owner) &&
    REPO_SEGMENT.test(name) &&
    !owner.includes('..') &&
    !name.includes('..')
  )
}

export function parseVersion(v: string): number[] {
  const clean = String(v || '')
    .trim()
    .replace(/^v/i, '')
    .split(/[-+]/)[0]
  return clean.split('.').map((p) => {
    const n = parseInt(p, 10)
    return Number.isFinite(n) ? n : 0
  })
}

export function compareVersions(a: string, b: string): number {
  const pa = parseVersion(a)
  const pb = parseVersion(b)
  const len = Math.max(pa.length, pb.length, 3)
  for (let i = 0; i < len; i++) {
    const x = pa[i] ?? 0
    const y = pb[i] ?? 0
    if (x > y) return 1
    if (x < y) return -1
  }
  return 0
}

export function isNewerVersion(remote: string, local: string): boolean {
  return compareVersions(remote, local) > 0
}

export function isAllowedUrl(rawUrl: string, opts: NetOptions = {}): boolean {
  let u: URL
  try {
    u = new URL(rawUrl)
  } catch {
    return false
  }
  const host = u.hostname.toLowerCase()
  const extras = Array.isArray(opts.extraAllowedOrigins) ? opts.extraAllowedOrigins : []
  const matchesExtra = extras.some((o) => {
    try {
      return new URL(o).origin === u.origin
    } catch {
      return false
    }
  })
  if (u.protocol === 'http:') {
    const isLoopback = host === '127.0.0.1' || host === 'localhost'
    return isLoopback && (Boolean(opts.allowLocalHttp) || matchesExtra)
  }
  if (u.protocol !== 'https:') return false
  if (matchesExtra) return true
  return ALLOWED_HOST_SUFFIXES.some((s) => host === s || host.endsWith('.' + s))
}

interface GithubAsset {
  name?: string
  browser_download_url?: string
  size?: number
  digest?: string
}

interface GithubRelease {
  tag_name?: string
  body?: string
  draft?: boolean
  prerelease?: boolean
  assets?: GithubAsset[]
}

export function pickReleaseFromGithubJson(
  json: unknown,
  assetNames: string | string[] = 'EchoStatus.exe',
  allowPrerelease = false,
): ReleaseInfo | null {
  const rel = json as GithubRelease
  if (!rel || typeof rel !== 'object' || !rel.tag_name || rel.draft || (rel.prerelease && !allowPrerelease)) return null
  const assets = Array.isArray(rel.assets) ? rel.assets : []
  const candidates = Array.isArray(assetNames) ? assetNames : [assetNames]

  let chosen: GithubAsset | undefined
  for (const name of candidates) {
    chosen = assets.find((a) => (a.name || '').toLowerCase() === name.toLowerCase())
    if (chosen) break
  }
  if (!chosen || !chosen.browser_download_url) return null

  const pickedName = chosen.name || candidates[0] || 'EchoStatus.exe'
  const assetKind: 'zip' | 'exe' = pickedName.toLowerCase().endsWith('.zip') ? 'zip' : 'exe'

  let sha = ''
  const digest = String(chosen.digest || '')
  const dm = /^sha256:([a-f0-9]{64})$/i.exec(digest)
  if (dm) sha = dm[1].toLowerCase()

  if (!sha) {
    const bm = /sha-?256\s*[:=]\s*([a-f0-9]{64})/i.exec(rel.body || '')
    if (bm) sha = bm[1].toLowerCase()
  }

  const shaAsset = assets.find(
    (a) => (a.name || '').toLowerCase() === (pickedName + '.sha256').toLowerCase(),
  )

  return {
    version: String(rel.tag_name).replace(/^v/i, ''),
    tag: String(rel.tag_name),
    assetName: pickedName,
    assetUrl: chosen.browser_download_url,
    assetKind,
    size: Number(chosen.size) || 0,
    sha256: sha,
    sha256AssetUrl: shaAsset?.browser_download_url || '',
    notes: String(rel.body || '').slice(0, 1200),
  }
}

function requestOnce(
  rawUrl: string,
  headers: Record<string, string>,
  timeoutMs: number,
): Promise<http.IncomingMessage> {
  return new Promise((resolve, reject) => {
    const mod = rawUrl.startsWith('https:') ? https : http
    const req = mod.get(rawUrl, { headers }, (res) => resolve(res))
    req.setTimeout(timeoutMs, () => req.destroy(new Error('timeout')))
    req.on('error', reject)
  })
}

async function openFollowingRedirects(
  rawUrl: string,
  opts: NetOptions,
  extraHeaders: Record<string, string> = {},
): Promise<http.IncomingMessage> {
  let current = rawUrl
  for (let hop = 0; hop < 6; hop++) {
    if (!isAllowedUrl(current, opts)) {
      throw new Error('URL bloqueada pela politica de seguranca: ' + current)
    }
    const res = await requestOnce(
      current,
      { 'User-Agent': 'EchoStatus-Updater', Accept: '*/*', ...extraHeaders },
      opts.timeoutMs ?? 20000,
    )
    const code = res.statusCode || 0
    if (code >= 300 && code < 400 && res.headers.location) {
      res.resume()
      current = new URL(res.headers.location, current).toString()
      continue
    }
    if (code < 200 || code >= 300) {
      res.resume()
      throw new Error('HTTP ' + code)
    }
    return res
  }
  throw new Error('Redirecionamentos demais')
}

export async function httpGetText(
  rawUrl: string,
  opts: NetOptions = {},
  maxBytes = 2_000_000,
): Promise<string> {
  const res = await openFollowingRedirects(rawUrl, opts, {
    Accept: 'application/vnd.github+json, text/plain, */*',
  })
  const chunks: Buffer[] = []
  let total = 0
  for await (const chunk of res) {
    const b = Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk)
    total += b.length
    if (total > maxBytes) {
      res.destroy()
      throw new Error('Resposta grande demais')
    }
    chunks.push(b)
  }
  return Buffer.concat(chunks).toString('utf8')
}

export async function downloadFile(
  rawUrl: string,
  dest: string,
  opts: NetOptions & { maxBytes?: number; onProgress?: (received: number, total: number) => void } = {},
): Promise<{ sha256: string; bytes: number }> {
  const res = await openFollowingRedirects(rawUrl, opts)
  const total = Number(res.headers['content-length'] || 0)
  const maxBytes = opts.maxBytes ?? 400 * 1024 * 1024
  fs.mkdirSync(path.dirname(dest), { recursive: true })
  const part = dest + '.part'
  const hash = crypto.createHash('sha256')
  const out = fs.createWriteStream(part)
  let received = 0
  try {
    await new Promise<void>((resolve, reject) => {
      res.on('data', (chunk: Buffer) => {
        received += chunk.length
        if (received > maxBytes) {
          res.destroy(new Error('Arquivo maior que o limite permitido'))
          return
        }
        hash.update(chunk)
        out.write(chunk)
        opts.onProgress?.(received, total)
      })
      res.on('end', () => out.end(() => resolve()))
      res.on('error', reject)
      res.on('aborted', () => reject(new Error('Download interrompido')))
      out.on('error', reject)
    })
  } catch (err) {
    try {
      out.destroy()
      fs.unlinkSync(part)
    } catch {
      // ignore
    }
    throw err
  }
  fs.renameSync(part, dest)
  return { sha256: hash.digest('hex'), bytes: received }
}

export function sha256OfFile(file: string): string {
  const h = crypto.createHash('sha256')
  h.update(fs.readFileSync(file))
  return h.digest('hex')
}

export function looksLikeWindowsExe(file: string): boolean {
  try {
    const fd = fs.openSync(file, 'r')
    const buf = Buffer.alloc(2)
    fs.readSync(fd, buf, 0, 2, 0)
    fs.closeSync(fd)
    return buf[0] === 0x4d && buf[1] === 0x5a
  } catch {
    return false
  }
}

export function looksLikeZipArchive(file: string): boolean {
  try {
    const fd = fs.openSync(file, 'r')
    const buf = Buffer.alloc(2)
    fs.readSync(fd, buf, 0, 2, 0)
    fs.closeSync(fd)
    return buf[0] === 0x50 && buf[1] === 0x4b
  } catch {
    return false
  }
}

export function buildApplyZipBatch(opts: {
  zipSrc: string
  installDir: string
  relaunchExe?: string
  relaunch: boolean
  version?: string
}): string {
  const esc = (p: string) => p.replace(/%/g, '%%')
  const psEsc = (p: string) => p.replace(/'/g, "''")
  const verFile = path.join(opts.installDir, '.echo_version')
  const lines = [
    '@echo off',
    'setlocal',
    `set "ZIPSRC=${esc(opts.zipSrc)}"`,
    `set "INST=${esc(opts.installDir)}"`,
    'set /a TRIES=0',
    ':waitunlock',
    'set /a TRIES+=1',
    'if %TRIES% GTR 40 goto apply',
    'ping -n 2 127.0.0.1 >nul',
    `powershell -NoProfile -ExecutionPolicy Bypass -Command "Expand-Archive -LiteralPath '${psEsc(opts.zipSrc)}' -DestinationPath '${psEsc(opts.installDir)}' -Force" >nul 2>&1`,
    'if errorlevel 1 goto waitunlock',
    'del /q "%ZIPSRC%" >nul 2>&1',
    'goto done',
    ':apply',
    `powershell -NoProfile -ExecutionPolicy Bypass -Command "Expand-Archive -LiteralPath '${psEsc(opts.zipSrc)}' -DestinationPath '${psEsc(opts.installDir)}' -Force" >nul 2>&1`,
    ':done',
  ]
  if (opts.version) {
    lines.push(
      `powershell -NoProfile -ExecutionPolicy Bypass -Command "Set-Content -LiteralPath '${psEsc(verFile)}' -Value '${psEsc(opts.version)}' -Encoding UTF8 -NoNewline" >nul 2>&1`,
    )
  }
  if (opts.relaunch && opts.relaunchExe) {
    lines.push(`start "" "${esc(opts.relaunchExe)}"`)
  }
  lines.push('(goto) 2>nul & del "%~f0"')
  return lines.join('\r\n') + '\r\n'
}

export function buildApplyLauncherExtractBatch(opts: {
  launcherSrc: string
  loaderDst?: string | null
  relaunch: boolean
}): string {
  const esc = (p: string) => p.replace(/%/g, '%%')
  const lines = [
    '@echo off',
    'setlocal',
    `set "SRC=${esc(opts.launcherSrc)}"`,
    'ping -n 2 127.0.0.1 >nul',
  ]
  if (opts.loaderDst) {
    lines.push(`set "LOADER=${esc(opts.loaderDst)}"`)
    lines.push('copy /y "%SRC%" "%LOADER%" >nul 2>&1')
  }
  lines.push(`start "" "%SRC%" --force-extract${opts.relaunch ? '' : ' --no-launch'}`)
  lines.push('(goto) 2>nul & del "%~f0"')
  return lines.join('\r\n') + '\r\n'
}

export function buildApplyBatch(opts: { src: string; dst: string; relaunch: boolean }): string {
  const esc = (p: string) => p.replace(/%/g, '%%')
  const lines = [
    '@echo off',
    'setlocal',
    `set "SRC=${esc(opts.src)}"`,
    `set "DST=${esc(opts.dst)}"`,
    'set /a TRIES=0',
    ':retry',
    'set /a TRIES+=1',
    'if %TRIES% GTR 60 exit /b 1',
    'copy /y "%DST%" "%DST%.bak" >nul 2>&1',
    'move /y "%SRC%" "%DST%" >nul 2>&1',
    'if errorlevel 1 (',
    '  ping -n 2 127.0.0.1 >nul',
    '  goto retry',
    ')',
  ]
  if (opts.relaunch) lines.push('start "" "%DST%"')
  lines.push('(goto) 2>nul & del "%~f0"')
  return lines.join('\r\n') + '\r\n'
}

// ---------------------------------------------------------------------------
// Gerenciador de estado do auto-update
// ---------------------------------------------------------------------------

export type UpdatePhase = 'disabled' | 'idle' | 'checking' | 'uptodate' | 'downloading' | 'ready' | 'error'

export interface UpdateState {
  phase: UpdatePhase
  currentVersion: string
  latestVersion: string
  repo: string
  autoCheck: boolean
  progress: number
  notes: string
  error: string
  lastCheckedMs: number
  canApply: boolean
}

export interface UpdateManagerOptions {
  dataDir: string
  currentVersion: string
  exePath: string | null
  installDir?: string | null
  loaderExePath?: string | null
  channel?: 'normal' | 'dev'
  preferZip?: boolean
  defaultRepo: string
  emit: (state: UpdateState) => void
  apiBase?: string
  net?: NetOptions
  getFeedUrl?: () => Promise<string | null>
  spawnApply?: (batPath: string) => void
  relaunchAfterApply?: boolean
}

interface PendingFile {
  version: string
  file: string
  sha256: string
  notes: string
  kind?: 'zip' | 'exe'
}

export class UpdateManager {
  private state: UpdateState
  private busy = false
  private applied = false
  private readonly opts: UpdateManagerOptions
  private cfgPath: string
  private pendingPath: string
  private updatesDir: string

  constructor(opts: UpdateManagerOptions) {
    this.opts = opts
    this.cfgPath = path.join(opts.dataDir, 'update_config.json')
    this.pendingPath = path.join(opts.dataDir, 'update_pending.json')
    this.updatesDir = path.join(opts.dataDir, 'updates')
    fs.mkdirSync(opts.dataDir, { recursive: true })

    let repo = opts.defaultRepo || ''
    let autoCheck = true
    try {
      const cfg = JSON.parse(fs.readFileSync(this.cfgPath, 'utf8')) as { repo?: string; autoCheck?: boolean }
      if (typeof cfg.repo === 'string') repo = cfg.repo
      if (typeof cfg.autoCheck === 'boolean') autoCheck = cfg.autoCheck
    } catch {
      // primeira execucao
    }

    this.state = {
      phase: isValidRepo(repo) || Boolean(opts.getFeedUrl) ? 'idle' : 'disabled',
      currentVersion: opts.currentVersion,
      latestVersion: '',
      repo,
      autoCheck,
      progress: 0,
      notes: '',
      error: '',
      lastCheckedMs: 0,
      canApply: Boolean(opts.exePath || opts.installDir),
    }
    this.restorePendingIfAny()
  }

  getState(): UpdateState {
    return { ...this.state }
  }

  private set(patch: Partial<UpdateState>): void {
    this.state = { ...this.state, ...patch }
    this.opts.emit(this.getState())
  }

  private saveConfig(): void {
    try {
      fs.writeFileSync(
        this.cfgPath,
        JSON.stringify({ repo: this.state.repo, autoCheck: this.state.autoCheck }, null, 2),
        'utf8',
      )
    } catch {
      // ignore
    }
  }

  setConfig(patch: { repo?: string; autoCheck?: boolean }): UpdateState {
    if (typeof patch.repo === 'string') {
      const repo = patch.repo.trim()
      this.state.repo = repo
      if (!isValidRepo(repo) && !this.opts.getFeedUrl) {
        this.state.phase = 'disabled'
      } else if (this.state.phase === 'disabled' || this.state.phase === 'error' || !repo) {
        this.state.phase = 'idle'
        this.state.error = ''
      }
    }
    if (typeof patch.autoCheck === 'boolean') this.state.autoCheck = patch.autoCheck
    this.saveConfig()
    this.opts.emit(this.getState())
    return this.getState()
  }

  private clearPending(): void {
    try {
      fs.unlinkSync(this.pendingPath)
    } catch {
      // ignore
    }
    try {
      for (const f of fs.readdirSync(this.updatesDir)) {
        try {
          fs.unlinkSync(path.join(this.updatesDir, f))
        } catch {
          // ignore
        }
      }
    } catch {
      // ignore
    }
  }

  private restorePendingIfAny(): void {
    try {
      const p = JSON.parse(fs.readFileSync(this.pendingPath, 'utf8')) as PendingFile
      if (!p || !p.file || !fs.existsSync(p.file)) {
        this.clearPending()
        return
      }
      if (!isNewerVersion(p.version, this.opts.currentVersion)) {
        this.clearPending()
        return
      }
      const isZip = p.kind === 'zip' || p.file.toLowerCase().endsWith('.zip')
      const validFile = isZip ? looksLikeZipArchive(p.file) : looksLikeWindowsExe(p.file)
      if (sha256OfFile(p.file) !== p.sha256 || !validFile) {
        this.clearPending()
        return
      }
      this.state = {
        ...this.state,
        phase: 'ready',
        latestVersion: p.version,
        notes: p.notes || '',
        progress: 100,
      }
    } catch {
      // sem pendencia
    }
  }

  async checkNow(): Promise<UpdateState> {
    if (this.busy) return this.getState()
    if (this.state.phase === 'ready') return this.getState()
    const hasGithub = isValidRepo(this.state.repo)
    const feedBase = this.opts.getFeedUrl ? await this.opts.getFeedUrl().catch(() => null) : null
    if (!hasGithub && !feedBase) {
      this.set({ phase: 'disabled', error: '' })
      return this.getState()
    }
    this.busy = true
    this.set({ phase: 'checking', error: '', progress: 0 })
    try {
      const channel = this.opts.channel === 'dev' ? 'dev' : 'normal'
      const assetPrefs = this.opts.preferZip
        ? channel === 'dev'
          ? ['EchoStatusDevDesktop.zip', 'EchoStatusDesktop.zip', 'EchoStatus-Dev.exe', 'EchoStatus.exe']
          : ['EchoStatusDesktop.zip', 'EchoStatus-Desktop.zip', 'EchoStatus.zip', 'EchoStatus.exe']
        : channel === 'dev'
          ? ['EchoStatus-Dev.exe', 'EchoStatusDevDesktop.zip', 'EchoStatus.exe']
          : ['EchoStatus.exe', 'EchoStatusDesktop.zip']

      const extraOrigins: string[] = [...(this.opts.net?.extraAllowedOrigins || [])]
      let targetRepo = this.state.repo
      let release: ReleaseInfo | null = null

      if (!hasGithub && feedBase) {
        extraOrigins.push(new URL(feedBase).origin)
        const feedUrlWithQuery = `${feedBase}${feedBase.includes('?') ? '&' : '?'}channel=${channel}`
        const feedText = await httpGetText(feedUrlWithQuery, { ...this.opts.net, extraAllowedOrigins: extraOrigins })
        const feedJson = JSON.parse(feedText) as { githubRepo?: string } & GithubRelease
        if (feedJson.githubRepo && isValidRepo(feedJson.githubRepo)) {
          targetRepo = feedJson.githubRepo.trim()
        } else {
          release = pickReleaseFromGithubJson(feedJson, assetPrefs, channel === 'dev')
        }
      }

      if (!release && isValidRepo(targetRepo)) {
        const base = this.opts.apiBase || 'https://api.github.com'
        const text = await httpGetText(`${base}/repos/${targetRepo}/releases/latest`, {
          ...this.opts.net,
          extraAllowedOrigins: extraOrigins,
        })
        release = pickReleaseFromGithubJson(JSON.parse(text), assetPrefs, channel === 'dev')
      }

      const now = Date.now()
      if (!release) {
        this.set({ phase: 'uptodate', lastCheckedMs: now, latestVersion: this.opts.currentVersion })
        return this.getState()
      }
      if (!isNewerVersion(release.version, this.opts.currentVersion)) {
        this.set({ phase: 'uptodate', lastCheckedMs: now, latestVersion: release.version })
        return this.getState()
      }

      const reqNetOpts: NetOptions = { ...this.opts.net, extraAllowedOrigins: extraOrigins }
      let sha = release.sha256
      if (!sha && release.sha256AssetUrl) {
        const shaText = await httpGetText(release.sha256AssetUrl, reqNetOpts, 4096)
        const m = /([a-f0-9]{64})/i.exec(shaText)
        if (m) sha = m[1].toLowerCase()
      }
      if (!sha) {
        this.set({
          phase: 'error',
          lastCheckedMs: now,
          latestVersion: release.version,
          error:
            'A versao ' +
            release.version +
            ' nao traz SHA-256 (asset digest, arquivo EchoStatus.exe.sha256 ou "sha256: ..." na descricao). Atualizacao recusada por seguranca.',
        })
        return this.getState()
      }

      this.set({
        phase: 'downloading',
        lastCheckedMs: now,
        latestVersion: release.version,
        notes: release.notes,
        progress: 0,
      })
      fs.mkdirSync(this.updatesDir, { recursive: true })
      const ext = release.assetKind === 'zip' ? 'zip' : 'exe'
      const dest = path.join(this.updatesDir, `EchoStatus-${release.version}.${ext}`)
      let lastEmit = 0
      const result = await downloadFile(release.assetUrl, dest, {
        ...reqNetOpts,
        onProgress: (recv, total) => {
          const nowMs = Date.now()
          if (nowMs - lastEmit < 400) return
          lastEmit = nowMs
          const pct = total > 0 ? Math.min(99, Math.floor((recv / total) * 100)) : 0
          this.set({ progress: pct })
        },
      })

      if (result.sha256 !== sha) {
        try {
          fs.unlinkSync(dest)
        } catch {
          // ignore
        }
        this.set({ phase: 'error', error: 'SHA-256 do arquivo baixado nao confere. Download descartado.' })
        return this.getState()
      }
      const formatValid =
        release.assetKind === 'zip' ? looksLikeZipArchive(dest) : looksLikeWindowsExe(dest)
      if (!formatValid) {
        try {
          fs.unlinkSync(dest)
        } catch {
          // ignore
        }
        this.set({
          phase: 'error',
          error:
            release.assetKind === 'zip'
              ? 'Arquivo baixado nao e um pacote ZIP valido.'
              : 'Arquivo baixado nao e um executavel do Windows valido.',
        })
        return this.getState()
      }

      const pending: PendingFile = {
        version: release.version,
        file: dest,
        sha256: sha,
        notes: release.notes,
        kind: release.assetKind,
      }
      fs.writeFileSync(this.pendingPath, JSON.stringify(pending), 'utf8')
      this.set({ phase: 'ready', progress: 100, error: '' })
    } catch (err) {
      this.set({
        phase: 'error',
        error: 'Falha ao verificar atualizacao: ' + (err instanceof Error ? err.message : String(err)),
      })
    } finally {
      this.busy = false
    }
    return this.getState()
  }

  /** Cria o script que atualiza o app (pasta descompactada via ZIP ou .exe portatil) ao fechar. */
  applyNow(relaunch?: boolean): boolean {
    if (this.applied) return true
    if (this.state.phase !== 'ready') return false
    if (!this.opts.exePath && !this.opts.installDir) return false
    let pending: PendingFile
    try {
      pending = JSON.parse(fs.readFileSync(this.pendingPath, 'utf8')) as PendingFile
    } catch {
      return false
    }
    if (!fs.existsSync(pending.file) || sha256OfFile(pending.file) !== pending.sha256) return false

    const bat = path.join(this.opts.dataDir, 'apply_update.cmd')
    const shouldRelaunch = typeof relaunch === 'boolean' ? relaunch : this.opts.relaunchAfterApply !== false
    const isZip = pending.kind === 'zip' || pending.file.toLowerCase().endsWith('.zip')
    if (isZip) {
      const targetDir =
        this.opts.installDir ||
        (this.opts.exePath ? path.dirname(this.opts.exePath) : '')
      if (!targetDir) return false
      fs.writeFileSync(
        bat,
        buildApplyZipBatch({
          zipSrc: pending.file,
          installDir: targetDir,
          relaunchExe: this.opts.exePath || undefined,
          relaunch: shouldRelaunch,
          version: pending.version,
        }),
        'ascii',
      )
    } else if (this.opts.installDir) {
      const loaderDst =
        this.opts.loaderExePath &&
        !path
          .resolve(this.opts.loaderExePath)
          .toLowerCase()
          .startsWith(path.resolve(this.opts.installDir).toLowerCase())
          ? this.opts.loaderExePath
          : null
      fs.writeFileSync(
        bat,
        buildApplyLauncherExtractBatch({
          launcherSrc: pending.file,
          loaderDst,
          relaunch: shouldRelaunch,
        }),
        'ascii',
      )
    } else {
      if (!this.opts.exePath) return false
      fs.writeFileSync(
        bat,
        buildApplyBatch({
          src: pending.file,
          dst: this.opts.exePath,
          relaunch: shouldRelaunch,
        }),
        'ascii',
      )
    }
    const run =
      this.opts.spawnApply ||
      ((b: string) => {
        const child = spawn('cmd.exe', ['/c', b], { detached: true, stdio: 'ignore', windowsHide: true })
        child.unref()
      })
    run(bat)
    this.applied = true
    try {
      fs.unlinkSync(this.pendingPath)
    } catch {
      // ignore
    }
    return true
  }

  /** Chamado ao fechar o app: aplica sozinho se ja houver update baixado. */
  applyOnQuitIfReady(): boolean {
    try {
      return this.applyNow(this.opts.relaunchAfterApply === true)
    } catch {
      return false
    }
  }
}
