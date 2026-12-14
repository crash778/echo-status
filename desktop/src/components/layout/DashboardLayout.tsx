import { useEffect, useState } from 'react'
import { Outlet, useLocation } from 'react-router-dom'
import { DownloadCloud, Megaphone, X } from 'lucide-react'
import { useEcho } from '@/context/EchoContext'
import { api } from '@/lib/api'
import { AccountPickerModal } from '@/components/layout/AccountPickerModal'
import { CommandPalette } from '@/components/layout/CommandPalette'
import { DevAccessGateScreen } from '@/components/layout/DevAccessGateScreen'
import { FundoBloom } from '@/components/layout/FundoBloom'
import { LoginGateScreen } from '@/components/layout/LoginGateScreen'
import { LyricsFoundChatBox } from '@/components/layout/LyricsFoundChatBox'
import { LyricsNotFoundModal } from '@/components/layout/LyricsNotFoundModal'
import { NavegacaoSuperior } from '@/components/layout/NavegacaoSuperior'
import { RoleBadge } from '@/components/ui/RoleBadge'
import { Sidebar } from '@/components/layout/Sidebar'

const DISMISSED_ANN_KEY = 'echo.dismissedAnnouncement'
const DISMISSED_UPDATE_KEY = 'echo.dismissedUpdateVersion'

function readDismissed(key: string): string {
  try {
    return window.localStorage.getItem(key) || ''
  } catch {
    return ''
  }
}

function writeDismissed(key: string, value: string): void {
  try {
    window.localStorage.setItem(key, value)
  } catch {
    // localStorage indisponivel: fica dispensado so nesta sessao
  }
}

// Um anuncio novo (id, horario ou texto diferente) volta a aparecer; o mesmo anuncio fica fechado entre reinicios.
function buildAnnouncementKey(ann?: { id?: string; sentAtMs?: number; text?: string } | null): string {
  if (!ann) return ''
  return `${ann.id || ''}|${ann.sentAtMs || 0}|${(ann.text || '').slice(0, 64)}`
}

