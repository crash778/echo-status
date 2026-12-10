import crypto from 'node:crypto'

export const INVITE_REGEX = /^[0-9a-f]{48}$/
export const CODE_6_REGEX = /^\d{6}$/
export const HWID_REGEX = /^[0-9a-f]{64}$/i
export const USERNAME_REGEX = /^[a-zA-Z0-9._-]{3,24}$/
export const EMAIL_REGEX = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/

export function generateInviteCode() {
  return crypto.randomBytes(24).toString('hex')
}

export function normalizeInviteCode(raw) {
  return String(raw || '').trim().toLowerCase()
}

export function isValidInviteFormat(raw) {
  return INVITE_REGEX.test(normalizeInviteCode(raw))
}

export function generate6DigitCode() {
  return String(crypto.randomInt(0, 1000000)).padStart(6, '0')
}

export function generateSessionToken() {
  return crypto.randomBytes(32).toString('hex')
}

export function hashPasswordScrypt(password, saltHex) {
  const salt = saltHex || crypto.randomBytes(16).toString('hex')
  const derived = crypto.scryptSync(String(password), Buffer.from(salt, 'hex'), 64, {
    N: 16384,
    r: 8,
    p: 1,
  })
  return {
    saltHex: salt,
    hashHex: derived.toString('hex'),
  }
}

export function verifyPasswordScrypt(password, expectedHashHex, saltHex) {
  if (!password || !expectedHashHex || !saltHex) return false
  try {
    const actual = crypto.scryptSync(String(password), Buffer.from(saltHex, 'hex'), 64, {
      N: 16384,
      r: 8,
      p: 1,
    })
    const expected = Buffer.from(expectedHashHex, 'hex')
    if (actual.length !== expected.length) return false
    return crypto.timingSafeEqual(actual, expected)
  } catch {
    return false
  }
}

export function sha256Hex(value) {
  return crypto.createHash('sha256').update(String(value || ''), 'utf8').digest('hex')
}

export function hmacSha256Hex(secret, value) {
  return crypto.createHmac('sha256', String(secret || '')).update(String(value || ''), 'utf8').digest('hex')
}

export function constantTimeEqualHex(aHex, bHex) {
  if (typeof aHex !== 'string' || typeof bHex !== 'string') return false
  if (aHex.length === 0 || aHex.length !== bHex.length) return false
  try {
    const a = Buffer.from(aHex, 'hex')
    const b = Buffer.from(bHex, 'hex')
    if (a.length === 0 || a.length !== b.length) return false
    return crypto.timingSafeEqual(a, b)
  } catch {
    return false
  }
}

export function maskEmail(email) {
  const s = String(email || '').trim()
  const at = s.indexOf('@')
  if (at <= 1) return '***'
  const local = s.slice(0, at)
  const domain = s.slice(at + 1)
  const head = local.slice(0, Math.min(2, local.length))
  return `${head}${'*'.repeat(Math.max(2, local.length - head.length))}@${domain}`
}
