import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import {
  Activity,
  AlertTriangle,
  ArrowRight,
  BarChart3,
  Code2,
  Cpu,
  Disc3,
  Eraser,
  Gamepad2,
  Languages,
  Pause,
  PictureInPicture2,
  Play,
  Radio,
  RefreshCw,
  Shield,
  Terminal,
  Timer,
} from 'lucide-react'
import { api } from '@/lib/api'
import { localizeBackendText } from '@/lib/i18n'
import { formatListeningDuration } from '@/lib/formatDuration'
import { useEcho } from '@/context/EchoContext'

function formatMs(ms: number): string {
  const safe = Math.max(0, Math.floor(ms / 1000))
  const m = Math.floor(safe / 60)
  const s = safe % 60
  return `${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
}

function formatSec(sec: number): string {
  const m = Math.floor(sec / 60)
  const s = sec % 60
  return `${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
}

export function OverviewPage() {
  const { state, lang, t, refreshState, notify, setShowAccountPicker } = useEcho()
  const [wrappedStats, setWrappedStats] = useState<{
    totalListeningMs: number
    totalGameMs: number
    totalPlays: number
    topTrackTitle?: string
    topGameName?: string
  } | null>(null)

  useEffect(() => {
    let active = true
    const loadWrapped = async () => {
      try {
        const res = await api.getPlayHistory()
        if (!active || !res.ok || !res.data) return
        const topTrack = res.data.topTracks?.[0]
        const topGame = res.data.topGames?.[0]
        setWrappedStats({
          totalListeningMs: res.data.totalListeningMs ?? 0,
          totalGameMs: res.data.totalGameMs ?? 0,
          totalPlays: res.data.totalPlays ?? 0,
          topTrackTitle: topTrack ? topTrack.trackName || topTrack.trackId : undefined,
          topGameName: topGame?.gameName,
        })
      } catch {
        // ignore
      }
    }
    void loadWrapped()
    return () => {
      active = false
    }
  }, [state?.totalPlaysRecorded])

  const pct =
    state && state.durationMs > 0
      ? Math.max(0, Math.min(100, (state.progressMs / state.durationMs) * 100))
      : 0

  const togglePause = async () => {
    const res = await api.togglePause()
    if (res.ok) {
      notify(res.data.paused ? t.toasts.syncPaused : t.toasts.syncResumed, 'info')
      await refreshState()
    }
  }

  const clearExisting = async () => {
    const res = await api.clearStatus()
    if (res.ok && res.data.ok) {
      notify(t.toasts.statusCleared, 'ok')
      await refreshState()
    } else {
      notify(t.toasts.statusClearFail, 'error')
    }
  }

  const resync = async () => {
    await api.resync()
    notify(t.toasts.resyncDone, 'ok')
    await refreshState()
  }

  const toggleQuickConfig = async (field: 'EcoMode' | 'AutoTranslateLyrics') => {
    if (!state) return
    const nextVal = !state.config[field]
    const res = await api.updateConfig({ [field]: nextVal })
    if (res.ok) {
      notify(
        field === 'EcoMode'
          ? nextVal
            ? t.toasts.ecoOn
            : t.toasts.ecoOff
          : nextVal
            ? t.toasts.transOn
            : t.toasts.transOff,
        'ok',
      )
      await refreshState()
    }
  }

  const localizedLyricNote = localizeBackendText(state?.lyricSourceNote, lang)
  const localizedPauseNote = localizeBackendText(state?.pauseNote, lang)
  const myRole = (state?.chat?.myRole || '').toLowerCase()
  const authRole = (state?.currentUser?.role || '').toLowerCase()
  const canAccessDev = Boolean(
    state?.isRootOwner ||
      state?.hasDevAccess ||
      state?.currentUser?.uid === 0 ||
      state?.currentUser?.isOwner ||
      authRole === 'dev' ||
      authRole === 'dono',
  )
  const isStaff = Boolean(
    canAccessDev ||
      myRole === 'dono' ||
      myRole === 'adm' ||
      myRole === 'staff' ||
      authRole === 'adm' ||
      authRole === 'staff',
  )

  return (
    <div className="space-y-5">
      {/* Canal DEV / Staff Acesso Rápido no Topo */}
      {(canAccessDev || isStaff) && (
        <div
          className={`flex flex-wrap items-center justify-between gap-3 rounded-2xl border p-4 ${
            canAccessDev
              ? 'border-violet-500/45 bg-violet-500/12'
              : 'border-amber-500/35 bg-amber-500/10'
          }`}
        >
          <div className="flex items-start gap-3">
            {canAccessDev ? (
              <Code2 size={20} className="mt-0.5 shrink-0 text-violet-300" />
            ) : (
              <Shield size={20} className="mt-0.5 shrink-0 text-amber-300" />
            )}
            <div>
              <div className="text-sm font-bold text-white">
                {canAccessDev
                  ? lang === 'en'
                    ? state?.isDevBuild
                      ? 'EchoStatus DEV Build v2.8.1 Active'
                      : 'DEV Control Panel Unlocked'
                    : state?.isDevBuild
                      ? 'EchoStatus DEV Build v2.8.1 Ativo'
                      : 'Categoria DEV Liberada'
                  : lang === 'en'
                    ? 'Staff Control & Logs Available'
                    : 'Categoria Staff & Logs Liberada'}
              </div>
              <p className="mt-0.5 text-xs text-neutral-300">
                {canAccessDev
                  ? lang === 'en'
                    ? 'Exclusive DEV Panel (edit names, assign roles, change UIDs, create invites) + Staff tools.'
                    : 'Acesso direto ao Painel DEV (trocar nomes, colocar cargos, mudar UIDs e criar invites) + Logs da Staff.'
                  : lang === 'en'
                    ? 'Inspect moderation audit logs, engine logs and live Call Monitor.'
                    : 'Acesse todas as logs administrativas, erros do sistema e Monitor de Calls.'}
              </p>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {canAccessDev && (
              <Link
                to="/dev-lab"
                className="inline-flex items-center gap-1.5 rounded-xl border border-violet-400/60 bg-violet-500/25 px-3 py-1.5 text-xs font-bold text-white hover:bg-violet-500/35"
              >
                <Code2 size={13} />
                <span>{lang === 'en' ? 'DEV Panel' : 'Painel DEV'}</span>
              </Link>
            )}
            <Link
              to="/staff-logs"
              className="inline-flex items-center gap-1.5 rounded-xl border border-amber-400/50 bg-amber-500/20 px-3 py-1.5 text-xs font-semibold text-amber-100 hover:bg-amber-500/30"
            >
              <Shield size={13} />
              <span>{lang === 'en' ? 'Staff Logs' : 'Logs da Staff'}</span>
            </Link>
            <Link
              to="/monitor"
              className="inline-flex items-center gap-1.5 rounded-xl border border-emerald-500/45 bg-emerald-500/15 px-3 py-1.5 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/25"
            >
              <Radio size={13} />
              <span>{lang === 'en' ? 'Call Monitor' : 'Monitor de Calls'}</span>
            </Link>
          </div>
        </div>
      )}

      {/* Alerta se houver status manual ativo no Discord */}
      {state?.blockedByExistingStatus && (
        <div className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-amber-500/35 bg-amber-500/10 p-4 animate-in fade-in-0 slide-in-from-top-2">
          <div className="flex items-start gap-3">
            <AlertTriangle size={18} className="mt-0.5 shrink-0 text-amber-400" />
            <div>
              <div className="text-sm font-semibold text-amber-200">{t.overview.existingStatusTitle}</div>
              <div className="mt-0.5 text-xs text-amber-300/80">
                {t.overview.currentStatusLabel}{' '}
                <span className="font-mono-geist text-white">
                  {state.existingStatusPreview || '(status)'}
                </span>
                . {t.overview.existingStatusDesc}
              </div>
            </div>
          </div>
          <button
            type="button"
            onClick={() => void clearExisting()}
            data-help={t.help.ovClearBlocked}
            className="rounded-xl bg-amber-400 px-3.5 py-2 text-xs font-semibold text-black transition-colors hover:bg-amber-300"
          >
            {t.overview.clearAndStart}
          </button>
        </div>
      )}

      {/* Alerta caso nao haja nenhuma conta configurada ainda */}
      {state && state.accountCount === 0 && (
        <div className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-white/15 bg-white/[0.04] p-4">
          <div>
            <div className="text-sm font-semibold text-white">{t.overview.noAccountsTitle}</div>
            <div className="mt-0.5 text-xs text-neutral-400">{t.overview.noAccountsDesc}</div>
          </div>
          <Link
            to="/contas"
            className="flex items-center gap-1.5 rounded-xl bg-white px-3.5 py-2 text-xs font-semibold text-black hover:bg-neutral-200"
          >
            <span>{t.overview.addAccount}</span>
            <ArrowRight size={14} />
          </Link>
        </div>
      )}

      {/* Alerta caso tenha 2+ contas e nenhuma selecionada */}
      {state && state.accountCount >= 2 && !state.activeAccount && (
        <div className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-white/15 bg-white/[0.04] p-4">
          <div>
            <div className="text-sm font-semibold text-white">{t.overview.chooseAccountTitle}</div>
            <div className="mt-0.5 text-xs text-neutral-400">
              {t.overview.chooseAccountDesc(state.accountCount)}
            </div>
          </div>
          <button
            type="button"
            onClick={() => setShowAccountPicker(true)}
            className="rounded-xl bg-white px-3.5 py-2 text-xs font-semibold text-black hover:bg-neutral-200"
          >
            {t.overview.chooseAccountBtn}
          </button>
        </div>
      )}

      {/* Card Principal Hero — Musica + Controles */}
      <section className="echo-card borda-neon relative overflow-hidden rounded-2xl p-6">
        <div className="flex flex-col gap-5 lg:flex-row lg:items-center lg:justify-between">
          <div className="flex items-start gap-4 min-w-0">
            <div className="relative flex h-16 w-16 shrink-0 items-center justify-center rounded-2xl border border-white/10 bg-black/80">
              <Disc3
                size={30}
                className={`texto-neon ${state?.isPlaying && !state?.paused ? 'animate-spin' : ''}`}
                style={{ animationDuration: '5s' }}
              />
              {state?.isPlaying && !state?.paused && (
                <div className="absolute -bottom-1 -right-1 flex items-end gap-[2px] rounded-md border border-white/10 bg-black px-1.5 py-1">
                  <span className="eq-bar h-2.5 w-[2px] bg-emerald-400" style={{ animationDelay: '0s' }} />
                  <span className="eq-bar h-3.5 w-[2px] bg-emerald-400" style={{ animationDelay: '0.2s' }} />
                  <span className="eq-bar h-2 w-[2px] bg-emerald-400" style={{ animationDelay: '0.4s' }} />
                </div>
              )}
            </div>

            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <span className="rounded-full border border-white/10 bg-white/5 px-2.5 py-0.5 text-[10px] font-semibold uppercase tracking-wider text-neutral-300">
                  {state?.sourceApp || 'SMTC Audio'}
                </span>
                {state?.trackPlayCount ? (
                  <span className="rounded-full border border-emerald-500/25 bg-emerald-500/10 px-2.5 py-0.5 font-mono-geist text-[10px] font-semibold text-emerald-300">
                    {t.overview.playsCount(state.trackPlayCount)}
                  </span>
                ) : null}
                {state?.paused && (
                  <span className="rounded-full border border-amber-500/30 bg-amber-500/10 px-2.5 py-0.5 text-[10px] font-semibold text-amber-300">
                    {t.overview.pausedBadge}
                  </span>
                )}
              </div>

              <h1 className="mt-2 truncate text-xl font-bold tracking-tight text-white">
                {state?.trackName || t.overview.noTrack}
              </h1>
              <p className="mt-0.5 truncate text-sm text-neutral-400">
                {state?.artistName
                  ? state.albumName
                    ? `${state.artistName} — ${state.albumName}`
                    : state.artistName
                  : localizedLyricNote || t.overview.noTrackHint}
              </p>
            </div>
          </div>

          {/* Botoes de acao */}
          <div className="flex flex-wrap items-center gap-2 shrink-0">
            <button
              type="button"
              onClick={() => void togglePause()}
              data-help={t.help.ovPauseResume}
              className="flex items-center gap-2 rounded-xl bg-white px-4 py-2 text-xs font-semibold text-black transition-all hover:bg-neutral-200 active:scale-[0.98]"
            >
              {state?.paused ? <Play size={14} /> : <Pause size={14} />}
              <span>{state?.paused ? t.overview.resume : t.overview.pause}</span>
            </button>
            <button
              type="button"
              onClick={() => void resync()}
              data-help={t.help.ovResync}
              className="flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3.5 py-2 text-xs font-medium text-neutral-200 transition-colors hover:bg-white/10"
            >
              <RefreshCw size={13} />
              <span>{t.overview.resync}</span>
            </button>
            <button
              type="button"
              onClick={() => void clearExisting()}
              data-help={t.help.ovClearStatus}
              className="flex items-center gap-1.5 rounded-xl border border-white/10 bg-white/[0.03] px-3 py-2 text-xs font-medium text-neutral-400 transition-colors hover:border-red-500/30 hover:bg-red-500/10 hover:text-red-300"
            >
              <Eraser size={13} />
              <span>{t.overview.clearStatus}</span>
            </button>
            <button
              type="button"
              onClick={() => void window.electronAPI.window.hideToTray()}
              data-help={t.help.ovBackground}
              className="flex items-center gap-1.5 rounded-xl border border-emerald-500/25 bg-emerald-500/10 px-3 py-2 text-xs font-medium text-emerald-300 transition-colors hover:border-emerald-500/45 hover:bg-emerald-500/20"
            >
              <PictureInPicture2 size={13} />
              <span>{t.overview.sendToBackground}</span>
            </button>
          </div>
        </div>

        {/* Barra de Progresso */}
        <div className="mt-5 space-y-1.5">
          <div className="h-1.5 w-full overflow-hidden rounded-full bg-white/10">
            <div
              className="h-full rounded-full transition-all duration-300 ease-linear"
              style={{
                width: `${pct}%`,
                background: 'var(--echo-secondary)',
                boxShadow: '0 0 12px rgba(var(--echo-neon-rgb), 0.55)',
              }}
            />
          </div>
          <div className="flex items-center justify-between font-mono-geist text-[11px] text-neutral-500">
            <span>{formatMs(state?.progressMs ?? 0)}</span>
            <span className="truncate px-3 text-neutral-400">
              {state?.formattedStatus ? `Discord -> "${state.formattedStatus}"` : localizedPauseNote}
            </span>
            <span>{formatMs(state?.durationMs ?? 0)}</span>
          </div>
        </div>
      </section>

      {/* Grid Karaoke + Metricas */}
      <div className="grid gap-5 lg:grid-cols-3">
        {/* Card Letras ao Vivo */}
        <section className="echo-card rounded-2xl p-5 lg:col-span-2 flex flex-col justify-between">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Radio size={15} className="texto-neon" />
              <h2 className="text-sm font-semibold text-white">{t.overview.liveSyncTitle}</h2>
            </div>
            <Link
              to="/letras"
              data-help={t.help.ovFullLyrics}
              className="flex items-center gap-1 text-xs text-neutral-400 transition-colors hover:text-white"
            >
              <span>{t.overview.viewFullLyrics}</span>
              <ArrowRight size={13} />
            </Link>
          </div>

          <div className="my-6 flex flex-col justify-center gap-3 min-h-[120px] px-2 text-center">
            <p className="truncate text-sm text-neutral-600 transition-all duration-300">
              {state?.prevLyric || '···'}
            </p>
            <p
              key={state?.currentLyric || 'idle'}
              className="text-xl sm:text-2xl font-bold tracking-tight text-white texto-neon animate-in fade-in-0 slide-in-from-bottom-1 duration-200"
            >
              {state?.paused
                ? t.overview.syncPaused
                : state?.currentLyric || localizedLyricNote || t.overview.waitingVerse}
            </p>
            <p className="truncate text-sm text-neutral-500 transition-all duration-300">
              {state?.nextLyric || '···'}
            </p>
          </div>

          <div className="flex items-center justify-between border-t border-white/10 pt-3 text-xs text-neutral-500">
            <span>
              {state?.totalLyricLines
                ? t.overview.syncedLines(state.totalLyricLines)
                : t.overview.trackWaitMode}
            </span>
            <span className="font-mono-geist">
              Offset: {(state?.config.LyricOffsetMs ?? 0) >= 0 ? '+' : ''}
              {state?.config.LyricOffsetMs ?? 0} ms
            </span>
          </div>
        </section>

        {/* Coluna de Cards Rapidos */}
        <div className="grid gap-3">
          <div className="echo-card rounded-2xl p-4 flex items-center justify-between">
            <div>
              <div className="text-[11px] text-neutral-500 uppercase tracking-wider">
                {t.overview.discordUpdates}
              </div>
              <div className="mt-1 font-mono-geist text-2xl font-bold text-white">
                {state?.updatesSent ?? 0}
              </div>
              <div className="text-[11px] text-neutral-500">
                {t.overview.allTimePlays(state?.totalPlaysRecorded ?? 0)}
              </div>
            </div>
            <div className="flex h-10 w-10 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <Activity size={18} className="texto-neon" />
            </div>
          </div>

          <button
            type="button"
            onClick={() => void toggleQuickConfig('EcoMode')}
            data-help={t.help.ovEcoCard}
            className="echo-card rounded-2xl p-4 flex items-center justify-between text-left"
          >
            <div>
              <div className="text-[11px] text-neutral-500 uppercase tracking-wider">
                {t.overview.cpuSaver}
              </div>
              <div className="mt-1 text-sm font-semibold text-white">
                {state?.config.EcoMode ? t.overview.enabled : t.overview.disabled}
              </div>
              <div className="text-[11px] text-neutral-500">{t.overview.cpuSaverHint}</div>
            </div>
            <div
              className={`flex h-9 w-9 items-center justify-center rounded-xl border ${
                state?.config.EcoMode
                  ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-400'
                  : 'border-white/10 bg-white/5 text-neutral-400'
              }`}
            >
              <Cpu size={17} />
            </div>
          </button>

          <button
            type="button"
            onClick={() => void toggleQuickConfig('AutoTranslateLyrics')}
            data-help={t.help.ovTranslatorCard}
            className="echo-card rounded-2xl p-4 flex items-center justify-between text-left"
          >
            <div>
              <div className="text-[11px] text-neutral-500 uppercase tracking-wider">
                {t.overview.translatorTitle}
              </div>
              <div className="mt-1 text-sm font-semibold text-white">
                {state?.config.AutoTranslateLyrics ? t.overview.autoLabel : t.overview.originalLabel}
              </div>
              <div className="text-[11px] text-neutral-500">
                {state?.autoPauseRemainingSec
                  ? t.overview.autoPauseIn(formatSec(state.autoPauseRemainingSec))
                  : !state?.config.AutoTranslateLyrics && state?.config.AutoTranslateChineseOnly !== false
                    ? lang === 'en'
                      ? 'Chinese Only: AUTO · Click for all'
                      : 'Só Chinês: AUTO · Clique p/ tudo'
                    : t.overview.clickToToggle}
              </div>
            </div>
            <div
              className={`flex h-9 w-9 items-center justify-center rounded-xl border ${
                state?.config.AutoTranslateLyrics
                  ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-400'
                  : 'border-white/10 bg-white/5 text-neutral-400'
              }`}
            >
              {state?.autoPauseRemainingSec ? <Timer size={17} /> : <Languages size={17} />}
            </div>
          </button>
        </div>
      </div>

      {/* Destaques: Echo Wrapped + Radar Rápido */}
      <div className="grid gap-4 md:grid-cols-2">
        <Link
          to="/wrapped"
          className="echo-card group rounded-2xl p-4 flex items-center justify-between gap-4 hover:border-emerald-500/35"
        >
          <div className="flex items-center gap-3.5 min-w-0">
            <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl border border-emerald-500/30 bg-emerald-500/15">
              <BarChart3 size={20} className="text-emerald-300" />
            </div>
            <div className="min-w-0">
              <div className="flex items-center gap-2">
                <span className="text-sm font-semibold text-white">Echo Wrapped</span>
                <span className="rounded-full border border-emerald-500/30 bg-emerald-500/10 px-2 py-0.5 font-mono-geist text-[10px] text-emerald-300">
                  {formatListeningDuration(wrappedStats?.totalListeningMs ?? 0)}
                </span>
              </div>
              <div className="mt-0.5 truncate text-xs text-neutral-400">
                {wrappedStats?.topTrackTitle
                  ? `#1 ${wrappedStats.topTrackTitle} · ${wrappedStats.totalPlays} ${lang === 'en' ? 'plays' : 'reproduções'}`
                  : lang === 'en'
                    ? `${wrappedStats?.totalPlays ?? state?.totalPlaysRecorded ?? 0} tracks recorded`
                    : `${wrappedStats?.totalPlays ?? state?.totalPlaysRecorded ?? 0} faixas registradas`}
              </div>
              {wrappedStats?.topGameName && (
                <div className="mt-0.5 flex items-center gap-1 truncate text-[11px] text-sky-300/90">
                  <Gamepad2 size={11} className="shrink-0" />
                  <span className="truncate">
                    {wrappedStats.topGameName} ({formatListeningDuration(wrappedStats.totalGameMs)})
                  </span>
                </div>
              )}
            </div>
          </div>
          <ArrowRight size={16} className="shrink-0 text-neutral-500 transition-transform group-hover:translate-x-0.5 group-hover:text-white" />
        </Link>

        <Link
          to="/chat"
          className="echo-card group rounded-2xl p-4 flex items-center justify-between gap-4 hover:border-sky-500/35"
        >
          <div className="flex items-center gap-3.5 min-w-0">
            <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl border border-sky-500/30 bg-sky-500/15">
              <Radio size={20} className="text-sky-300" />
            </div>
            <div className="min-w-0">
              <div className="flex items-center gap-2">
                <span className="text-sm font-semibold text-white">
                  {lang === 'en' ? 'Community Radar' : 'Radar da Comunidade'}
                </span>
                <span className="rounded-full border border-sky-500/30 bg-sky-500/10 px-2 py-0.5 font-mono-geist text-[10px] text-sky-300">
                  {(state?.chat?.peers ?? []).filter((p) => p.isOnline).length}{' '}
                  {lang === 'en' ? 'online' : 'online'}
                </span>
              </div>
              <div className="mt-0.5 truncate text-xs text-neutral-400">
                {lang === 'en'
                  ? 'See who is playing games, listening to music, and Discord handles'
                  : 'Veja quem está jogando, ouvindo música e os comandos do chat'}
              </div>
            </div>
          </div>
          <ArrowRight size={16} className="shrink-0 text-neutral-500 transition-transform group-hover:translate-x-0.5 group-hover:text-white" />
        </Link>
      </div>

      {/* Feed de Atividade */}
      <section className="echo-card rounded-2xl p-5">
        <div className="mb-3 flex items-center gap-2">
          <Terminal size={14} className="text-neutral-400" />
          <h2 className="text-xs font-semibold uppercase tracking-wider text-neutral-400">
            {t.overview.recentActivity}
          </h2>
        </div>
        <div className="max-h-40 space-y-1.5 overflow-y-auto rounded-xl border border-white/10 bg-black/70 p-3 font-mono-geist text-xs">
          {(state?.logs && state.logs.length > 0) ? (
            [...state.logs].reverse().slice(0, 12).map((line, i) => (
              <div key={`${i}-${line}`} className="text-neutral-300 leading-relaxed">
                {line}
              </div>
            ))
          ) : (
            <div className="text-neutral-600">{t.overview.noLogsYet}</div>
          )}
        </div>
      </section>
    </div>
  )
}
