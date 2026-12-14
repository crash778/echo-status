import crypto from 'node:crypto'
import fs from 'node:fs'
import path from 'node:path'
import {
  CODE_6_REGEX,
  EMAIL_REGEX,
  HWID_REGEX,
  USERNAME_REGEX,
  constantTimeEqualHex,
  generate6DigitCode,
  generateInviteCode,
  generateSessionToken,
  hashPasswordScrypt,
  hmacSha256Hex,
  isValidInviteFormat,
  maskEmail,
  normalizeInviteCode,
  sha256Hex,
  verifyPasswordScrypt,
} from './crypto.mjs'
import { DEFAULT_WELCOME_MESSAGE } from './mailer.mjs'

const CODE_TTL_MS = 15 * 60 * 1000
const RESEND_COOLDOWN_MS = 30 * 1000
const MAX_CODE_ATTEMPTS = 5
const SESSION_TTL_MS = 365 * 24 * 60 * 60 * 1000
const MAX_RPC_IMAGE_BYTES = 2 * 1024 * 1024
const RPC_IMAGE_CACHE_MAX = 32
const ASSIGNABLE_ROLES = new Set(['member', 'vip', 'staff', 'adm', 'dev'])
const ROLE_PRIORITY = ['dono', 'dev', 'adm', 'staff', 'vip', 'member']

function detectImageMimeFromBuffer(buf) {
  if (!Buffer.isBuffer(buf) || buf.length < 8) return null
  // PNG: 89 50 4E 47 0D 0A 1A 0A
  if (
    buf[0] === 0x89 &&
    buf[1] === 0x50 &&
    buf[2] === 0x4e &&
    buf[3] === 0x47 &&
    buf[4] === 0x0d &&
    buf[5] === 0x0a &&
    buf[6] === 0x1a &&
    buf[7] === 0x0a
  ) {
    return { mimeType: 'image/png', ext: 'png' }
  }
  // JPEG: FF D8 FF
  if (buf[0] === 0xff && buf[1] === 0xd8 && buf[2] === 0xff) {
    return { mimeType: 'image/jpeg', ext: 'jpg' }
  }
  // GIF87a / GIF89a
  if (
    buf[0] === 0x47 &&
    buf[1] === 0x49 &&
    buf[2] === 0x46 &&
    buf[3] === 0x38 &&
    (buf[4] === 0x37 || buf[4] === 0x39) &&
    buf[5] === 0x61
  ) {
    return { mimeType: 'image/gif', ext: 'gif' }
  }
  // WEBP: RIFF....WEBP
  if (
    buf.length >= 12 &&
    buf.subarray(0, 4).toString('ascii') === 'RIFF' &&
    buf.subarray(8, 12).toString('ascii') === 'WEBP'
  ) {
    return { mimeType: 'image/webp', ext: 'webp' }
  }
  return null
}

function normalizeUserRole(rawRole) {
  const clean = String(rawRole || '').trim().toLowerCase()
  if (clean === 'membro') return 'member'
  return clean
}

function normalizeUserRolesList(rawRoles, fallbackRole = 'member', isOwner = false) {
  if (isOwner) return ['dono']
  const rawList = Array.isArray(rawRoles)
    ? rawRoles
    : typeof rawRoles === 'string' && rawRoles.trim().length > 0
      ? rawRoles.split(',')
      : [fallbackRole || 'member']

  const valid = []
  for (const item of rawList) {
    const clean = normalizeUserRole(item)
    if (ASSIGNABLE_ROLES.has(clean) && !valid.includes(clean)) {
      valid.push(clean)
    }
  }
  const elevated = valid.filter((r) => r !== 'member')
  const list = elevated.length > 0 ? elevated : ['member']
  list.sort((a, b) => ROLE_PRIORITY.indexOf(a) - ROLE_PRIORITY.indexOf(b))
  return list
}

function getPrimaryRoleFromList(roles, isOwner = false) {
  if (isOwner) return 'dono'
  const list = normalizeUserRolesList(roles, 'member', false)
  return list[0] || 'member'
}

export class AuthStore {
  constructor({ dbPath, tokenSecret, mailer, storage = null }) {
    this.dbPath = dbPath
    this.tokenSecret = tokenSecret || sha256Hex(dbPath + '::echo-auth-secret')
    this.mailer = mailer
    this.storage = storage
    this.queue = Promise.resolve()
    this._dirty = false
    this._rpcImageCache = new Map()
    this.data = this._loadFromDisk()
  }

  _normalizeLoadedData(parsed) {
    return {
      version: 1,
      nextUid: Number.isInteger(parsed?.nextUid) && parsed.nextUid >= 1 ? parsed.nextUid : 1,
      users: Array.isArray(parsed?.users) ? parsed.users : [],
      invites: Array.isArray(parsed?.invites) ? parsed.invites : [],
      challenges: Array.isArray(parsed?.challenges) ? parsed.challenges : [],
      sessions: Array.isArray(parsed?.sessions) ? parsed.sessions : [],
    }
  }

  async init() {
    if (!this.storage) return
    await this._withLock(async () => {
      const remote = await this.storage.loadDb()
      if (remote && typeof remote === 'object') {
        this.data = this._normalizeLoadedData(remote)
        this._writeDiskSync()
      } else if (this.data.users.length > 0 || this.data.invites.length > 0) {
        await this.storage.saveDb(this.data)
      }
    })
  }

  _defaultData() {
    return {
      version: 1,
      nextUid: 1,
      users: [],
      invites: [],
      challenges: [],
      sessions: [],
    }
  }

  _loadFromDisk() {
    if (!this.dbPath || this.dbPath === ':memory:') {
      return this._defaultData()
    }
    try {
      if (fs.existsSync(this.dbPath)) {
        const raw = fs.readFileSync(this.dbPath, 'utf8')
        const parsed = JSON.parse(raw)
        if (parsed && typeof parsed === 'object') {
          return {
            version: 1,
            nextUid: Number.isInteger(parsed.nextUid) && parsed.nextUid >= 1 ? parsed.nextUid : 1,
            users: Array.isArray(parsed.users) ? parsed.users : [],
            invites: Array.isArray(parsed.invites) ? parsed.invites : [],
            challenges: Array.isArray(parsed.challenges) ? parsed.challenges : [],
            sessions: Array.isArray(parsed.sessions) ? parsed.sessions : [],
          }
        }
      }
    } catch {
      const bak = `${this.dbPath}.bak`
      if (fs.existsSync(bak)) {
        try {
          const parsed = JSON.parse(fs.readFileSync(bak, 'utf8'))
          if (parsed && typeof parsed === 'object') {
            return {
              version: 1,
              nextUid: Number.isInteger(parsed.nextUid) && parsed.nextUid >= 1 ? parsed.nextUid : 1,
              users: Array.isArray(parsed.users) ? parsed.users : [],
              invites: Array.isArray(parsed.invites) ? parsed.invites : [],
              challenges: Array.isArray(parsed.challenges) ? parsed.challenges : [],
              sessions: Array.isArray(parsed.sessions) ? parsed.sessions : [],
            }
          }
        } catch {
          // fall back to empty default
        }
      }
    }
    return this._defaultData()
  }

