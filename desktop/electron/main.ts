import {
  app,
  BrowserWindow,
  Menu,
  Tray,
  clipboard,
  dialog,
  globalShortcut,
  ipcMain,
  nativeImage,
  safeStorage,
  screen,
  session,
  shell,
} from 'electron'
import { ChildProcess, spawn } from 'child_process'
import * as crypto from 'crypto'
import * as fs from 'fs'
import * as http from 'http'
import * as path from 'path'
import { UpdateManager } from './updateCore'
import { SyncError, SyncStore } from './syncCore'
import {
  fetchDiscordAppInfo,
  fetchTrackArtwork,
  resolveRpcImageUrl,
  resolveRpcImageUrlDetailed,
  RpcConfig,
  RpcManager,
  RpcPlaybackContext,
} from './rpcCore'
import {
  DEFAULT_MUSIC_OVERLAY_CONFIG,
  sanitizeMusicOverlayConfig,
  type MusicOverlayConfig,
} from './musicOverlayCore'

interface BridgeConnection {
  port: number
  token: string
}

let mainWindow: BrowserWindow | null = null
let musicCardWindow: BrowserWindow | null = null
let musicLyricsWindow: BrowserWindow | null = null
let musicOverlayOpen = false
let musicOverlayCfg: MusicOverlayConfig = { ...DEFAULT_MUSIC_OVERLAY_CONFIG }
let musicAutoOpenedByGame = false
let musicManualClosedGameSession = false
let lastMusicGameDetected = false
let lastMusicState: Record<string, unknown> = {}
const artworkCache = new Map<string, string>()
let artworkPendingKey = ''
let suppressCardMoveSave = false
let tray: Tray | null = null
let bridgeProc: ChildProcess | null = null
let bridgeConn: BridgeConnection | null = null
let bridgeReadyPromise: Promise<BridgeConnection | null> | null = null
let isQuitting = false
let currentLang: 'pt' | 'en' = 'pt'
let rebuildTrayMenu: (() => void) | null = null
let updateMgr: UpdateManager | null = null
let syncStore: SyncStore | null = null
let rpcMgr: RpcManager | null = null

function sha256Text(text: string): string {
  return crypto.createHash('sha256').update(String(text ?? ''), 'utf8').digest('hex')
}

function syncErrResult(err: unknown): { ok: false; error: string; code: string } {
  const code = err instanceof SyncError ? err.code : 'io'
  const error = err instanceof Error ? err.message : String(err)
  return { ok: false, error, code }
}

function isSafeExternalHttpsUrl(rawUrl: string): boolean {
  const clean = String(rawUrl || '').trim()
  if (!clean || /[\r\n\0]/.test(clean)) return false
  try {
    const parsed = new URL(clean)
    return parsed.protocol === 'https:' && !parsed.username && !parsed.password
  } catch {
    return false
  }
}

function isAllowedAppNavigationUrl(targetUrl: string): boolean {
  const raw = String(targetUrl || '').trim()
  if (!raw) return false
  const devUrl = process.env.VITE_DEV_SERVER_URL
  if (devUrl) {
    try {
      const devOrigin = new URL(devUrl).origin
      return new URL(raw).origin === devOrigin
    } catch {
      return false
    }
  }
  return raw.startsWith('file://') && raw.toLowerCase().includes('dist-frontend/index.html')
}

function applyWindowSecurityGuards(win: BrowserWindow): void {
  win.webContents.setWindowOpenHandler(({ url }) => {
    if (isSafeExternalHttpsUrl(url)) {
      void shell.openExternal(url)
    }
    return { action: 'deny' }
  })
  win.webContents.on('will-navigate', (event, targetUrl) => {
    if (!isAllowedAppNavigationUrl(targetUrl)) {
      event.preventDefault()
      if (isSafeExternalHttpsUrl(targetUrl)) {
        void shell.openExternal(targetUrl)
      }
    }
  })
}

interface HotkeysConfig {
  toggleMicMute: string
  panicKey: string
}

const DEFAULT_HOTKEYS: HotkeysConfig = {
  toggleMicMute: 'Alt+Shift+M',
  panicKey: 'Alt+Shift+P',
}

let currentHotkeys: HotkeysConfig = { ...DEFAULT_HOTKEYS }

function getHotkeysPath(): string {
  return path.join(app.getPath('userData'), 'hotkeys.json')
}

function getMusicOverlayPrefsPath(): string {
  return path.join(app.getPath('userData'), 'music_overlay_config.json')
}

function saveMusicOverlayConfig(): void {
  try {
    fs.writeFileSync(
      getMusicOverlayPrefsPath(),
      JSON.stringify({ ...musicOverlayCfg, prefsVersion: 2 }, null, 2),
      'utf8',
    )
  } catch {
    // ignore
  }
}

function loadUserPrefs(): void {
  try {
    const rawH = fs.readFileSync(getHotkeysPath(), 'utf8')
    const parsedH = JSON.parse(rawH) as Partial<HotkeysConfig>
    currentHotkeys = { ...DEFAULT_HOTKEYS, ...parsedH }
  } catch {
    currentHotkeys = { ...DEFAULT_HOTKEYS }
  }
  try {
    const rawM = fs.readFileSync(getMusicOverlayPrefsPath(), 'utf8')
    const parsedM = JSON.parse(rawM) as Partial<MusicOverlayConfig> & { prefsVersion?: number }
    const migratedPatch =
      (parsedM.prefsVersion ?? 1) < 2
        ? { ...parsedM, clickThrough: false, autoOpenOnGame: false }
        : parsedM
    musicOverlayCfg = sanitizeMusicOverlayConfig(migratedPatch)
    if ((parsedM.prefsVersion ?? 1) < 2) {
      saveMusicOverlayConfig()
    }
  } catch {
    musicOverlayCfg = { ...DEFAULT_MUSIC_OVERLAY_CONFIG }
  }
}

