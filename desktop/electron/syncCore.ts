import * as crypto from 'crypto'
import * as fs from 'fs'
import * as path from 'path'

// ---------------------------------------------------------------------------
// Sincronizacao na nuvem do EchoStatus: arquivo unico criptografado
// (AES-256-GCM + scrypt) numa pasta que o usuario ja sincroniza
// (OneDrive / Google Drive / Dropbox). Nunca inclui tokens do Discord.
// ---------------------------------------------------------------------------

export const SYNC_FILE_NAME = 'EchoStatusSync.enc'

export class SyncError extends Error {
  code: 'wrong-password' | 'no-file' | 'corrupt' | 'not-configured' | 'io'
  constructor(code: SyncError['code'], message: string) {
    super(message)
    this.code = code
  }
}

interface Envelope {
  v: 1
  kdf: 'scrypt'
  salt: string
  iv: string
  tag: string
  ct: string
  updatedAtMs: number
}

function deriveKey(password: string, salt: Buffer): Buffer {
  return crypto.scryptSync(password, salt, 32, { N: 16384, r: 8, p: 1 })
}

function aad(updatedAtMs: number): Buffer {
  return Buffer.from('echostatus-sync-v1|' + updatedAtMs, 'utf8')
}

export function encryptBundle(bundleJson: string, password: string, updatedAtMs: number): string {
  if (!password) throw new SyncError('not-configured', 'Senha de sincronizacao ausente.')
  const salt = crypto.randomBytes(16)
  const iv = crypto.randomBytes(12)
  const key = deriveKey(password, salt)
  const cipher = crypto.createCipheriv('aes-256-gcm', key, iv)
  cipher.setAAD(aad(updatedAtMs))
  const ct = Buffer.concat([cipher.update(Buffer.from(bundleJson, 'utf8')), cipher.final()])
  const env: Envelope = {
    v: 1,
    kdf: 'scrypt',
    salt: salt.toString('base64'),
    iv: iv.toString('base64'),
    tag: cipher.getAuthTag().toString('base64'),
    ct: ct.toString('base64'),
    updatedAtMs,
  }
  return JSON.stringify(env)
}

function parseEnvelope(fileText: string): Envelope {
  try {
    const env = JSON.parse(fileText) as Envelope
    if (env.v !== 1 || !env.salt || !env.iv || !env.tag || !env.ct || !Number.isFinite(env.updatedAtMs)) {
      throw new Error('bad')
    }
    return env
  } catch {
    throw new SyncError('corrupt', 'Arquivo de sincronizacao corrompido ou de formato desconhecido.')
  }
}

export function readEnvelopeMeta(fileText: string): { updatedAtMs: number } {
  return { updatedAtMs: parseEnvelope(fileText).updatedAtMs }
}

export function decryptBundle(
  fileText: string,
  password: string,
): { bundleJson: string; updatedAtMs: number } {
  const env = parseEnvelope(fileText)
  try {
    const key = deriveKey(password, Buffer.from(env.salt, 'base64'))
    const decipher = crypto.createDecipheriv('aes-256-gcm', key, Buffer.from(env.iv, 'base64'))
    decipher.setAAD(aad(env.updatedAtMs))
    decipher.setAuthTag(Buffer.from(env.tag, 'base64'))
    const plain = Buffer.concat([decipher.update(Buffer.from(env.ct, 'base64')), decipher.final()])
    return { bundleJson: plain.toString('utf8'), updatedAtMs: env.updatedAtMs }
  } catch {
    throw new SyncError('wrong-password', 'Senha incorreta (ou arquivo adulterado).')
  }
}

export interface SyncConfigView {
  folder: string
  hasPassword: boolean
  autoSync: boolean
  lastSyncedAtMs: number
  lastPushedHash: string
  fileExists: boolean
  remoteUpdatedAtMs: number
  secureStorage: boolean
}

interface StoredConfig {
  folder: string
  passwordEnc: string
  autoSync: boolean
  lastSyncedAtMs: number
  lastPushedHash: string
}

export interface SyncStoreOptions {
  dataDir: string
  encryptSecret: ((plain: string) => string) | null
  decryptSecret: ((enc: string) => string) | null
}

export class SyncStore {
  private cfg: StoredConfig
  private readonly cfgPath: string

