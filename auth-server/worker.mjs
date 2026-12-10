// Cloudflare Worker (D1 SQLite + Resend HTTP API) compatível com a mesma API do EchoStatus Auth Server

const INVITE_REGEX = /^[0-9a-f]{48}$/
const CODE_6_REGEX = /^\d{6}$/
const HWID_REGEX = /^[0-9a-f]{64}$/i
const USERNAME_REGEX = /^[a-zA-Z0-9._-]{3,24}$/
const EMAIL_REGEX = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/

const CODE_TTL_MS = 15 * 60 * 1000
const RESEND_COOLDOWN_MS = 30 * 1000
const MAX_CODE_ATTEMPTS = 5
const SESSION_TTL_MS = 30 * 24 * 60 * 60 * 1000

const enc = new TextEncoder()

function toHex(buf) {
  return Array.from(new Uint8Array(buf))
    .map((b) => b.toString(16).padStart(2, '0'))
    .join('')
}

function fromHex(hex) {
  const bytes = new Uint8Array(hex.length / 2)
  for (let i = 0; i < bytes.length; i++) {
    bytes[i] = parseInt(hex.slice(i * 2, i * 2 + 2), 16)
  }
  return bytes
}

function randomHex(byteLen) {
  const arr = new Uint8Array(byteLen)
  crypto.getRandomValues(arr)
  return toHex(arr)
}

function generate6DigitCode() {
  const arr = new Uint32Array(1)
  crypto.getRandomValues(arr)
  return String(arr[0] % 1000000).padStart(6, '0')
}

async function sha256Hex(value) {
  const digest = await crypto.subtle.digest('SHA-256', enc.encode(String(value || '')))
  return toHex(digest)
}

async function hmacSha256Hex(secret, value) {
  const key = await crypto.subtle.importKey(
    'raw',
    enc.encode(String(secret || '')),
    { name: 'HMAC', hash: 'SHA-256' },
    false,
    ['sign'],
  )
  const sig = await crypto.subtle.sign('HMAC', key, enc.encode(String(value || '')))
  return toHex(sig)
}

async function hashPasswordPbkdf2(password, saltHex) {
  const salt = saltHex || randomHex(16)
  const key = await crypto.subtle.importKey('raw', enc.encode(String(password)), 'PBKDF2', false, ['deriveBits'])
  const bits = await crypto.subtle.deriveBits(
    { name: 'PBKDF2', salt: fromHex(salt), iterations: 100000, hash: 'SHA-512' },
    key,
    512,
  )
  return { saltHex: salt, hashHex: toHex(bits) }
}

function constantTimeEqualHex(a, b) {
  if (typeof a !== 'string' || typeof b !== 'string' || a.length === 0 || a.length !== b.length) return false
  let diff = 0
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i)
  return diff === 0
}

function maskEmail(email) {
  const s = String(email || '').trim()
  const at = s.indexOf('@')
  if (at <= 1) return '***'
  const local = s.slice(0, at)
  const head = local.slice(0, Math.min(2, local.length))
  return `${head}${'*'.repeat(Math.max(2, local.length - head.length))}@${s.slice(at + 1)}`
}

function jsonResp(status, payload) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' },
  })
}