function getMusicCardBounds(): { x: number; y: number; width: number; height: number } {
  const bounds = screen.getPrimaryDisplay().bounds
  const sc = musicOverlayCfg.hudScale / 100
  const width = Math.round(356 * sc)
  const height = Math.round(112 * sc)
  const x = Math.max(bounds.x, Math.min(bounds.x + bounds.width - width, bounds.x + musicOverlayCfg.hudX))
  const y = Math.max(bounds.y, Math.min(bounds.y + bounds.height - height, bounds.y + musicOverlayCfg.hudY))
  return { x, y, width, height }
}

function notifyMusicOverlayStatus(): void {
  const payload = {
    open: musicOverlayOpen,
    config: musicOverlayCfg,
  }
  mainWindow?.webContents.send('musicOverlay:status', payload)
  if (musicCardWindow && !musicCardWindow.isDestroyed()) {
    musicCardWindow.webContents.send('musicOverlay:status', payload)
  }
  if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
    musicLyricsWindow.webContents.send('musicOverlay:status', payload)
  }
}

async function ensureMusicCardWindow(): Promise<void> {
  const b = getMusicCardBounds()
  if (musicCardWindow && !musicCardWindow.isDestroyed()) {
    suppressCardMoveSave = true
    musicCardWindow.setBounds(b)
    suppressCardMoveSave = false
    musicCardWindow.setIgnoreMouseEvents(musicOverlayCfg.clickThrough)
    musicCardWindow.setFocusable(!musicOverlayCfg.clickThrough)
    musicCardWindow.showInactive()
    return
  }

  musicCardWindow = new BrowserWindow({
    x: b.x,
    y: b.y,
    width: b.width,
    height: b.height,
    show: false,
    frame: false,
    transparent: true,
    backgroundColor: '#00000000',
    alwaysOnTop: true,
    skipTaskbar: true,
    resizable: false,
    movable: true,
    hasShadow: false,
    focusable: !musicOverlayCfg.clickThrough,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      webSecurity: true,
      spellcheck: false,
      backgroundThrottling: false,
    },
  })
  applyWindowSecurityGuards(musicCardWindow)
  musicCardWindow.setAlwaysOnTop(true, 'screen-saver')
  musicCardWindow.setVisibleOnAllWorkspaces(true, { visibleOnFullScreen: true })
  musicCardWindow.setIgnoreMouseEvents(musicOverlayCfg.clickThrough)

  musicCardWindow.on('moved', () => {
    if (suppressCardMoveSave || !musicCardWindow || musicCardWindow.isDestroyed()) return
    const cur = musicCardWindow.getBounds()
    const db = screen.getPrimaryDisplay().bounds
    musicOverlayCfg = sanitizeMusicOverlayConfig(
      { hudX: Math.max(0, cur.x - db.x), hudY: Math.max(0, cur.y - db.y) },
      musicOverlayCfg,
    )
    saveMusicOverlayConfig()
    notifyMusicOverlayStatus()
  })

  musicCardWindow.on('closed', () => {
    musicCardWindow = null
  })

  const devUrl = process.env.VITE_DEV_SERVER_URL
  if (devUrl) {
    await musicCardWindow.loadURL(`${devUrl}#/music-card`)
  } else {
    const indexPath = resolveAssetPath('dist-frontend/index.html')
    await musicCardWindow.loadFile(indexPath, { hash: '/music-card' })
  }
  if (musicCardWindow && !musicCardWindow.isDestroyed()) {
    musicCardWindow.webContents.send('musicOverlay:status', { open: musicOverlayOpen, config: musicOverlayCfg })
    musicCardWindow.webContents.send('musicOverlay:state', lastMusicState)
    musicCardWindow.showInactive()
  }
}

async function ensureMusicLyricsWindow(): Promise<void> {
  const db = screen.getPrimaryDisplay().bounds
  const w = Math.min(db.width - 32, Math.max(680, Math.round(db.width * 0.56)))
  const x = db.x + Math.round((db.width - w) / 2)
  const h = Math.max(240, Math.round(db.height * 0.44))
  const lyricsPlaying = Boolean(lastMusicState.isPlaying && lastMusicState.trackName)

  if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
    musicLyricsWindow.setBounds({ x, y: db.y, width: w, height: h })
    musicLyricsWindow.setIgnoreMouseEvents(true)
    if (lyricsPlaying) {
      musicLyricsWindow.showInactive()
    } else {
      musicLyricsWindow.hide()
    }
    return
  }

  if (!lyricsPlaying) return

  musicLyricsWindow = new BrowserWindow({
    x,
    y: db.y,
    width: w,
    height: h,
    show: false,
    frame: false,
    transparent: true,
    backgroundColor: '#00000000',
    alwaysOnTop: true,
    skipTaskbar: true,
    resizable: false,
    hasShadow: false,
    focusable: false,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      webSecurity: true,
      spellcheck: false,
      backgroundThrottling: false,
    },
  })
  applyWindowSecurityGuards(musicLyricsWindow)
  musicLyricsWindow.setAlwaysOnTop(true, 'screen-saver')
  musicLyricsWindow.setVisibleOnAllWorkspaces(true, { visibleOnFullScreen: true })
  musicLyricsWindow.setIgnoreMouseEvents(true)

  musicLyricsWindow.on('closed', () => {
    musicLyricsWindow = null
  })

  const devUrl = process.env.VITE_DEV_SERVER_URL
  if (devUrl) {
    await musicLyricsWindow.loadURL(`${devUrl}#/music-lyrics`)
  } else {
    const indexPath = resolveAssetPath('dist-frontend/index.html')
    await musicLyricsWindow.loadFile(indexPath, { hash: '/music-lyrics' })
  }
  if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
    musicLyricsWindow.webContents.send('musicOverlay:status', { open: musicOverlayOpen, config: musicOverlayCfg })
    musicLyricsWindow.webContents.send('musicOverlay:state', lastMusicState)
    if (Boolean(lastMusicState.isPlaying && lastMusicState.trackName)) {
      musicLyricsWindow.showInactive()
    }
  }
}

