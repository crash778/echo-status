import net from 'node:net'
import tls from 'node:tls'
import crypto from 'node:crypto'

export const DEFAULT_WELCOME_MESSAGE =
  'Boas-vindas ao EchoStatus! Caso queira saber alguma coisa, pergunte para o dono no Discord: crashvh.'

export const DEFAULT_WELCOME_TEMPLATE = {
  subject: 'EchoStatus — Código de verificação: {{CODE}}',
  greetingTitle: 'Boas-vindas ao EchoStatus!',
  messageText:
    'Boas-vindas ao EchoStatus! Sua conta foi criada com sucesso. Caso queira saber alguma coisa, pergunte para o dono no Discord: crashvh. Digite o código de 6 dígitos abaixo no aplicativo para verificar seu e-mail e liberar seu acesso.',
  welcomeSubject: 'Boas-vindas ao EchoStatus!',
  welcomeText: DEFAULT_WELCOME_MESSAGE,
  hwidMessageText:
    'Detectamos um novo dispositivo, formatação ou alteração de hardware na sua conta. Digite o código de 6 dígitos abaixo para confirmar que é você.',
  footerNote: 'Este código expira em 15 minutos. Se você não solicitou isso, ignore este e-mail.',
}

function sanitizeHeaderValue(value) {
  return String(value || '').replace(/[\r\n]+/g, ' ').trim()
}

function encodeRfc2047Utf8(text) {
  const clean = sanitizeHeaderValue(text)
  const b64 = Buffer.from(clean, 'utf8').toString('base64')
  return `=?UTF-8?B?${b64}?=`
}

function escapeHtml(text) {
  return String(text || '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;')
}

export function renderVerificationEmail({
  username,
  code,
  purpose,
  uid,
  template,
}) {
  const tpl = {
    ...DEFAULT_WELCOME_TEMPLATE,
    ...(template || {}),
  }
  const safeUser = String(username || 'Usuário').trim()
  const safeCode = String(code || '').trim()
  const isHwid = purpose === 'hwid_verify'
  const uidLabel = Number.isInteger(uid) && uid >= 0 ? `#${uid}` : 'pendente'

  const applyVars = (s) =>
    String(s || '')
      .replace(/\{\{CODE\}\}/g, safeCode)
      .replace(/\{\{USERNAME\}\}/g, safeUser)
      .replace(/\{\{UID\}\}/g, uidLabel)

  const subject = applyVars(
    isHwid ? 'EchoStatus — Confirme seu dispositivo: {{CODE}}' : tpl.subject,
  )
  const headline = applyVars(
    isHwid ? 'Confirmação de novo dispositivo / HWID' : tpl.greetingTitle,
  )
  const bodyMsg = applyVars(isHwid ? tpl.hwidMessageText : tpl.messageText)
  const footer = applyVars(tpl.footerNote)

  const textBody = [
    headline,
    '',
    `Olá, ${safeUser}!`,
    bodyMsg,
    '',
    `Código de verificação: ${safeCode}`,
    '',
    footer,
  ].join('\r\n')

  const htmlBody = `<!doctype html>
<html lang="pt-BR">
<body style="margin:0;padding:24px;background:#07080c;font-family:Segoe UI,Arial,sans-serif;color:#f4f4f5;">
  <div style="max-width:500px;margin:0 auto;border:1px solid rgba(16,185,129,0.35);border-radius:18px;background:#0e1017;padding:28px;">
    <div style="font-size:12px;letter-spacing:1.6px;font-weight:700;color:#34d399;text-transform:uppercase;margin-bottom:8px;">
      ECHOSTATUS
    </div>
    <h1 style="margin:0 0 10px 0;font-size:21px;line-height:1.3;color:#ffffff;">${escapeHtml(headline)}</h1>
    <p style="margin:0 0 18px 0;font-size:14px;line-height:1.55;color:#cbd5e1;">
      Olá, <strong style="color:#ffffff;">${escapeHtml(safeUser)}</strong>!<br/>
      ${escapeHtml(bodyMsg)}
    </p>
    <div style="margin:22px 0;padding:18px;border-radius:14px;border:1px dashed rgba(52,211,153,0.5);background:#07090e;text-align:center;">
      <div style="font-size:11px;color:#94a3b8;text-transform:uppercase;letter-spacing:1.2px;margin-bottom:6px;">
        Código de verificação
      </div>
      <div style="font-family:Consolas,monospace;font-size:32px;font-weight:800;letter-spacing:8px;color:#34d399;">
        ${escapeHtml(safeCode)}
      </div>
    </div>
    <p style="margin:0;font-size:12px;line-height:1.5;color:#64748b;">
      ${escapeHtml(footer)}
    </p>
  </div>
</body>
</html>`

  return { subject, textBody, htmlBody }
}

