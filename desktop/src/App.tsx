import { Suspense, lazy } from 'react'
import { HashRouter, Navigate, Route, Routes } from 'react-router-dom'
import { EchoProvider } from '@/context/EchoContext'
import { DashboardLayout } from '@/components/layout/DashboardLayout'
import { GlobalHelpTooltip } from '@/components/ui/GlobalHelpTooltip'
import { OverviewPage } from '@/pages/OverviewPage'
import { MusicCardOverlayPage } from '@/pages/MusicCardOverlayPage'
import { FloatingLyricsOverlayPage } from '@/pages/FloatingLyricsOverlayPage'

const LyricsPage = lazy(() => import('@/pages/LyricsPage').then((m) => ({ default: m.LyricsPage })))
const WrappedPage = lazy(() => import('@/pages/WrappedPage').then((m) => ({ default: m.WrappedPage })))
const ChatPage = lazy(() => import('@/pages/ChatPage').then((m) => ({ default: m.ChatPage })))
const StaffLogsPage = lazy(() =>
  import('@/pages/StaffLogsPage').then((m) => ({ default: m.StaffLogsPage })),
)
const ProfilePage = lazy(() => import('@/pages/ProfilePage').then((m) => ({ default: m.ProfilePage })))
const AppearancePage = lazy(() =>
  import('@/pages/AppearancePage').then((m) => ({ default: m.AppearancePage })),
)
const RpcPage = lazy(() => import('@/pages/RpcPage').then((m) => ({ default: m.RpcPage })))
const StatusPanelPage = lazy(() =>
  import('@/pages/StatusPanelPage').then((m) => ({ default: m.StatusPanelPage })),
)
const ClonerPage = lazy(() =>
  import('@/pages/ClonerPage').then((m) => ({ default: m.ClonerPage })),
)
const MonitorPage = lazy(() =>
  import('@/pages/MonitorPage').then((m) => ({ default: m.MonitorPage })),
)
const PackagePage = lazy(() =>
  import('@/pages/PackagePage').then((m) => ({ default: m.PackagePage })),
)
const AccountsPage = lazy(() => import('@/pages/AccountsPage').then((m) => ({ default: m.AccountsPage })))
const SettingsPage = lazy(() => import('@/pages/SettingsPage').then((m) => ({ default: m.SettingsPage })))
const LogsPage = lazy(() => import('@/pages/LogsPage').then((m) => ({ default: m.LogsPage })))
const DevLabPage = lazy(() => import('@/pages/DevLabPage').then((m) => ({ default: m.DevLabPage })))

function PageFallback() {
  return (
    <div className="flex h-48 items-center justify-center">
      <div className="h-6 w-6 animate-spin rounded-full border-2 border-neutral-800 border-t-emerald-500" />
    </div>
  )
}

export function App() {
  const hash = typeof window !== 'undefined' ? window.location.hash : ''
  const isMusicCardWindow = hash.startsWith('#/music-card')
  const isMusicLyricsWindow = hash.startsWith('#/music-lyrics')

  if (isMusicCardWindow) {
    return (
      <HashRouter>
        <Routes>
          <Route path="/music-card" element={<MusicCardOverlayPage />} />
          <Route path="*" element={<MusicCardOverlayPage />} />
        </Routes>
      </HashRouter>
    )
  }

  if (isMusicLyricsWindow) {
    return (
      <HashRouter>
        <Routes>
          <Route path="/music-lyrics" element={<FloatingLyricsOverlayPage />} />
          <Route path="*" element={<FloatingLyricsOverlayPage />} />
        </Routes>
      </HashRouter>
    )
  }

  return (
    <EchoProvider>
      <HashRouter>
        <Suspense fallback={<PageFallback />}>
            <Routes>
              <Route element={<DashboardLayout />}>
                <Route path="/" element={<OverviewPage />} />
                <Route path="/letras" element={<LyricsPage />} />
                <Route path="/wrapped" element={<WrappedPage />} />
                <Route path="/chat" element={<ChatPage />} />
                <Route path="/staff-logs" element={<StaffLogsPage />} />
                <Route path="/perfil" element={<ProfilePage />} />
                <Route path="/aparencia" element={<AppearancePage />} />
                <Route path="/rpc" element={<RpcPage />} />
                <Route path="/clonagem" element={<ClonerPage />} />
                <Route path="/monitor" element={<MonitorPage />} />
                <Route path="/pacote" element={<PackagePage />} />
                <Route path="/status" element={<StatusPanelPage />} />
                <Route path="/contas" element={<AccountsPage />} />
                <Route path="/configuracoes" element={<SettingsPage />} />
                <Route path="/logs" element={<LogsPage />} />
                <Route path="/dev-lab" element={<DevLabPage />} />
                <Route path="*" element={<Navigate to="/" replace />} />
              </Route>
            </Routes>
          </Suspense>
      </HashRouter>
      <GlobalHelpTooltip />
    </EchoProvider>
  )
}