function closeMusicOverlayWindows(): void {
  if (musicCardWindow && !musicCardWindow.isDestroyed()) {
    try {
      musicCardWindow.close()
    } catch {
      // ignore
    }
    musicCardWindow = null
  }
  if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
    try {
      musicLyricsWindow.close()
    } catch {
      // ignore
    }
    musicLyricsWindow = null
  }
}

async function setMusicOverlayOpen(nextOpen: boolean, source: 'manual' | 'game'): Promise<boolean> {
  musicOverlayOpen = Boolean(nextOpen)
  if (source === 'manual') {
    musicAutoOpenedByGame = false
    if (!musicOverlayOpen && lastMusicGameDetected) {
      musicManualClosedGameSession = true
    } else if (musicOverlayOpen) {
      musicManualClosedGameSession = false
    }
  } else {
    musicAutoOpenedByGame = musicOverlayOpen
  }

  if (!musicOverlayOpen) {
    closeMusicOverlayWindows()
    notifyMusicOverlayStatus()
    return false
  }

  if (musicOverlayCfg.showHudCard) {
    await ensureMusicCardWindow()
  } else if (musicCardWindow && !musicCardWindow.isDestroyed()) {
    musicCardWindow.close()
    musicCardWindow = null
  }

  if (musicOverlayCfg.showFloatingLyrics) {
    await ensureMusicLyricsWindow()
  } else if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
    musicLyricsWindow.close()
    musicLyricsWindow = null
  }

  notifyMusicOverlayStatus()
  return true
}

function pushMusicOverlayStateToWindows(payload: Record<string, unknown>): void {
  if (musicCardWindow && !musicCardWindow.isDestroyed()) {
    musicCardWindow.webContents.send('musicOverlay:state', payload)
  }
  if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
    musicLyricsWindow.webContents.send('musicOverlay:state', payload)
  }
}

async function resolveArtworkForMusicState(trackId: string, trackName: string, artistName: string): Promise<void> {
  if (!trackName || !trackId || artworkCache.has(trackId) || artworkPendingKey === trackId) return
  artworkPendingKey = trackId
  try {
    const url = await fetchTrackArtwork(trackName, artistName)
    artworkCache.set(trackId, url || '')
    if (String(lastMusicState.trackId || '') === trackId) {
      lastMusicState = { ...lastMusicState, artworkUrl: url || '' }
      pushMusicOverlayStateToWindows(lastMusicState)
    }
  } catch {
    artworkCache.set(trackId, '')
  } finally {
    if (artworkPendingKey === trackId) artworkPendingKey = ''
  }
}

function registerGlobalHotkeys(): void {
  try {
    globalShortcut.unregisterAll()
  } catch {
    // ignore
  }
  const entries: Array<[string, () => void]> = [
    [
      currentHotkeys.toggleMicMute,
      () => {
        mainWindow?.webContents.send('hotkeys:toggle-voice-mute')
      },
    ],
    [
      currentHotkeys.panicKey,
      () => {
        mainWindow?.webContents.send('hotkeys:panic-lock')
      },
    ],
    [
      'Alt+Shift+K',
      () => {
        void setMusicOverlayOpen(!musicOverlayOpen, 'manual')
      },
    ],
    [
      'Alt+Shift+U',
      () => {
        musicOverlayCfg = sanitizeMusicOverlayConfig({ clickThrough: !musicOverlayCfg.clickThrough }, musicOverlayCfg)
        saveMusicOverlayConfig()
        if (musicCardWindow && !musicCardWindow.isDestroyed()) {
          suppressCardMoveSave = true
          musicCardWindow.setBounds(getMusicCardBounds())
          suppressCardMoveSave = false
          musicCardWindow.setIgnoreMouseEvents(musicOverlayCfg.clickThrough)
          musicCardWindow.setFocusable(!musicOverlayCfg.clickThrough)
        }
        notifyMusicOverlayStatus()
      },
    ],
  ]
  for (const [accel, handler] of entries) {
    if (!accel || !accel.trim()) continue
    try {
      globalShortcut.register(accel.trim(), handler)
    } catch {
      // ignore occupied OS hotkey gracefully
    }
  }
}

const bridgeHttpAgent = new http.Agent({ keepAlive: true, maxSockets: 4 })

app.commandLine.appendSwitch(
  'disable-features',
  'SpellCheck,MediaRouter,HardwareMediaKeyHandling,Translate,OptimizationHints',
)

const IS_DEV_BUILD =
  process.env.ECHO_DEV_BUILD === '1' ||
  fs.existsSync(path.join(process.resourcesPath || '', '.echo_dev_build')) ||
  path.basename(path.dirname(process.execPath)).toLowerCase() === 'echostatusdevdesktop'

if (IS_DEV_BUILD) {
  app.setName('EchoStatus-Dev')
  app.setPath('userData', path.join(app.getPath('appData'), 'EchoStatus-Dev'))
}

const gotLock = app.requestSingleInstanceLock()
if (!gotLock) {
  app.quit()
}

app.on('second-instance', () => {
  if (mainWindow) {
    if (mainWindow.isMinimized()) mainWindow.restore()
    mainWindow.show()
    mainWindow.focus()
  }
})

function resolveAssetPath(relativeFromRoot: string): string {
  const candidates = [
    path.join(__dirname, '../../', relativeFromRoot),
    path.join(process.resourcesPath || '', relativeFromRoot),
    path.join(process.cwd(), relativeFromRoot),
  ]
  for (const candidate of candidates) {
    if (fs.existsSync(candidate)) return candidate
  }
  return candidates[0]
}

function resolveBackendExePath(): string {
  const portableDir = process.env.PORTABLE_EXECUTABLE_DIR || ''
  const candidates = [
    path.join(process.resourcesPath || '', 'EchoStatusCMD.exe'),
    portableDir ? path.join(portableDir, 'EchoStatusCMD.exe') : '',
    path.resolve(__dirname, '../../../dist/EchoStatusCMD.exe'),
    path.resolve(process.cwd(), '../dist/EchoStatusCMD.exe'),
  ].filter(Boolean)
  for (const candidate of candidates) {
    if (fs.existsSync(candidate)) return candidate
  }
  throw new Error('Executavel EchoStatusCMD.exe nao encontrado para iniciar a bridge local.')
}

