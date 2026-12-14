export interface AccountItem {
  name: string
  username: string
  displayUsername?: string
  updatedAt: string
  userId?: string
  profileMode?: 'discord' | 'custom'
  globalName?: string
  avatarUrl?: string
  bannerUrl?: string
  bannerColor?: string
  bio?: string
  discordGlobalName?: string
  discordAvatarUrl?: string
  discordBannerUrl?: string
  discordBannerColor?: string
  discordBio?: string
  customDisplayName?: string
  customHandle?: string
  customAvatarDataUrl?: string
  customBannerDataUrl?: string
  customBannerColor?: string
  customBio?: string
  hasCustomOverrides?: boolean
}

export interface LyricLineItem {
  timeMs: number
  text: string
}

export interface ThemeConfig {
  PresetName: string
  AccentHex: string
  SecondaryHex: string
  BackgroundHex: string
  TextHex: string
  CaptionHex: string
  RgbMode: boolean
  RgbSpeed: number
  StealthMode: boolean
  AutoPauseMinutes: number
  PlayCounterInStatus: boolean
  TimezoneInStatus: boolean
  VisualizerInStatus: boolean
  AutoTranslateLyrics: boolean
  AutoTranslateChineseOnly?: boolean
  AutoTranslateChat?: boolean
  ChatTranslateLang?: string
  EcoMode: boolean
  LyricOffsetMs: number
  AutoMuteInCall?: boolean
  AutoPauseStatusInCall?: boolean
  CallDuckPercent?: number
}

export interface LyricSearchCandidate {
  id: string
  title: string
  artist: string
  album: string
  durationMs: number
  source: string
  isSynced: boolean
  syncedLyrics: string
  plainLyrics: string
  preview: string
  externalUrl?: string
}

export type ChatRole = '' | 'staff' | 'adm' | 'dono'

export interface ChatMessageItem {
  id: string
  senderId: string
  displayName: string
  handle: string
  avatarUrl: string
  accentColor: string
  playingTrack: string
  text: string
  translatedText?: string
  sourceLang?: string
  translatedLang?: string
  msgKind?: 'chat' | 'mod' | 'voice' | 'sfx'
  senderRole?: ChatRole
  mediaData?: string
  mediaDurationMs?: number
  mediaLabel?: string
  sentAtMs: number
  isSelf: boolean
}

export interface ChatPeerItem {
  senderId: string
  displayName: string
  forcedNickname: string
  handle: string
  avatarUrl: string
  accentColor: string
  role: ChatRole
  isDev?: boolean
  isRootOwner?: boolean
  playingTrack: string
  playingGame?: string
  isSelf: boolean
  isOnline: boolean
  isMuted: boolean
  mutedUntilMs: number
  isBanned: boolean
  isSharingScreen: boolean
  shareTitle: string
  inVoiceCall?: boolean
  voiceMuted?: boolean
  lastSeenMs: number
}

export interface ChatAuditEntryItem {
  id: string
  timestampMs: number
  actorId: string
  actorName: string
  actorRole: ChatRole
  action: string
  targetId: string
  targetName: string
  value: string
  reason: string
}

export interface ChatRtcSignalItem {
  id: string
  fromSenderId: string
  toSenderId: string
  signalType: string
  payloadJson: string
  sentAtMs: number
}

export interface ChatAnnouncementItem {
  id: string
  text: string
  authorName: string
  authorRole: ChatRole
  sentAtMs: number
  active: boolean
}

export interface ChatSummary {
  connected: boolean
  status: string
  roomCode: string
  hasPassword: boolean
  relayBaseUrl: string
  nickname: string
  shareNowPlaying: boolean
  clientId: string
  myRole?: ChatRole
  myIsRootOwner?: boolean
  myIsDev?: boolean
  roomLocked?: boolean
  slowModeSec?: number
  myMutedUntilMs?: number
  myBanned?: boolean
  unreadCount: number
  lastPreview: string
  auditRetentionDays?: number
  announcement?: ChatAnnouncementItem | null
  dismissedAnnouncementKeys?: string[]
  peers?: ChatPeerItem[]
  auditLog?: ChatAuditEntryItem[]
}

export interface HotkeyConfig {
  toggleMicMute: string
  panicKey?: string
}