  _writeDiskSync() {
    if (!this.dbPath || this.dbPath === ':memory:') return
    const dir = path.dirname(this.dbPath)
    if (!fs.existsSync(dir)) {
      fs.mkdirSync(dir, { recursive: true })
    }
    const tmp = `${this.dbPath}.${process.pid}.tmp`
    const json = JSON.stringify(this.data, null, 2)
    fs.writeFileSync(tmp, json, 'utf8')
    if (fs.existsSync(this.dbPath)) {
      try {
        fs.copyFileSync(this.dbPath, `${this.dbPath}.bak`)
      } catch {
        // best effort backup
      }
    }
    fs.renameSync(tmp, this.dbPath)
  }

  _saveToDisk() {
    this._writeDiskSync()
    if (this.storage) {
      this._dirty = true
    }
  }

  _withLock(fn) {
    const run = this.queue.then(async () => {
      this._dirty = false
      let result
      try {
        result = await fn()
      } catch (err) {
        if (this._dirty && this.storage) {
          await this.storage.saveDb(this.data)
          this._dirty = false
        }
        throw err
      }
      if (this._dirty && this.storage) {
        await this.storage.saveDb(this.data)
        this._dirty = false
      }
      return result
    })
    this.queue = run.catch(() => {})
    return run
  }

  _pruneExpired(now = Date.now()) {
    this.data.challenges = this.data.challenges.filter(
      (c) => !c.consumed && c.expiresAtMs > now,
    )
    this.data.sessions = this.data.sessions.filter(
      (s) => s.expiresAtMs > now,
    )
  }

  _allocateNextFreeUid() {
    const used = new Set(this.data.users.map((u) => u.uid))
    let candidate = Math.max(1, this.data.nextUid || 1)
    while (used.has(candidate)) {
      candidate++
    }
    this.data.nextUid = candidate + 1
    return candidate
  }

  _recomputeNextUidFloor() {
    let maxUid = 0
    for (const u of this.data.users) {
      if (u.uid > maxUid) maxUid = u.uid
    }
    if ((this.data.nextUid || 1) <= maxUid) {
      this.data.nextUid = maxUid + 1
    }
  }

  _findUserByLogin(login) {
    const q = String(login || '').trim().toLowerCase()
    if (!q) return null
    return (
      this.data.users.find(
        (u) => u.username.toLowerCase() === q || u.email.toLowerCase() === q,
      ) || null
    )
  }

  _sanitizeUser(u) {
    const isOwner = u.uid === 0 || Boolean(u.isOwner)
    const roles = normalizeUserRolesList(u.roles, u.role || 'member', isOwner)
    const primaryRole = getPrimaryRoleFromList(roles, isOwner)
    return {
      uid: u.uid,
      username: u.username,
      email: u.email,
      maskedEmail: maskEmail(u.email),
      isVerified: Boolean(u.isVerified),
      isOwner,
      role: primaryRole,
      roles,
      hasTrustedHwid: Boolean(u.trustedHwidHash),
      trustedHwidPreview: u.trustedHwidHash ? `${u.trustedHwidHash.slice(0, 10)}...` : '',
      inviteUsed: u.inviteUsed || '',
      createdAtMs: u.createdAtMs || 0,
      lastLoginMs: u.lastLoginMs || 0,
      updatedAtMs: u.updatedAtMs || 0,
    }
  }

  _issueSession(uid, hwidHash, rememberMe) {
    const token = generateSessionToken()
    const now = Date.now()
    const tokenHash = sha256Hex(token)
    this.data.sessions.push({
      tokenHash,
      uid,
      hwidHash: String(hwidHash || '').toLowerCase(),
      rememberMe: Boolean(rememberMe),
      createdAtMs: now,
      expiresAtMs: now + SESSION_TTL_MS,
    })
    return token
  }

  _revokeUserSessions(uid, exceptTokenHash = null) {
    this.data.sessions = this.data.sessions.filter(
      (s) => s.uid !== uid || (exceptTokenHash && s.tokenHash === exceptTokenHash),
    )
  }

  async ensureOwnerSeed({ username, email, password, hwidHash = '' }) {
    return this._withLock(() => {
      const existingOwner = this.data.users.find((u) => u.uid === 0)
      if (existingOwner) {
        return { created: false, user: this._sanitizeUser(existingOwner) }
      }
      if (!username || !email || !password) {
        return { created: false, user: null }
      }
      const cleanUser = String(username).trim()
      const cleanEmail = String(email).trim().toLowerCase()
      const { saltHex, hashHex } = hashPasswordScrypt(password)
      const now = Date.now()
      const owner = {
        uid: 0,
        username: cleanUser,
        email: cleanEmail,
        passwordHash: hashHex,
        passwordSalt: saltHex,
        isVerified: true,
        isOwner: true,
        role: 'dono',
        roles: ['dono'],
        trustedHwidHash: HWID_REGEX.test(hwidHash) ? hwidHash.toLowerCase() : '',
        inviteUsed: 'OWNER_ROOT',
        createdAtMs: now,
        lastLoginMs: 0,
        updatedAtMs: now,
      }
      this.data.users.push(owner)
      this._saveToDisk()
      return { created: true, user: this._sanitizeUser(owner) }
    })
  }

  hasOwnerAccount() {
    return this.data.users.some((u) => u.uid === 0)
  }