function resolveIconImage(): Electron.NativeImage {
  const pngPath = resolveAssetPath('public/icon.png')
  if (fs.existsSync(pngPath)) {
    const img = nativeImage.createFromPath(pngPath)
    if (!img.isEmpty()) return img
  }
  const icoPath = resolveAssetPath('public/icon.ico')
  if (fs.existsSync(icoPath)) {
    return nativeImage.createFromPath(icoPath)
  }
  return nativeImage.createEmpty()
}

function startBackendBridge(): Promise<BridgeConnection> {
  return new Promise((resolve, reject) => {
    let exePath: string
    try {
      exePath = resolveBackendExePath()
    } catch (err) {
      reject(err)
      return
    }

    const execLow = process.execPath.toLowerCase()
    const inTemp = execLow.includes('\\temp\\') || execLow.includes('/temp/')
    const bridgeArgs = ['--gui-bridge', '--parent-pid', String(process.pid)]
    if (app.isPackaged && !inTemp) {
      bridgeArgs.push('--desktop-exe', process.execPath)
    }

    const child = spawn(exePath, bridgeArgs, {
      cwd: path.dirname(exePath),
      windowsHide: true,
      stdio: ['ignore', 'pipe', 'pipe'],
    })
    bridgeProc = child

    let settled = false
    let lineBuffer = ''
    const timer = setTimeout(() => {
      if (!settled) {
        settled = true
        reject(new Error('Tempo esgotado aguardando handshake do backend EchoStatus.'))
      }
    }, 12000)

    child.stdout?.on('data', (chunk: Buffer) => {
      lineBuffer += chunk.toString('utf8')
      const lines = lineBuffer.split(/\r?\n/)
      lineBuffer = lines.pop() ?? ''
      for (const line of lines) {
        const match = /^ECHOBRIDGE\s+(\d+)\s+(\S+)\s*$/.exec(line.trim())
        if (match && !settled) {
          settled = true
          clearTimeout(timer)
          bridgeConn = { port: Number(match[1]), token: match[2] }
          resolve(bridgeConn)
          return
        }
      }
    })

    child.on('error', (err) => {
      if (!settled) {
        settled = true
        clearTimeout(timer)
        reject(err)
      }
    })

    child.on('exit', () => {
      bridgeProc = null
      bridgeConn = null
      if (!settled) {
        settled = true
        clearTimeout(timer)
        reject(new Error('Backend EchoStatus encerrou antes de responder.'))
      }
    })
  })
}

async function callBridgeHttp(
  method: string,
  reqPath: string,
  body?: unknown,
  timeoutMs?: number,
): Promise<{ status: number; ok: boolean; data: unknown }> {
  const effectiveTimeoutMs = timeoutMs ?? (reqPath.startsWith('/api/auth/') ? 55000 : 15000)
  if (!bridgeConn && bridgeReadyPromise) {
    await bridgeReadyPromise
  }
  if (!bridgeConn) {
    return {
      status: 503,
      ok: false,
      data: { ok: false, error: 'Bridge local ainda nao conectada.' },
    }
  }

  const conn = bridgeConn
  const payload = body !== undefined ? Buffer.from(JSON.stringify(body), 'utf8') : undefined

  return new Promise((resolve) => {
    const req = http.request(
      {
        hostname: '127.0.0.1',
        port: conn.port,
        path: reqPath,
        method: method.toUpperCase(),
        agent: bridgeHttpAgent,
        timeout: effectiveTimeoutMs,
        headers: {
          Authorization: `Bearer ${conn.token}`,
          ...(payload
            ? {
                'Content-Type': 'application/json; charset=utf-8',
                'Content-Length': String(payload.length),
              }
            : {}),
        },
      },
      (res) => {
        const chunks: Buffer[] = []
        res.on('data', (c: Buffer) => chunks.push(c))
        res.on('end', () => {
          const text = Buffer.concat(chunks).toString('utf8')
          let parsed: unknown = null
          try {
            parsed = text ? JSON.parse(text) : {}
          } catch {
            parsed = { ok: false, raw: text }
          }
          const code = res.statusCode ?? 500
          resolve({ status: code, ok: code >= 200 && code < 300, data: parsed })
        })
      },
    )

    req.on('timeout', () => {
      req.destroy()
      resolve({ status: 504, ok: false, data: { ok: false, error: 'Timeout na comunicacao local.' } })
    })

    req.on('error', (err) => {
      resolve({ status: 502, ok: false, data: { ok: false, error: err.message } })
    })

    if (payload) req.write(payload)
    req.end()
  })
}

function setupTray() {
  if (tray) return
  const icon = resolveIconImage()
  tray = new Tray(icon.resize({ width: 16, height: 16 }))

  const rebuildMenu = () => {
    const isEn = currentLang === 'en'
    tray?.setToolTip(isEn ? 'EchoStatus — Synced Discord Lyrics' : 'EchoStatus — Letras Sincronizadas')
    const menu = Menu.buildFromTemplate([
      {
        label: isEn ? 'Open EchoStatus' : 'Abrir EchoStatus',
        click: () => {
          if (mainWindow) {
            mainWindow.show()
            mainWindow.focus()
          }
        },
      },
      {
        label: isEn ? 'Pause / Resume Lyrics' : 'Pausar / Retomar Letras',
        click: () => {
          void callBridgeHttp('POST', '/api/playback/toggle-pause')
        },
      },
      {
        label: isEn ? 'Open CMD Version' : 'Abrir Versao CMD',
        click: () => {
          void callBridgeHttp('POST', '/api/app/open-cmd')
        },
      },
      { type: 'separator' },
      {
        label: isEn ? 'Quit Completely' : 'Sair por Completo',
        click: () => {
          app.quit()
        },
      },
    ])
    tray?.setContextMenu(menu)
  }

  rebuildTrayMenu = rebuildMenu
  rebuildMenu()
  tray.on('double-click', () => {
    if (mainWindow) {
      mainWindow.show()
      mainWindow.focus()
    }
  })
}

