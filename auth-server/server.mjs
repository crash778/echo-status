import fs from 'node:fs'
import path from 'node:path'
import http from 'node:http'
import { fileURLToPath } from 'node:url'
import { createAuthHttpHandler } from './app.mjs'
import { DEFAULT_WELCOME_TEMPLATE, MailerService } from './mailer.mjs'
import { AuthStore } from './store.mjs'
import { createUpstashPersistence } from './upstash.mjs'

const __dirname = path.dirname(fileURLToPath(import.meta.url))

function loadDotEnv(filePath) {
  if (!fs.existsSync(filePath)) return
  const lines = fs.readFileSync(filePath, 'utf8').split(/\r?\n/)
  for (const rawLine of lines) {
    const line = rawLine.trim()
    if (!line || line.startsWith('#')) continue
    const eq = line.indexOf('=')
    if (eq <= 0) continue
    const key = line.slice(0, eq).trim()
    let val = line.slice(eq + 1).trim()
    if ((val.startsWith('"') && val.endsWith('"')) || (val.startsWith("'") && val.endsWith("'"))) {
      val = val.slice(1, -1)
    }
    if (process.env[key] === undefined) {
      process.env[key] = val
    }
  }
}

loadDotEnv(path.join(__dirname, '.env'))

const dataDir = process.env.ECHO_AUTH_DATA_DIR || path.join(__dirname, 'data')
const dbPath = path.join(dataDir, 'auth-db.json')
const mailCfgPath = path.join(dataDir, 'mail-config.json')
const upstash = createUpstashPersistence()

async function loadMailConfig() {
  let saved = {}
  if (upstash) {
    try {
      const remoteCfg = await upstash.loadMailConfig()
      if (remoteCfg && typeof remoteCfg === 'object') {
        saved = remoteCfg
      }
    } catch (err) {
      console.warn(`[EchoAuth] Aviso ao ler mail-config do Upstash: ${err.message}`)
    }
  }
  if (!saved || Object.keys(saved).length === 0) {
    try {
      if (fs.existsSync(mailCfgPath)) {
        saved = JSON.parse(fs.readFileSync(mailCfgPath, 'utf8')) || {}
      }
    } catch {
      saved = {}
    }
  }

  return {
    mode: process.env.ECHO_MAIL_MODE || saved.mode || 'unconfigured',
    fromEmail: process.env.ECHO_MAIL_FROM || saved.fromEmail || process.env.ECHO_SMTP_USER || '',
    smtpHost: process.env.ECHO_SMTP_HOST || saved.smtpHost || 'smtp.gmail.com',
    smtpPort: Number(process.env.ECHO_SMTP_PORT || saved.smtpPort || 465),
    smtpSecure:
      process.env.ECHO_SMTP_SECURE !== undefined
        ? process.env.ECHO_SMTP_SECURE === '1' || process.env.ECHO_SMTP_SECURE === 'true'
        : saved.smtpSecure !== undefined
          ? Boolean(saved.smtpSecure)
          : true,
    smtpStartTls:
      process.env.ECHO_SMTP_STARTTLS !== undefined
        ? process.env.ECHO_SMTP_STARTTLS === '1' || process.env.ECHO_SMTP_STARTTLS === 'true'
        : Boolean(saved.smtpStartTls),
    smtpUser: process.env.ECHO_SMTP_USER || saved.smtpUser || '',
    smtpPass: process.env.ECHO_SMTP_PASS || saved.smtpPass || '',
    resendApiKey: process.env.ECHO_RESEND_API_KEY || saved.resendApiKey || '',
    welcomeOnly:
      process.env.ECHO_EMAIL_WELCOME_ONLY !== undefined
        ? process.env.ECHO_EMAIL_WELCOME_ONLY === '1' || process.env.ECHO_EMAIL_WELCOME_ONLY === 'true'
        : Boolean(saved.welcomeOnly),
    template: {
      ...DEFAULT_WELCOME_TEMPLATE,
      ...(saved.template || {}),
      ...(process.env.ECHO_EMAIL_SUBJECT ? { subject: process.env.ECHO_EMAIL_SUBJECT } : {}),
      ...(process.env.ECHO_EMAIL_TITLE ? { greetingTitle: process.env.ECHO_EMAIL_TITLE } : {}),
      ...(process.env.ECHO_EMAIL_MESSAGE ? { messageText: process.env.ECHO_EMAIL_MESSAGE } : {}),
      ...(process.env.ECHO_EMAIL_WELCOME_TEXT ? { welcomeText: process.env.ECHO_EMAIL_WELCOME_TEXT } : {}),
    },
  }
}

async function persistMailConfig(cfg) {
  if (!fs.existsSync(dataDir)) {
    fs.mkdirSync(dataDir, { recursive: true })
  }
  const tmp = `${mailCfgPath}.${process.pid}.tmp`
  fs.writeFileSync(tmp, JSON.stringify(cfg, null, 2), 'utf8')
  fs.renameSync(tmp, mailCfgPath)
  if (upstash) {
    await upstash.saveMailConfig(cfg)
  }
}

const mailer = new MailerService(await loadMailConfig())
const store = new AuthStore({
  dbPath,
  tokenSecret: process.env.ECHO_TOKEN_SECRET || '',
  mailer,
  storage: upstash,
})
await store.init()

await store.ensureOwnerSeed({
  username: process.env.ECHO_OWNER_USERNAME || '',
  email: process.env.ECHO_OWNER_EMAIL || '',
  password: process.env.ECHO_OWNER_PASSWORD || '',
})

const host = process.env.ECHO_AUTH_HOST || (process.env.PORT ? '0.0.0.0' : '127.0.0.1')
const port = Number(process.env.ECHO_AUTH_PORT || process.env.PORT || 47890)
const updateConfig = {
  githubRepo: process.env.ECHO_UPDATE_GITHUB_REPO || '',
  publicBaseUrl: process.env.ECHO_UPDATE_PUBLIC_URL || '',
  updatesDir: process.env.ECHO_UPDATES_DIR || path.join(__dirname, 'updates'),
}
const handler = createAuthHttpHandler({ store, persistMailConfig, updateConfig })
const server = http.createServer(handler)

server.listen(port, host, () => {
  const mailSummary = mailer.getSafeSummary()
  console.log(`[EchoAuth] Servidor ativo em http://${host}:${port}`)
  console.log(`[EchoAuth] Persistencia: ${upstash ? 'Upstash Redis (online)' : 'arquivo local (' + dbPath + ')'}`)
  console.log(`[EchoAuth] Owner UID 0: ${store.hasOwnerAccount() ? 'configurado' : 'aguardando bootstrap inicial'}`)
  console.log(`[EchoAuth] E-mail: mode=${mailSummary.mode}, configured=${mailSummary.configured}`)
})

for (const sig of ['SIGINT', 'SIGTERM']) {
  process.on(sig, () => {
    server.close(() => process.exit(0))
  })
}