  constructor(private readonly opts: SyncStoreOptions) {
    fs.mkdirSync(opts.dataDir, { recursive: true })
    this.cfgPath = path.join(opts.dataDir, 'sync_config.json')
    this.cfg = { folder: '', passwordEnc: '', autoSync: true, lastSyncedAtMs: 0, lastPushedHash: '' }
    try {
      const raw = JSON.parse(fs.readFileSync(this.cfgPath, 'utf8')) as Partial<StoredConfig>
      this.cfg = { ...this.cfg, ...raw }
    } catch {
      // primeira execucao
    }
  }

  private persist(): void {
    fs.writeFileSync(this.cfgPath, JSON.stringify(this.cfg, null, 2), 'utf8')
  }

  private filePath(): string {
    return path.join(this.cfg.folder, SYNC_FILE_NAME)
  }

  private password(): string {
    if (!this.cfg.passwordEnc || !this.opts.decryptSecret) return ''
    try {
      return this.opts.decryptSecret(this.cfg.passwordEnc)
    } catch {
      return ''
    }
  }

  getConfig(): SyncConfigView {
    let fileExists = false
    let remoteUpdatedAtMs = 0
    if (this.cfg.folder) {
      try {
        const text = fs.readFileSync(this.filePath(), 'utf8')
        fileExists = true
        remoteUpdatedAtMs = readEnvelopeMeta(text).updatedAtMs
      } catch {
        // sem arquivo
      }
    }
    return {
      folder: this.cfg.folder,
      hasPassword: Boolean(this.password()),
      autoSync: this.cfg.autoSync,
      lastSyncedAtMs: this.cfg.lastSyncedAtMs,
      lastPushedHash: this.cfg.lastPushedHash,
      fileExists,
      remoteUpdatedAtMs,
      secureStorage: Boolean(this.opts.encryptSecret),
    }
  }

  configure(patch: { folder?: string; password?: string; autoSync?: boolean }): SyncConfigView {
    if (typeof patch.folder === 'string') {
      const f = patch.folder.trim()
      if (f && !fs.existsSync(f)) throw new SyncError('io', 'A pasta escolhida nao existe.')
      this.cfg.folder = f
    }
    if (typeof patch.password === 'string' && patch.password.length > 0) {
      if (!this.opts.encryptSecret) {
        this.cfg.passwordEnc = ''
        throw new SyncError('io', 'Armazenamento seguro do Windows indisponivel; senha nao pode ser lembrada.')
      }
      this.cfg.passwordEnc = this.opts.encryptSecret(patch.password)
    }
    if (typeof patch.autoSync === 'boolean') this.cfg.autoSync = patch.autoSync
    this.persist()
    return this.getConfig()
  }

  forget(): SyncConfigView {
    this.cfg = { folder: '', passwordEnc: '', autoSync: true, lastSyncedAtMs: 0, lastPushedHash: '' }
    this.persist()
    return this.getConfig()
  }

  push(bundleJson: string, hash: string, nowMs = Date.now()): { updatedAtMs: number } {
    if (!this.cfg.folder) throw new SyncError('not-configured', 'Escolha uma pasta de sincronizacao primeiro.')
    const pw = this.password()
    if (!pw) throw new SyncError('not-configured', 'Defina a senha de sincronizacao primeiro.')
    const text = encryptBundle(bundleJson, pw, nowMs)
    const target = this.filePath()
    try {
      if (fs.existsSync(target)) fs.copyFileSync(target, target + '.bak')
      const tmp = target + '.tmp'
      fs.writeFileSync(tmp, text, 'utf8')
      fs.renameSync(tmp, target)
    } catch (err) {
      throw new SyncError('io', 'Nao foi possivel gravar na pasta: ' + (err instanceof Error ? err.message : String(err)))
    }
    this.cfg.lastSyncedAtMs = nowMs
    this.cfg.lastPushedHash = hash
    this.persist()
    return { updatedAtMs: nowMs }
  }

  pull(): { bundleJson: string; updatedAtMs: number } {
    if (!this.cfg.folder) throw new SyncError('not-configured', 'Escolha uma pasta de sincronizacao primeiro.')
    const pw = this.password()
    if (!pw) throw new SyncError('not-configured', 'Defina a senha de sincronizacao primeiro.')
    let text: string
    try {
      text = fs.readFileSync(this.filePath(), 'utf8')
    } catch {
      throw new SyncError('no-file', 'Ainda nao existe backup nesta pasta.')
    }
    return decryptBundle(text, pw)
  }

  markSynced(updatedAtMs: number, hash: string): void {
    this.cfg.lastSyncedAtMs = updatedAtMs
    this.cfg.lastPushedHash = hash
    this.persist()
  }
}