async function createWindow() {
  const iconImg = resolveIconImage()

  mainWindow = new BrowserWindow({
    width: 1260,
    height: 810,
    minWidth: 1020,
    minHeight: 680,
    frame: false,
    title: IS_DEV_BUILD ? 'EchoStatus Dev' : 'EchoStatus',
    backgroundColor: '#000000',
    icon: iconImg,
    show: true,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      webSecurity: true,
      spellcheck: false,
      backgroundThrottling: true,
    },
  })

  mainWindow.on('maximize', () => mainWindow?.webContents.send('window:maximized-changed', true))
  mainWindow.on('unmaximize', () => mainWindow?.webContents.send('window:maximized-changed', false))
  mainWindow.on('closed', () => {
    mainWindow = null
    if (!isQuitting) {
      app.quit()
    }
  })

  applyWindowSecurityGuards(mainWindow)

  const devUrl = process.env.VITE_DEV_SERVER_URL
  if (devUrl) {
    await mainWindow.loadURL(devUrl)
  } else {
    const indexPath = resolveAssetPath('dist-frontend/index.html')
    await mainWindow.loadFile(indexPath)
  }
}

function registerIpc() {
  ipcMain.handle('bridge:request', async (_evt, method: string, reqPath: string, body?: unknown) => {
    return callBridgeHttp(method, reqPath, body)
  })
  ipcMain.handle('window:minimize', () => {
    mainWindow?.minimize()
  })
  ipcMain.handle('window:maximize', () => {
    if (!mainWindow) return false
    if (mainWindow.isMaximized()) {
      mainWindow.unmaximize()
      return false
    }
    mainWindow.maximize()
    return true
  })
  ipcMain.handle('window:isMaximized', () => {
    return mainWindow?.isMaximized() ?? false
  })
  ipcMain.handle('window:hideToTray', () => {
    setupTray()
    mainWindow?.hide()
    const isEn = currentLang === 'en'
    void callBridgeHttp('GET', '/api/config')
      .then((res) => {
        const cfg = (res.data as { config?: { StealthMode?: boolean } } | null)?.config
        if (cfg?.StealthMode) return
        tray?.displayBalloon({
          iconType: 'custom',
          icon: resolveIconImage(),
          title: isEn ? 'EchoStatus in Background' : 'EchoStatus em segundo plano!',
          content: isEn
            ? 'Syncing near the clock. Double-click the tray icon to reopen.'
            : 'Rodando perto do relogio! Clique duas vezes no icone para reabrir.',
        })
      })
      .catch(() => {
        // ignore balloon errors
      })
  })
  ipcMain.handle('window:close', () => {
    app.quit()
  })
  ipcMain.handle('clipboard:writeText', (_evt, text: string) => {
    clipboard.writeText(String(text ?? ''))
  })
  ipcMain.handle('app:version', () => app.getVersion())
  ipcMain.on('app:setLanguage', (_evt, lang: string) => {
    currentLang = lang === 'en' ? 'en' : 'pt'
    rebuildTrayMenu?.()
  })

  ipcMain.handle('musicOverlay:getStatus', () => ({
    open: musicOverlayOpen,
    config: musicOverlayCfg,
    state: lastMusicState,
  }))

  ipcMain.handle('musicOverlay:getConfig', () => musicOverlayCfg)

  ipcMain.handle('musicOverlay:toggle', async (_evt, forceOpen?: boolean) => {
    const target = typeof forceOpen === 'boolean' ? forceOpen : !musicOverlayOpen
    return setMusicOverlayOpen(target, 'manual')
  })

  ipcMain.handle('musicOverlay:setClickThrough', (_evt, ignore: boolean) => {
    musicOverlayCfg = sanitizeMusicOverlayConfig({ clickThrough: Boolean(ignore) }, musicOverlayCfg)
    saveMusicOverlayConfig()
    if (musicCardWindow && !musicCardWindow.isDestroyed()) {
      suppressCardMoveSave = true
      musicCardWindow.setBounds(getMusicCardBounds())
      suppressCardMoveSave = false
      musicCardWindow.setIgnoreMouseEvents(musicOverlayCfg.clickThrough)
      musicCardWindow.setFocusable(!musicOverlayCfg.clickThrough)
    }
    notifyMusicOverlayStatus()
    return musicOverlayCfg.clickThrough
  })

  ipcMain.handle('musicOverlay:updateConfig', async (_evt, patch: Partial<MusicOverlayConfig>) => {
    musicOverlayCfg = sanitizeMusicOverlayConfig(patch, musicOverlayCfg)
    saveMusicOverlayConfig()
    if (musicOverlayOpen) {
      await setMusicOverlayOpen(true, 'manual')
    } else {
      notifyMusicOverlayStatus()
    }
    return musicOverlayCfg
  })

  ipcMain.on('musicOverlay:syncPulse', (_evt, pulsePayload: Record<string, unknown>) => {
    if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
      musicLyricsWindow.webContents.send('musicOverlay:pulse', pulsePayload || {})
    }
  })

  ipcMain.on('musicOverlay:syncState', (_evt, payload: Record<string, unknown>) => {
    const p = payload || {}
    const trackId = String(p.trackId || '')
    const trackName = String(p.trackName || '')
    const artistName = String(p.artistName || '')
    const gameDetected = Boolean(p.gameDetected)

    if (gameDetected !== lastMusicGameDetected) {
      lastMusicGameDetected = gameDetected
      if (!gameDetected) {
        musicManualClosedGameSession = false
        if (musicAutoOpenedByGame && musicOverlayOpen) {
          void setMusicOverlayOpen(false, 'game')
        }
      } else if (musicOverlayCfg.autoOpenOnGame && !musicManualClosedGameSession && !musicOverlayOpen) {
        void setMusicOverlayOpen(true, 'game')
      }
    }

    const rpcArt = rpcMgr?.getStatus()?.currentArtworkUrl || ''
    const cachedArt = trackId && artworkCache.has(trackId) ? artworkCache.get(trackId) || '' : ''
    const artworkUrl = String(p.artworkUrl || cachedArt || rpcArt || '')
    if (trackId && !artworkCache.has(trackId) && !rpcArt && trackName) {
      void resolveArtworkForMusicState(trackId, trackName, artistName)
    } else if (trackId && rpcArt && !artworkCache.has(trackId)) {
      artworkCache.set(trackId, rpcArt)
    }

    lastMusicState = { ...p, artworkUrl }
    if (musicOverlayOpen) {
      if (musicOverlayCfg.showFloatingLyrics) {
        if (Boolean(p.isPlaying && trackName)) {
          void ensureMusicLyricsWindow()
        } else if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
          musicLyricsWindow.hide()
        }
      }
      pushMusicOverlayStateToWindows(lastMusicState)
    }
  })

  ipcMain.handle('hotkeys:get', () => currentHotkeys)

  ipcMain.handle('hotkeys:update', async (_evt, patch: Partial<HotkeysConfig>) => {
    currentHotkeys = { ...currentHotkeys, ...patch }
    try {
      await fs.promises.writeFile(getHotkeysPath(), JSON.stringify(currentHotkeys, null, 2), 'utf8')
    } catch {
      // ignore
    }
    registerGlobalHotkeys()
    return currentHotkeys
  })

  ipcMain.handle('update:getState', () => updateMgr?.getState() ?? null)
  ipcMain.handle('update:setConfig', (_evt, patch: { repo?: string; autoCheck?: boolean }) => {
    return updateMgr?.setConfig(patch || {}) ?? null
  })
  ipcMain.handle('update:checkNow', async () => {
    return (await updateMgr?.checkNow()) ?? null
  })
  ipcMain.handle('update:applyAndRestart', () => {
    const ok = updateMgr?.applyNow(true) ?? false
    if (ok) {
      setTimeout(() => app.quit(), 80)
    }
    return ok
  })

  ipcMain.handle('sync:getConfig', () => syncStore?.getConfig() ?? null)
  ipcMain.handle('sync:pickFolder', async () => {
    const opts = {
      properties: ['openDirectory', 'createDirectory'] as Array<'openDirectory' | 'createDirectory'>,
      title:
        currentLang === 'en'
          ? 'Select synced cloud folder (OneDrive / Google Drive / Dropbox)'
          : 'Escolher pasta sincronizada (OneDrive / Google Drive / Dropbox)',
    }
    const res =
      mainWindow && !mainWindow.isDestroyed()
        ? await dialog.showOpenDialog(mainWindow, opts)
        : await dialog.showOpenDialog(opts)
    if (res.canceled || res.filePaths.length === 0) {
      return { canceled: true, folder: '' }
    }
    return { canceled: false, folder: res.filePaths[0] }
  })
  ipcMain.handle('sync:configure', (_evt, patch: { folder?: string; password?: string; autoSync?: boolean }) => {
    if (!syncStore) return { ok: false, error: 'Sync store indisponivel.', code: 'io' }
    try {
      return { ok: true, config: syncStore.configure(patch || {}) }
    } catch (err) {
      return syncErrResult(err)
    }
  })
  ipcMain.handle('sync:forget', () => {
    if (!syncStore) return { ok: false, error: 'Sync store indisponivel.', code: 'io' }
    try {
      return { ok: true, config: syncStore.forget() }
    } catch (err) {
      return syncErrResult(err)
    }
  })
  ipcMain.handle('sync:push', (_evt, bundleJson: string) => {
    if (!syncStore) return { ok: false, error: 'Sync store indisponivel.', code: 'io' }
    try {
      const payload = String(bundleJson ?? '')
      const hash = sha256Text(payload)
      const res = syncStore.push(payload, hash)
      return { ok: true, updatedAtMs: res.updatedAtMs, hash, config: syncStore.getConfig() }
    } catch (err) {
      return syncErrResult(err)
    }
  })
  ipcMain.handle('sync:pull', () => {
    if (!syncStore) return { ok: false, error: 'Sync store indisponivel.', code: 'io' }
    try {
      const res = syncStore.pull()
      const hash = sha256Text(res.bundleJson)
      return {
        ok: true,
        bundleJson: res.bundleJson,
        updatedAtMs: res.updatedAtMs,
        hash,
        config: syncStore.getConfig(),
      }
    } catch (err) {
      return syncErrResult(err)
    }
  })
  ipcMain.handle('sync:markSynced', (_evt, updatedAtMs: number, bundleJson: string) => {
    if (!syncStore) return { ok: false, error: 'Sync store indisponivel.', code: 'io' }
    try {
      const hash = sha256Text(String(bundleJson ?? ''))
      syncStore.markSynced(Number(updatedAtMs) || Date.now(), hash)
      return { ok: true, hash, config: syncStore.getConfig() }
    } catch (err) {
      return syncErrResult(err)
    }
  })
  ipcMain.handle('sync:hash', (_evt, bundleJson: string) => sha256Text(String(bundleJson ?? '')))

  ipcMain.handle('app:openExternal', async (_evt, rawUrl: string) => {
    const clean = String(rawUrl || '').trim()
    if (isSafeExternalHttpsUrl(clean)) {
      await shell.openExternal(clean)
      return true
    }
    return false
  })

  ipcMain.handle('dialog:pickZip', async () => {
    const opts: Electron.OpenDialogOptions = {
      title: currentLang === 'en' ? 'Select Discord Data Package ZIP' : 'Selecione o Pacote ZIP de Dados do Discord',
      properties: ['openFile'],
      filters: [{ name: 'Arquivo ZIP', extensions: ['zip'] }],
    }
    const res = mainWindow ? await dialog.showOpenDialog(mainWindow, opts) : await dialog.showOpenDialog(opts)
    if (res.canceled || !res.filePaths?.length) return null
    return res.filePaths[0]
  })

  ipcMain.handle('rpc:getStatus', () => rpcMgr?.getStatus() ?? null)
  ipcMain.handle('rpc:updateConfig', async (_evt, patch: Partial<RpcConfig>) => {
    return (await rpcMgr?.updateConfig(patch || {})) ?? null
  })
  ipcMain.handle('rpc:toggle', async (_evt, enabled?: boolean) => {
    if (!rpcMgr) return null
    const next = typeof enabled === 'boolean' ? enabled : !rpcMgr.getStatus().enabled
    return rpcMgr.setEnabled(next)
  })
  ipcMain.handle('rpc:restart', async () => {
    return (await rpcMgr?.restart()) ?? null
  })
  ipcMain.handle('rpc:fetchAppInfo', async (_evt, appId: string) => {
    return fetchDiscordAppInfo(String(appId || ''))
  })
  ipcMain.handle('rpc:resolveImageUrl', async (_evt, url: string) => {
    return resolveRpcImageUrl(String(url || ''))
  })
  ipcMain.handle('rpc:resolveImageUrlDetailed', async (_evt, url: string) => {
    return resolveRpcImageUrlDetailed(String(url || ''))
  })
  ipcMain.handle('rpc:pickAndUploadImage', async () => {
    const opts: Electron.OpenDialogOptions = {
      title: currentLang === 'en' ? 'Select Image for Rich Presence' : 'Escolher Imagem do PC para Rich Presence',
      properties: ['openFile'],
      filters: [
        {
          name: currentLang === 'en' ? 'Images' : 'Imagens',
          extensions: ['png', 'jpg', 'jpeg', 'gif', 'webp', 'bmp'],
        },
      ],
    }
    const picked = mainWindow ? await dialog.showOpenDialog(mainWindow, opts) : await dialog.showOpenDialog(opts)
    if (picked.canceled || !picked.filePaths?.length) {
      return { ok: false, canceled: true }
    }
    const filePath = picked.filePaths[0]
    try {
      const stat = fs.statSync(filePath)
      if (!stat.isFile() || stat.size <= 0) {
        return { ok: false, error: 'Arquivo de imagem vazio ou inválido.' }
      }
      if (stat.size > 25 * 1024 * 1024) {
        return { ok: false, error: 'Arquivo maior que 25 MB. Escolha uma imagem menor.' }
      }

      const rawBuf = fs.readFileSync(filePath)
      const isGif =
        rawBuf.length >= 6 &&
        rawBuf[0] === 0x47 &&
        rawBuf[1] === 0x49 &&
        rawBuf[2] === 0x46 &&
        rawBuf[3] === 0x38
      const isSupportedSmallRaster =
        rawBuf.length <= 1200 * 1024 &&
        ((rawBuf[0] === 0x89 && rawBuf[1] === 0x50 && rawBuf[2] === 0x4e && rawBuf[3] === 0x47) ||
          (rawBuf[0] === 0xff && rawBuf[1] === 0xd8 && rawBuf[2] === 0xff) ||
          (rawBuf.length >= 12 &&
            rawBuf.subarray(0, 4).toString('ascii') === 'RIFF' &&
            rawBuf.subarray(8, 12).toString('ascii') === 'WEBP'))

      let uploadBuf: Buffer = rawBuf
      if (isGif) {
        if (rawBuf.length > 2 * 1024 * 1024) {
          return {
            ok: false,
            error: 'GIF animado acima de 2 MB. Escolha um GIF menor ou converta para PNG/JPG.',
          }
        }
      } else if (!isSupportedSmallRaster) {
        let img = nativeImage.createFromBuffer(rawBuf)
        if (img.isEmpty()) {
          img = nativeImage.createFromPath(filePath)
        }
        if (img.isEmpty()) {
          return { ok: false, error: 'Não foi possível decodificar essa imagem no Windows.' }
        }
        const sz = img.getSize()
        if (sz.width > 1024 || sz.height > 1024) {
          const ratio = Math.min(1024 / Math.max(1, sz.width), 1024 / Math.max(1, sz.height))
          img = img.resize({
            width: Math.max(1, Math.round(sz.width * ratio)),
            height: Math.max(1, Math.round(sz.height * ratio)),
            quality: 'better',
          })
        }
        const pngCandidate = img.toPNG()
        if (pngCandidate.length > 0 && pngCandidate.length <= 1400 * 1024) {
          uploadBuf = pngCandidate
        } else {
          let jpgCandidate = img.toJPEG(90)
          for (const q of [82, 72, 60]) {
            if (jpgCandidate.length <= 1800 * 1024) break
            jpgCandidate = img.toJPEG(q)
          }
          uploadBuf = jpgCandidate
        }
      }

      if (uploadBuf.length > 2 * 1024 * 1024) {
        return { ok: false, error: 'A imagem continuou maior que 2 MB após otimização.' }
      }

      const upRes = await callBridgeHttp(
        'POST',
        '/api/rpc/upload-image',
        {
          fileName: path.basename(filePath),
          dataBase64: uploadBuf.toString('base64'),
        },
        50000,
      )
      const data = (upRes.data || {}) as {
        ok?: boolean
        url?: string
        fileName?: string
        mimeType?: string
        bytes?: number
        error?: string
      }
      if (!upRes.ok || !data.ok || !data.url) {
        return {
          ok: false,
          error: data.error || 'Falha ao enviar imagem para o servidor.',
        }
      }
      return {
        ok: true,
        url: data.url,
        fileName: data.fileName || path.basename(filePath),
        mimeType: data.mimeType || 'image/png',
        bytes: data.bytes || uploadBuf.length,
      }
    } catch (err) {
      return {
        ok: false,
        error: err instanceof Error ? err.message : 'Erro ao ler ou enviar imagem selecionada.',
      }
    }
  })
  ipcMain.on('rpc:syncContext', (_evt, ctx: RpcPlaybackContext) => {
    if (ctx && typeof ctx === 'object') {
      rpcMgr?.updateContext(ctx)
    }
  })

  ipcMain.handle('system:getTelemetry', () => {
    const metrics = app.getAppMetrics()
    let totalKb = 0
    let totalCpu = 0
    for (const m of metrics) {
      totalKb += Number(m.memory?.workingSetSize || 0)
      totalCpu += Number(m.cpu?.percentCPUUsage || 0)
    }
    const sysMem = process.getSystemMemoryInfo()
    return {
      electronRamMb: Math.round((totalKb / 1024) * 10) / 10,
      electronCpuPct: Math.round(Math.min(100, totalCpu) * 10) / 10,
      electronProcessCount: metrics.length,
      electronUptimeSec: Math.floor(process.uptime()),
      systemTotalMb: Math.round(sysMem.total / 1024),
      systemFreeMb: Math.round(sysMem.free / 1024),
    }
  })
}

