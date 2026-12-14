import crypto from 'node:crypto'
import fs from 'node:fs'
import pathMod from 'node:path'
import { URL } from 'node:url'

const ALLOWED_UPDATE_ASSETS = new Set([
  'EchoStatusDesktop.zip',
  'EchoStatusDevDesktop.zip',
  'EchoStatus.exe',
  'EchoStatus-Dev.exe',
])

function resolveRequestOrigin(req, fallbackBaseUrl = '') {
  if (fallbackBaseUrl) return String(fallbackBaseUrl).replace(/\/+$/, '')
  const proto = String(req.headers['x-forwarded-proto'] || 'http').split(',')[0].trim()
  const host = String(req.headers['x-forwarded-host'] || req.headers.host || '127.0.0.1:47890').split(',')[0].trim()
  return `${proto}://${host}`
}

function buildUpdateFeedPayload({ req, channel, updateConfig }) {
  if (updateConfig?.githubRepo) {
    return { ok: true, githubRepo: String(updateConfig.githubRepo).trim() }
  }
  const updatesDir = updateConfig?.updatesDir
  if (!updatesDir || !fs.existsSync(updatesDir)) {
    return { ok: true, tag_name: null, assets: [] }
  }
  let manifest = {}
  const manifestPath = pathMod.join(updatesDir, 'manifest.json')
  if (fs.existsSync(manifestPath)) {
    try {
      manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8')) || {}
    } catch {
      manifest = {}
    }
  }
  const rawVer =
    channel === 'dev' && manifest.devVersion
      ? String(manifest.devVersion)
      : String(manifest.version || '')
  if (!rawVer) {
    return { ok: true, tag_name: null, assets: [] }
  }
  const tag = rawVer.startsWith('v') ? rawVer : `v${rawVer}`
  const origin = resolveRequestOrigin(req, updateConfig?.publicBaseUrl)
  const assets = []
  for (const name of ALLOWED_UPDATE_ASSETS) {
    const filePath = pathMod.join(updatesDir, name)
    if (!fs.existsSync(filePath)) continue
    const stat = fs.statSync(filePath)
    if (!stat.isFile()) continue
    const digest = crypto.createHash('sha256').update(fs.readFileSync(filePath)).digest('hex')
    assets.push({
      name,
      size: stat.size,
      digest: `sha256:${digest}`,
      browser_download_url: `${origin}/v1/update/download/${encodeURIComponent(name)}`,
    })
  }
  return {
    ok: true,
    tag_name: tag,
    prerelease: channel === 'dev',
    body: channel === 'dev' ? String(manifest.devNotes || manifest.notes || '') : String(manifest.notes || ''),
    assets,
  }
}

const MAX_BODY_BYTES = 128 * 1024
const MAX_RPC_IMAGE_BODY_BYTES = 3 * 1024 * 1024

function createRateLimiter(windowMs = 60_000, maxHits = 45) {
  const buckets = new Map()
  return {
    check(key, limit = maxHits) {
      const now = Date.now()
      const existing = buckets.get(key)
      if (!existing || existing.resetAt <= now) {
        buckets.set(key, { count: 1, resetAt: now + windowMs })
        return { allowed: true, retryAfterSec: 0 }
      }
      existing.count++
      if (existing.count > limit) {
        const retryAfterSec = Math.max(1, Math.ceil((existing.resetAt - now) / 1000))
        return { allowed: false, retryAfterSec }
      }
      return { allowed: true, retryAfterSec: 0 }
    },
  }
}

function sendJson(res, status, payload) {
  const body = JSON.stringify(payload)
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store',
    'X-Content-Type-Options': 'nosniff',
  })
  res.end(body)
}

function readJsonBody(req, maxBytes = MAX_BODY_BYTES) {
  return new Promise((resolve, reject) => {
    const chunks = []
    let total = 0
    req.on('data', (chunk) => {
      total += chunk.length
      if (total > maxBytes) {
        reject(new Error('Payload muito grande.'))
        req.destroy()
        return
      }
      chunks.push(chunk)
    })
    req.on('end', () => {
      if (total === 0) {
        resolve({})
        return
      }
      try {
        const raw = Buffer.concat(chunks).toString('utf8')
        const parsed = JSON.parse(raw)
        resolve(parsed && typeof parsed === 'object' ? parsed : {})
      } catch {
        reject(new Error('JSON inválido.'))
      }
    })
    req.on('error', reject)
  })
}

function getBearerOrHeaderToken(req, body) {
  const auth = String(req.headers.authorization || '')
  if (auth.toLowerCase().startsWith('bearer ')) {
    return auth.slice(7).trim()
  }
  return String(body?.sessionToken || '').trim()
}

function getClientIp(req) {
  const fwd = String(req.headers['x-forwarded-for'] || '').split(',')[0].trim()
  return fwd || req.socket?.remoteAddress || 'unknown'
}