  async bootstrapOwner({ username, email, password, hwidHash, rememberMe = true }) {
    return this._withLock(() => {
      if (this.hasOwnerAccount()) {
        return { ok: false, status: 409, error: 'Conta do dono (UID 0) já existe.' }
      }
      const cleanUser = String(username || '').trim()
      const cleanEmail = String(email || '').trim().toLowerCase()
      if (!USERNAME_REGEX.test(cleanUser)) {
        return { ok: false, status: 400, error: 'Nome inválido (3-24 caracteres alfanuméricos, ponto, _ ou -).' }
      }
      if (!EMAIL_REGEX.test(cleanEmail)) {
        return { ok: false, status: 400, error: 'Informe um e-mail válido.' }
      }
      if (String(password || '').length < 6) {
        return { ok: false, status: 400, error: 'Senha deve ter pelo menos 6 caracteres.' }
      }
      const normHwid = String(hwidHash || '').trim().toLowerCase()
      if (!HWID_REGEX.test(normHwid)) {
        return { ok: false, status: 400, error: 'HWID inválido.' }
      }

      const { saltHex, hashHex } = hashPasswordScrypt(password)
      const now = Date.now()
      const owner = {
        uid: 0,
        username: cleanUser,
        email: cleanEmail,
        passwordHash: hashHex,
        passwordSalt: saltHex,
        isVerified: true,
        isOwner: true,
        role: 'dono',
        roles: ['dono'],
        trustedHwidHash: normHwid,
        inviteUsed: 'OWNER_ROOT',
        createdAtMs: now,
        lastLoginMs: now,
        updatedAtMs: now,
      }
      this.data.users.push(owner)
      const sessionToken = this._issueSession(0, normHwid, rememberMe)
      this._saveToDisk()
      return {
        ok: true,
        status: 200,
        authenticated: true,
        sessionToken,
        user: this._sanitizeUser(owner),
      }
    })
  }

  async startRegister({ username, email, password, inviteCode, hwidHash, rememberMe, devBuildOnly = false }) {
    if (devBuildOnly) {
      return {
        ok: false,
        status: 403,
        devAccessDenied: true,
        error: 'A build DEV é exclusiva do Dono (UID #0). Use a build Normal para registrar contas.',
      }
    }
    const cleanUser = String(username || '').trim()
    const cleanEmail = String(email || '').trim().toLowerCase()
    const normInvite = normalizeInviteCode(inviteCode)
    const normHwid = String(hwidHash || '').trim().toLowerCase()

    if (!USERNAME_REGEX.test(cleanUser)) {
      return { ok: false, status: 400, error: 'Nome de usuário inválido (use 3 a 24 letras, números, ., _ ou -).' }
    }
    if (!EMAIL_REGEX.test(cleanEmail)) {
      return { ok: false, status: 400, error: 'Informe um endereço de e-mail válido.' }
    }
    if (String(password || '').length < 6) {
      return { ok: false, status: 400, error: 'A senha deve ter pelo menos 6 caracteres.' }
    }
    if (!isValidInviteFormat(normInvite)) {
      return { ok: false, status: 400, error: 'Formato de invite inválido (esperado código de 48 caracteres hexadecimais).' }
    }
    if (!HWID_REGEX.test(normHwid)) {
      return { ok: false, status: 400, error: 'Identificação de hardware (HWID) inválida.' }
    }

    return this._withLock(async () => {
      this._pruneExpired()
      if (!this.hasOwnerAccount()) {
        return {
          ok: false,
          status: 400,
          error: 'Conta do Dono (UID 0) ainda não foi configurada no servidor.',
        }
      }

      if (this.data.users.some((u) => u.username.toLowerCase() === cleanUser.toLowerCase())) {
        return { ok: false, status: 409, error: 'Esse nome de usuário já está em uso.' }
      }
      if (this.data.users.some((u) => u.email.toLowerCase() === cleanEmail)) {
        return { ok: false, status: 409, error: 'Esse e-mail já está cadastrado.' }
      }

      const invite = this.data.invites.find((inv) => inv.code === normInvite)
      if (!invite || invite.revoked) {
        return { ok: false, status: 403, error: 'Invite inválido ou revogado.' }
      }
      if (invite.usedCount >= invite.maxUses) {
        return { ok: false, status: 403, error: 'Esse invite já atingiu o limite máximo de usos.' }
      }

      const mailSummary = this.mailer.getSafeSummary()
      if (!mailSummary.configured || mailSummary.welcomeOnly) {
        const inviteSnapshot = this.data.invites.find((inv) => inv.code === normInvite)
        const { saltHex, hashHex } = hashPasswordScrypt(password)
        const now = Date.now()
        const uid = this._allocateNextFreeUid()
        const user = {
          uid,
          username: cleanUser,
          email: cleanEmail,
          passwordHash: hashHex,
          passwordSalt: saltHex,
          isVerified: true,
          isOwner: false,
          role: 'member',
          roles: ['member'],
          trustedHwidHash: normHwid,
          inviteUsed: inviteSnapshot.code,
          createdAtMs: now,
          lastLoginMs: now,
          updatedAtMs: now,
        }
        this.data.users.push(user)
        inviteSnapshot.usedCount++
        if (!Array.isArray(inviteSnapshot.usedByUids)) inviteSnapshot.usedByUids = []
        inviteSnapshot.usedByUids.push(uid)
        const sessionToken = this._issueSession(uid, normHwid, Boolean(rememberMe))
        this._saveToDisk()

        let welcomeEmailSent = false
        if (mailSummary.configured && typeof this.mailer.sendWelcomeEmail === 'function') {
          try {
            const sent = await this.mailer.sendWelcomeEmail({
              to: cleanEmail,
              username: cleanUser,
              uid,
            })
            welcomeEmailSent = Boolean(sent && sent.delivered)
          } catch {
            welcomeEmailSent = false
          }
        }

        const welcomeMessage = String(
          this.mailer.config?.template?.welcomeText || DEFAULT_WELCOME_MESSAGE,
        ).trim()

        return {
          ok: true,
          status: 200,
          authenticated: true,
          verificationRequired: false,
          welcomeOnly: true,
          welcomeEmailSent,
          welcomeMessage,
          sessionToken,
          rememberMe: Boolean(rememberMe),
          user: this._sanitizeUser(user),
        }
      }

      const code = generate6DigitCode()
      const challengeId = generateSessionToken().slice(0, 32)
      const now = Date.now()
      const { saltHex, hashHex } = hashPasswordScrypt(password)

      const mailRes = await this.mailer.sendVerificationEmail({
        to: cleanEmail,
        username: cleanUser,
        code,
        purpose: 'register',
      })

      this.data.challenges = this.data.challenges.filter(
        (c) => !(c.purpose === 'register' && c.email === cleanEmail),
      )

      this.data.challenges.push({
        id: challengeId,
        purpose: 'register',
        uid: null,
        username: cleanUser,
        email: cleanEmail,
        passwordHash: hashHex,
        passwordSalt: saltHex,
        inviteCode: normInvite,
        targetHwidHash: normHwid,
        rememberMe: Boolean(rememberMe),
        codeHash: hmacSha256Hex(this.tokenSecret, `${challengeId}:${code}`),
        createdAtMs: now,
        lastSentAtMs: now,
        expiresAtMs: now + CODE_TTL_MS,
        attempts: 0,
        consumed: false,
      })

      this._saveToDisk()
      return {
        ok: true,
        status: 200,
        verificationRequired: true,
        challengeId,
        maskedEmail: maskEmail(cleanEmail),
        expiresInSec: Math.round(CODE_TTL_MS / 1000),
        ...(mailRes.previewCode ? { devPreviewCode: mailRes.previewCode } : {}),
      }
    })
  }