export interface AuthUserInfo {
  uid: number
  username: string
  email: string
  maskedEmail: string
  isVerified: boolean
  isOwner: boolean
  role: string
  roles?: string[]
  hasTrustedHwid: boolean
  trustedHwidPreview: string
  inviteUsed: string
  createdAtMs: number
  lastLoginMs: number
  updatedAtMs: number
}

export interface AuthServerStatus {
  reachable: boolean
  hasOwner: boolean
  mailConfigured: boolean
  welcomeOnly?: boolean
  requiresEmailCode?: boolean
  serverUrl: string
  error?: string
}

export interface InviteRecord {
  code: string
  label: string
  maxUses: number
  usedCount: number
  usedByUids: number[]
  revoked: boolean
  createdAtMs: number
}

export interface MailTemplateConfig {
  subject: string
  greetingTitle: string
  messageText: string
  welcomeSubject?: string
  welcomeText?: string
  hwidMessageText?: string
  footerNote?: string
}

export interface MailConfigSummary {
  mode: string
  configured: boolean
  welcomeOnly?: boolean
  fromEmail: string
  smtpHost: string
  smtpPort: number
  smtpUser: string
  hasSmtpPass: boolean
  hasResendKey: boolean
  template: MailTemplateConfig
}

export interface EchoState {
  ok: boolean
  authenticated: boolean
  isDevBuild?: boolean
  buildChannel?: string
  isRootOwner?: boolean
  hasDevAccess?: boolean
  authServerUrl?: string
  hwidPreview?: string
  currentUser?: AuthUserInfo | null
  activeAccount: string
  accountCount: number
  accounts: AccountItem[]
  paused: boolean
  pauseNote: string
  voiceCallActive?: boolean
  voiceCallSource?: string
  callAutoMuted?: boolean
  callAutoPausedStatus?: boolean
  blockedByExistingStatus: boolean
  existingStatusPreview: string
  autoPauseRemainingSec: number
  discordConnected: boolean
  discordState: string
  updatesSent: number
  isPlaying: boolean
  trackPlayCount: number
  sourceApp: string
  trackName: string
  artistName: string
  albumName: string
  progressMs: number
  durationMs: number
  stateTimestampMs?: number
  prevLyric: string
  currentLyric: string
  nextLyric: string
  totalLyricLines: number
  currentTrackId?: string
  lyricsProvider?: string
  hasCustomLyrics?: boolean
  lyricsNotFound?: boolean
  currentLyricIndex: number
  lyricSourceNote: string
  formattedStatus: string
  lyrics: LyricLineItem[]
  logs: string[]
  config: ThemeConfig
  startupEnabled: boolean
  activeGame?: ActiveGameInfo
  gameAutoMode?: boolean
  gameAutoRpcSwitch?: boolean
  totalPlaysRecorded: number
  totalUniqueTracks: number
  aiStatus?: AudioAiStatus
  chat?: ChatSummary
}

export interface LyricsFoundNotice {
  id: string
  trackId: string
  trackName: string
  artistName: string
  sourceLabel: string
  lineCount: number
  previewLine: string
  createdAtMs: number
}

export interface AudioAiStatus {
  autoListenMissingLyrics: boolean
  modelSize: 'tiny' | 'base' | 'small' | string
  languageHint: string
  engineMode: 'local' | 'cloud' | string
  cloudProvider: 'groq' | 'openai' | 'gemini' | string
  hasCloudKey: boolean
  installed: boolean
  installing: boolean
  installProgressPct: number
  installNote: string
  phase: 'idle' | 'installing' | 'researching' | 'listening' | 'analyzing' | 'found' | 'error' | string
  active: boolean
  trackId: string
  trackName: string
  artistName: string
  recordedMs: number
  targetDurationMs: number
  vocalDetected: boolean
  researchSummary: string
  liveTranscript: string
  foundCount: number
  message: string
  errorMessage: string
  foundNotice: LyricsFoundNotice | null
}

export interface ChangelogEntry {
  version: string
  date: string
  bigUpdate?: boolean
  added: string[]
  changed: string[]
  removed: string[]
}

export interface PlayHistoryItem {
  trackId: string
  trackName?: string
  artistName?: string
  count: number
  listenedMs?: number
  lastPlayedMs?: number
}