export function createAuthHttpHandler({ store, persistMailConfig, updateConfig = null }) {
  const ipLimiter = createRateLimiter(60_000, 60)
  const sensitiveLimiter = createRateLimiter(60_000, 18)

  return async function handleRequest(req, res) {
    try {
      const url = new URL(req.url || '/', 'http://localhost')
      const path = url.pathname
      const method = (req.method || 'GET').toUpperCase()
      const ip = getClientIp(req)

      if ((path === '/' || path === '/v1/health') && method === 'GET') {
        return sendJson(res, 200, {
          ok: true,
          service: 'echostatus-auth',
          hasOwner: store.hasOwnerAccount(),
          mail: store.mailer.getSafeSummary(),
        })
      }

      if (path === '/v1/update/latest' && method === 'GET') {
        const channel = url.searchParams.get('channel') === 'dev' ? 'dev' : 'normal'
        return sendJson(res, 200, buildUpdateFeedPayload({ req, channel, updateConfig }))
      }

      if (path.startsWith('/v1/update/download/') && method === 'GET') {
        const assetName = decodeURIComponent(path.slice('/v1/update/download/'.length))
        const updatesDir = updateConfig?.updatesDir
        if (!ALLOWED_UPDATE_ASSETS.has(assetName) || !updatesDir) {
          return sendJson(res, 404, { ok: false, error: 'Asset de atualização não encontrado.' })
        }
        const filePath = pathMod.join(updatesDir, assetName)
        if (!fs.existsSync(filePath)) {
          return sendJson(res, 404, { ok: false, error: 'Arquivo de atualização não encontrado.' })
        }
        const stat = fs.statSync(filePath)
        res.writeHead(200, {
          'Content-Type': 'application/octet-stream',
          'Content-Length': String(stat.size),
          'Cache-Control': 'no-store',
        })
        fs.createReadStream(filePath).pipe(res)
        return
      }

      if (path.startsWith('/v1/rpc/images/') && (method === 'GET' || method === 'HEAD')) {
        const fileName = decodeURIComponent(path.slice('/v1/rpc/images/'.length))
        const img = await store.getRpcImage(fileName)
        if (!img) {
          return sendJson(res, 404, { ok: false, error: 'Imagem RPC não encontrada.' })
        }
        res.writeHead(200, {
          'Content-Type': img.mimeType,
          'Content-Length': String(img.buffer.length),
          'Cache-Control': 'public, max-age=31536000, immutable',
          'X-Content-Type-Options': 'nosniff',
          'Cross-Origin-Resource-Policy': 'cross-origin',
        })
        if (method === 'HEAD') {
          res.end()
        } else {
          res.end(img.buffer)
        }
        return
      }

      const ipRate = ipLimiter.check(`ip:${ip}`)
      if (!ipRate.allowed) {
        return sendJson(res, 429, {
          ok: false,
          retryAfterSeconds: ipRate.retryAfterSec,
          error: `Muitas requisições. Aguarde ${ipRate.retryAfterSec}s.`,
        })
      }

      const bodyLimit = path === '/v1/rpc/images' && method === 'POST' ? MAX_RPC_IMAGE_BODY_BYTES : MAX_BODY_BYTES
      const body = method === 'GET' || method === 'HEAD' ? {} : await readJsonBody(req, bodyLimit)
      const hwidHeader = String(req.headers['x-echo-hwid'] || body.hwidHash || '').trim()

      if (path === '/v1/rpc/images' && method === 'POST') {
        const sens = sensitiveLimiter.check(`rpcimg:${ip}`, 15)
        if (!sens.allowed) {
          return sendJson(res, 429, {
            ok: false,
            retryAfterSeconds: sens.retryAfterSec,
            error: `Aguarde ${sens.retryAfterSec}s antes de enviar outra imagem.`,
          })
        }
        const result = await store.saveRpcImage({
          sessionToken: getBearerOrHeaderToken(req, body),
          hwidHash: body.hwidHash || hwidHeader,
          dataBase64: body.dataBase64,
        })
        if (!result.ok) {
          return sendJson(res, result.status || 400, result)
        }
        const origin = resolveRequestOrigin(req, updateConfig?.publicBaseUrl)
        return sendJson(res, 201, {
          ok: true,
          id: result.id,
          fileName: result.fileName,
          mimeType: result.mimeType,
          bytes: result.bytes,
          url: `${origin}/v1/rpc/images/${encodeURIComponent(result.fileName)}`,
        })
      }

      if (path === '/v1/auth/status' && method === 'GET') {
        const mailSummary = store.mailer.getSafeSummary()
        return sendJson(res, 200, {
          ok: true,
          hasOwner: store.hasOwnerAccount(),
          mailConfigured: mailSummary.configured,
          welcomeOnly: Boolean(mailSummary.welcomeOnly),
          requiresEmailCode: Boolean(mailSummary.configured && !mailSummary.welcomeOnly),
        })
      }

      if (path === '/v1/auth/bootstrap-owner' && method === 'POST') {
        const result = await store.bootstrapOwner({
          username: body.username,
          email: body.email,
          password: body.password,
          hwidHash: body.hwidHash || hwidHeader,
          rememberMe: body.rememberMe !== false,
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/auth/register' && method === 'POST') {
        const sens = sensitiveLimiter.check(`reg:${ip}`, 10)
        if (!sens.allowed) {
          return sendJson(res, 429, {
            ok: false,
            retryAfterSeconds: sens.retryAfterSec,
            error: `Aguarde ${sens.retryAfterSec}s antes de tentar registrar novamente.`,
          })
        }
        const result = await store.startRegister({
          username: body.username,
          email: body.email,
          password: body.password,
          inviteCode: body.inviteCode,
          hwidHash: body.hwidHash || hwidHeader,
          rememberMe: Boolean(body.rememberMe),
          devBuildOnly: Boolean(body.devBuildOnly),
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/auth/verify-code' && method === 'POST') {
        const sens = sensitiveLimiter.check(`verify:${ip}`, 15)
        if (!sens.allowed) {
          return sendJson(res, 429, {
            ok: false,
            retryAfterSeconds: sens.retryAfterSec,
            error: `Aguarde ${sens.retryAfterSec}s antes de tentar verificar novamente.`,
          })
        }
        const result = await store.verifyCode({
          challengeId: body.challengeId,
          code: body.code,
          hwidHash: body.hwidHash || hwidHeader,
          rememberMe: body.rememberMe,
          devBuildOnly: Boolean(body.devBuildOnly),
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/auth/resend-code' && method === 'POST') {
        const result = await store.resendCode({ challengeId: body.challengeId })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/auth/login' && method === 'POST') {
        const sens = sensitiveLimiter.check(`login:${ip}`, 12)
        if (!sens.allowed) {
          return sendJson(res, 429, {
            ok: false,
            retryAfterSeconds: sens.retryAfterSec,
            error: `Muitas tentativas de login. Aguarde ${sens.retryAfterSec}s.`,
          })
        }
        const result = await store.login({
          login: body.login || body.username,
          password: body.password,
          hwidHash: body.hwidHash || hwidHeader,
          rememberMe: Boolean(body.rememberMe),
          devBuildOnly: Boolean(body.devBuildOnly),
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/auth/auto-login' && method === 'POST') {
        const result = await store.autoLogin({
          sessionToken: getBearerOrHeaderToken(req, body),
          hwidHash: body.hwidHash || hwidHeader,
          devBuildOnly: Boolean(body.devBuildOnly),
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/auth/logout' && method === 'POST') {
        const result = await store.logout({
          sessionToken: getBearerOrHeaderToken(req, body),
        })
        return sendJson(res, result.status || 200, result)
      }

      // Rotas administrativas exclusivas do Dono (UID 0)
      const sessionToken = getBearerOrHeaderToken(req, body)

      if (path === '/v1/admin/overview' && method === 'GET') {
        const result = await store.getAdminOverview({ sessionToken, hwidHash: hwidHeader })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/admin/invites' && method === 'POST') {
        const result = await store.createInvite({
          sessionToken,
          hwidHash: hwidHeader,
          label: body.label,
          maxUses: body.maxUses,
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/admin/invites/revoke' && method === 'POST') {
        const result = await store.revokeInvite({
          sessionToken,
          hwidHash: hwidHeader,
          code: body.code,
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/admin/users/update' && method === 'POST') {
        const result = await store.updateUserByAdmin({
          sessionToken,
          hwidHash: hwidHeader,
          targetUid: body.targetUid,
          newUid: body.newUid,
          newUsername: body.newUsername,
          newRole: body.newRole,
          newRoles: body.newRoles,
          swapIfTaken: body.swapIfTaken !== false,
          revokeHwid: Boolean(body.revokeHwid),
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/admin/users/bulk-roles' && method === 'POST') {
        const result = await store.bulkUpdateRoles({
          sessionToken,
          hwidHash: hwidHeader,
          targetUids: body.targetUids,
          roles: body.roles,
          mode: body.mode,
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/admin/mail-settings' && method === 'POST') {
        const result = await store.updateMailConfig({
          sessionToken,
          hwidHash: hwidHeader,
          configPatch: body,
          persistMailConfig,
        })
        return sendJson(res, result.status || 200, result)
      }

      if (path === '/v1/admin/mail-test' && method === 'POST') {
        const result = await store.sendTestEmail({
          sessionToken,
          hwidHash: hwidHeader,
          to: body.to,
        })
        return sendJson(res, result.status || 200, result)
      }

      return sendJson(res, 404, { ok: false, error: 'Endpoint não encontrado.' })
    } catch (err) {
      return sendJson(res, 500, {
        ok: false,
        error: err instanceof Error ? err.message : 'Erro interno no servidor Auth.',
      })
    }
  }
}