  async verifyCode({ challengeId, code, hwidHash, rememberMe, devBuildOnly = false }) {
    const cleanId = String(challengeId || '').trim()
    const cleanCode = String(code || '').trim()
    const normHwid = String(hwidHash || '').trim().toLowerCase()

    if (!cleanId || !CODE_6_REGEX.test(cleanCode)) {
      return { ok: false, status: 400, error: 'Informe o código de confirmação de 6 dígitos.' }
    }
    if (!HWID_REGEX.test(normHwid)) {
      return { ok: false, status: 400, error: 'HWID inválido.' }
    }

    return this._withLock(() => {
      const now = Date.now()
      this._pruneExpired(now)
      const ch = this.data.challenges.find((c) => c.id === cleanId && !c.consumed)
      if (!ch || ch.expiresAtMs <= now) {
        this._saveToDisk()
        return { ok: false, status: 401, error: 'Código expirado ou inválido. Solicite um novo código.' }
      }
      if (ch.targetHwidHash !== normHwid) {
        return { ok: false, status: 403, error: 'Este código foi solicitado por outro dispositivo/HWID.' }
      }

      const expected = ch.codeHash
      const actual = hmacSha256Hex(this.tokenSecret, `${cleanId}:${cleanCode}`)
      if (!constantTimeEqualHex(expected, actual)) {
        ch.attempts++
        if (ch.attempts >= MAX_CODE_ATTEMPTS) {
          ch.consumed = true
          this._saveToDisk()
          return {
            ok: false,
            status: 401,
            attemptsExhausted: true,
            error: 'Muitas tentativas incorretas no código. Inicie a verificação novamente.',
          }
        }
        this._saveToDisk()
        return {
          ok: false,
          status: 401,
          error: `Código incorreto (${MAX_CODE_ATTEMPTS - ch.attempts} tentativa(s) restante(s)).`,
        }
      }

      const persistRemember = rememberMe !== undefined ? Boolean(rememberMe) : Boolean(ch.rememberMe)

      if (ch.purpose === 'register') {
        if (devBuildOnly) {
          return {
            ok: false,
            status: 403,
            devAccessDenied: true,
            error: 'A build DEV é exclusiva do Dono (UID #0).',
          }
        }
        if (this.data.users.some((u) => u.username.toLowerCase() === ch.username.toLowerCase())) {
          ch.consumed = true
          this._saveToDisk()
          return { ok: false, status: 409, error: 'Nome de usuário acabou de ser registrado por outra conta.' }
        }
        if (this.data.users.some((u) => u.email.toLowerCase() === ch.email.toLowerCase())) {
          ch.consumed = true
          this._saveToDisk()
          return { ok: false, status: 409, error: 'E-mail já cadastrado.' }
        }

        const invite = this.data.invites.find((inv) => inv.code === ch.inviteCode)
        if (!invite || invite.revoked || invite.usedCount >= invite.maxUses) {
          ch.consumed = true
          this._saveToDisk()
          return { ok: false, status: 403, error: 'Invite não está mais disponível.' }
        }

        const uid = this._allocateNextFreeUid()
        const user = {
          uid,
          username: ch.username,
          email: ch.email,
          passwordHash: ch.passwordHash,
          passwordSalt: ch.passwordSalt,
          isVerified: true,
          isOwner: false,
          role: 'member',
          roles: ['member'],
          trustedHwidHash: normHwid,
          inviteUsed: invite.code,
          createdAtMs: now,
          lastLoginMs: now,
          updatedAtMs: now,
        }
        this.data.users.push(user)
        invite.usedCount++
        if (!Array.isArray(invite.usedByUids)) invite.usedByUids = []
        invite.usedByUids.push(uid)
        ch.consumed = true

        const sessionToken = this._issueSession(uid, normHwid, persistRemember)
        this._saveToDisk()
        return {
          ok: true,
          status: 200,
          authenticated: true,
          sessionToken,
          rememberMe: persistRemember,
          user: this._sanitizeUser(user),
        }
      }

      const user = this.data.users.find((u) => u.uid === ch.uid)
      if (!user) {
        ch.consumed = true
        this._saveToDisk()
        return { ok: false, status: 404, error: 'Usuário não encontrado.' }
      }
      if (devBuildOnly && (user.uid !== 0 || !user.isOwner)) {
        ch.consumed = true
        this._saveToDisk()
        return {
          ok: false,
          status: 403,
          devAccessDenied: true,
          error: 'A build DEV é exclusiva do Dono (UID #0). Acesso bloqueado.',
        }
      }

      user.isVerified = true
      user.trustedHwidHash = normHwid
      user.lastLoginMs = now
      user.updatedAtMs = now
      ch.consumed = true

      this._revokeUserSessions(user.uid)
      const sessionToken = this._issueSession(user.uid, normHwid, persistRemember)
      this._saveToDisk()

      return {
        ok: true,
        status: 200,
        authenticated: true,
        sessionToken,
        rememberMe: persistRemember,
        user: this._sanitizeUser(user),
      }
    })
  }