export function renderWelcomeEmail({ username, uid, template }) {
  const tpl = {
    ...DEFAULT_WELCOME_TEMPLATE,
    ...(template || {}),
  }
  const safeUser = String(username || 'Usuário').trim()
  const uidLabel = Number.isInteger(uid) && uid >= 0 ? `#${uid}` : '#0+'
  const applyVars = (s) =>
    String(s || '')
      .replace(/\{\{USERNAME\}\}/g, safeUser)
      .replace(/\{\{UID\}\}/g, uidLabel)

  const subject = applyVars(tpl.welcomeSubject || DEFAULT_WELCOME_TEMPLATE.welcomeSubject)
  const headline = applyVars(tpl.greetingTitle || DEFAULT_WELCOME_TEMPLATE.greetingTitle)
  const welcomeBody = applyVars(tpl.welcomeText || DEFAULT_WELCOME_MESSAGE)

  const textBody = [
    headline,
    '',
    `Olá, ${safeUser} (${uidLabel})!`,
    welcomeBody,
  ].join('\r\n')

  const htmlBody = `<!doctype html>
<html lang="pt-BR">
<body style="margin:0;padding:24px;background:#07080c;font-family:Segoe UI,Arial,sans-serif;color:#f4f4f5;">
  <div style="max-width:500px;margin:0 auto;border:1px solid rgba(16,185,129,0.35);border-radius:18px;background:#0e1017;padding:28px;">
    <div style="font-size:12px;letter-spacing:1.6px;font-weight:700;color:#34d399;text-transform:uppercase;margin-bottom:8px;">
      ECHOSTATUS
    </div>
    <h1 style="margin:0 0 10px 0;font-size:21px;line-height:1.3;color:#ffffff;">${escapeHtml(headline)}</h1>
    <p style="margin:0;font-size:14px;line-height:1.6;color:#cbd5e1;">
      Olá, <strong style="color:#ffffff;">${escapeHtml(safeUser)}</strong> (${escapeHtml(uidLabel)})!<br/><br/>
      ${escapeHtml(welcomeBody)}
    </p>
  </div>
</body>
</html>`

  return { subject, textBody, htmlBody }
}

function buildMimeMessage({ from, to, subject, textBody, htmlBody }) {
  const boundary = `----=_EchoMail_${crypto.randomBytes(12).toString('hex')}`
  const safeFrom = sanitizeHeaderValue(from)
  const safeTo = sanitizeHeaderValue(to)
  const lines = [
    `From: ${safeFrom}`,
    `To: ${safeTo}`,
    `Subject: ${encodeRfc2047Utf8(subject)}`,
    'MIME-Version: 1.0',
    `Content-Type: multipart/alternative; boundary="${boundary}"`,
    '',
    `--${boundary}`,
    'Content-Type: text/plain; charset=UTF-8',
    'Content-Transfer-Encoding: base64',
    '',
    Buffer.from(textBody, 'utf8').toString('base64').replace(/(.{76})/g, '$1\r\n').trimEnd(),
    '',
    `--${boundary}`,
    'Content-Type: text/html; charset=UTF-8',
    'Content-Transfer-Encoding: base64',
    '',
    Buffer.from(htmlBody, 'utf8').toString('base64').replace(/(.{76})/g, '$1\r\n').trimEnd(),
    '',
    `--${boundary}--`,
    '',
  ]
  return lines.join('\r\n')
}

function dotStuffSmtp(rawMime) {
  return rawMime
    .split('\r\n')
    .map((line) => (line.startsWith('.') ? `.${line}` : line))
    .join('\r\n')
}

