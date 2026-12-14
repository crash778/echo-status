import { contextBridge, ipcRenderer } from 'electron'

export interface BridgeResponse<T = unknown> {
  status: number
  ok: boolean
  data: T
}

contextBridge.exposeInMainWorld('electronAPI', {
  bridge: {
    request: <T = unknown>(method: string, path: string, body?: unknown): Promise<BridgeResponse<T>> =>
      ipcRenderer.invoke('bridge:request', method, path, body),
  },
  window: {
    minimize: (): Promise<void> => ipcRenderer.invoke('window:minimize'),
    maximize: (): Promise<boolean> => ipcRenderer.invoke('window:maximize'),
    isMaximized: (): Promise<boolean> => ipcRenderer.invoke('window:isMaximized'),
    hideToTray: (): Promise<void> => ipcRenderer.invoke('window:hideToTray'),
    close: (): Promise<void> => ipcRenderer.invoke('window:close'),
    onMaximizeChange: (cb: (maximized: boolean) => void) => {
      const listener = (_event: unknown, maximized: boolean) => cb(maximized)
      ipcRenderer.on('window:maximized-changed', listener)
      return () => ipcRenderer.removeListener('window:maximized-changed', listener)
    },
  },
  clipboard: {
    writeText: (text: string): Promise<void> => ipcRenderer.invoke('clipboard:writeText', text),
  },
  app: {
    getVersion: (): Promise<string> => ipcRenderer.invoke('app:version'),
    setLanguage: (lang: 'pt' | 'en'): void => ipcRenderer.send('app:setLanguage', lang),
    openExternal: (url: string): Promise<boolean> => ipcRenderer.invoke('app:openExternal', url),
    pickZipFile: (): Promise<string | null> => ipcRenderer.invoke('dialog:pickZip'),
  },
  musicOverlay: {
    getStatus: () => ipcRenderer.invoke('musicOverlay:getStatus'),
    getConfig: () => ipcRenderer.invoke('musicOverlay:getConfig'),
    toggle: (forceOpen?: boolean) => ipcRenderer.invoke('musicOverlay:toggle', forceOpen),
    setClickThrough: (ignore: boolean) => ipcRenderer.invoke('musicOverlay:setClickThrough', ignore),
    updateConfig: (patch: Record<string, unknown>) => ipcRenderer.invoke('musicOverlay:updateConfig', patch),
    syncState: (statePayload: Record<string, unknown>) => ipcRenderer.send('musicOverlay:syncState', statePayload),
    syncPulse: (pulsePayload: Record<string, unknown>) => ipcRenderer.send('musicOverlay:syncPulse', pulsePayload),
    onState: (cb: (statePayload: Record<string, unknown>) => void) => {
      const listener = (_event: unknown, statePayload: Record<string, unknown>) => cb(statePayload)
      ipcRenderer.on('musicOverlay:state', listener)
      return () => ipcRenderer.removeListener('musicOverlay:state', listener)
    },
    onPulse: (cb: (pulsePayload: Record<string, unknown>) => void) => {
      const listener = (_event: unknown, pulsePayload: Record<string, unknown>) => cb(pulsePayload)
      ipcRenderer.on('musicOverlay:pulse', listener)
      return () => ipcRenderer.removeListener('musicOverlay:pulse', listener)
    },
    onStatus: (cb: (statusPayload: Record<string, unknown>) => void) => {
      const listener = (_event: unknown, statusPayload: Record<string, unknown>) => cb(statusPayload)
      ipcRenderer.on('musicOverlay:status', listener)
      return () => ipcRenderer.removeListener('musicOverlay:status', listener)
    },
  },
  hotkeys: {
    get: () => ipcRenderer.invoke('hotkeys:get'),
    update: (patch: Record<string, string>) => ipcRenderer.invoke('hotkeys:update', patch),
    onToggleVoiceMute: (cb: () => void) => {
      const listener = () => cb()
      ipcRenderer.on('hotkeys:toggle-voice-mute', listener)
      return () => ipcRenderer.removeListener('hotkeys:toggle-voice-mute', listener)
    },
    onPanicLock: (cb: () => void) => {
      const listener = () => cb()
      ipcRenderer.on('hotkeys:panic-lock', listener)
      return () => ipcRenderer.removeListener('hotkeys:panic-lock', listener)
    },
  },
  update: {
    getState: () => ipcRenderer.invoke('update:getState'),
    setConfig: (patch: { repo?: string; autoCheck?: boolean }) => ipcRenderer.invoke('update:setConfig', patch),
    checkNow: () => ipcRenderer.invoke('update:checkNow'),
    applyAndRestart: () => ipcRenderer.invoke('update:applyAndRestart'),
    onState: (cb: (state: Record<string, unknown>) => void) => {
      const listener = (_event: unknown, state: Record<string, unknown>) => cb(state)
      ipcRenderer.on('update:state', listener)
      return () => ipcRenderer.removeListener('update:state', listener)
    },
  },
  sync: {
    getConfig: () => ipcRenderer.invoke('sync:getConfig'),
    pickFolder: () => ipcRenderer.invoke('sync:pickFolder'),
    configure: (patch: { folder?: string; password?: string; autoSync?: boolean }) =>
      ipcRenderer.invoke('sync:configure', patch),
    forget: () => ipcRenderer.invoke('sync:forget'),
    push: (bundleJson: string) => ipcRenderer.invoke('sync:push', bundleJson),
    pull: () => ipcRenderer.invoke('sync:pull'),
    markSynced: (updatedAtMs: number, bundleJson: string) =>
      ipcRenderer.invoke('sync:markSynced', updatedAtMs, bundleJson),
    hash: (bundleJson: string) => ipcRenderer.invoke('sync:hash', bundleJson),
  },
  rpc: {
    getStatus: () => ipcRenderer.invoke('rpc:getStatus'),
    updateConfig: (patch: Record<string, unknown>) => ipcRenderer.invoke('rpc:updateConfig', patch),
    toggle: (enabled?: boolean) => ipcRenderer.invoke('rpc:toggle', enabled),
    restart: () => ipcRenderer.invoke('rpc:restart'),
    fetchAppInfo: (appId: string) => ipcRenderer.invoke('rpc:fetchAppInfo', appId),
    resolveImageUrl: (url: string) => ipcRenderer.invoke('rpc:resolveImageUrl', url),
    resolveImageUrlDetailed: (url: string) => ipcRenderer.invoke('rpc:resolveImageUrlDetailed', url),
    pickAndUploadImage: () => ipcRenderer.invoke('rpc:pickAndUploadImage'),
    syncContext: (ctx: Record<string, unknown>) => ipcRenderer.send('rpc:syncContext', ctx),
    onStatus: (cb: (status: Record<string, unknown>) => void) => {
      const listener = (_event: unknown, status: Record<string, unknown>) => cb(status)
      ipcRenderer.on('rpc:status', listener)
      return () => ipcRenderer.removeListener('rpc:status', listener)
    },
  },
  system: {
    getTelemetry: () => ipcRenderer.invoke('system:getTelemetry'),
  },
})