  async resendCode({ challengeId }) {
    const cleanId = String(challengeId || '').trim()
    if (!cleanId) {
      return { ok: false, status: 400, error: 'Challenge inválido.' }
    }

    return this._withLock(async () => {
      const now = Date.now()
      this._pruneExpired(now)
      const ch = this.data.challenges.find((c) => c.id === cleanId && !c.consumed)
      if (!ch) {
        return { ok: false, status: 404, error: 'Solicitação de código expirada. Faça o processo novamente.' }
      }

      const waitMs = RESEND_COOLDOWN_MS - (now - (ch.lastSentAtMs || 0))
      if (waitMs > 0) {
        const sec = Math.max(1, Math.ceil(waitMs / 1000))
        return {
          ok: false,
          status: 429,
          retryAfterSeconds: sec,
          error: `Aguarde ${sec}s antes de reenviar outro código.`,
        }
      }

      const code = generate6DigitCode()
      const mailRes = await this.mailer.sendVerificationEmail({
        to: ch.email,
        username: ch.username,
        code,
        purpose: ch.purpose,
        uid: ch.uid,
      })

      ch.codeHash = hmacSha256Hex(this.tokenSecret, `${cleanId}:${code}`)
      ch.lastSentAtMs = now
      ch.expiresAtMs = now + CODE_TTL_MS
      ch.attempts = 0
      this._saveToDisk()

      return {
        ok: true,
        status: 200,
        maskedEmail: maskEmail(ch.email),
        expiresInSec: Math.round(CODE_TTL_MS / 1000),
        ...(mailRes.previewCode ? { devPreviewCode: mailRes.previewCode } : {}),
      }
    })
  }

  async login({ login, password, hwidHash, rememberMe, devBuildOnly = false }) {
    const cleanLogin = String(login || '').trim()
    const cleanPass = String(password || '')
    const normHwid = String(hwidHash || '').trim().toLowerCase()

    if (!cleanLogin || !cleanPass) {
      return { ok: false, status: 400, error: 'Informe nome (ou e-mail) e senha.' }
    }
    if (!HWID_REGEX.test(normHwid)) {
      return { ok: false, status: 400, error: 'HWID do dispositivo inválido.' }
    }

    return this._withLock(async () => {
      const now = Date.now()
      this._pruneExpired(now)
      const user = this._findUserByLogin(cleanLogin)
      if (!user || !verifyPasswordScrypt(cleanPass, user.passwordHash, user.passwordSalt)) {
        return { ok: false, status: 401, error: 'Nome de usuário ou senha incorretos.' }
      }
      if (devBuildOnly && (user.uid !== 0 || !user.isOwner)) {
        return {
          ok: false,
          status: 403,
          devAccessDenied: true,
          error: 'A build DEV é exclusiva do Dono (UID #0). Apenas o Dono pode usar a build DEV.',
        }
      }

      const hwidMatches =
        Boolean(user.trustedHwidHash) && user.trustedHwidHash.toLowerCase() === normHwid

      const mailSummary = this.mailer.getSafeSummary()
      if ((!user.isVerified || !hwidMatches) && (!mailSummary.configured || mailSummary.welcomeOnly)) {
        user.isVerified = true
        user.trustedHwidHash = normHwid
        user.lastLoginMs = now
        user.updatedAtMs = now
        const sessionToken = this._issueSession(user.uid, normHwid, Boolean(rememberMe))
        this._saveToDisk()
        return {
          ok: true,
          status: 200,
          authenticated: true,
          sessionToken,
          rememberMe: Boolean(rememberMe),
          user: this._sanitizeUser(user),
        }
      }

      if (!user.isVerified || !hwidMatches) {
        const hadPreviousHwid = Boolean(user.trustedHwidHash)
        this._revokeUserSessions(user.uid)

        const code = generate6DigitCode()
        const challengeId = generateSessionToken().slice(0, 32)
        const mailRes = await this.mailer.sendVerificationEmail({
          to: user.email,
          username: user.username,
          code,
          purpose: 'hwid_verify',
          uid: user.uid,
        })

        this.data.challenges = this.data.challenges.filter(
          (c) => !(c.purpose === 'hwid_verify' && c.uid === user.uid),
        )
        this.data.challenges.push({
          id: challengeId,
          purpose: 'hwid_verify',
          uid: user.uid,
          username: user.username,
          email: user.email,
          targetHwidHash: normHwid,
          rememberMe: Boolean(rememberMe),
          codeHash: hmacSha256Hex(this.tokenSecret, `${challengeId}:${code}`),
          createdAtMs: now,
          lastSentAtMs: now,
          expiresAtMs: now + CODE_TTL_MS,
          attempts: 0,
          consumed: false,
        })
        this._saveToDisk()

        return {
          ok: true,
          status: 200,
          authenticated: false,
          requiresEmailVerification: true,
          hwidChanged: hadPreviousHwid,
          challengeId,
          maskedEmail: maskEmail(user.email),
          expiresInSec: Math.round(CODE_TTL_MS / 1000),
          ...(mailRes.previewCode ? { devPreviewCode: mailRes.previewCode } : {}),
        }
      }

      user.lastLoginMs = now
      const sessionToken = this._issueSession(user.uid, normHwid, Boolean(rememberMe))
      this._saveToDisk()
      return {
        ok: true,
        status: 200,
        authenticated: true,
        sessionToken,
        rememberMe: Boolean(rememberMe),
        user: this._sanitizeUser(user),
      }
    })
  }

  async autoLogin({ sessionToken, hwidHash, devBuildOnly = false }) {
    const cleanTok = String(sessionToken || '').trim()
    const normHwid = String(hwidHash || '').trim().toLowerCase()
    if (!cleanTok || !HWID_REGEX.test(normHwid)) {
      return { ok: false, status: 401, hwidMismatch: true, error: 'Sessão inválida.' }
    }

    return this._withLock(() => {
      const now = Date.now()
      this._pruneExpired(now)
      const tokHash = sha256Hex(cleanTok)
      const session = this.data.sessions.find((s) => s.tokenHash === tokHash)
      if (!session) {
        this._saveToDisk()
        return { ok: false, status: 401, error: 'Sessão expirada ou revogada. Faça login novamente.' }
      }

      const user = this.data.users.find((u) => u.uid === session.uid)
      if (!user || !user.isVerified) {
        this.data.sessions = this.data.sessions.filter((s) => s.tokenHash !== tokHash)
        this._saveToDisk()
        return { ok: false, status: 401, error: 'Conta não verificada ou removida.' }
      }
      if (devBuildOnly && (user.uid !== 0 || !user.isOwner)) {
        return {
          ok: false,
          status: 403,
          devAccessDenied: true,
          error: 'A build DEV é exclusiva do Dono (UID #0).',
        }
      }

      if (
        !session.rememberMe ||
        session.hwidHash !== normHwid ||
        !user.trustedHwidHash ||
        user.trustedHwidHash.toLowerCase() !== normHwid
      ) {
        this.data.sessions = this.data.sessions.filter((s) => s.tokenHash !== tokHash)
        this._saveToDisk()
        return {
          ok: false,
          status: 401,
          hwidMismatch: true,
          error: 'Hardware alterado ou dispositivo não reconhecido. Entre com e-mail e verificação de 6 dígitos.',
        }
      }

      user.lastLoginMs = now
      session.expiresAtMs = now + SESSION_TTL_MS
      this._saveToDisk()
      return {
        ok: true,
        status: 200,
        authenticated: true,
        user: this._sanitizeUser(user),
      }
    })
  }