export interface WrappedArtistItem {
  artistName: string
  count: number
  listenedMs: number
}

export interface WrappedGameItem {
  gameName: string
  playedMs: number
  lastPlayedMs: number
}

export interface LeaveGuildsStatus {
  running: boolean
  finished: boolean
  cancelled: boolean
  phase: 'idle' | 'running' | 'completed' | 'cancelled' | 'error'
  total: number
  leftCount: number
  skippedCount: number
  failedCount: number
  currentGuildName: string
  delayMs: number
  message: string
  errorMessage: string
}

export type UpdatePhase = 'disabled' | 'idle' | 'checking' | 'uptodate' | 'downloading' | 'ready' | 'error'

export interface UpdateState {
  phase: UpdatePhase
  currentVersion: string
  latestVersion: string
  repo: string
  autoCheck: boolean
  progress: number
  notes: string
  error: string
  lastCheckedMs: number
  canApply: boolean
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

export interface SyncActionResult {
  ok: boolean
  config?: SyncConfigView
  bundleJson?: string
  updatedAtMs?: number
  hash?: string
  error?: string
  code?: string
}

export type RpcMode = 'music' | 'custom' | 'pages'

export interface RpcButton {
  label: string
  url: string
}

export interface RpcConfig {
  enabled: boolean
  mode: RpcMode
  applicationId: string
  nome: string
  detalhes: string
  estado: string
  imagemUrl: string
  imagemTexto: string
  smallImagemUrl: string
  smallImagemTexto: string
  showAvatarSmallImage: boolean
  showElapsed: boolean
  showMusicProgress: boolean
  useTrackArtwork?: boolean
  botoes: RpcButton[]
}

export interface RpcPlaybackContext {
  isPlaying: boolean
  paused: boolean
  trackName?: string
  artistName?: string
  albumName?: string
  currentLyric?: string
  progressMs?: number
  durationMs?: number
  currentPage?: string
  avatarUrl?: string
  username?: string
  useGameRpc?: boolean
  activeGame?: ActiveGameInfo | null
}

export interface ActiveGameInfo {
  detected: boolean
  processName: string
  displayName: string
  rpcDetails: string
  rpcState: string
}

export interface GameRuleItem {
  processName: string
  displayName: string
  rpcDetails: string
  rpcState: string
  builtin: boolean
}

export interface GameDetectorStatus {
  ok: boolean
  enabled: boolean
  autoGameMode: boolean
  autoRpcSwitch: boolean
  activeGame: ActiveGameInfo
  customRules: GameRuleItem[]
  builtinRules: GameRuleItem[]
}

export interface PackageStats {
  analyzedAt: string
  fileName: string
  savedId?: string
  account: {
    id: string
    username: string
    displayName: string
    email: string
    verified: boolean
    friendCount: number
    badges: string[]
    avatarDataUrl: string
  }
  servers: {
    count: number
    items: Array<{ id: string; name: string }>
  }
  messages: {
    totalMessages: number
    totalCharacters: number
    totalWords: number
    averageWords: number
    totalLinks: number
    totalAttachments: number
    totalMentions: number
    totalEmojisUsed: number
    channelsVisited: number
    byHour: number[]
    byWeekday: number[]
    firstMessageAt: string
    lastMessageAt: string
    longestMessage: { length: number; preview: string; channelName: string }
    topChannels: Array<{ id: string; name: string; isDm: boolean; messages: number; characters: number }>
    topWords: Array<{ key: string; count: number }>
    topEmojis: Array<{ id: string; name: string; animated: boolean; url: string; count: number }>
  }
  activity: {
    totalEvents: number
    topGames: Array<{ id: string; name: string; iconUrl: string; events: number }>
    topOs: Array<{ key: string; count: number }>
    topCountries: Array<{ key: string; count: number }>
  }
  billing: {
    paymentCount: number
    totalSpent: number
    currency: string
    supportTickets: number
  }
}

export interface PackageAnalyzeStatus {
  running: boolean
  finished: boolean
  progress: number
  message: string
  errorMessage: string
  result: PackageStats | null
}

export interface SavedPackageMeta {
  id: string
  savedAt: string
  fileName: string
  displayName: string
  username: string
  totalMessages: number
}

export interface CallMonitorTargetItem {
  userId: string
  label: string
  addedAtMs: number
}

export interface CallMonitorSessionItem {
  key: string
  source: string
  userId: string
  displayName: string
  guildId: string
  guildName: string
  channelId: string
  channelName: string
  selfMute: boolean
  selfDeaf: boolean
  selfVideo: boolean
  selfStream: boolean
  startedAtMs: number
}

export interface CallMonitorEventItem {
  id: string
  source: string
  userId: string
  displayName: string
  eventType: string
  guildName: string
  channelName: string
  timestampMs: number
}

export interface CallMonitorStatus {
  ok: boolean
  discordRunning: boolean
  discordConnected: boolean
  discordStatus: string
  watchAll: boolean
  targets: CallMonitorTargetItem[]
  activeSessions: CallMonitorSessionItem[]
  events: CallMonitorEventItem[]
  error?: string
}

export interface RpcAppInfo {
  name: string
  icon: string | null
}

export interface RpcIpcUser {
  id: string
  username: string
  avatarUrl: string
}

export interface BackendMetrics {
  ok: boolean
  backendRamMb: number
  backendPrivateMb: number
  backendCpuPct: number
  backendThreads: number
  backendUptimeSec: number
  updatesSent: number
  rateLimitsHit: number
  httpErrorCount: number
  lastDiscordUpdateMs: number
  errorLogLinesCount: number
  voiceCallActive?: boolean
  voiceCallSource?: string
}

export interface ElectronTelemetry {
  electronRamMb: number
  electronCpuPct: number
  electronProcessCount: number
  electronUptimeSec: number
  systemTotalMb: number
  systemFreeMb: number
}

export interface DiscordGuildItem {
  id: string
  name: string
  iconUrl: string
  owner: boolean
  canManage: boolean
  memberCount: number
}

export interface CloneServerStatus {
  running: boolean
  finished: boolean
  cancelled: boolean
  phase: 'idle' | 'running' | 'completed' | 'cancelled' | 'error'
  step: number
  totalSteps: number
  message: string
  sourceGuildName: string
  sourceGuildIcon: string
  targetGuildName: string
  targetGuildIcon: string
  rolesCreated: number
  categoriesCreated: number
  channelsCreated: number
  emojisCreated: number
  stickersCreated: number
  errors: number
  errorMessage: string
}

export interface InspectedUserProfile {
  id: string
  username: string
  globalName: string
  avatarUrl: string
  bannerUrl: string
  bannerColor: string
  bio: string
  pronouns: string
  badges: string[]
  fullProfileLoaded: boolean
}

export interface ScrapedMediaItem {
  kind: 'icon' | 'banner' | 'emoji' | 'sticker'
  name: string
  url: string
  path: string
}

export interface ClearDmHistoryItem {
  id: string
  targetId: string
  targetUserId: string
  channelId: string
  targetUsername: string
  targetAvatarUrl: string
  deletedCount: number
  scannedCount: number
  timeFilterLabel: string
  durationSec: number
  hadBackup: boolean
  finishedAtMs: number
}

export interface ClearDmStatus {
  running: boolean
  finished: boolean
  cancelled: boolean
  phase: 'idle' | 'resolving' | 'backup' | 'fetching' | 'deleting' | 'completed' | 'cancelled' | 'error'
  targetId: string
  channelId: string
  targetUserId: string
  targetUsername: string
  targetAvatarUrl: string
  scannedCount: number
  foundCount: number
  deletedCount: number
  failedCount: number
  totalToDelete: number
  delayMs: number
  timeFilterLabel: string
  elapsedSec: number
  backupTxtPath: string
  backupFolderPath: string
  message: string
  errorMessage: string
  history: ClearDmHistoryItem[]
}

export interface ResolvedRpcImageResult {
  url: string
  resolved: boolean
  isDirectImage: boolean
  reason?: string
}

export interface RpcUploadImageResult {
  ok: boolean
  canceled?: boolean
  url?: string
  fileName?: string
  mimeType?: string
  bytes?: number
  error?: string
}

export interface RpcStatusView {
  connected: boolean
  connecting: boolean
  enabled: boolean
  startedAtMs: number | null
  lastError: string
  ipcUser: RpcIpcUser | null
  appInfo: RpcAppInfo | null
  currentArtworkUrl?: string
  resolvedImagemUrl?: string
  resolvedSmallImagemUrl?: string
  config: RpcConfig
}

export interface BridgeResponse<T = Record<string, unknown>> {
  status: number
  ok: boolean
  data: T
}

declare global {
  interface Window {
    electronAPI: {
      bridge: {
        request: <T = Record<string, unknown>>(
          method: string,
          path: string,
          body?: unknown,
        ) => Promise<BridgeResponse<T>>
      }
      window: {
        minimize: () => Promise<void>
        maximize: () => Promise<boolean>
        isMaximized: () => Promise<boolean>
        hideToTray: () => Promise<void>
        close: () => Promise<void>
        onMaximizeChange: (cb: (maximized: boolean) => void) => () => void
      }
      clipboard: {
        writeText: (text: string) => Promise<void>
      }
      app: {
        getVersion: () => Promise<string>
        setLanguage: (lang: 'pt' | 'en') => void
        openExternal?: (url: string) => Promise<boolean>
        pickZipFile?: () => Promise<string | null>
      }
      musicOverlay: {
        getStatus: () => Promise<{
          open: boolean
          config: import('@/lib/musicOverlay').MusicOverlayConfig
          state: Record<string, unknown>
        }>
        getConfig: () => Promise<import('@/lib/musicOverlay').MusicOverlayConfig>
        toggle: (forceOpen?: boolean) => Promise<boolean>
        setClickThrough: (ignore: boolean) => Promise<boolean>
        updateConfig: (
          patch: Partial<import('@/lib/musicOverlay').MusicOverlayConfig>,
        ) => Promise<import('@/lib/musicOverlay').MusicOverlayConfig>
        syncState: (statePayload: Record<string, unknown>) => void
        syncPulse: (pulsePayload: Record<string, unknown>) => void
        onState: (cb: (statePayload: Record<string, unknown>) => void) => () => void
        onPulse: (cb: (pulsePayload: Record<string, unknown>) => void) => () => void
        onStatus: (cb: (statusPayload: Record<string, unknown>) => void) => () => void
      }
      hotkeys: {
        get: () => Promise<HotkeyConfig>
        update: (patch: Partial<HotkeyConfig>) => Promise<HotkeyConfig>
        onToggleVoiceMute?: (cb: () => void) => () => void
        onPanicLock?: (cb: () => void) => () => void
      }
      update: {
        getState: () => Promise<UpdateState | null>
        setConfig: (patch: { repo?: string; autoCheck?: boolean }) => Promise<UpdateState | null>
        checkNow: () => Promise<UpdateState | null>
        applyAndRestart: () => Promise<boolean>
        onState: (cb: (state: UpdateState) => void) => () => void
      }
      sync: {
        getConfig: () => Promise<SyncConfigView | null>
        pickFolder: () => Promise<{ canceled: boolean; folder: string }>
        configure: (patch: { folder?: string; password?: string; autoSync?: boolean }) => Promise<SyncActionResult>
        forget: () => Promise<SyncActionResult>
        push: (bundleJson: string) => Promise<SyncActionResult>
        pull: () => Promise<SyncActionResult>
        markSynced: (updatedAtMs: number, bundleJson: string) => Promise<SyncActionResult>
        hash: (bundleJson: string) => Promise<string>
      }
      rpc: {
        getStatus: () => Promise<RpcStatusView | null>
        updateConfig: (patch: Partial<RpcConfig>) => Promise<RpcStatusView | null>
        toggle: (enabled?: boolean) => Promise<RpcStatusView | null>
        restart: () => Promise<RpcStatusView | null>
        fetchAppInfo: (appId: string) => Promise<RpcAppInfo>
        resolveImageUrl?: (url: string) => Promise<string>
        resolveImageUrlDetailed?: (url: string) => Promise<ResolvedRpcImageResult>
        pickAndUploadImage?: () => Promise<RpcUploadImageResult>
        syncContext: (ctx: RpcPlaybackContext) => void
        onStatus: (cb: (status: RpcStatusView) => void) => () => void
      }
      system: {
        getTelemetry: () => Promise<ElectronTelemetry>
      }
    }
  }
}
