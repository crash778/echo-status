import type {
  AccountItem,
  AudioAiStatus,
  AuthServerStatus,
  AuthUserInfo,
  BackendMetrics,
  CallMonitorStatus,
  ChangelogEntry,
  ChatMessageItem,
  ChatRtcSignalItem,
  ChatSummary,
  CloneServerStatus,
  ClearDmStatus,
  DiscordGuildItem,
  EchoState,
  GameDetectorStatus,
  InspectedUserProfile,
  InviteRecord,
  LeaveGuildsStatus,
  LyricSearchCandidate,
  MailConfigSummary,
  PackageAnalyzeStatus,
  PackageStats,
  PlayHistoryItem,
  SavedPackageMeta,
  ScrapedMediaItem,
  ThemeConfig,
  WrappedArtistItem,
  WrappedGameItem,
} from '@/types/echo'

async function call<T>(method: string, path: string, body?: unknown) {
  return window.electronAPI.bridge.request<T>(method, path, body)
}

export interface AuthFlowResponse {
  ok: boolean
  authenticated?: boolean
  verificationRequired?: boolean
  hwidChanged?: boolean
  hwidMismatch?: boolean
  attemptsExhausted?: boolean
  challengeId?: string
  maskedEmail?: string
  expiresInSec?: number
  retryAfterSeconds?: number
  devPreviewCode?: string
  welcomeMessage?: string
  error?: string
  user?: AuthUserInfo
  accounts?: AccountItem[]
}