  async logout({ sessionToken }) {
    const cleanTok = String(sessionToken || '').trim()
    if (!cleanTok) return { ok: true, status: 200 }
    return this._withLock(() => {
      const tokHash = sha256Hex(cleanTok)
      this.data.sessions = this.data.sessions.filter((s) => s.tokenHash !== tokHash)
      this._saveToDisk()
      return { ok: true, status: 200 }
    })
  }

  _requireAuthenticatedSession(sessionToken, hwidHash = '') {
    const cleanTok = String(sessionToken || '').trim()
    if (!cleanTok) {
      return { error: { ok: false, status: 401, error: 'Token de sessão ausente.' } }
    }
    const tokHash = sha256Hex(cleanTok)
    const now = Date.now()
    this._pruneExpired(now)
    const session = this.data.sessions.find((s) => s.tokenHash === tokHash)
    if (!session) {
      return { error: { ok: false, status: 401, error: 'Sessão inválida ou expirada.' } }
    }
    if (HWID_REGEX.test(hwidHash) && session.hwidHash !== hwidHash.toLowerCase()) {
      return { error: { ok: false, status: 403, error: 'Sessão pertence a outro hardware.' } }
    }
    const user = this.data.users.find((u) => u.uid === session.uid)
    if (!user) {
      return { error: { ok: false, status: 401, error: 'Conta vinculada à sessão não encontrada.' } }
    }
    return { user, session }
  }

  _requireOwnerSession(sessionToken, hwidHash = '') {
    const auth = this._requireAuthenticatedSession(sessionToken, hwidHash)
    if (auth.error) return auth
    const roles = normalizeUserRolesList(
      auth.user?.roles,
      auth.user?.role || 'member',
      auth.user?.uid === 0 || Boolean(auth.user?.isOwner),
    )
    if (auth.user.uid !== 0 && !auth.user.isOwner && !roles.includes('dev') && !roles.includes('dono')) {
      return { error: { ok: false, status: 403, error: 'Acesso restrito ao Dono (UID 0) ou cargo DEV.' } }
    }
    return auth
  }

  async getAdminOverview({ sessionToken, hwidHash }) {
    return this._withLock(() => {
      const auth = this._requireOwnerSession(sessionToken, hwidHash)
      if (auth.error) return auth.error

      const users = [...this.data.users]
        .sort((a, b) => a.uid - b.uid)
        .map((u) => this._sanitizeUser(u))

      const invites = [...this.data.invites]
        .sort((a, b) => (b.createdAtMs || 0) - (a.createdAtMs || 0))
        .map((inv) => ({
          code: inv.code,
          label: inv.label || '',
          maxUses: inv.maxUses,
          usedCount: inv.usedCount,
          usedByUids: Array.isArray(inv.usedByUids) ? [...inv.usedByUids] : [],
          revoked: Boolean(inv.revoked),
          createdAtMs: inv.createdAtMs || 0,
        }))

      return {
        ok: true,
        status: 200,
        nextUid: this.data.nextUid,
        users,
        invites,
        mail: this.mailer.getSafeSummary(),
      }
    })
  }

  async createInvite({ sessionToken, hwidHash, label, maxUses }) {
    return this._withLock(() => {
      const auth = this._requireOwnerSession(sessionToken, hwidHash)
      if (auth.error) return auth.error

      let code = generateInviteCode()
      while (this.data.invites.some((inv) => inv.code === code)) {
        code = generateInviteCode()
      }
      const parsedMax = Math.max(1, Math.min(1000, Number(maxUses) || 1))
      const invite = {
        code,
        label: String(label || '').trim().slice(0, 60),
        maxUses: parsedMax,
        usedCount: 0,
        usedByUids: [],
        createdByUid: auth.user.uid,
        createdAtMs: Date.now(),
        revoked: false,
      }
      this.data.invites.push(invite)
      this._saveToDisk()
      return { ok: true, status: 200, invite }
    })
  }

  async revokeInvite({ sessionToken, hwidHash, code }) {
    const normCode = normalizeInviteCode(code)
    return this._withLock(() => {
      const auth = this._requireOwnerSession(sessionToken, hwidHash)
      if (auth.error) return auth.error

      const invite = this.data.invites.find((inv) => inv.code === normCode)
      if (!invite) {
        return { ok: false, status: 404, error: 'Invite não encontrado.' }
      }
      invite.revoked = true
      this._saveToDisk()
      return { ok: true, status: 200, invite }
    })
  }