async function sendResendEmail(env, { to, username, code, purpose }) {
  const apiKey = env.RESEND_API_KEY
  const from = env.ECHO_MAIL_FROM
  if (!apiKey || !from) {
    throw new Error('Configure RESEND_API_KEY e ECHO_MAIL_FROM nas variáveis do Worker.')
  }
  const isHwid = purpose === 'hwid_verify'
  const subject = (isHwid
    ? 'EchoStatus — Confirme seu dispositivo: {{CODE}}'
    : env.ECHO_EMAIL_SUBJECT || 'EchoStatus — Código de verificação: {{CODE}}'
  ).replace(/\{\{CODE\}\}/g, code)

  const msg = isHwid
    ? 'Detectamos um novo dispositivo, formatação ou alteração de hardware na sua conta. Digite o código de 6 dígitos abaixo para confirmar.'
    : env.ECHO_EMAIL_MESSAGE ||
      'Sua conta foi criada com sucesso! Digite o código de 6 dígitos abaixo no aplicativo para verificar seu e-mail e liberar seu acesso.'

  const res = await fetch('https://api.resend.com/emails', {
    method: 'POST',
    headers: { Authorization: `Bearer ${apiKey}`, 'Content-Type': 'application/json' },
    body: JSON.stringify({
      from,
      to: [to],
      subject,
      text: `Olá, ${username}!\n\n${msg}\n\nCódigo de verificação: ${code}\n\nExpira em 15 minutos.`,
    }),
  })
  if (!res.ok) throw new Error(`Resend HTTP ${res.status}`)
}

function sanitizeUser(u) {
  return {
    uid: Number(u.uid),
    username: u.username,
    email: u.email,
    maskedEmail: maskEmail(u.email),
    isVerified: Boolean(u.is_verified),
    isOwner: Number(u.uid) === 0 || Boolean(u.is_owner),
    role: Number(u.uid) === 0 || u.is_owner ? 'dono' : u.role || 'member',
    hasTrustedHwid: Boolean(u.trusted_hwid_hash),
    trustedHwidPreview: u.trusted_hwid_hash ? `${String(u.trusted_hwid_hash).slice(0, 10)}...` : '',
    inviteUsed: u.invite_used || '',
    createdAtMs: Number(u.created_at_ms || 0),
    lastLoginMs: Number(u.last_login_ms || 0),
    updatedAtMs: Number(u.updated_at_ms || 0),
  }
}