export const api = {
  authStatus: () =>
    call<{
      ok: boolean
      authenticated: boolean
      isDevBuild?: boolean
      trustExists: boolean
      rememberExists?: boolean
      hwidPreview?: string
      ownerDiscord?: string
      currentUser?: AuthUserInfo | null
      serverStatus?: AuthServerStatus
    }>('GET', '/api/auth/status'),

  setAuthServerUrl: (serverUrl: string) =>
    call<{ ok: boolean; serverUrl: string; serverStatus: AuthServerStatus }>(
      'POST',
      '/api/auth/server-url',
      { serverUrl },
    ),

  bootstrapOwner: (payload: {
    username: string
    email: string
    password: string
    rememberMe?: boolean
  }) => call<AuthFlowResponse>('POST', '/api/auth/bootstrap-owner', payload),

  login: (login: string, password: string, rememberMe = false) =>
    call<AuthFlowResponse>('POST', '/api/auth/login', { login, username: login, password, rememberMe }),

  register: (payload: {
    username: string
    email: string
    password: string
    inviteCode: string
    rememberMe?: boolean
  }) => call<AuthFlowResponse>('POST', '/api/auth/register', payload),

  verifyEmailCode: (payload: { challengeId: string; code: string; rememberMe?: boolean }) =>
    call<AuthFlowResponse>('POST', '/api/auth/verify-code', payload),

  resendVerificationCode: (challengeId: string) =>
    call<AuthFlowResponse>('POST', '/api/auth/resend-code', { challengeId }),

  lock: () => call<{ ok: boolean; authenticated: boolean }>('POST', '/api/auth/lock'),

  logout: () => call<{ ok: boolean; authenticated: boolean }>('POST', '/api/auth/logout'),

  getAdminOverview: () =>
    call<{
      ok: boolean
      nextUid?: number
      users?: AuthUserInfo[]
      invites?: InviteRecord[]
      mail?: MailConfigSummary
      error?: string
    }>('GET', '/api/admin/overview'),

  createAdminInvite: (label: string, maxUses: number) =>
    call<{ ok: boolean; invite?: InviteRecord; error?: string }>('POST', '/api/admin/invites', {
      label,
      maxUses,
    }),

  revokeAdminInvite: (code: string) =>
    call<{ ok: boolean; invite?: InviteRecord; error?: string }>('POST', '/api/admin/invites/revoke', {
      code,
    }),

  updateAdminUser: (payload: {
    targetUid: number
    newUid?: number | string
    newUsername?: string
    newRole?: string
    newRoles?: string[]
    swapIfTaken?: boolean
    revokeHwid?: boolean
  }) =>
    call<{ ok: boolean; user?: AuthUserInfo; users?: AuthUserInfo[]; error?: string }>(
      'POST',
      '/api/admin/users/update',
      payload,
    ),

  bulkUpdateAdminRoles: (payload: {
    targetUids: number[]
    roles: string[]
    mode?: 'set' | 'add' | 'remove'
  }) =>
    call<{ ok: boolean; updatedCount?: number; users?: AuthUserInfo[]; error?: string }>(
      'POST',
      '/api/admin/users/bulk-roles',
      payload,
    ),

  updateAdminMailSettings: (payload: Record<string, unknown>) =>
    call<{ ok: boolean; mail?: MailConfigSummary; error?: string }>('POST', '/api/admin/mail-settings', payload),

  sendAdminTestEmail: (to: string) =>
    call<{ ok: boolean; error?: string }>('POST', '/api/admin/mail-test', { to }),

  getState: () => call<EchoState>('GET', '/api/state'),

  togglePause: () => call<{ ok: boolean; paused: boolean }>('POST', '/api/playback/toggle-pause'),

  clearStatus: () => call<{ ok: boolean }>('POST', '/api/playback/clear-status'),

  resync: () => call<{ ok: boolean }>('POST', '/api/playback/resync'),

  searchLyrics: (trackName: string, artistName: string, durationMs?: number) =>
    call<{ ok: boolean; candidates: LyricSearchCandidate[]; error?: string }>(
      'POST',
      '/api/lyrics/search',
      { trackName, artistName, durationMs },
    ),

  saveCustomLyrics: (payload: {
    trackId?: string
    trackName?: string
    artistName?: string
    source?: string
    syncedLyrics?: string
    plainLyrics?: string
    rawText?: string
    remove?: boolean
  }) =>
    call<{
      ok: boolean
      trackId?: string
      isSynced?: boolean
      lineCount?: number
      removed?: boolean
      error?: string
    }>('POST', '/api/lyrics/custom', payload),

  getAccounts: () =>
    call<{ ok: boolean; activeAccount: string; accounts: AccountItem[] }>('GET', '/api/accounts'),

  selectAccount: (name: string) =>
    call<{
      ok: boolean
      activeAccount: string
      discordConnected: boolean
      discordState: string
      error?: string
    }>('POST', '/api/accounts/select', { name }),

  registerAccount: (name: string, token: string, autoSelect = true) =>
    call<{
      ok: boolean
      activeAccount?: string
      account?: AccountItem
      accounts?: AccountItem[]
      error?: string
    }>('POST', '/api/accounts/register', { name, token, autoSelect }),

  removeAccount: (name: string) =>
    call<{ ok: boolean; activeAccount: string; accounts: AccountItem[]; error?: string }>(
      'DELETE',
      `/api/accounts?name=${encodeURIComponent(name)}`,
    ),

  updateProfile: (payload: {
    accountName?: string
    profileMode?: 'discord' | 'custom'
    customDisplayName?: string
    customHandle?: string
    customAvatarDataUrl?: string
    customBannerDataUrl?: string
    customBannerColor?: string
    customBio?: string
    resetCustom?: boolean
  }) =>
    call<{ ok: boolean; accounts?: AccountItem[]; error?: string }>(
      'POST',
      '/api/accounts/profile',
      payload,
    ),

  refreshProfile: () =>
    call<{ ok: boolean; accounts?: AccountItem[]; error?: string }>(
      'POST',
      '/api/accounts/profile/refresh',
    ),

  updateConfig: (patch: Partial<ThemeConfig> & { startupEnabled?: boolean }) =>
    call<{ ok: boolean; error?: string; config: ThemeConfig; startupEnabled: boolean }>(
      'POST',
      '/api/config',
      patch,
    ),

  applyPreset: (preset: string) =>
    call<{ ok: boolean; config: ThemeConfig }>('POST', '/api/config/preset', { preset }),

  getChangelog: () => call<{ ok: boolean; entries: ChangelogEntry[] }>('GET', '/api/changelog'),

  getErrorLogs: () =>
    call<{ ok: boolean; path: string; lines: string[] }>('GET', '/api/logs/errors'),

  clearErrorLogs: () => call<{ ok: boolean; error?: string }>('DELETE', '/api/logs/errors'),

  getPlayHistory: () =>
    call<{
      ok: boolean
      totalPlays: number
      totalUniqueTracks: number
      totalUniqueArtists?: number
      totalListeningMs?: number
      totalGameMs?: number
      items: PlayHistoryItem[]
      topTracks?: PlayHistoryItem[]
      topArtists?: WrappedArtistItem[]
      topGames?: WrappedGameItem[]
    }>('GET', '/api/playhistory'),

  removePlayHistoryTrack: (trackId: string, purgeNonMusic = false) =>
    call<{ ok: boolean; removedCount: number }>(
      'DELETE',
      purgeNonMusic
        ? '/api/playhistory?purge=1'
        : `/api/playhistory?trackId=${encodeURIComponent(trackId)}`,
    ),

  removePlayHistoryArtist: (artistName: string) =>
    call<{ ok: boolean; removedCount: number }>(
      'DELETE',
      `/api/playhistory?artist=${encodeURIComponent(artistName)}`,
    ),

  getAiStatus: () => call<{ ok: boolean; aiStatus: AudioAiStatus }>('GET', '/api/ai/status'),

  installAiWhisper: (modelSize?: string) =>
    call<{ ok: boolean; aiStatus: AudioAiStatus }>('POST', '/api/ai/install', { modelSize }),

  updateAiConfig: (payload: {
    autoListenMissingLyrics?: boolean
    modelSize?: string
    languageHint?: string
    engineMode?: string
    cloudProvider?: string
    cloudApiKey?: string
    clearCloudKey?: boolean
  }) => call<{ ok: boolean; aiStatus: AudioAiStatus }>('POST', '/api/ai/config', payload),

  startAiListen: (payload?: {
    trackId?: string
    trackName?: string
    artistName?: string
    durationMs?: number
  }) => call<{ ok: boolean; aiStatus: AudioAiStatus }>('POST', '/api/ai/listen/start', payload ?? {}),

  analyzeAiNow: () => call<{ ok: boolean; aiStatus: AudioAiStatus }>('POST', '/api/ai/listen/analyze'),

  stopAiListen: () => call<{ ok: boolean; aiStatus: AudioAiStatus }>('POST', '/api/ai/listen/stop'),

  dismissAiFoundNotice: (id: string) =>
    call<{ ok: boolean }>('POST', '/api/ai/found-notice/dismiss', { id }),

  openCmd: () => call<{ ok: boolean }>('POST', '/api/app/open-cmd'),

  shutdown: () => call<{ ok: boolean }>('POST', '/api/app/shutdown'),

  getChatMessages: (markRead = true) =>
    call<ChatSummary & { ok: boolean; messages: ChatMessageItem[]; error?: string }>(
      'GET',
      `/api/chat/messages?read=${markRead ? '1' : '0'}`,
    ),

  sendChatMessage: (text: string) =>
    call<{ ok: boolean; message?: ChatMessageItem; error?: string }>('POST', '/api/chat/send', {
      text,
    }),

  executeChatCommand: (command: string) =>
    call<ChatSummary & { ok: boolean; handled?: boolean; clearLocalOnly?: boolean; notice?: string; error?: string }>(
      'POST',
      '/api/chat/command',
      { command },
    ),

  clearChatLocal: () =>
    call<ChatSummary & { ok: boolean; error?: string }>('POST', '/api/chat/local-clear'),

  updateChatConfig: (payload: {
    roomCode?: string
    password?: string
    relayBaseUrl?: string
    nickname?: string
    shareNowPlaying?: boolean
  }) => call<ChatSummary & { ok: boolean; error?: string }>('POST', '/api/chat/config', payload),

  markChatRead: () => call<{ ok: boolean }>('POST', '/api/chat/mark-read'),

  dismissChatAnnouncement: (key: string) =>
    call<{ ok: boolean; dismissedAnnouncementKeys?: string[] }>('POST', '/api/chat/dismiss-announcement', { key }),

  moderateChat: (payload: {
    action: string
    targetSenderId?: string
    value?: string
    reason?: string
  }) => call<ChatSummary & { ok: boolean; error?: string }>('POST', '/api/chat/mod', payload),

  sendChatPresence: (isSharingScreen: boolean, shareTitle?: string) =>
    call<ChatSummary & { ok: boolean; error?: string }>('POST', '/api/chat/presence', {
      isSharingScreen,
      shareTitle,
    }),

  updateVoicePresence: (inVoiceCall: boolean, voiceMuted: boolean) =>
    call<ChatSummary & { ok: boolean; error?: string }>('POST', '/api/chat/presence', {
      inVoiceCall,
      voiceMuted,
    }),

  sendChatVoice: (mediaData: string, durationMs: number) =>
    call<{ ok: boolean; message?: ChatMessageItem; error?: string }>('POST', '/api/chat/voice', {
      mediaData,
      durationMs,
    }),

  sendChatSfx: (soundId: string, label: string, audioData?: string) =>
    call<{ ok: boolean; message?: ChatMessageItem; error?: string }>('POST', '/api/chat/sfx', {
      soundId,
      label,
      audioData,
    }),

  sendRtcSignal: (toSenderId: string, signalType: string, payloadJson: string) =>
    call<{ ok: boolean; error?: string }>('POST', '/api/chat/rtc/signal', {
      toSenderId,
      signalType,
      payloadJson,
    }),

  drainRtcSignals: () =>
    call<{ ok: boolean; signals: ChatRtcSignalItem[] }>('GET', '/api/chat/rtc/signals'),

  getMetrics: () => call<BackendMetrics>('GET', '/api/metrics'),

  listDiscordGuilds: () =>
    call<{ ok: boolean; guilds: DiscordGuildItem[]; error?: string }>('GET', '/api/discord/guilds'),

  createDiscordGuild: (name: string) =>
    call<{ ok: boolean; guild: DiscordGuildItem; error?: string }>('POST', '/api/discord/guilds/create', {
      name,
    }),

  startCloneServer: (payload: {
    sourceGuildId: string
    targetGuildId: string
    cloneBasics: boolean
    cloneRoles: boolean
    cloneChannels: boolean
    cloneEmojis: boolean
    cloneStickers: boolean
  }) => call<{ ok: boolean; status: CloneServerStatus; error?: string }>('POST', '/api/discord/clone-server', payload),

  getCloneServerStatus: () =>
    call<{ ok: boolean; status: CloneServerStatus }>('GET', '/api/discord/clone-server/status'),

  cancelCloneServer: () =>
    call<{ ok: boolean; cancelled: boolean; status: CloneServerStatus }>('POST', '/api/discord/clone-server/cancel'),

  inspectDiscordProfile: (userId: string) =>
    call<{ ok: boolean; profile: InspectedUserProfile; error?: string }>('POST', '/api/discord/profile/inspect', {
      userId,
    }),

  cloneDiscordProfile: (payload: {
    userId: string
    target: 'local' | 'discord'
    cloneDisplayName: boolean
    cloneAvatar: boolean
    cloneBanner: boolean
    cloneBannerColor: boolean
    cloneBio: boolean
  }) => call<{ ok: boolean; target: string; note?: string; error?: string }>('POST', '/api/discord/profile/clone', payload),

  scrapeServerMedia: (guildId: string) =>
    call<{
      ok: boolean
      guildName: string
      folderPath: string
      count: number
      items: ScrapedMediaItem[]
      error?: string
    }>('POST', '/api/discord/scrape-server-media', { guildId }),

  exportServerJson: (guildId: string) =>
    call<{
      ok: boolean
      guildName: string
      filePath: string
      rolesCount: number
      channelsCount: number
      emojisCount: number
      error?: string
    }>('POST', '/api/discord/export-server-json', { guildId }),

  backupChannelMessages: (channelId: string, maxMessages = 300) =>
    call<{
      ok: boolean
      channelName: string
      count: number
      jsonPath: string
      txtPath: string
      folderPath: string
      error?: string
    }>('POST', '/api/discord/backup-channel', { channelId, maxMessages }),

  startClearDm: (payload: {
    targetId: string
    afterUtcMs: number
    beforeUtcMs: number
    timeFilterLabel: string
    delayMs: number
    backupBeforeDelete: boolean
  }) => call<{ ok: boolean; status: ClearDmStatus; error?: string }>('POST', '/api/discord/clear-dm', payload),

  getClearDmStatus: () =>
    call<{ ok: boolean; status: ClearDmStatus }>('GET', '/api/discord/clear-dm/status'),

  cancelClearDm: () =>
    call<{ ok: boolean; cancelled: boolean; status: ClearDmStatus }>('POST', '/api/discord/clear-dm/cancel'),

  startLeaveGuilds: (guildIds: string[], delayMs = 900) =>
    call<{ ok: boolean; status: LeaveGuildsStatus; error?: string }>('POST', '/api/discord/leave-guilds', {
      guildIds,
      delayMs,
    }),

  getLeaveGuildsStatus: () =>
    call<{ ok: boolean; status: LeaveGuildsStatus }>('GET', '/api/discord/leave-guilds/status'),

  cancelLeaveGuilds: () =>
    call<{ ok: boolean; cancelled: boolean; status: LeaveGuildsStatus }>('POST', '/api/discord/leave-guilds/cancel'),

  openOutputFolder: (folderPath: string) =>
    call<{ ok: boolean; error?: string }>('POST', '/api/discord/open-folder', { folderPath }),

  getPttKeyState: (vk: number) =>
    call<{ ok: boolean; vk: number; pressed: boolean }>('GET', `/api/input/key-state?vk=${encodeURIComponent(String(vk))}`),

  getGamesConfig: () => call<GameDetectorStatus>('GET', '/api/games'),

  saveGamesConfig: (payload: {
    enabled?: boolean
    autoGameMode?: boolean
    autoRpcSwitch?: boolean
    addProcessName?: string
    addDisplayName?: string
    addRpcDetails?: string
    addRpcState?: string
    removeProcessName?: string
  }) => call<GameDetectorStatus>('POST', '/api/games', payload),

  analyzePackageZip: (zipPath: string, saveSnapshot = true) =>
    call<{ ok: boolean; status: PackageAnalyzeStatus; error?: string }>('POST', '/api/package/analyze', {
      zipPath,
      saveSnapshot,
    }),

  getPackageStatus: () => call<{ ok: boolean; status: PackageAnalyzeStatus }>('GET', '/api/package/status'),

  listSavedPackages: () => call<{ ok: boolean; items: SavedPackageMeta[] }>('GET', '/api/package/saved'),

  viewSavedPackage: (id: string) =>
    call<{ ok: boolean; stats: PackageStats; error?: string }>(
      'GET',
      `/api/package/saved/view?id=${encodeURIComponent(id)}`,
    ),

  deleteSavedPackage: (id: string) =>
    call<{ ok: boolean }>('DELETE', `/api/package/saved?id=${encodeURIComponent(id)}`),

  getMonitorStatus: () => call<CallMonitorStatus>('GET', '/api/monitor/status'),

  toggleMonitor: (enable: boolean, watchAll?: boolean) =>
    call<CallMonitorStatus>('POST', '/api/monitor/toggle', { enable, watchAll }),

  addMonitorTarget: (userId: string, label?: string, watchAll?: boolean) =>
    call<CallMonitorStatus>('POST', '/api/monitor/targets', { userId, label, watchAll }),

  removeMonitorTarget: (userId: string) =>
    call<CallMonitorStatus>('DELETE', `/api/monitor/targets?userId=${encodeURIComponent(userId)}`),

  clearMonitorHistory: () => call<CallMonitorStatus>('POST', '/api/monitor/clear'),

  sendMediaControl: (command: 'prev' | 'playpause' | 'next') =>
    call<{ ok: boolean; command: string }>('POST', '/api/media/control', { command }),

  getMediaPulse: () =>
    call<{
      ok: boolean
      active: boolean
      silent: boolean
      rms: number
      beat: number
      bass: number
      mid: number
      vocal: number
      flux: number
    }>('GET', '/api/media/pulse'),
}