function createSmtpReader(socket) {
  let buffer = ''
  const waiters = []

  const processBuffer = () => {
    while (waiters.length > 0) {
      const lines = buffer.split('\r\n')
      let foundEnd = -1
      const parsedLines = []
      for (let i = 0; i < lines.length - 1; i++) {
        const line = lines[i]
        parsedLines.push(line)
        if (/^\d{3}(?: |$)/.test(line)) {
          foundEnd = i
          break
        }
      }
      if (foundEnd === -1) break
      const consumed = parsedLines.join('\r\n') + '\r\n'
      buffer = buffer.slice(consumed.length)
      const code = parseInt(parsedLines[parsedLines.length - 1].slice(0, 3), 10)
      const waiter = waiters.shift()
      waiter.resolve({ code, text: parsedLines.join('\n') })
    }
  }

  const onData = (chunk) => {
    buffer += chunk.toString('utf8')
    processBuffer()
  }

  const onError = (err) => {
    while (waiters.length > 0) {
      waiters.shift().reject(err)
    }
  }

  const onClose = () => {
    onError(new Error('Conexão SMTP encerrada inesperadamente.'))
  }

  socket.on('data', onData)
  socket.on('error', onError)
  socket.on('close', onClose)

  return {
    readResponse(timeoutMs = 15000) {
      return new Promise((resolve, reject) => {
        const timer = setTimeout(() => {
          const idx = waiters.findIndex((w) => w.resolve === wrappedResolve)
          if (idx >= 0) waiters.splice(idx, 1)
          reject(new Error('Timeout aguardando resposta do servidor SMTP.'))
        }, timeoutMs)

        const wrappedResolve = (val) => {
          clearTimeout(timer)
          resolve(val)
        }
        const wrappedReject = (err) => {
          clearTimeout(timer)
          reject(err)
        }
        waiters.push({ resolve: wrappedResolve, reject: wrappedReject })
        processBuffer()
      })
    },
    detach() {
      socket.off('data', onData)
      socket.off('error', onError)
      socket.off('close', onClose)
    },
  }
}

async function smtpCommand(socket, reader, cmd, expectedCodes) {
  if (cmd !== null) {
    socket.write(cmd + '\r\n')
  }
  const resp = await reader.readResponse()
  if (!expectedCodes.includes(resp.code)) {
    throw new Error(`SMTP erro (${resp.code}): ${resp.text}`)
  }
  return resp
}

export async function sendViaSmtp(config, { to, subject, textBody, htmlBody }) {
  const host = String(config.smtpHost || '').trim()
  const port = Number(config.smtpPort || 465)
  const secure =
    config.smtpSecure !== undefined ? Boolean(config.smtpSecure) : port === 465
  const startTls =
    config.smtpStartTls !== undefined ? Boolean(config.smtpStartTls) : !secure && port === 587
  const user = String(config.smtpUser || '').trim()
  const pass = String(config.smtpPass || '')
  const from = sanitizeHeaderValue(config.fromEmail || user)
  const toClean = sanitizeHeaderValue(to)
  const envelopeFromMatch = from.match(/<([^>]+)>/)
  const envelopeFrom = envelopeFromMatch ? envelopeFromMatch[1].trim() : from

  if (!host || !from || !toClean) {
    throw new Error('Configuração SMTP incompleta (host/remetente/destinatário).')
  }

  let socket = secure
    ? tls.connect({ host, port, servername: host, rejectUnauthorized: config.smtpRejectUnauthorized !== false })
    : net.createConnection({ host, port })

  await new Promise((resolve, reject) => {
    const eventName = secure ? 'secureConnect' : 'connect'
    const onOk = () => {
      socket.off('error', onErr)
      resolve()
    }
    const onErr = (err) => {
      socket.off(eventName, onOk)
      reject(err)
    }
    socket.once(eventName, onOk)
    socket.once('error', onErr)
  })

  let reader = createSmtpReader(socket)
  try {
    await smtpCommand(socket, reader, null, [220])
    let ehlo = await smtpCommand(socket, reader, 'EHLO echostatus.local', [250])

    if (!secure && startTls && /STARTTLS/i.test(ehlo.text)) {
      await smtpCommand(socket, reader, 'STARTTLS', [220])
      reader.detach()
      socket = tls.connect({
        socket,
        servername: host,
        rejectUnauthorized: config.smtpRejectUnauthorized !== false,
      })
      await new Promise((resolve, reject) => {
        socket.once('secureConnect', resolve)
        socket.once('error', reject)
      })
      reader = createSmtpReader(socket)
      ehlo = await smtpCommand(socket, reader, 'EHLO echostatus.local', [250])
    }

    if (user || pass) {
      if (/AUTH[^\n]*LOGIN/i.test(ehlo.text)) {
        await smtpCommand(socket, reader, 'AUTH LOGIN', [334])
        await smtpCommand(socket, reader, Buffer.from(user, 'utf8').toString('base64'), [334])
        await smtpCommand(socket, reader, Buffer.from(pass, 'utf8').toString('base64'), [235])
      } else {
        const plainToken = Buffer.from(`\u0000${user}\u0000${pass}`, 'utf8').toString('base64')
        await smtpCommand(socket, reader, `AUTH PLAIN ${plainToken}`, [235])
      }
    }

    await smtpCommand(socket, reader, `MAIL FROM:<${envelopeFrom}>`, [250])
    await smtpCommand(socket, reader, `RCPT TO:<${toClean}>`, [250, 251])
    await smtpCommand(socket, reader, 'DATA', [354])

    const mime = dotStuffSmtp(buildMimeMessage({ from, to: toClean, subject, textBody, htmlBody }))
    await smtpCommand(socket, reader, `${mime}\r\n.`, [250])
    try {
      await smtpCommand(socket, reader, 'QUIT', [221, 250])
    } catch {
      // ignore quit errors after delivery
    }
  } finally {
    reader.detach()
    socket.destroy()
  }
}