async function shutdownGracefully() {
  try {
    globalShortcut.unregisterAll()
  } catch {
    // ignore
  }
  if (musicCardWindow && !musicCardWindow.isDestroyed()) {
    try {
      musicCardWindow.destroy()
    } catch {
      // ignore
    }
    musicCardWindow = null
  }
  if (musicLyricsWindow && !musicLyricsWindow.isDestroyed()) {
    try {
      musicLyricsWindow.destroy()
    } catch {
      // ignore
    }
    musicLyricsWindow = null
  }
  const bridgeShutdownPromise = (async () => {
    if (bridgeConn) {
      try {
        await Promise.race([
          callBridgeHttp('POST', '/api/app/shutdown'),
          new Promise((r) => setTimeout(r, 5500)),
        ])
      } catch {
        // ignore
      }
    }
    const proc = bridgeProc
    if (proc && !proc.killed) {
      await new Promise<void>((resolve) => {
        let done = false
        const finish = () => {
          if (done) return
          done = true
          clearTimeout(t)
          resolve()
        }
        const t = setTimeout(finish, 1200)
        proc.once('exit', finish)
      })
    }
    if (bridgeProc && !bridgeProc.killed) {
      try {
        bridgeProc.kill()
      } catch {
        // ignore
      }
    }
  })()

  const rpcShutdownPromise = rpcMgr
    ? Promise.race([rpcMgr.destroy(), new Promise((r) => setTimeout(r, 1200))]).catch(() => {})
    : Promise.resolve()

  await Promise.all([bridgeShutdownPromise, rpcShutdownPromise])
  tray?.destroy()
  tray = null
  updateMgr?.applyOnQuitIfReady()
}

