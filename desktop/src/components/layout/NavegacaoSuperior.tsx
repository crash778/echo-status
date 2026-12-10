import { useEffect, useState } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { ChevronRight, DownloadCloud, Eye, EyeOff, Lock, Minimize2, Minus, PictureInPicture2, Search, Square, X } from 'lucide-react'
import { useEcho } from '@/context/EchoContext'

export function NavegacaoSuperior() {
  const location = useLocation()
  const navigate = useNavigate()
  const { state, lockSession, t, lang, updateState, streamerMode, toggleStreamerMode, notify } = useEcho()
  const [maximized, setMaximized] = useState(false)

  useEffect(() => {
    void window.electronAPI.window.isMaximized().then(setMaximized)
    return window.electronAPI.window.onMaximizeChange(setMaximized)
  }, [])

  const pageTitle = t.routes[location.pathname] ?? 'EchoStatus'

  const statusPill = !state?.activeAccount
    ? { dot: 'bg-neutral-500', text: t.topbar.noAccount, badge: 'border-white/10 bg-white/5 text-neutral-400' }
    : state.paused
      ? { dot: 'bg-amber-400', text: t.topbar.paused, badge: 'border-amber-500/30 bg-amber-500/10 text-amber-300' }
      : state.discordConnected
        ? {
            dot: 'bg-emerald-400',
            text: state.isPlaying ? t.topbar.syncing : t.topbar.online,
            badge: 'border-emerald-500/30 bg-emerald-500/10 text-emerald-300',
          }
        : { dot: 'bg-red-400', text: t.topbar.disconnected, badge: 'border-red-500/30 bg-red-500/10 text-red-300' }

  return (
    <header className="app-drag sticky top-0 z-20 flex h-14 shrink-0 items-center justify-between border-b border-white/10 bg-black/75 px-5 backdrop-blur-md">
      {/* Breadcrumbs */}
      <div className="flex items-center gap-2 text-xs">
        <span className="font-medium text-neutral-500">EchoStatus</span>
        <ChevronRight size={13} className="text-neutral-600" />
        <span className="font-semibold text-white">{pageTitle}</span>
      </div>

      {/* Controles direitos */}
      <div className="app-no-drag flex items-center gap-2">
        <button
          type="button"
          onClick={() => window.dispatchEvent(new Event('open-command-palette'))}
          data-help={t.help.topSearch}
          className="hidden sm:flex items-center gap-2 rounded-xl border border-white/10 bg-white/[0.04] px-3 py-1.5 text-xs text-neutral-400 transition-all hover:border-white/20 hover:bg-white/[0.08] hover:text-white"
        >
          <Search size={13} />
          <span>{t.topbar.search}</span>
          <kbd className="rounded border border-white/10 bg-black/60 px-1.5 py-0.5 font-mono-geist text-[10px] text-neutral-400">
            Ctrl K
          </kbd>
        </button>

        {/* Pill UID Logado */}
        {state?.currentUser && state.currentUser.uid >= 0 && (
          <div
            title={`${state.currentUser.username} (${state.currentUser.email})`}
            className="streamer-sensitive hidden sm:flex items-center gap-1.5 rounded-full border border-violet-400/35 bg-violet-500/15 px-2.5 py-1 font-mono-geist text-[11px] font-semibold text-violet-200"
          >
            <span>UID #{state.currentUser.uid}</span>
          </div>
        )}

        {/* Pill Online / Status */}
        <div
          data-help={t.help.topStatusPill}
          className={`flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium ${statusPill.badge}`}
        >
          <span className={`h-1.5 w-1.5 rounded-full ${statusPill.dot}`} />
          <span>{statusPill.text}</span>
        </div>

        {(updateState?.phase === 'downloading' || updateState?.phase === 'ready') && (
          <button
            type="button"
            onClick={() => navigate('/configuracoes')}
            data-help={t.help.navSettings}
            className="flex h-8 items-center gap-1.5 rounded-lg border border-emerald-500/40 bg-emerald-500/15 px-2.5 text-[11px] font-medium text-emerald-300 transition-colors hover:bg-emerald-500/25"
          >
            <DownloadCloud size={13} />
            <span>
              {updateState.phase === 'downloading'
                ? `${updateState.progress}%`
                : `v${updateState.latestVersion}`}
            </span>
          </button>
        )}

        {/* Modo Streamer (Privacidade em 1 clique) */}
        <button
          type="button"
          onClick={() => {
            const next = !streamerMode
            toggleStreamerMode()
            notify(
              lang === 'en'
                ? next ? 'Streamer Mode ON (sensitive data hidden)' : 'Streamer Mode OFF'
                : next ? 'Modo Streamer ATIVO (dados sensíveis ocultos)' : 'Modo Streamer DESATIVADO',
              'info',
            )
          }}
          data-help={
            lang === 'en'
              ? 'Toggle Streamer Mode: blurs Discord IDs, handles, tokens and accounts'
              : 'Modo Streamer: oculta @users, IDs, tokens e contas sensíveis em 1 clique'
          }
          className={`flex h-8 items-center gap-1.5 rounded-lg border px-2 text-[11px] font-medium transition-colors ${
            streamerMode
              ? 'border-violet-400/55 bg-violet-500/20 text-violet-200'
              : 'border-white/10 bg-white/[0.04] text-neutral-400 hover:bg-white/10 hover:text-white'
          }`}
        >
          {streamerMode ? <EyeOff size={13} /> : <Eye size={13} />}
          <span className="hidden md:inline">{lang === 'en' ? 'Privacy' : 'Streamer'}</span>
        </button>

        {/* Bloquear */}
        <button
          type="button"
          onClick={() => void lockSession()}
          data-help={t.help.topLock}
          className="flex h-8 w-8 items-center justify-center rounded-lg text-neutral-400 transition-colors hover:bg-white/10 hover:text-white"
        >
          <Lock size={14} />
        </button>

        {/* Ocultar na Bandeja */}
        <button
          type="button"
          onClick={() => void window.electronAPI.window.hideToTray()}
          data-help={t.help.topTray}
          className="flex h-8 w-8 items-center justify-center rounded-lg text-neutral-400 transition-colors hover:bg-white/10 hover:text-white"
        >
          <PictureInPicture2 size={14} />
        </button>

        <div className="mx-1 h-4 w-px bg-white/10" />

        {/* Min / Max / Close */}
        <button
          type="button"
          onClick={() => void window.electronAPI.window.minimize()}
          aria-label={t.topbar.minimize}
          data-help={t.help.topMinimize}
          className="flex h-8 w-8 items-center justify-center rounded-lg text-neutral-400 transition-colors hover:bg-white/10 hover:text-white"
        >
          <Minus size={15} />
        </button>
        <button
          type="button"
          onClick={() => void window.electronAPI.window.maximize().then(setMaximized)}
          aria-label={t.topbar.maximize}
          data-help={t.help.topMaximize}
          className="flex h-8 w-8 items-center justify-center rounded-lg text-neutral-400 transition-colors hover:bg-white/10 hover:text-white"
        >
          {maximized ? <Minimize2 size={13} /> : <Square size={13} />}
        </button>
        <button
          type="button"
          onClick={() => void window.electronAPI.window.close()}
          aria-label={t.topbar.closeCompletely}
          data-help={t.help.topClose}
          className="flex h-8 w-8 items-center justify-center rounded-lg text-neutral-400 transition-colors hover:bg-red-500/20 hover:text-red-400"
        >
          <X size={15} />
        </button>
      </div>
    </header>
  )
}