export async function sendViaResend(config, { to, subject, textBody, htmlBody }) {
  const apiKey = String(config.resendApiKey || '').trim()
  const from = sanitizeHeaderValue(config.fromEmail || '')
  const toClean = sanitizeHeaderValue(to)
  if (!apiKey || !from) {
    throw new Error('Configuração Resend incompleta (resendApiKey / fromEmail).')
  }

  const res = await fetch(config.resendEndpoint || 'https://api.resend.com/emails', {
    method: 'POST',
    headers: {
      Authorization: `Bearer ${apiKey}`,
      'Content-Type': 'application/json',
    },
    body: JSON.stringify({
      from,
      to: [toClean],
      subject: sanitizeHeaderValue(subject),
      text: textBody,
      html: htmlBody,
    }),
  })
  if (!res.ok) {
    const body = await res.text()
    throw new Error(`Resend HTTP ${res.status}: ${body.slice(0, 240)}`)
  }
  return await res.json().catch(() => ({}))
}

export class MailerService {
  constructor(initialConfig = {}) {
    this.config = {
      mode: initialConfig.mode || 'unconfigured',
      fromEmail: initialConfig.fromEmail || '',
      smtpHost: initialConfig.smtpHost || 'smtp.gmail.com',
      smtpPort: Number(initialConfig.smtpPort || 465),
      smtpSecure: initialConfig.smtpSecure !== undefined ? Boolean(initialConfig.smtpSecure) : true,
      smtpStartTls: Boolean(initialConfig.smtpStartTls),
      smtpUser: initialConfig.smtpUser || '',
      smtpPass: initialConfig.smtpPass || '',
      smtpRejectUnauthorized: initialConfig.smtpRejectUnauthorized !== false,
      resendApiKey: initialConfig.resendApiKey || '',
      resendEndpoint: initialConfig.resendEndpoint || 'https://api.resend.com/emails',
      welcomeOnly:
        initialConfig.welcomeOnly !== undefined
          ? Boolean(initialConfig.welcomeOnly)
          : !initialConfig.mode || initialConfig.mode === 'unconfigured',
      template: { ...DEFAULT_WELCOME_TEMPLATE, ...(initialConfig.template || {}) },
    }
    this.mailbox = []
  }