app.whenReady().then(() => {
  session.defaultSession.setPermissionRequestHandler((webContents, permission, callback) => {
    const isMain = mainWindow && !mainWindow.isDestroyed() && webContents.id === mainWindow.webContents.id
    if (isMain && permission === 'media' && isAllowedAppNavigationUrl(webContents.getURL())) {
      callback(true)
      return
    }
    callback(false)
  })
  bridgeReadyPromise = startBackendBridge().catch((err) => {
    console.error('Erro iniciando backend bridge:', err)
    return null
  })
  registerIpc()
  void createWindow()

  setImmediate(() => {
    loadUserPrefs()
    const userDataDir = app.getPath('userData')
    const execDir = path.dirname(process.execPath)
    const execBase = path.basename(execDir).toLowerCase()
    const isUnpackedDesktop = execBase === 'echostatusdesktop' || execBase === 'echostatusdevdesktop'
    const exePath = app.isPackaged ? process.env.PORTABLE_EXECUTABLE_FILE || process.execPath : null
    const installDir = isUnpackedDesktop ? execDir : null
    updateMgr = new UpdateManager({
      dataDir: userDataDir,
      currentVersion: app.getVersion(),
      exePath,
      installDir,
      loaderExePath: process.env.ECHOSTATUS_LOADER_EXE || null,
      channel: IS_DEV_BUILD ? 'dev' : 'normal',
      preferZip: isUnpackedDesktop,
      defaultRepo: 'crash778/echo-status',
      relaunchAfterApply: false,
      getFeedUrl: async () => {
        try {
          const st = await callBridgeHttp('GET', '/api/auth/status')
          const srv = (st.data as { serverStatus?: { serverUrl?: string } } | null)?.serverStatus
          if (srv?.serverUrl) {
            return srv.serverUrl.replace(/\/+$/, '') + '/v1/update/latest'
          }
        } catch {
          // ignore
        }
        return null
      },
      emit: (st) => {
        if (mainWindow && !mainWindow.isDestroyed()) {
          mainWindow.webContents.send('update:state', st)
        }
      },
    })
    syncStore = new SyncStore({
      dataDir: userDataDir,
      encryptSecret: safeStorage.isEncryptionAvailable()
        ? (plain: string) => safeStorage.encryptString(plain).toString('base64')
        : null,
      decryptSecret: safeStorage.isEncryptionAvailable()
        ? (enc: string) => safeStorage.decryptString(Buffer.from(enc, 'base64'))
        : null,
    })
    rpcMgr = new RpcManager({
      dataDir: userDataDir,
      currentVersion: app.getVersion(),
      emit: (st) => {
        if (mainWindow && !mainWindow.isDestroyed()) {
          mainWindow.webContents.send('rpc:status', st)
        }
      },
    })
    registerGlobalHotkeys()
    setupTray()
    if (updateMgr.getState().autoCheck) {
      setTimeout(() => {
        void updateMgr?.checkNow()
      }, 4000)
    }
    if (rpcMgr.getStatus().enabled) {
      setTimeout(() => {
        void rpcMgr?.connect(true)
      }, 2500)
    }
  })
})

app.on('before-quit', (e) => {
  if (isQuitting) return
  e.preventDefault()
  isQuitting = true
  void shutdownGracefully().finally(() => {
    app.exit(0)
  })
})

process.on('SIGINT', () => app.quit())
process.on('SIGTERM', () => app.quit())

app.on('window-all-closed', () => {
  app.quit()
})