export function DashboardLayout() {
  const { booting, authenticated, state, t, updateState, refreshState, applyAndRestartUpdate } = useEcho()
  const location = useLocation()
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false)
  const [dismissedVersion, setDismissedVersion] = useState(() => readDismissed(DISMISSED_UPDATE_KEY))
  const [dismissedAnnId, setDismissedAnnId] = useState(() => readDismissed(DISMISSED_ANN_KEY))
  const announcementKey = buildAnnouncementKey(state?.chat?.announcement)
  const isAnnouncementDismissed = Boolean(
    announcementKey &&
      (dismissedAnnId === announcementKey ||
        (state?.chat?.dismissedAnnouncementKeys || []).includes(announcementKey)),
  )

  const activeAccount = state?.accounts.find(
    (a) => state.activeAccount && a.name.toLowerCase() === state.activeAccount.toLowerCase(),
  )

  useEffect(() => {
    if (!authenticated || !state) return
    window.electronAPI?.rpc?.syncContext({
      isPlaying: Boolean(state.isPlaying),
      paused: Boolean(state.paused),
      trackName: state.trackName || '',
      artistName: state.artistName || '',
      albumName: state.albumName || '',
      currentLyric: state.currentLyric || '',
      progressMs: Number(state.progressMs || 0),
      durationMs: Number(state.durationMs || 0),
      currentPage: location.pathname,
      avatarUrl: activeAccount?.avatarUrl || activeAccount?.discordAvatarUrl || '',
      username: activeAccount?.globalName || activeAccount?.username || state.activeAccount || '',
      useGameRpc: Boolean(state.gameAutoRpcSwitch),
      activeGame: state.activeGame || null,
    })
  }, [
    authenticated,
    state?.isPlaying,
    state?.paused,
    state?.trackName,
    state?.artistName,
    state?.albumName,
    state?.currentLyric,
    state?.progressMs,
    state?.durationMs,
    state?.gameAutoRpcSwitch,
    state?.activeGame?.detected,
    state?.activeGame?.displayName,
    state?.activeGame?.rpcDetails,
    state?.activeGame?.rpcState,
    location.pathname,
    activeAccount?.avatarUrl,
    activeAccount?.discordAvatarUrl,
    activeAccount?.globalName,
    activeAccount?.username,
    state?.activeAccount,
  ])

  useEffect(() => {
    if (!authenticated || !state) return
    window.electronAPI?.musicOverlay?.syncState({
      trackId: state.currentTrackId || '',
      isPlaying: Boolean(state.isPlaying),
      trackName: state.trackName || '',
      artistName: state.artistName || '',
      albumName: state.albumName || '',
      sourceApp: state.sourceApp || '',
      currentLyric: state.currentLyric || '',
      nextLyric: state.nextLyric || '',
      lyrics: state.lyrics || [],
      progressMs: Number(state.progressMs || 0),
      durationMs: Number(state.durationMs || 0),
      capturedAtMs: Number(state.stateTimestampMs || Date.now()),
      accentHex: state.config?.AccentHex || '#10B981',
      gameDetected: Boolean(state.activeGame?.detected),
      activeGameName: state.activeGame?.displayName || '',
    })
  }, [
    authenticated,
    state?.currentTrackId,
    state?.isPlaying,
    state?.trackName,
    state?.artistName,
    state?.albumName,
    state?.sourceApp,
    state?.currentLyric,
    state?.nextLyric,
    state?.lyrics,
    state?.progressMs,
    state?.durationMs,
    state?.stateTimestampMs,
    state?.config?.AccentHex,
    state?.activeGame?.detected,
    state?.activeGame?.displayName,
  ])

  if (booting) {
    return (
      <div className="flex h-screen w-screen flex-col items-center justify-center gap-4 bg-black text-neutral-400">
        <div className="h-9 w-9 animate-spin rounded-full border-2 border-neutral-800 border-t-emerald-500" />
        <span className="text-xs tracking-wide">{t.loading.connecting}</span>
      </div>
    )
  }

  if (!authenticated) {
    return <LoginGateScreen />
  }

  if (state?.isDevBuild && !state?.hasDevAccess) {
    return <DevAccessGateScreen />
  }

  return (
    <div className="relative flex h-screen w-screen overflow-hidden bg-black text-white">
      <FundoBloom />
      <Sidebar
        collapsed={sidebarCollapsed}
        onToggleCollapse={() => setSidebarCollapsed((v) => !v)}
      />

      <div
        className={`relative z-10 flex flex-1 flex-col overflow-hidden transition-all duration-300 ease-out ${
          sidebarCollapsed ? 'ml-[72px]' : 'ml-64'
        }`}
      >
        <NavegacaoSuperior />
        {state?.chat?.announcement?.active &&
          state.chat.announcement.text &&
          !isAnnouncementDismissed && (
            <div className="flex items-center justify-between gap-3 border-b border-amber-400/35 bg-gradient-to-r from-amber-500/18 via-blue-500/12 to-black/75 px-6 py-2 text-xs text-white shadow-sm animate-in fade-in-0 duration-200">
              <div className="flex flex-wrap items-center gap-2 min-w-0">
                <span className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-lg border border-amber-400/45 bg-amber-500/20 text-amber-300">
                  <Megaphone size={13} />
                </span>
                <RoleBadge role={state.chat.announcement.authorRole} />
                <span className="font-semibold text-amber-200 shrink-0">
                  {state.chat.announcement.authorName || 'Staff'}:
                </span>
                <span className="text-neutral-100 break-words">
                  {state.chat.announcement.text}
                </span>
              </div>
              <button
                type="button"
                onClick={() => {
                  setDismissedAnnId(announcementKey)
                  writeDismissed(DISMISSED_ANN_KEY, announcementKey)
                  void api.dismissChatAnnouncement(announcementKey).then(() => refreshState()).catch(() => {})
                }}
                className="shrink-0 rounded-lg p-1 text-neutral-300 hover:bg-white/10 hover:text-white"
                title="Fechar aviso"
              >
                <X size={14} />
              </button>
            </div>
          )}
        {updateState?.phase === 'ready' && dismissedVersion !== updateState.latestVersion && (
          <div className="flex items-center justify-between gap-3 border-b border-emerald-500/30 bg-emerald-500/10 px-6 py-2 text-xs text-emerald-200">
            <div className="flex items-center gap-2">
              <DownloadCloud size={15} className="shrink-0 text-emerald-400" />
              <span>{t.settings.updateReadyBanner(updateState.latestVersion)}</span>
            </div>
            <div className="flex items-center gap-2 shrink-0">
              {updateState.canApply && (
                <button
                  type="button"
                  onClick={() => void applyAndRestartUpdate()}
                  className="rounded-lg border border-emerald-400/50 bg-emerald-500/20 px-3 py-1 text-[11px] font-semibold text-white hover:bg-emerald-500/35 transition-colors"
                >
                  {t.settings.updateRestartShort}
                </button>
              )}
              <button
                type="button"
                onClick={() => {
                  setDismissedVersion(updateState.latestVersion)
                  writeDismissed(DISMISSED_UPDATE_KEY, updateState.latestVersion)
                }}
                className="rounded-lg p-1 text-emerald-300/70 hover:bg-white/10 hover:text-white"
              >
                <X size={14} />
              </button>
            </div>
          </div>
        )}
        <main className="flex-1 overflow-y-auto px-6 py-6">
          <div key={location.pathname} className="mx-auto max-w-6xl animate-page-in">
            <Outlet />
          </div>
        </main>
      </div>

      <AccountPickerModal />
      <LyricsNotFoundModal />
      <LyricsFoundChatBox />
      <CommandPalette />
    </div>
  )
}