  updateConfig(patch = {}) {
    const next = { ...this.config }
    if (typeof patch.mode === 'string') next.mode = patch.mode.trim().toLowerCase()
    if (typeof patch.fromEmail === 'string') next.fromEmail = patch.fromEmail.trim()
    if (typeof patch.smtpHost === 'string') next.smtpHost = patch.smtpHost.trim()
    if (patch.smtpPort !== undefined && Number.isFinite(Number(patch.smtpPort))) {
      next.smtpPort = Number(patch.smtpPort)
    }
    if (typeof patch.smtpSecure === 'boolean') next.smtpSecure = patch.smtpSecure
    if (typeof patch.smtpStartTls === 'boolean') next.smtpStartTls = patch.smtpStartTls
    if (typeof patch.smtpUser === 'string') next.smtpUser = patch.smtpUser.trim()
    if (typeof patch.smtpPass === 'string' && patch.smtpPass.length > 0) {
      next.smtpPass = patch.smtpPass
    }
    if (typeof patch.resendApiKey === 'string' && patch.resendApiKey.length > 0) {
      next.resendApiKey = patch.resendApiKey.trim()
    }
    if (typeof patch.welcomeOnly === 'boolean') {
      next.welcomeOnly = patch.welcomeOnly
    }
    if (patch.template && typeof patch.template === 'object') {
      next.template = {
        ...next.template,
        ...(typeof patch.template.subject === 'string' && patch.template.subject.trim()
          ? { subject: patch.template.subject.trim() }
          : {}),
        ...(typeof patch.template.greetingTitle === 'string' && patch.template.greetingTitle.trim()
          ? { greetingTitle: patch.template.greetingTitle.trim() }
          : {}),
        ...(typeof patch.template.messageText === 'string' && patch.template.messageText.trim()
          ? { messageText: patch.template.messageText.trim() }
          : {}),
        ...(typeof patch.template.welcomeSubject === 'string' && patch.template.welcomeSubject.trim()
          ? { welcomeSubject: patch.template.welcomeSubject.trim() }
          : {}),
        ...(typeof patch.template.welcomeText === 'string' && patch.template.welcomeText.trim()
          ? { welcomeText: patch.template.welcomeText.trim() }
          : {}),
        ...(typeof patch.template.hwidMessageText === 'string' && patch.template.hwidMessageText.trim()
          ? { hwidMessageText: patch.template.hwidMessageText.trim() }
          : {}),
        ...(typeof patch.template.footerNote === 'string' && patch.template.footerNote.trim()
          ? { footerNote: patch.template.footerNote.trim() }
          : {}),
      }
    }
    this.config = next
  }

  getSafeSummary() {
    const mode = this.config.mode
    const configured =
      (mode === 'smtp' && Boolean(this.config.smtpHost && this.config.smtpUser && this.config.smtpPass)) ||
      (mode === 'resend' && Boolean(this.config.resendApiKey && this.config.fromEmail)) ||
      mode === 'mailbox'
    return {
      mode,
      configured,
      welcomeOnly: Boolean(this.config.welcomeOnly),
      fromEmail: this.config.fromEmail || this.config.smtpUser || '',
      smtpHost: this.config.smtpHost,
      smtpPort: this.config.smtpPort,
      smtpUser: this.config.smtpUser,
      hasSmtpPass: Boolean(this.config.smtpPass),
      hasResendKey: Boolean(this.config.resendApiKey),
      template: { ...this.config.template },
    }
  }

  async _deliverRenderedEmail(rendered, { to, username, code = '', purpose }) {
    if (this.config.mode === 'mailbox') {
      const entry = {
        to: sanitizeHeaderValue(to),
        username,
        code,
        purpose,
        subject: rendered.subject,
        textBody: rendered.textBody,
        htmlBody: rendered.htmlBody,
        sentAtMs: Date.now(),
      }
      this.mailbox.push(entry)
      if (this.mailbox.length > 100) this.mailbox.shift()
      return { delivered: true, mode: 'mailbox', ...(code ? { previewCode: code } : {}) }
    }

    if (this.config.mode === 'smtp') {
      await sendViaSmtp(this.config, { to, ...rendered })
      return { delivered: true, mode: 'smtp' }
    }

    if (this.config.mode === 'resend') {
      await sendViaResend(this.config, { to, ...rendered })
      return { delivered: true, mode: 'resend' }
    }

    return null
  }

  async sendVerificationEmail({ to, username, code, purpose, uid }) {
    const rendered = renderVerificationEmail({
      username,
      code,
      purpose,
      uid,
      template: this.config.template,
    })
    const res = await this._deliverRenderedEmail(rendered, { to, username, code, purpose })
    if (res) return res

    throw new Error(
      'Serviço de e-mail do servidor não configurado. Configure SMTP (Gmail/Senha de App) ou Resend API Key no servidor.',
    )
  }

  async sendWelcomeEmail({ to, username, uid }) {
    const rendered = renderWelcomeEmail({
      username,
      uid,
      template: this.config.template,
    })
    const res = await this._deliverRenderedEmail(rendered, {
      to,
      username,
      code: '',
      purpose: 'welcome',
    })
    if (res) return res
    return { delivered: false, mode: 'unconfigured' }
  }
}