  async updateUserByAdmin({
    sessionToken,
    hwidHash,
    targetUid,
    newUid,
    newUsername,
    newRole,
    newRoles,
    swapIfTaken = true,
    revokeHwid = false,
  }) {
    return this._withLock(() => {
      const auth = this._requireOwnerSession(sessionToken, hwidHash)
      if (auth.error) return auth.error

      const curUid = Number(targetUid)
      if (!Number.isInteger(curUid) || curUid < 0) {
        return { ok: false, status: 400, error: 'UID alvo inválido.' }
      }
      const target = this.data.users.find((u) => u.uid === curUid)
      if (!target) {
        return { ok: false, status: 404, error: `Usuário UID #${curUid} não encontrado.` }
      }

      const actorIsRootOwner = auth.user.uid === 0 || Boolean(auth.user.isOwner)
      const targetIsRootOwner = target.uid === 0 || Boolean(target.isOwner)
      if (targetIsRootOwner && !actorIsRootOwner) {
        return {
          ok: false,
          status: 403,
          error: 'Apenas o Dono (UID #0) pode editar a conta principal.',
        }
      }

      const now = Date.now()

      if (typeof newUsername === 'string' && newUsername.trim().length > 0) {
        const cleanName = newUsername.trim()
        if (!USERNAME_REGEX.test(cleanName)) {
          return {
            ok: false,
            status: 400,
            error: 'Novo nome inválido (use 3 a 24 letras, números, ., _ ou -).',
          }
        }
        const dup = this.data.users.find(
          (u) => u.uid !== target.uid && u.username.toLowerCase() === cleanName.toLowerCase(),
        )
        if (dup) {
          return {
            ok: false,
            status: 409,
            error: `Já existe outro usuário (UID #${dup.uid}) com o nome "${cleanName}".`,
          }
        }
        target.username = cleanName
        target.updatedAtMs = now
      }

      const hasRolesUpdate =
        Array.isArray(newRoles) || (typeof newRole === 'string' && newRole.trim().length > 0)
      if (hasRolesUpdate) {
        const rawRequested = Array.isArray(newRoles)
          ? newRoles
          : typeof newRole === 'string' && newRole.includes(',')
            ? newRole.split(',')
            : [newRole]

        const cleanedReq = []
        for (const item of rawRequested) {
          const clean = normalizeUserRole(item)
          if (!clean) continue
          if (clean === 'dono') {
            if (!targetIsRootOwner) {
              return { ok: false, status: 400, error: 'O cargo Dono é exclusivo do UID #0.' }
            }
          } else if (!ASSIGNABLE_ROLES.has(clean)) {
            return {
              ok: false,
              status: 400,
              error: 'Cargo inválido. Use: member, vip, staff, adm ou dev.',
            }
          } else if (!cleanedReq.includes(clean)) {
            cleanedReq.push(clean)
          }
        }

        if (targetIsRootOwner) {
          return {
            ok: false,
            status: 403,
            error: 'O cargo do Dono (UID #0) não pode ser alterado.',
          }
        }

        const nextRoles = normalizeUserRolesList(cleanedReq, 'member', false)
        const currentRoles = normalizeUserRolesList(target.roles, target.role || 'member', false)
        const devToggled = currentRoles.includes('dev') !== nextRoles.includes('dev')
        if (devToggled && !actorIsRootOwner) {
          return {
            ok: false,
            status: 403,
            error: 'Apenas o Dono (UID #0) pode atribuir ou remover o cargo DEV.',
          }
        }
        target.roles = nextRoles
        target.role = getPrimaryRoleFromList(nextRoles, false)
        target.updatedAtMs = now
      }

      if (newUid !== undefined && newUid !== null && newUid !== '') {
        const desiredUid = Number(newUid)
        if (!Number.isInteger(desiredUid) || desiredUid < 0) {
          return { ok: false, status: 400, error: 'Novo UID deve ser um número inteiro >= 0.' }
        }
        if (desiredUid !== target.uid) {
          if (target.uid === 0 || desiredUid === 0) {
            return {
              ok: false,
              status: 403,
              error: 'O UID 0 é reservado exclusivamente ao Dono.',
            }
          }
          const occupant = this.data.users.find((u) => u.uid === desiredUid)
          if (occupant) {
            if (!swapIfTaken) {
              return {
                ok: false,
                status: 409,
                error: `UID #${desiredUid} já pertence a "${occupant.username}". Ative a troca automática ou escolha outro UID.`,
              }
            }
            const oldUid = target.uid
            occupant.uid = oldUid
            occupant.updatedAtMs = now
            for (const s of this.data.sessions) {
              if (s.uid === desiredUid) s.uid = oldUid
              else if (s.uid === oldUid) s.uid = desiredUid
            }
          } else {
            for (const s of this.data.sessions) {
              if (s.uid === target.uid) s.uid = desiredUid
            }
          }
          target.uid = desiredUid
          target.updatedAtMs = now
          this._recomputeNextUidFloor()
        }
      }

      if (revokeHwid) {
        target.trustedHwidHash = ''
        target.updatedAtMs = now
        this._revokeUserSessions(target.uid)
      }

      this._saveToDisk()
      return {
        ok: true,
        status: 200,
        user: this._sanitizeUser(target),
        users: [...this.data.users].sort((a, b) => a.uid - b.uid).map((u) => this._sanitizeUser(u)),
      }
    })
  }

  async bulkUpdateRoles({ sessionToken, hwidHash, targetUids, roles, mode = 'set' }) {
    return this._withLock(() => {
      const auth = this._requireOwnerSession(sessionToken, hwidHash)
      if (auth.error) return auth.error

      const actorIsRootOwner = auth.user.uid === 0 || Boolean(auth.user.isOwner)
      const normMode = mode === 'add' || mode === 'remove' ? mode : 'set'
      const uidList = Array.isArray(targetUids)
        ? [...new Set(targetUids.map((n) => Number(n)).filter((n) => Number.isInteger(n) && n >= 0))]
        : []
      if (uidList.length === 0) {
        return { ok: false, status: 400, error: 'Selecione pelo menos 1 usuário.' }
      }

      const rawReq = Array.isArray(roles)
        ? roles
        : typeof roles === 'string'
          ? roles.split(',')
          : []
      const cleanReq = []
      for (const r of rawReq) {
        const c = normalizeUserRole(r)
        if (!c) continue
        if (c === 'dono') {
          return { ok: false, status: 400, error: 'O cargo Dono é exclusivo do UID #0.' }
        }
        if (!ASSIGNABLE_ROLES.has(c)) {
          return { ok: false, status: 400, error: 'Cargo inválido. Use: member, vip, staff, adm ou dev.' }
        }
        if (!cleanReq.includes(c)) cleanReq.push(c)
      }
      if (cleanReq.length === 0) {
        return { ok: false, status: 400, error: 'Escolha pelo menos 1 cargo.' }
      }

      const targets = []
      for (const uid of uidList) {
        const u = this.data.users.find((x) => x.uid === uid)
        if (!u) continue
        if (u.uid === 0 || u.isOwner) continue
        targets.push(u)
      }
      if (targets.length === 0) {
        return { ok: false, status: 400, error: 'Nenhum usuário editável selecionado (UID #0 é protegido).' }
      }

      const now = Date.now()
      const pendingUpdates = []
      for (const target of targets) {
        const cur = normalizeUserRolesList(target.roles, target.role || 'member', false)
        let nextList
        if (normMode === 'add') {
          nextList = normalizeUserRolesList([...cur, ...cleanReq], 'member', false)
        } else if (normMode === 'remove') {
          const removeSet = new Set(cleanReq)
          nextList = normalizeUserRolesList(
            cur.filter((r) => !removeSet.has(r)),
            'member',
            false,
          )
        } else {
          nextList = normalizeUserRolesList(cleanReq, 'member', false)
        }

        const devChanged = cur.includes('dev') !== nextList.includes('dev')
        if (devChanged && !actorIsRootOwner) {
          return {
            ok: false,
            status: 403,
            error: 'Apenas o Dono (UID #0) pode atribuir ou remover o cargo DEV.',
          }
        }
        pendingUpdates.push({ target, nextList })
      }

      for (const item of pendingUpdates) {
        item.target.roles = item.nextList
        item.target.role = getPrimaryRoleFromList(item.nextList, false)
        item.target.updatedAtMs = now
      }

      this._saveToDisk()
      return {
        ok: true,
        status: 200,
        updatedCount: pendingUpdates.length,
        users: [...this.data.users].sort((a, b) => a.uid - b.uid).map((u) => this._sanitizeUser(u)),
      }
    })
  }

