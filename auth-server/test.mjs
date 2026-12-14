import assert from 'node:assert/strict'
import fs from 'node:fs'
import http from 'node:http'
import net from 'node:net'
import os from 'node:os'
import path from 'node:path'
import { createAuthHttpHandler } from './app.mjs'
import { INVITE_REGEX, sha256Hex } from './crypto.mjs'
import { MailerService, sendViaSmtp } from './mailer.mjs'
import { AuthStore } from './store.mjs'
import { createUpstashPersistence } from './upstash.mjs'

async function reqJson(baseUrl, method, urlPath, body, headers = {}) {
  const res = await fetch(`${baseUrl}${urlPath}`, {
    method,
    headers: {
      'Content-Type': 'application/json',
      ...headers,
    },
    ...(body !== undefined ? { body: JSON.stringify(body) } : {}),
  })
  const data = await res.json()
  return { status: res.status, data }
}

async function runTests() {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'echo-auth-test-'))
  try {
    // 1. Validar formato exato do exemplo enviado pelo usuario
    assert.equal(INVITE_REGEX.test('a271447f1508925e253f08e6717bbce44e23203278269fda'), true)
    assert.equal(INVITE_REGEX.test('ECHO-a271447f1508925e253f08e6717bbce4'), false)

    // 2. Testar cliente SMTP nativo contra servidor SMTP loopback real (EHLO -> AUTH LOGIN -> MAIL FROM -> RCPT -> DATA)
    let capturedMailRaw = ''
    const smtpServer = net.createServer((sock) => {
      let step = 'greeting'
      let dataMode = false
      let buf = ''
      sock.write('220 mock.smtp.local ESMTP\r\n')
      sock.on('data', (chunk) => {
        buf += chunk.toString('utf8')
        if (dataMode) {
          const endIdx = buf.indexOf('\r\n.\r\n')
          if (endIdx >= 0) {
            capturedMailRaw = buf.slice(0, endIdx)
            buf = buf.slice(endIdx + 5)
            dataMode = false
            sock.write('250 2.0.0 OK queued\r\n')
          }
          return
        }
        while (buf.includes('\r\n')) {
          const nl = buf.indexOf('\r\n')
          const line = buf.slice(0, nl)
          buf = buf.slice(nl + 2)
          if (step === 'auth_user') {
            assert.equal(Buffer.from(line, 'base64').toString('utf8'), 'mailer@echo.local')
            step = 'auth_pass'
            sock.write('334 UGFzc3dvcmQ6\r\n')
          } else if (step === 'auth_pass') {
            assert.equal(Buffer.from(line, 'base64').toString('utf8'), 'secret-app-pass')
            step = 'cmd'
            sock.write('235 2.7.0 Authentication successful\r\n')
          } else if (line.startsWith('EHLO')) {
            sock.write('250-mock.smtp.local\r\n250 AUTH LOGIN PLAIN\r\n')
          } else if (line === 'AUTH LOGIN') {
            step = 'auth_user'
            sock.write('334 VXNlcm5hbWU6\r\n')
          } else if (line.startsWith('MAIL FROM:')) {
            sock.write('250 Ok\r\n')
          } else if (line.startsWith('RCPT TO:')) {
            sock.write('250 Ok\r\n')
          } else if (line === 'DATA') {
            dataMode = true
            sock.write('354 End data with <CR><LF>.<CR><LF>\r\n')
            break
          } else if (line === 'QUIT') {
            sock.write('221 Bye\r\n')
            sock.end()
          }
        }
      })
    })
    await new Promise((resolve) => smtpServer.listen(0, '127.0.0.1', resolve))
    const smtpPort = smtpServer.address().port
    await sendViaSmtp(
      {
        smtpHost: '127.0.0.1',
        smtpPort,
        smtpSecure: false,
        smtpStartTls: false,
        smtpUser: 'mailer@echo.local',
        smtpPass: 'secret-app-pass',
        fromEmail: 'EchoStatus <mailer@echo.local>',
      },
      {
        to: 'dest@example.com',
        subject: 'EchoStatus — Código: 918273',
        textBody: 'Olá!\nSeu código: 918273',
        htmlBody: '<p>918273</p>',
      },
    )
    smtpServer.close()
    assert.ok(capturedMailRaw.includes('From: EchoStatus <mailer@echo.local>'))
    assert.ok(capturedMailRaw.includes('To: dest@example.com'))
    assert.ok(capturedMailRaw.includes('=?UTF-8?B?'))
    console.log('[PASS] Native SMTP client E2E protocol delivery')

    // 3. Fluxo completo HTTP: Bootstrap Dono UID 0 -> Invite 48 hex -> Registro UID 1 & 2 -> OTP 6 digitos -> HWID Lembrar -> Troca de placa-mae/formatacao -> Admin troca Nome & UID
    const dbPath = path.join(tmpDir, 'auth-db.json')
    const updatesDir = path.join(tmpDir, 'updates')
    fs.mkdirSync(updatesDir, { recursive: true })
    const fakeZipBytes = Buffer.from('PK\x03\x04TEST_ZIP_PAYLOAD')
    fs.writeFileSync(path.join(updatesDir, 'EchoStatusDesktop.zip'), fakeZipBytes)
    fs.writeFileSync(path.join(updatesDir, 'manifest.json'), JSON.stringify({ version: '2.9.0', notes: 'Nova release' }))
    const mailer = new MailerService({ mode: 'mailbox', fromEmail: 'noreply@echostatus.test' })
    const store = new AuthStore({ dbPath, tokenSecret: 'unit-test-secret', mailer })
    const server = http.createServer(createAuthHttpHandler({ store, updateConfig: { updatesDir } }))
    await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve))
    const baseUrl = `http://127.0.0.1:${server.address().port}`

    try {
      const hwidOwner = sha256Hex('OWNER-MACHINE-MOTHERBOARD-1')
      const hwidUser1 = sha256Hex('USER1-BOARD-A')
      const hwidUser1NewBoard = sha256Hex('USER1-BOARD-B-AFTER-FORMAT')
      const hwidUser2 = sha256Hex('USER2-BOARD-A')

      // Bootstrap UID 0
      const st0 = await reqJson(baseUrl, 'GET', '/v1/auth/status')
      assert.equal(st0.data.hasOwner, false)
      assert.equal(st0.data.requiresEmailCode, true)

      const boot = await reqJson(baseUrl, 'POST', '/v1/auth/bootstrap-owner', {
        username: 'dono',
        email: 'dono@echo.test',
        password: 'owner-password-123',
        hwidHash: hwidOwner,
      })
      assert.equal(boot.status, 200)
      assert.equal(boot.data.user.uid, 0)
      assert.equal(boot.data.user.isOwner, true)
      const ownerToken = boot.data.sessionToken

      // Criar invite de 48 hex chars sem "echo"
      const invRes = await reqJson(
        baseUrl,
        'POST',
        '/v1/admin/invites',
        { label: 'Grupo VIP', maxUses: 2 },
        { Authorization: `Bearer ${ownerToken}`, 'X-Echo-Hwid': hwidOwner },
      )
      assert.equal(invRes.status, 200)
      const inviteCode = invRes.data.invite.code
      assert.equal(INVITE_REGEX.test(inviteCode), true)
      assert.equal(inviteCode.includes('echo'), false)

      // Registro User 1 -> UID 1 apos verificar 6 digitos
      const reg1 = await reqJson(baseUrl, 'POST', '/v1/auth/register', {
        username: 'joao',
        email: 'joao@example.com',
        password: 'user1-secret',
        inviteCode,
        hwidHash: hwidUser1,
        rememberMe: true,
      })
      assert.equal(reg1.status, 200)
      assert.equal(reg1.data.verificationRequired, true)
      assert.equal(mailer.mailbox.length, 1)
      const code1 = mailer.mailbox[mailer.mailbox.length - 1].code
      assert.match(code1, /^\d{6}$/)

      // Codigo errado falha antes do correto
      const badOtp = await reqJson(baseUrl, 'POST', '/v1/auth/verify-code', {
        challengeId: reg1.data.challengeId,
        code: '000000' === code1 ? '000001' : '000000',
        hwidHash: hwidUser1,
      })
      assert.equal(badOtp.status, 401)

      const okOtp1 = await reqJson(baseUrl, 'POST', '/v1/auth/verify-code', {
        challengeId: reg1.data.challengeId,
        code: code1,
        hwidHash: hwidUser1,
        rememberMe: true,
      })
      assert.equal(okOtp1.status, 200)
      assert.equal(okOtp1.data.authenticated, true)
      assert.equal(okOtp1.data.user.uid, 1)
      const user1Session = okOtp1.data.sessionToken

      // "Lembre de mim" funciona no mesmo HWID
      const autoOk = await reqJson(baseUrl, 'POST', '/v1/auth/auto-login', {
        sessionToken: user1Session,
        hwidHash: hwidUser1,
      })
      assert.equal(autoOk.status, 200)
      assert.equal(autoOk.data.user.uid, 1)

      // Formatou PC ou trocou placa-mae -> Lembre de mim INVALIDA imediatamente!
      const autoFail = await reqJson(baseUrl, 'POST', '/v1/auth/auto-login', {
        sessionToken: user1Session,
        hwidHash: hwidUser1NewBoard,
      })
      assert.equal(autoFail.status, 401)
      assert.equal(autoFail.data.hwidMismatch, true)

      // Novo login com nome + senha na nova placa-mae exige novo codigo de 6 digitos no e-mail
      const relogin = await reqJson(baseUrl, 'POST', '/v1/auth/login', {
        login: 'joao',
        password: 'user1-secret',
        hwidHash: hwidUser1NewBoard,
        rememberMe: true,
      })
      assert.equal(relogin.status, 200)
      assert.equal(relogin.data.authenticated, false)
      assert.equal(relogin.data.requiresEmailVerification, true)
      assert.equal(relogin.data.hwidChanged, true)

      const reloginCode = mailer.mailbox[mailer.mailbox.length - 1].code
      const verifyNewHwid = await reqJson(baseUrl, 'POST', '/v1/auth/verify-code', {
        challengeId: relogin.data.challengeId,
        code: reloginCode,
        hwidHash: hwidUser1NewBoard,
        rememberMe: true,
      })
      assert.equal(verifyNewHwid.status, 200)
      assert.equal(verifyNewHwid.data.authenticated, true)
      assert.equal(verifyNewHwid.data.user.uid, 1)

      // Segundo usuario com mesmo invite (maxUses=2) recebe UID 2 e esgota invite
      const reg2 = await reqJson(baseUrl, 'POST', '/v1/auth/register', {
        username: 'maria',
        email: 'maria@example.com',
        password: 'user2-secret',
        inviteCode,
        hwidHash: hwidUser2,
      })
      const code2 = mailer.mailbox[mailer.mailbox.length - 1].code
      const verify2 = await reqJson(baseUrl, 'POST', '/v1/auth/verify-code', {
        challengeId: reg2.data.challengeId,
        code: code2,
        hwidHash: hwidUser2,
      })
      assert.equal(verify2.data.user.uid, 2)

      // Terceiro uso do mesmo invite deve ser bloqueado (403)
      const reg3Fail = await reqJson(baseUrl, 'POST', '/v1/auth/register', {
        username: 'pedro',
        email: 'pedro@example.com',
        password: 'user3-secret',
        inviteCode,
        hwidHash: sha256Hex('USER3'),
      })
      assert.equal(reg3Fail.status, 403)

      // Usuario comum NAO pode acessar rota admin
      const nonOwnerAdmin = await reqJson(
        baseUrl,
        'GET',
        '/v1/admin/overview',
        undefined,
        { Authorization: `Bearer ${verify2.data.sessionToken}`, 'X-Echo-Hwid': hwidUser2 },
      )
      assert.equal(nonOwnerAdmin.status, 403)

      // Dono (UID 0) troca Nome, Cargo (member -> staff -> dev) e faz Swap de UID (1 <-> 2)
      const updateRes = await reqJson(
        baseUrl,
        'POST',
        '/v1/admin/users/update',
        { targetUid: 2, newUid: 1, newUsername: 'maria_vip', newRole: 'staff', swapIfTaken: true },
        { Authorization: `Bearer ${ownerToken}`, 'X-Echo-Hwid': hwidOwner },
      )
      assert.equal(updateRes.status, 200)
      const maria = updateRes.data.users.find((u) => u.username === 'maria_vip')
      const joao = updateRes.data.users.find((u) => u.username === 'joao')
      assert.equal(maria.uid, 1)
      assert.equal(maria.role, 'staff')
      assert.equal(joao.uid, 2)

      // Cargo staff continua bloqueado no painel DEV; apenas dev ou UID 0 acessa
      const staffDenied = await reqJson(
        baseUrl,
        'GET',
        '/v1/admin/overview',
        undefined,
        { Authorization: `Bearer ${verify2.data.sessionToken}`, 'X-Echo-Hwid': hwidUser2 },
      )
      assert.equal(staffDenied.status, 403)

      const promoteDev = await reqJson(
        baseUrl,
        'POST',
        '/v1/admin/users/update',
        { targetUid: 1, newRole: 'dev' },
        { Authorization: `Bearer ${ownerToken}`, 'X-Echo-Hwid': hwidOwner },
      )
      assert.equal(promoteDev.status, 200)
      assert.equal(promoteDev.data.user.role, 'dev')

      const devAllowed = await reqJson(
        baseUrl,
        'GET',
        '/v1/admin/overview',
        undefined,
        { Authorization: `Bearer ${verify2.data.sessionToken}`, 'X-Echo-Hwid': hwidUser2 },
      )
      assert.equal(devAllowed.status, 200)

      // Usuario com cargo dev NAO pode alterar conta UID 0 (Dono)
      const devTouchOwner = await reqJson(
        baseUrl,
        'POST',
        '/v1/admin/users/update',
        { targetUid: 0, newUsername: 'hack' },
        { Authorization: `Bearer ${verify2.data.sessionToken}`, 'X-Echo-Hwid': hwidUser2 },
      )
      assert.equal(devTouchOwner.status, 403)

      // Multiplos cargos em 1 usuario + atribuicao em lote para varios usuarios de 1 vez
      const multiSingle = await reqJson(
        baseUrl,
        'POST',
        '/v1/admin/users/update',
        { targetUid: 1, newRoles: ['vip', 'adm', 'dev'] },
        { Authorization: `Bearer ${ownerToken}`, 'X-Echo-Hwid': hwidOwner },
      )
      assert.equal(multiSingle.status, 200)
      assert.deepEqual(multiSingle.data.user.roles, ['dev', 'adm', 'vip'])
      assert.equal(multiSingle.data.user.role, 'dev')

      const bulkRes = await reqJson(
        baseUrl,
        'POST',
        '/v1/admin/users/bulk-roles',
        { targetUids: [0, 1], roles: ['vip', 'staff'], mode: 'set' },
        { Authorization: `Bearer ${ownerToken}`, 'X-Echo-Hwid': hwidOwner },
      )
      assert.equal(bulkRes.status, 200)
      assert.equal(bulkRes.data.updatedCount, 1)
      const u1Bulk = bulkRes.data.users.find((u) => u.uid === 1)
      const u0Bulk = bulkRes.data.users.find((u) => u.uid === 0)
      assert.deepEqual(u1Bulk.roles, ['staff', 'vip'])
      assert.deepEqual(u0Bulk.roles, ['dono'])

      const bulkAddRes = await reqJson(
        baseUrl,
        'POST',
        '/v1/admin/users/bulk-roles',
        { targetUids: [1], roles: ['adm'], mode: 'add' },
        { Authorization: `Bearer ${ownerToken}`, 'X-Echo-Hwid': hwidOwner },
      )
      assert.equal(bulkAddRes.status, 200)
      assert.deepEqual(bulkAddRes.data.users.find((u) => u.uid === 1).roles, ['adm', 'staff', 'vip'])

      // Rebaixar maria de volta para vip
      const demoteRes = await reqJson(
        baseUrl,
        'POST',
        '/v1/admin/users/update',
        { targetUid: 1, newRole: 'vip' },
        { Authorization: `Bearer ${ownerToken}`, 'X-Echo-Hwid': hwidOwner },
      )
      assert.equal(demoteRes.status, 200)
      assert.equal(demoteRes.data.user.role, 'vip')

      // 4. Trava estrita DEV BUILD: apenas UID 0 (Dono) consegue entrar ou usar!
      const devUserLogin = await reqJson(baseUrl, 'POST', '/v1/auth/login', {
        login: 'maria_vip',
        password: 'user2-secret',
        hwidHash: hwidUser2,
        devBuildOnly: true,
      })
      assert.equal(devUserLogin.status, 403)
      assert.equal(devUserLogin.data.devAccessDenied, true)

      const devAutoLogin = await reqJson(baseUrl, 'POST', '/v1/auth/auto-login', {
        sessionToken: verify2.data.sessionToken,
        hwidHash: hwidUser2,
        devBuildOnly: true,
      })
      assert.equal(devAutoLogin.status, 403)
      assert.equal(devAutoLogin.data.devAccessDenied, true)

      const devOwnerLogin = await reqJson(baseUrl, 'POST', '/v1/auth/login', {
        login: 'dono',
        password: 'owner-password-123',
        hwidHash: hwidOwner,
        devBuildOnly: true,
      })
      assert.equal(devOwnerLogin.status, 200)
      assert.equal(devOwnerLogin.data.user.uid, 0)

      // 5. Feed de Auto-Update no auth-server (/v1/update/latest + /v1/update/download)
      const updLatest = await reqJson(baseUrl, 'GET', '/v1/update/latest?channel=normal')
      assert.equal(updLatest.status, 200)
      assert.equal(updLatest.data.tag_name, 'v2.9.0')
      const zipAsset = updLatest.data.assets.find((a) => a.name === 'EchoStatusDesktop.zip')
      assert.ok(zipAsset && zipAsset.digest === `sha256:${sha256Hex(fakeZipBytes.toString())}`)
      const dlRes = await fetch(zipAsset.browser_download_url)
      assert.equal(dlRes.status, 200)
      const dlBuf = Buffer.from(await dlRes.arrayBuffer())
      assert.equal(Buffer.compare(dlBuf, fakeZipBytes), 0)

      // 5b. Upload de imagem local para Discord RPC (/v1/rpc/images)
      const unauthImg = await reqJson(baseUrl, 'POST', '/v1/rpc/images', {
        dataBase64: Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 0]).toString('base64'),
      })
      assert.equal(unauthImg.status, 401)
      const badImg = await reqJson(
        baseUrl,
        'POST',
        '/v1/rpc/images',
        { dataBase64: Buffer.from('<html>not an image</html>').toString('base64') },
        { Authorization: `Bearer ${verify2.data.sessionToken}`, 'x-echo-hwid': hwidUser2 },
      )
      assert.equal(badImg.status, 400)
      const tinyPng = Buffer.from([
        0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0x00, 0x00, 0x00, 0x0d, 0x49, 0x48, 0x44, 0x52,
      ])
      const okImg = await reqJson(
        baseUrl,
        'POST',
        '/v1/rpc/images',
        { dataBase64: `data:image/png;base64,${tinyPng.toString('base64')}` },
        { Authorization: `Bearer ${verify2.data.sessionToken}`, 'x-echo-hwid': hwidUser2 },
      )
      assert.equal(okImg.status, 201)
      assert.ok(okImg.data.ok === true && okImg.data.url.startsWith(`${baseUrl}/v1/rpc/images/`) && okImg.data.url.endsWith('.png'))
      const getImgRes = await fetch(okImg.data.url)
      assert.equal(getImgRes.status, 200)
      assert.equal(getImgRes.headers.get('content-type'), 'image/png')
      assert.equal(Buffer.compare(Buffer.from(await getImgRes.arrayBuffer()), tinyPng), 0)
      const headImgRes = await fetch(okImg.data.url, { method: 'HEAD' })
      assert.equal(headImgRes.status, 200)

      console.log('[PASS] Full Invite/UID/OTP/HWID/Admin/DEV-Lock/UpdateFeed AuthServer E2E flow')

      // 6. Testar persistencia Upstash Redis REST API simulando reinicio sem disco local
      const redisMem = new Map()
      const mockUpstashSrv = http.createServer((req, res) => {
        if (req.headers.authorization !== 'Bearer mock-upstash-tok') {
          res.writeHead(401, { 'Content-Type': 'application/json' })
          res.end(JSON.stringify({ error: 'unauthorized' }))
          return
        }
        const chunks = []
        req.on('data', (c) => chunks.push(c))
        req.on('end', () => {
          const [cmd, key, val] = JSON.parse(Buffer.concat(chunks).toString('utf8'))
          if (cmd === 'GET') {
            res.writeHead(200, { 'Content-Type': 'application/json' })
            res.end(JSON.stringify({ result: redisMem.has(key) ? redisMem.get(key) : null }))
            return
          }
          if (cmd === 'SET') {
            redisMem.set(key, String(val))
            res.writeHead(200, { 'Content-Type': 'application/json' })
            res.end(JSON.stringify({ result: 'OK' }))
            return
          }
          res.writeHead(400, { 'Content-Type': 'application/json' })
          res.end(JSON.stringify({ error: 'unsupported cmd' }))
        })
      })
      await new Promise((r) => mockUpstashSrv.listen(0, '127.0.0.1', r))
      try {
        const upUrl = `http://127.0.0.1:${mockUpstashSrv.address().port}`
        const p1 = createUpstashPersistence({ url: upUrl, token: 'mock-upstash-tok', keyPrefix: 'test:echo' })
        const storeA = new AuthStore({ dbPath: ':memory:', tokenSecret: 's', mailer: new MailerService({ mode: 'mailbox' }), storage: p1 })
        await storeA.init()
        const bootA = await storeA.bootstrapOwner({
          username: 'crash',
          email: 'crash@echo.local',
          password: 'owner-pass-999',
          hwidHash: hwidOwner,
        })
        assert.equal(bootA.ok, true)
        const invA = await storeA.createInvite({
          sessionToken: bootA.sessionToken,
          hwidHash: hwidOwner,
          label: 'render-persist',
          maxUses: 3,
        })
        assert.equal(invA.ok, true)
        await p1.saveMailConfig({ mode: 'resend', fromEmail: 'noreply@echo.local', resendApiKey: 're_test_123' })

        const tinyWebp = Buffer.concat([Buffer.from('RIFF\x10\x00\x00\x00WEBPVP8 ')])
        const upRpcImg = await storeA.saveRpcImage({
          sessionToken: bootA.sessionToken,
          hwidHash: hwidOwner,
          dataBase64: tinyWebp.toString('base64'),
        })
        assert.equal(upRpcImg.ok, true)

        // Simular novo container sem disco: carregar tudo do Upstash
        const p2 = createUpstashPersistence({ url: upUrl, token: 'mock-upstash-tok', keyPrefix: 'test:echo' })
        const restoredMail = await p2.loadMailConfig()
        assert.equal(restoredMail.mode, 'resend')
        const storeB = new AuthStore({ dbPath: ':memory:', tokenSecret: 's', mailer: new MailerService(restoredMail), storage: p2 })
        await storeB.init()
        assert.equal(storeB.hasOwnerAccount(), true)
        const restoredImg = await storeB.getRpcImage(upRpcImg.fileName)
        assert.ok(restoredImg && restoredImg.mimeType === 'image/webp' && Buffer.compare(restoredImg.buffer, tinyWebp) === 0)
        const loginB = await storeB.login({ login: 'crash', password: 'owner-pass-999', hwidHash: hwidOwner, devBuildOnly: true })
        assert.equal(loginB.ok, true)
        assert.equal(loginB.user.uid, 0)
        assert.equal(storeB.data.invites.some((x) => x.code === invA.invite.code), true)
        console.log('[PASS] Upstash Redis REST persistence survives container restart')

        // 7. Modo sem remetente configurado & modo welcomeOnly (envia boas-vindas sem travar registro)
        const storeUnconf = new AuthStore({
          dbPath: ':memory:',
          tokenSecret: 's-unconf',
          mailer: new MailerService({ mode: 'unconfigured' }),
        })
        const bootU = await storeUnconf.bootstrapOwner({
          username: 'crash',
          email: 'crash@echo.local',
          password: 'owner-password-123',
          hwidHash: hwidOwner,
        })
        assert.equal(bootU.ok, true)
        const invU = await storeUnconf.createInvite({
          sessionToken: bootU.sessionToken,
          hwidHash: hwidOwner,
          label: 'no-mail-yet',
          maxUses: 3,
        })
        assert.equal(invU.ok, true)
        const regDirect = await storeUnconf.startRegister({
          username: 'amigo_teste',
          email: 'amigo@echo.local',
          password: 'amigo-secret-123',
          inviteCode: invU.invite.code,
          hwidHash: hwidUser1,
          rememberMe: true,
        })
        assert.equal(regDirect.ok, true)
        assert.equal(regDirect.authenticated, true)
        assert.equal(regDirect.verificationRequired, false)
        assert.equal(regDirect.welcomeOnly, true)
        assert.ok(regDirect.welcomeMessage.includes('Boas-vindas ao EchoStatus'))
        assert.ok(regDirect.welcomeMessage.includes('crashvh.'))
        assert.equal(regDirect.user.uid, 1)

        // Login de novo HWID sem e-mail configurado nao trava
        const loginNewHwid = await storeUnconf.login({
          login: 'amigo_teste',
          password: 'amigo-secret-123',
          hwidHash: hwidUser2,
          rememberMe: true,
        })
        assert.equal(loginNewHwid.ok, true)
        assert.equal(loginNewHwid.authenticated, true)

        // Modo welcomeOnly com remetente ativo dispara e-mail de boas-vindas sem exigir 6 digitos
        const welcomeMailer = new MailerService({ mode: 'mailbox', welcomeOnly: true })
        const storeWelcome = new AuthStore({
          dbPath: ':memory:',
          tokenSecret: 's-welc',
          mailer: welcomeMailer,
        })
        const bootW = await storeWelcome.bootstrapOwner({
          username: 'crash',
          email: 'crash@echo.local',
          password: 'owner-password-123',
          hwidHash: hwidOwner,
        })
        const invW = await storeWelcome.createInvite({
          sessionToken: bootW.sessionToken,
          hwidHash: hwidOwner,
          label: 'welcome-only',
          maxUses: 2,
        })
        const regWelc = await storeWelcome.startRegister({
          username: 'amigo_mail',
          email: 'amigo_mail@echo.local',
          password: 'amigo-secret-123',
          inviteCode: invW.invite.code,
          hwidHash: hwidUser1,
          rememberMe: true,
        })
        assert.equal(regWelc.ok, true)
        assert.equal(regWelc.authenticated, true)
        assert.equal(regWelc.welcomeEmailSent, true)
        assert.equal(welcomeMailer.mailbox.length, 1)
        assert.equal(welcomeMailer.mailbox[0].purpose, 'welcome')
        assert.ok(welcomeMailer.mailbox[0].subject.includes('Boas-vindas ao EchoStatus'))
        assert.ok(welcomeMailer.mailbox[0].textBody.includes('crashvh.'))
        console.log('[PASS] Welcome-only & unconfigured-mail direct registration flow')
      } finally {
        mockUpstashSrv.close()
      }
    } finally {
      server.close()
    }
  } finally {
    fs.rmSync(tmpDir, { recursive: true, force: true })
  }
}

runTests().catch((err) => {
  console.error(err)
  process.exit(1)
})