export default {
  async fetch(request, env) {
    const db = env.DB
    const url = new URL(request.url)
    const path = url.pathname
    const method = request.method.toUpperCase()
    const body = method === 'GET' ? {} : await request.json().catch(() => ({}))
    const hwid = String(request.headers.get('x-echo-hwid') || body.hwidHash || '').trim().toLowerCase()
    const bearer = (request.headers.get('authorization') || '').replace(/^Bearer\s+/i, '').trim()
    const sessionToken = bearer || String(body.sessionToken || '').trim()
    const secret = env.ECHO_TOKEN_SECRET || 'echostatus-worker-secret'

    if (path === '/v1/health' && method === 'GET') {
      const owner = await db.prepare('SELECT uid FROM users WHERE uid = 0').first()
      return jsonResp(200, { ok: true, service: 'echostatus-auth-worker', hasOwner: Boolean(owner) })
    }

    if (path === '/v1/update/latest' && method === 'GET') {
      if (env.ECHO_UPDATE_GITHUB_REPO) {
        return jsonResp(200, { ok: true, githubRepo: String(env.ECHO_UPDATE_GITHUB_REPO).trim() })
      }
      return jsonResp(200, { ok: true, tag_name: null, assets: [] })
    }

    if (path === '/v1/auth/status' && method === 'GET') {
      const owner = await db.prepare('SELECT uid FROM users WHERE uid = 0').first()
      return jsonResp(200, { ok: true, hasOwner: Boolean(owner), mailConfigured: Boolean(env.RESEND_API_KEY && env.ECHO_MAIL_FROM) })
    }

    if (path === '/v1/auth/bootstrap-owner' && method === 'POST') {
      const ownerExists = await db.prepare('SELECT uid FROM users WHERE uid = 0').first()
      if (ownerExists) return jsonResp(409, { ok: false, error: 'Conta do dono (UID 0) já existe.' })
      const username = String(body.username || '').trim()
      const email = String(body.email || '').trim().toLowerCase()
      const password = String(body.password || '')
      if (!USERNAME_REGEX.test(username) || !EMAIL_REGEX.test(email) || password.length < 6 || !HWID_REGEX.test(hwid)) {
        return jsonResp(400, { ok: false, error: 'Dados inválidos para criar UID 0.' })
      }
      const { saltHex, hashHex } = await hashPasswordPbkdf2(password)
      const now = Date.now()
      const tok = randomHex(32)
      if (body.devBuildOnly && Number(ch.uid) !== 0) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      await db.batch([
        db.prepare('INSERT INTO users (uid,username,email,password_hash,password_salt,is_verified,is_owner,role,trusted_hwid_hash,invite_used,created_at_ms,last_login_ms,updated_at_ms) VALUES (0,?1,?2,?3,?4,1,1,\'dono\',?5,\'OWNER_ROOT\',?6,?6,?6)')
          .bind(username, email, hashHex, saltHex, hwid, now),
        db.prepare('INSERT INTO sessions (token_hash,uid,hwid_hash,remember_me,created_at_ms,expires_at_ms) VALUES (?1,0,?2,1,?3,?4)')
          .bind(await sha256Hex(tok), hwid, now, now + SESSION_TTL_MS),
      ])
      const created = await db.prepare('SELECT * FROM users WHERE uid = 0').first()
      return jsonResp(200, { ok: true, authenticated: true, sessionToken: tok, user: sanitizeUser(created) })
    }

    if (path === '/v1/auth/register' && method === 'POST') {
      if (body.devBuildOnly) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      const username = String(body.username || '').trim()
      const email = String(body.email || '').trim().toLowerCase()
      const password = String(body.password || '')
      const inviteCode = String(body.inviteCode || '').trim().toLowerCase()
      if (!USERNAME_REGEX.test(username)) return jsonResp(400, { ok: false, error: 'Nome de usuário inválido.' })
      if (!EMAIL_REGEX.test(email)) return jsonResp(400, { ok: false, error: 'E-mail inválido.' })
      if (password.length < 6) return jsonResp(400, { ok: false, error: 'Senha muito curta (mínimo 6 caracteres).' })
      if (!INVITE_REGEX.test(inviteCode)) return jsonResp(400, { ok: false, error: 'Invite inválido (48 caracteres hexadecimais).' })
      if (!HWID_REGEX.test(hwid)) return jsonResp(400, { ok: false, error: 'HWID inválido.' })

      const dup = await db.prepare('SELECT uid FROM users WHERE username = ?1 OR email = ?2').bind(username, email).first()
      if (dup) return jsonResp(409, { ok: false, error: 'Nome ou e-mail já cadastrado.' })

      const inv = await db.prepare('SELECT * FROM invites WHERE code = ?1').bind(inviteCode).first()
      if (!inv || inv.revoked || inv.used_count >= inv.max_uses) {
        return jsonResp(403, { ok: false, error: 'Invite inválido, revogado ou esgotado.' })
      }

      const code = generate6DigitCode()
      const challengeId = randomHex(16)
      await sendResendEmail(env, { to: email, username, code, purpose: 'register' })
      const { saltHex, hashHex } = await hashPasswordPbkdf2(password)
      const now = Date.now()
      await db.prepare(
        'INSERT INTO challenges (id,purpose,uid,username,email,password_hash,password_salt,invite_code,target_hwid_hash,remember_me,code_hash,created_at_ms,last_sent_at_ms,expires_at_ms,attempts,consumed) VALUES (?1,\'register\',NULL,?2,?3,?4,?5,?6,?7,?8,?9,?10,?10,?11,0,0)',
      ).bind(
        challengeId, username, email, hashHex, saltHex, inviteCode, hwid,
        body.rememberMe ? 1 : 0, await hmacSha256Hex(secret, `${challengeId}:${code}`),
        now, now + CODE_TTL_MS,
      ).run()

      return jsonResp(200, { ok: true, verificationRequired: true, challengeId, maskedEmail: maskEmail(email), expiresInSec: 900 })
    }

    if (path === '/v1/auth/verify-code' && method === 'POST') {
      const challengeId = String(body.challengeId || '').trim()
      const code = String(body.code || '').trim()
      if (!challengeId || !CODE_6_REGEX.test(code) || !HWID_REGEX.test(hwid)) {
        return jsonResp(400, { ok: false, error: 'Código de 6 dígitos ou HWID inválido.' })
      }
      const now = Date.now()
      const ch = await db.prepare('SELECT * FROM challenges WHERE id = ?1 AND consumed = 0').bind(challengeId).first()
      if (!ch || ch.expires_at_ms <= now) return jsonResp(401, { ok: false, error: 'Código expirado ou inválido.' })
      if (ch.target_hwid_hash !== hwid) return jsonResp(403, { ok: false, error: 'Código vinculado a outro dispositivo.' })

      const actualHash = await hmacSha256Hex(secret, `${challengeId}:${code}`)
      if (!constantTimeEqualHex(ch.code_hash, actualHash)) {
        const attempts = Number(ch.attempts || 0) + 1
        await db.prepare('UPDATE challenges SET attempts = ?1, consumed = ?2 WHERE id = ?3')
          .bind(attempts, attempts >= MAX_CODE_ATTEMPTS ? 1 : 0, challengeId).run()
        return jsonResp(401, { ok: false, error: attempts >= MAX_CODE_ATTEMPTS ? 'Tentativas esgotadas.' : 'Código incorreto.' })
      }

      const remember = body.rememberMe !== undefined ? Boolean(body.rememberMe) : Boolean(ch.remember_me)
      const tok = randomHex(32)

      if (ch.purpose === 'register') {
        if (body.devBuildOnly) return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
        const metaRow = await db.prepare('SELECT value FROM meta WHERE key = \'next_uid\'').first()
        let nextUid = Math.max(1, parseInt(metaRow?.value || '1', 10))
        while (await db.prepare('SELECT uid FROM users WHERE uid = ?1').bind(nextUid).first()) nextUid++
        const inv = await db.prepare('SELECT * FROM invites WHERE code = ?1').bind(ch.invite_code).first()
        if (!inv || inv.revoked || inv.used_count >= inv.max_uses) {
          return jsonResp(403, { ok: false, error: 'Invite não disponível.' })
        }
        const usedArr = JSON.parse(inv.used_by_uids || '[]')
        usedArr.push(nextUid)
        if (body.devBuildOnly && Number(ch.uid) !== 0) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      await db.batch([
          db.prepare('INSERT INTO users (uid,username,email,password_hash,password_salt,is_verified,is_owner,role,trusted_hwid_hash,invite_used,created_at_ms,last_login_ms,updated_at_ms) VALUES (?1,?2,?3,?4,?5,1,0,\'member\',?6,?7,?8,?8,?8)')
            .bind(nextUid, ch.username, ch.email, ch.password_hash, ch.password_salt, hwid, inv.code, now),
          db.prepare('UPDATE invites SET used_count = used_count + 1, used_by_uids = ?1 WHERE code = ?2').bind(JSON.stringify(usedArr), inv.code),
          db.prepare('INSERT OR REPLACE INTO meta (key,value) VALUES (\'next_uid\', ?1)').bind(String(nextUid + 1)),
          db.prepare('UPDATE challenges SET consumed = 1 WHERE id = ?1').bind(challengeId),
          db.prepare('INSERT INTO sessions (token_hash,uid,hwid_hash,remember_me,created_at_ms,expires_at_ms) VALUES (?1,?2,?3,?4,?5,?6)')
            .bind(await sha256Hex(tok), nextUid, hwid, remember ? 1 : 0, now, now + SESSION_TTL_MS),
        ])
        const user = await db.prepare('SELECT * FROM users WHERE uid = ?1').bind(nextUid).first()
        return jsonResp(200, { ok: true, authenticated: true, sessionToken: tok, rememberMe: remember, user: sanitizeUser(user) })
      }

      if (body.devBuildOnly && Number(ch.uid) !== 0) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      await db.batch([
        db.prepare('UPDATE users SET is_verified = 1, trusted_hwid_hash = ?1, last_login_ms = ?2, updated_at_ms = ?2 WHERE uid = ?3').bind(hwid, now, ch.uid),
        db.prepare('DELETE FROM sessions WHERE uid = ?1').bind(ch.uid),
        db.prepare('UPDATE challenges SET consumed = 1 WHERE id = ?1').bind(challengeId),
        db.prepare('INSERT INTO sessions (token_hash,uid,hwid_hash,remember_me,created_at_ms,expires_at_ms) VALUES (?1,?2,?3,?4,?5,?6)')
          .bind(await sha256Hex(tok), ch.uid, hwid, remember ? 1 : 0, now, now + SESSION_TTL_MS),
      ])
      const user = await db.prepare('SELECT * FROM users WHERE uid = ?1').bind(ch.uid).first()
      return jsonResp(200, { ok: true, authenticated: true, sessionToken: tok, rememberMe: remember, user: sanitizeUser(user) })
    }

    if (path === '/v1/auth/login' && method === 'POST') {
      const login = String(body.login || body.username || '').trim()
      const password = String(body.password || '')
      if (!login || !password || !HWID_REGEX.test(hwid)) {
        return jsonResp(400, { ok: false, error: 'Informe login, senha e HWID.' })
      }
      const user = await db.prepare('SELECT * FROM users WHERE username = ?1 OR email = ?1').bind(login, login.toLowerCase()).first()
      if (!user) return jsonResp(401, { ok: false, error: 'Nome ou senha incorretos.' })
      const derived = await hashPasswordPbkdf2(password, user.password_salt)
      if (!constantTimeEqualHex(derived.hashHex, user.password_hash)) {
        return jsonResp(401, { ok: false, error: 'Nome ou senha incorretos.' })
      }
      if (body.devBuildOnly && (Number(user.uid) !== 0 || !user.is_owner)) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      const now = Date.now()
      if (!user.is_verified || !user.trusted_hwid_hash || String(user.trusted_hwid_hash).toLowerCase() !== hwid) {
        await db.prepare('DELETE FROM sessions WHERE uid = ?1').bind(user.uid).run()
        const code = generate6DigitCode()
        const challengeId = randomHex(16)
        await sendResendEmail(env, { to: user.email, username: user.username, code, purpose: 'hwid_verify' })
        await db.prepare(
          'INSERT INTO challenges (id,purpose,uid,username,email,password_hash,password_salt,invite_code,target_hwid_hash,remember_me,code_hash,created_at_ms,last_sent_at_ms,expires_at_ms,attempts,consumed) VALUES (?1,\'hwid_verify\',?2,?3,?4,\'\',\'\',\'\',?5,?6,?7,?8,?8,?9,0,0)',
        ).bind(challengeId, user.uid, user.username, user.email, hwid, body.rememberMe ? 1 : 0, await hmacSha256Hex(secret, `${challengeId}:${code}`), now, now + CODE_TTL_MS).run()
        return jsonResp(200, {
          ok: true, authenticated: false, requiresEmailVerification: true,
          hwidChanged: Boolean(user.trusted_hwid_hash), challengeId, maskedEmail: maskEmail(user.email), expiresInSec: 900,
        })
      }

      const tok = randomHex(32)
      if (body.devBuildOnly && Number(ch.uid) !== 0) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      await db.batch([
        db.prepare('UPDATE users SET last_login_ms = ?1 WHERE uid = ?2').bind(now, user.uid),
        db.prepare('INSERT INTO sessions (token_hash,uid,hwid_hash,remember_me,created_at_ms,expires_at_ms) VALUES (?1,?2,?3,?4,?5,?6)')
          .bind(await sha256Hex(tok), user.uid, hwid, body.rememberMe ? 1 : 0, now, now + SESSION_TTL_MS),
      ])
      return jsonResp(200, { ok: true, authenticated: true, sessionToken: tok, rememberMe: Boolean(body.rememberMe), user: sanitizeUser(user) })
    }

    if (path === '/v1/auth/auto-login' && method === 'POST') {
      if (!sessionToken || !HWID_REGEX.test(hwid)) return jsonResp(401, { ok: false, hwidMismatch: true, error: 'Sessão inválida.' })
      const tokHash = await sha256Hex(sessionToken)
      const sess = await db.prepare('SELECT * FROM sessions WHERE token_hash = ?1').bind(tokHash).first()
      if (!sess || sess.expires_at_ms <= Date.now()) return jsonResp(401, { ok: false, error: 'Sessão expirada.' })
      const user = await db.prepare('SELECT * FROM users WHERE uid = ?1').bind(sess.uid).first()
      if (!user || !sess.remember_me || sess.hwid_hash !== hwid || String(user.trusted_hwid_hash).toLowerCase() !== hwid) {
        await db.prepare('DELETE FROM sessions WHERE token_hash = ?1').bind(tokHash).run()
        return jsonResp(401, { ok: false, hwidMismatch: true, error: 'Hardware alterado. Faça login e verifique o e-mail.' })
      }
      if (body.devBuildOnly && (Number(user.uid) !== 0 || !user.is_owner)) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      return jsonResp(200, { ok: true, authenticated: true, user: sanitizeUser(user) })
    }

    if (path === '/v1/auth/logout' && method === 'POST') {
      if (sessionToken) await db.prepare('DELETE FROM sessions WHERE token_hash = ?1').bind(await sha256Hex(sessionToken)).run()
      return jsonResp(200, { ok: true })
    }

    // Rotas Admin UID 0
    if (path.startsWith('/v1/admin/')) {
      const tokHash = await sha256Hex(sessionToken)
      const sess = sessionToken ? await db.prepare('SELECT * FROM sessions WHERE token_hash = ?1').bind(tokHash).first() : null
      if (!sess || sess.expires_at_ms <= Date.now()) return jsonResp(401, { ok: false, error: 'Sessão expirada.' })
      const actor = await db.prepare('SELECT * FROM users WHERE uid = ?1').bind(sess.uid).first()
      if (!actor || (Number(actor.uid) !== 0 && !actor.is_owner)) return jsonResp(403, { ok: false, error: 'Apenas o Dono (UID 0) tem acesso.' })

      if (path === '/v1/admin/overview' && method === 'GET') {
        const usersRows = (await db.prepare('SELECT * FROM users ORDER BY uid ASC').all()).results || []
        const invRows = (await db.prepare('SELECT * FROM invites ORDER BY created_at_ms DESC').all()).results || []
        const metaRow = await db.prepare('SELECT value FROM meta WHERE key = \'next_uid\'').first()
        return jsonResp(200, {
          ok: true,
          nextUid: parseInt(metaRow?.value || '1', 10),
          users: usersRows.map(sanitizeUser),
          invites: invRows.map((i) => ({
            code: i.code, label: i.label, maxUses: i.max_uses, usedCount: i.used_count,
            usedByUids: JSON.parse(i.used_by_uids || '[]'), revoked: Boolean(i.revoked), createdAtMs: i.created_at_ms,
          })),
        })
      }

      if (path === '/v1/admin/invites' && method === 'POST') {
        const code = randomHex(24)
        const label = String(body.label || '').trim().slice(0, 60)
        const maxUses = Math.max(1, Math.min(1000, Number(body.maxUses) || 1))
        const now = Date.now()
        await db.prepare('INSERT INTO invites (code,label,max_uses,used_count,used_by_uids,created_by_uid,created_at_ms,revoked) VALUES (?1,?2,?3,0,\'[]\',0,?4,0)')
          .bind(code, label, maxUses, now).run()
        return jsonResp(200, { ok: true, invite: { code, label, maxUses, usedCount: 0, usedByUids: [], revoked: false, createdAtMs: now } })
      }

      if (path === '/v1/admin/invites/revoke' && method === 'POST') {
        await db.prepare('UPDATE invites SET revoked = 1 WHERE code = ?1').bind(String(body.code || '').trim().toLowerCase()).run()
        return jsonResp(200, { ok: true })
      }

      if (path === '/v1/admin/users/update' && method === 'POST') {
        const curUid = Number(body.targetUid)
        const target = await db.prepare('SELECT * FROM users WHERE uid = ?1').bind(curUid).first()
        if (!target) return jsonResp(404, { ok: false, error: 'Usuário não encontrado.' })
        const now = Date.now()

        if (typeof body.newUsername === 'string' && body.newUsername.trim()) {
          const cleanName = body.newUsername.trim()
          await db.prepare('UPDATE users SET username = ?1, updated_at_ms = ?2 WHERE uid = ?3').bind(cleanName, now, curUid).run()
        }
        if (body.newUid !== undefined && body.newUid !== null && body.newUid !== '' && Number(body.newUid) !== curUid) {
          const desiredUid = Number(body.newUid)
          if (curUid === 0 || desiredUid === 0) return jsonResp(403, { ok: false, error: 'UID 0 é exclusivo do Dono.' })
          const occupant = await db.prepare('SELECT uid FROM users WHERE uid = ?1').bind(desiredUid).first()
          if (occupant) {
            if (body.devBuildOnly && Number(ch.uid) !== 0) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      await db.batch([
              db.prepare('UPDATE users SET uid = -999999999 WHERE uid = ?1').bind(desiredUid),
              db.prepare('UPDATE users SET uid = ?1, updated_at_ms = ?2 WHERE uid = ?3').bind(desiredUid, now, curUid),
              db.prepare('UPDATE users SET uid = ?1, updated_at_ms = ?2 WHERE uid = -999999999').bind(curUid, now),
              db.prepare('UPDATE sessions SET uid = -999999999 WHERE uid = ?1').bind(desiredUid),
              db.prepare('UPDATE sessions SET uid = ?1 WHERE uid = ?2').bind(desiredUid, curUid),
              db.prepare('UPDATE sessions SET uid = ?1 WHERE uid = -999999999').bind(curUid),
            ])
          } else {
            if (body.devBuildOnly && Number(ch.uid) !== 0) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      await db.batch([
              db.prepare('UPDATE users SET uid = ?1, updated_at_ms = ?2 WHERE uid = ?3').bind(desiredUid, now, curUid),
              db.prepare('UPDATE sessions SET uid = ?1 WHERE uid = ?2').bind(desiredUid, curUid),
            ])
          }
        }
        if (body.revokeHwid) {
          const effectiveUid = body.newUid !== undefined && body.newUid !== '' ? Number(body.newUid) : curUid
          if (body.devBuildOnly && Number(ch.uid) !== 0) {
        return jsonResp(403, { ok: false, devAccessDenied: true, error: 'A build DEV é exclusiva do Dono (UID #0).' })
      }
      await db.batch([
            db.prepare('UPDATE users SET trusted_hwid_hash = \'\', updated_at_ms = ?1 WHERE uid = ?2').bind(now, effectiveUid),
            db.prepare('DELETE FROM sessions WHERE uid = ?1').bind(effectiveUid),
          ])
        }
        const usersRows = (await db.prepare('SELECT * FROM users ORDER BY uid ASC').all()).results || []
        return jsonResp(200, { ok: true, users: usersRows.map(sanitizeUser) })
      }
    }

    return jsonResp(404, { ok: false, error: 'Endpoint não encontrado.' })
  },
}