  async updateMailConfig({ sessionToken, hwidHash, configPatch, persistMailConfig }) {
    return this._withLock(async () => {
      const auth = this._requireOwnerSession(sessionToken, hwidHash)
      if (auth.error) return auth.error

      this.mailer.updateConfig(configPatch || {})
      if (typeof persistMailConfig === 'function') {
        await persistMailConfig(this.mailer.config)
      }
      return { ok: true, status: 200, mail: this.mailer.getSafeSummary() }
    })
  }

  async sendTestEmail({ sessionToken, hwidHash, to }) {
    return this._withLock(async () => {
      const auth = this._requireOwnerSession(sessionToken, hwidHash)
      if (auth.error) return auth.error

      const targetEmail = String(to || auth.user.email || '').trim().toLowerCase()
      if (!EMAIL_REGEX.test(targetEmail)) {
        return { ok: false, status: 400, error: 'Informe um e-mail de destino válido.' }
      }
      const res = await this.mailer.sendVerificationEmail({
        to: targetEmail,
        username: auth.user.username,
        code: '123456',
        purpose: 'register',
        uid: auth.user.uid,
      })
      return { ok: true, status: 200, delivery: res }
    })
  }

  _cacheRpcImage(id, record) {
    if (!id || !record) return
    if (this._rpcImageCache.size >= RPC_IMAGE_CACHE_MAX) {
      const oldest = this._rpcImageCache.keys().next().value
      if (oldest !== undefined) this._rpcImageCache.delete(oldest)
    }
    this._rpcImageCache.set(id, record)
  }

  _getRpcImageDiskPath(id) {
    if (!this.dbPath || this.dbPath === ':memory:') return ''
    return path.join(path.dirname(this.dbPath), 'rpc-images', `${id}.json`)
  }

  async saveRpcImage({ sessionToken, hwidHash, dataBase64 }) {
    const auth = await this._withLock(() => this._requireAuthenticatedSession(sessionToken, hwidHash))
    if (auth.error) return auth.error

    const raw = String(dataBase64 || '')
      .trim()
      .replace(/^data:image\/[a-z0-9.+-]+;base64,/i, '')
      .replace(/\s+/g, '')
    if (!raw) {
      return { ok: false, status: 400, error: 'Imagem vazia ou inválida.' }
    }
    if (!/^[a-zA-Z0-9+/=]+$/.test(raw)) {
      return { ok: false, status: 400, error: 'Formato base64 inválido para a imagem.' }
    }

    const buf = Buffer.from(raw, 'base64')
    if (buf.length < 8) {
      return { ok: false, status: 400, error: 'Arquivo de imagem corrompido ou muito pequeno.' }
    }
    if (buf.length > MAX_RPC_IMAGE_BYTES) {
      return {
        ok: false,
        status: 413,
        error: 'Imagem muito grande (máximo 2 MB após otimização).',
      }
    }

    const detected = detectImageMimeFromBuffer(buf)
    if (!detected) {
      return {
        ok: false,
        status: 400,
        error: 'Formato não suportado. Use PNG, JPG, GIF ou WEBP válido.',
      }
    }

    const id = crypto.randomBytes(12).toString('hex')
    const fileName = `${id}.${detected.ext}`
    const record = {
      id,
      ext: detected.ext,
      mimeType: detected.mimeType,
      bytes: buf.length,
      uid: auth.user.uid,
      createdAtMs: Date.now(),
      dataBase64: buf.toString('base64'),
    }

    this._cacheRpcImage(id, record)
    const diskPath = this._getRpcImageDiskPath(id)
    if (diskPath) {
      try {
        fs.mkdirSync(path.dirname(diskPath), { recursive: true })
        const tmp = `${diskPath}.${process.pid}.tmp`
        fs.writeFileSync(tmp, JSON.stringify(record), 'utf8')
        fs.renameSync(tmp, diskPath)
      } catch {
        // se falhar em disco efêmero, Upstash e memória mantêm a imagem
      }
    }
    if (this.storage && typeof this.storage.saveRpcImage === 'function') {
      await this.storage.saveRpcImage(id, record)
    }

    return {
      ok: true,
      status: 201,
      id,
      fileName,
      mimeType: detected.mimeType,
      bytes: buf.length,
    }
  }

  async getRpcImage(rawFileName) {
    const match = /^([a-f0-9]{16,40})(?:\.(png|jpe?g|gif|webp))?$/i.exec(String(rawFileName || '').trim())
    if (!match) return null
    const id = match[1].toLowerCase()
    const reqExt = (match[2] || '').toLowerCase()

    let record = this._rpcImageCache.get(id) || null
    if (!record) {
      const diskPath = this._getRpcImageDiskPath(id)
      if (diskPath && fs.existsSync(diskPath)) {
        try {
          record = JSON.parse(fs.readFileSync(diskPath, 'utf8'))
        } catch {
          record = null
        }
      }
    }
    if (!record && this.storage && typeof this.storage.loadRpcImage === 'function') {
      try {
        record = await this.storage.loadRpcImage(id)
      } catch {
        record = null
      }
    }
    if (!record || !record.dataBase64 || !record.mimeType) return null

    if (reqExt) {
      const recExt = String(record.ext || '').toLowerCase()
      const extMatches = reqExt === recExt || (reqExt === 'jpeg' && recExt === 'jpg')
      if (!extMatches) return null
    }

    const buffer = Buffer.from(String(record.dataBase64), 'base64')
    if (buffer.length === 0) return null
    this._cacheRpcImage(id, record)
    return {
      id,
      mimeType: String(record.mimeType),
      buffer,
    }
  }
}
