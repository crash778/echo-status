import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import {
  Activity,
  Cloud,
  Copy,
  Cpu,
  Disc3,
  DownloadCloud,
  ExternalLink,
  Gamepad2,
  HardDrive,
  MessagesSquare,
  Music2,
  RefreshCw,
  Server,
  ShieldCheck,
  Terminal,
  Trash2,
  Zap,
} from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'
import type { BackendMetrics, ElectronTelemetry, PlayHistoryItem } from '@/types/echo'

interface SamplePoint {
  ts: number
  ramMb: number
  cpuPct: number
  updatesPerMin: number
}

function fmtUptime(totalSec: number): string {
  const s = Math.max(0, Math.floor(totalSec))
  const h = Math.floor(s / 3600)
  const m = Math.floor((s % 3600) / 60)
  const rem = s % 60
  if (h > 0) return `${h}h ${m.toString().padStart(2, '0')}m`
  if (m > 0) return `${m}m ${rem.toString().padStart(2, '0')}s`
  return `${rem}s`
}

function fmtAgo(ms: number, isEn: boolean): string {
  if (!ms || ms <= 0) return isEn ? 'Never' : 'Nunca'
  const sec = Math.max(0, Math.floor((Date.now() - ms) / 1000))
  if (sec < 3) return isEn ? 'Just now' : 'Agora'
  if (sec < 60) return isEn ? `${sec}s ago` : `há ${sec}s`
  const min = Math.floor(sec / 60)
  return isEn ? `${min}m ago` : `há ${min}m`
}

interface SparklineProps {
  title: string
  valueLabel: string
  subLabel: string
  points: number[]
  strokeColor: string
  unit: string
  minCeiling?: number
}

function LiveSparkline({
  title,
  valueLabel,
  subLabel,
  points,
  strokeColor,
  unit,
  minCeiling = 10,
}: SparklineProps) {
  const w = 320
  const h = 76
  const maxVal = Math.max(minCeiling, ...points, 1)
  const minVal = 0

  const coords = useMemo(() => {
    const safe = points.length >= 2 ? points : [0, ...(points.length ? points : [0])]
    return safe.map((v, i) => {
      const x = (i / Math.max(1, safe.length - 1)) * w
      const norm = Math.max(0, Math.min(1, (v - minVal) / (maxVal - minVal)))
      const y = h - 6 - norm * (h - 14)
      return { x, y }
    })
  }, [points, maxVal])

  const linePath = coords.map((p) => `${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' ')
  const areaPath =
    coords.length > 0
      ? `M 0,${h} L ${coords.map((p) => `${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' L ')} L ${w},${h} Z`
      : ''

  const peak = points.length > 0 ? Math.max(...points) : 0
  const gradId = `grad-${title.replace(/[^a-zA-Z0-9]/g, '')}`

  return (
    <div className="echo-card rounded-2xl p-4 space-y-3">
      <div className="flex items-start justify-between gap-2">
        <div>
          <div className="text-xs font-semibold text-white">{title}</div>
          <div className="text-[11px] text-neutral-400">{subLabel}</div>
        </div>
        <div className="text-right">
          <div className="font-mono-geist text-sm font-bold text-white">{valueLabel}</div>
          <div className="font-mono-geist text-[10px] text-neutral-500">
            Pico: {peak.toFixed(1)}
            {unit}
          </div>
        </div>
      </div>

      <div className="relative h-[76px] w-full overflow-hidden rounded-xl border border-white/5 bg-black/60">
        <svg viewBox={`0 0 ${w} ${h}`} preserveAspectRatio="none" className="h-full w-full">
          <defs>
            <linearGradient id={gradId} x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor={strokeColor} stopOpacity="0.32" />
              <stop offset="100%" stopColor={strokeColor} stopOpacity="0.02" />
            </linearGradient>
          </defs>
          {areaPath && <path d={areaPath} fill={`url(#${gradId})`} />}
          {linePath && (
            <polyline
              fill="none"
              stroke={strokeColor}
              strokeWidth="2"
              strokeLinejoin="round"
              strokeLinecap="round"
              points={linePath}
            />
          )}
        </svg>
      </div>
    </div>
  )
}

export function StatusPanelPage() {
  const navigate = useNavigate()
  const {
    state,
    lang,
    notify,
    refreshState,
    rpcStatus,
    restartRpc,
    updateState,
    syncConfig,
    pushSyncNow,
  } = useEcho()
  const isEn = lang === 'en'

  const [metrics, setMetrics] = useState<BackendMetrics | null>(null)
  const [telemetry, setTelemetry] = useState<ElectronTelemetry | null>(null)
  const [samples, setSamples] = useState<SamplePoint[]>([])
  const [topTracks, setTopTracks] = useState<PlayHistoryItem[]>([])
  const [busyAction, setBusyAction] = useState(false)
  const [nowTick, setNowTick] = useState(() => Date.now())

  const prevUpdatesRef = useRef<{ updates: number; ts: number } | null>(null)

  const sampleOnce = useCallback(async () => {
    try {
      const [mRes, tRes] = await Promise.all([
        api.getMetrics(),
        window.electronAPI.system?.getTelemetry(),
      ])
      const bm = mRes.ok && mRes.data?.ok ? mRes.data : null
      if (bm) setMetrics(bm)
      if (tRes) setTelemetry(tRes)

      const now = Date.now()
      setNowTick(now)
      const totalRam = Number(((bm?.backendRamMb || 0) + (tRes?.electronRamMb || 0)).toFixed(1))
      const totalCpu = Number(
        Math.min(100, (bm?.backendCpuPct || 0) + (tRes?.electronCpuPct || 0)).toFixed(1),
      )

      let ratePerMin = 0
      if (bm) {
        const prev = prevUpdatesRef.current
        if (prev && now > prev.ts && bm.updatesSent >= prev.updates) {
          const dtMin = (now - prev.ts) / 60000
          ratePerMin = dtMin > 0 ? Math.round((bm.updatesSent - prev.updates) / dtMin) : 0
        }
        prevUpdatesRef.current = { updates: bm.updatesSent, ts: now }
      }

      setSamples((prev) => [
        ...prev.slice(-59),
        { ts: now, ramMb: totalRam, cpuPct: totalCpu, updatesPerMin: ratePerMin },
      ])
    } catch {
      // ignore transient sampling error
    }
  }, [])

  useEffect(() => {
    void sampleOnce()
    const id = setInterval(() => {
      if (typeof document !== 'undefined' && document.hidden) return
      void sampleOnce()
    }, 2500)
    return () => clearInterval(id)
  }, [sampleOnce])

  useEffect(() => {
    void api.getPlayHistory().then((res) => {
      if (res.ok && res.data?.items) {
        setTopTracks(res.data.items.slice(0, 5))
      }
    })
  }, [state?.totalPlaysRecorded])

  const totalAppRamMb = Number(
    ((metrics?.backendRamMb || 0) + (telemetry?.electronRamMb || 0)).toFixed(1),
  )
  const totalAppCpuPct = Number(
    Math.min(100, (metrics?.backendCpuPct || 0) + (telemetry?.electronCpuPct || 0)).toFixed(1),
  )
  const sysUsedMb = telemetry ? Math.max(0, telemetry.systemTotalMb - telemetry.systemFreeMb) : 0
  const sysUsedPct =
    telemetry && telemetry.systemTotalMb > 0
      ? Math.round((sysUsedMb / telemetry.systemTotalMb) * 100)
      : 0

  const copyDiagnostics = async () => {
    const diag = {
      capturedAt: new Date(nowTick).toISOString(),
      version: updateState?.currentVersion || '2.3.0',
      discordStatus: {
        connected: state?.discordConnected,
        state: state?.discordState,
        paused: state?.paused,
        updatesSent: metrics?.updatesSent ?? state?.updatesSent,
        rateLimitsHit: metrics?.rateLimitsHit ?? 0,
        httpErrorCount: metrics?.httpErrorCount ?? 0,
      },
      richPresence: rpcStatus
        ? { enabled: rpcStatus.enabled, connected: rpcStatus.connected, mode: rpcStatus.config.mode }
        : null,
      playback: {
        isPlaying: state?.isPlaying,
        sourceApp: state?.sourceApp,
        track: state?.trackName,
        artist: state?.artistName,
        lyricsProvider: state?.lyricsProvider,
        totalLyricLines: state?.totalLyricLines,
      },
      resources: {
        backend: metrics,
        electron: telemetry,
        totalAppRamMb,
        totalAppCpuPct,
      },
      chat: state?.chat
        ? {
            connected: state.chat.connected,
            room: state.chat.roomCode,
            peersOnline: (state.chat.peers || []).filter((p) => p.isOnline).length,
          }
        : null,
    }
    await window.electronAPI.clipboard.writeText(JSON.stringify(diag, null, 2))
    notify(isEn ? 'Diagnostic JSON copied!' : 'Diagnóstico JSON copiado!', 'ok')
  }

  const resyncNow = async () => {
    setBusyAction(true)
    try {
      await api.resync()
      await refreshState()
      notify(isEn ? 'Resync triggered!' : 'Ressincronia acionada!', 'ok')
    } finally {
      setBusyAction(false)
    }
  }

  const onlinePeers = (state?.chat?.peers || []).filter((p) => p.isOnline)
  const liveCalls = onlinePeers.filter((p) => p.inVoiceCall).length
  const liveStreams = onlinePeers.filter((p) => p.isSharingScreen).length

  const maxPlayCount = Math.max(1, ...topTracks.map((t) => t.count))

  return (
    <div className="space-y-5">
      {/* Cabecalho */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <div className="flex items-center gap-2.5">
            <h1 className="text-lg font-bold text-white">
              {isEn ? 'Real-Time Status Panel' : 'Painel de Status em Tempo Real'}
            </h1>
            <span className="inline-flex items-center gap-1.5 rounded-full border border-emerald-500/35 bg-emerald-500/15 px-2.5 py-0.5 font-mono-geist text-[10px] font-semibold text-emerald-300">
              <span className="h-1.5 w-1.5 rounded-full bg-emerald-400 animate-pulse" />
              {isEn ? 'LIVE · 2S' : 'AO VIVO · 2S'}
            </span>
          </div>
          <p className="text-xs text-neutral-400">
            {isEn
              ? 'Live health, resource telemetry, Discord API metrics, and usage stats.'
              : 'Saúde de todos os serviços, telemetria real de CPU/RAM, métricas do Discord e estatísticas de uso.'}
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            disabled={busyAction}
            onClick={() => void resyncNow()}
            className="flex h-8 items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3 text-xs font-medium text-neutral-200 hover:bg-white/15 disabled:opacity-50"
          >
            <RefreshCw size={12} className={busyAction ? 'animate-spin' : ''} />
            <span>{isEn ? 'Resync' : 'Ressincronizar'}</span>
          </button>
          <button
            type="button"
            onClick={() => void restartRpc()}
            className="flex h-8 items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3 text-xs font-medium text-neutral-200 hover:bg-white/15"
          >
            <Gamepad2 size={12} />
            <span>{isEn ? 'Reconnect RPC' : 'Reconectar RPC'}</span>
          </button>
          {syncConfig?.folder && syncConfig?.hasPassword && (
            <button
              type="button"
              onClick={() => void pushSyncNow(false)}
              className="flex h-8 items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3 text-xs font-medium text-neutral-200 hover:bg-white/15"
            >
              <Cloud size={12} />
              <span>{isEn ? 'Cloud Push' : 'Backup Nuvem'}</span>
            </button>
          )}
          <button
            type="button"
            onClick={() => void copyDiagnostics()}
            className="flex h-8 items-center gap-1.5 rounded-xl border border-emerald-500/35 bg-emerald-500/15 px-3 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/25"
          >
            <Copy size={12} />
            <span>{isEn ? 'Copy Diagnostic' : 'Copiar Diagnóstico'}</span>
          </button>
        </div>
      </div>

      {/* 6 Cards de Saúde em Tempo Real */}
      <div className="grid gap-3.5 sm:grid-cols-2 lg:grid-cols-3">
        {/* 1. Discord Custom Status */}
        <div className="echo-card rounded-2xl p-4 space-y-2.5">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <Zap size={15} className="texto-neon" />
              <span>Discord Custom Status</span>
            </div>
            <span
              className={`rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                state?.paused
                  ? 'border border-amber-500/30 bg-amber-500/15 text-amber-300'
                  : state?.discordConnected
                    ? 'border border-emerald-500/30 bg-emerald-500/15 text-emerald-300'
                    : 'border border-red-500/30 bg-red-500/15 text-red-300'
              }`}
            >
              {state?.paused
                ? isEn
                  ? 'Paused'
                  : 'Pausado'
                : state?.discordConnected
                  ? 'Online'
                  : isEn
                    ? 'Offline'
                    : 'Desconectado'}
            </span>
          </div>
          <div className="grid grid-cols-3 gap-2 pt-1 font-mono-geist text-[11px]">
            <div className="rounded-lg bg-black/50 p-2">
              <div className="text-[10px] text-neutral-500">{isEn ? 'Sent' : 'Envios'}</div>
              <div className="font-bold text-white">{metrics?.updatesSent ?? state?.updatesSent ?? 0}</div>
            </div>
            <div className="rounded-lg bg-black/50 p-2">
              <div className="text-[10px] text-neutral-500">429s</div>
              <div className={`font-bold ${(metrics?.rateLimitsHit ?? 0) > 0 ? 'text-amber-300' : 'text-white'}`}>
                {metrics?.rateLimitsHit ?? 0}
              </div>
            </div>
            <div className="rounded-lg bg-black/50 p-2">
              <div className="text-[10px] text-neutral-500">{isEn ? 'Errors' : 'Erros'}</div>
              <div className={`font-bold ${(metrics?.httpErrorCount ?? 0) > 0 ? 'text-red-300' : 'text-white'}`}>
                {metrics?.httpErrorCount ?? 0}
              </div>
            </div>
          </div>
          <div className="flex items-center justify-between text-[11px] text-neutral-400">
            <span className="truncate">{state?.activeAccount || (isEn ? 'No account' : 'Sem conta')}</span>
            <span className="font-mono-geist">{fmtAgo(metrics?.lastDiscordUpdateMs ?? 0, isEn)}</span>
          </div>
        </div>

        {/* 2. Discord Rich Presence IPC */}
        <div
          onClick={() => navigate('/rpc')}
          className="echo-card cursor-pointer rounded-2xl p-4 space-y-2.5"
        >
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <Gamepad2 size={15} className="texto-neon" />
              <span>Discord Rich Presence</span>
            </div>
            <span
              className={`rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                rpcStatus?.connected
                  ? 'border border-emerald-500/30 bg-emerald-500/15 text-emerald-300'
                  : rpcStatus?.enabled
                    ? 'border border-amber-500/30 bg-amber-500/15 text-amber-300'
                    : 'border border-white/10 bg-white/5 text-neutral-400'
              }`}
            >
              {rpcStatus?.connected
                ? 'IPC OK'
                : rpcStatus?.enabled
                  ? isEn
                    ? 'Waiting'
                    : 'Aguardando'
                  : isEn
                    ? 'Off'
                    : 'Desligado'}
            </span>
          </div>
          <div className="text-xs text-neutral-200 truncate">
            {rpcStatus?.config.nome || 'EchoStatus'}{' '}
            <span className="text-neutral-500">({rpcStatus?.config.mode || 'music'})</span>
          </div>
          <div className="flex items-center justify-between text-[11px] text-neutral-400">
            <span className="truncate">
              {rpcStatus?.ipcUser?.username ? `@${rpcStatus.ipcUser.username}` : rpcStatus?.lastError || 'discord-ipc'}
            </span>
            <ExternalLink size={12} className="shrink-0 opacity-60" />
          </div>
        </div>

        {/* 3. Player SMTC & Música */}
        <div className="echo-card rounded-2xl p-4 space-y-2.5">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <Disc3
                size={15}
                className={`texto-neon ${state?.isPlaying && !state.paused ? 'animate-spin' : ''}`}
                style={{ animationDuration: '4s' }}
              />
              <span>{isEn ? 'Media & SMTC' : 'Mídia & SMTC'}</span>
            </div>
            <span className="font-mono-geist text-[10px] text-neutral-400">
              {state?.sourceApp || 'Windows SMTC'}
            </span>
          </div>
          <div className="truncate text-xs font-medium text-white">
            {state?.trackName
              ? `${state.trackName}${state.artistName ? ` — ${state.artistName}` : ''}`
              : isEn
                ? 'Waiting for media playback...'
                : 'Aguardando música tocando...'}
          </div>
          <div className="h-1.5 w-full overflow-hidden rounded-full bg-white/10">
            <div
              className="h-full bg-emerald-400 transition-all duration-500"
              style={{
                width:
                  state && state.durationMs > 0
                    ? `${Math.min(100, Math.round((state.progressMs / state.durationMs) * 100))}%`
                    : '0%',
              }}
            />
          </div>
        </div>

        {/* 4. Motor de Letras */}
        <div
          onClick={() => navigate('/letras')}
          className="echo-card cursor-pointer rounded-2xl p-4 space-y-2.5"
        >
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <Music2 size={15} className="texto-neon" />
              <span>{isEn ? 'Lyrics Engine' : 'Motor de Letras'}</span>
            </div>
            <span className="rounded-md border border-white/10 bg-white/5 px-1.5 py-0.5 font-mono-geist text-[10px] text-neutral-300">
              {state?.lyricsProvider || (state?.hasCustomLyrics ? 'Custom' : 'Auto')}
            </span>
          </div>
          <div className="truncate text-xs text-neutral-300">
            {state?.currentLyric || state?.lyricSourceNote || (isEn ? 'No active lyric line' : 'Sem verso ativo')}
          </div>
          <div className="flex items-center justify-between font-mono-geist text-[11px] text-neutral-400">
            <span>{state?.totalLyricLines ?? 0} {isEn ? 'lines' : 'versos'}</span>
            <span>Offset {(state?.config.LyricOffsetMs ?? 0) >= 0 ? `+${state?.config.LyricOffsetMs ?? 0}` : state?.config.LyricOffsetMs}ms</span>
          </div>
        </div>

        {/* 5. Chat Comunidade & Voz/Tela */}
        <div
          onClick={() => navigate('/chat')}
          className="echo-card cursor-pointer rounded-2xl p-4 space-y-2.5"
        >
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <MessagesSquare size={15} className="texto-neon" />
              <span>{isEn ? 'Community Chat' : 'Chat Comunidade'}</span>
            </div>
            <span
              className={`rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                state?.chat?.connected
                  ? 'border border-emerald-500/30 bg-emerald-500/15 text-emerald-300'
                  : 'border border-amber-500/30 bg-amber-500/15 text-amber-300'
              }`}
            >
              {state?.chat?.connected ? `#${state.chat.roomCode}` : state?.chat?.status || 'Offline'}
            </span>
          </div>
          <div className="grid grid-cols-3 gap-2 font-mono-geist text-[11px]">
            <div className="rounded-lg bg-black/50 p-1.5 text-center">
              <div className="text-[10px] text-neutral-500">Online</div>
              <div className="font-bold text-white">{onlinePeers.length}</div>
            </div>
            <div className="rounded-lg bg-black/50 p-1.5 text-center">
              <div className="text-[10px] text-neutral-500">{isEn ? 'Voice' : 'Call'}</div>
              <div className="font-bold text-emerald-300">{liveCalls}</div>
            </div>
            <div className="rounded-lg bg-black/50 p-1.5 text-center">
              <div className="text-[10px] text-neutral-500">{isEn ? 'Live' : 'Telas'}</div>
              <div className="font-bold text-sky-300">{liveStreams}</div>
            </div>
          </div>
        </div>

        {/* 6. Nuvem & Auto-Update */}
        <div
          onClick={() => navigate('/configuracoes')}
          className="echo-card cursor-pointer rounded-2xl p-4 space-y-2.5"
        >
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <ShieldCheck size={15} className="texto-neon" />
              <span>{isEn ? 'Updates & Cloud' : 'Updates & Nuvem'}</span>
            </div>
            <span className="font-mono-geist text-[10px] text-neutral-300">
              v{updateState?.currentVersion || '2.3.0'}
            </span>
          </div>
          <div className="flex items-center justify-between text-xs">
            <span className="flex items-center gap-1.5 text-neutral-300">
              <DownloadCloud size={12} className="text-neutral-400" />
              {updateState?.phase === 'ready'
                ? `v${updateState.latestVersion} OK`
                : updateState?.phase || 'idle'}
            </span>
            <span className="flex items-center gap-1.5 text-neutral-300">
              <Cloud size={12} className="text-neutral-400" />
              {syncConfig?.folder && syncConfig?.hasPassword ? 'AES-256 ON' : 'OFF'}
            </span>
          </div>
          <div className="text-[11px] text-neutral-400">
            {isEn ? 'Uptime:' : 'Tempo ligado:'}{' '}
            <span className="font-mono-geist text-white">
              {fmtUptime(metrics?.backendUptimeSec ?? telemetry?.electronUptimeSec ?? 0)}
            </span>
          </div>
        </div>
      </div>

      {/* Gráficos em Tempo Real (RAM & CPU) */}
      <div className="grid gap-4 lg:grid-cols-2">
        <LiveSparkline
          title={isEn ? 'App Memory Usage (RAM)' : 'Consumo de Memória RAM (Electron + C#)'}
          subLabel={`Desktop: ${telemetry?.electronRamMb ?? 0} MB · C#: ${metrics?.backendRamMb ?? 0} MB · PC: ${sysUsedPct}%`}
          valueLabel={`${totalAppRamMb} MB`}
          points={samples.map((s) => s.ramMb)}
          strokeColor="#22c55e"
          unit=" MB"
          minCeiling={120}
        />
        <LiveSparkline
          title={isEn ? 'Real-Time CPU Load' : 'Uso Real de CPU (Electron + Motor C#)'}
          subLabel={`Electron (${telemetry?.electronProcessCount ?? 0} procs): ${telemetry?.electronCpuPct ?? 0}% · C# (${metrics?.backendThreads ?? 0} threads): ${metrics?.backendCpuPct ?? 0}%`}
          valueLabel={`${totalAppCpuPct}%`}
          points={samples.map((s) => s.cpuPct)}
          strokeColor="#38bdf8"
          unit="%"
          minCeiling={10}
        />
      </div>

      {/* Resumo de Hardware + Top 5 Músicas + Log Ao Vivo */}
      <div className="grid gap-4 lg:grid-cols-3">
        {/* Card Processos & Sistema */}
        <section className="echo-card rounded-2xl p-4 space-y-3">
          <div className="flex items-center gap-2 text-sm font-semibold text-white">
            <Server size={15} className="texto-neon" />
            <span>{isEn ? 'System Resources' : 'Processos & Sistema'}</span>
          </div>
          <div className="space-y-2 text-xs">
            <div className="flex items-center justify-between rounded-xl bg-black/50 px-3 py-2">
              <span className="flex items-center gap-2 text-neutral-400">
                <Cpu size={13} />
                {isEn ? 'Eco Mode' : 'Modo Economia CPU'}
              </span>
              <span className="font-mono-geist font-semibold text-white">
                {state?.config.EcoMode ? (isEn ? 'ON' : 'ATIVO') : 'Normal'}
              </span>
            </div>
            <div className="flex items-center justify-between rounded-xl bg-black/50 px-3 py-2">
              <span className="flex items-center gap-2 text-neutral-400">
                <HardDrive size={13} />
                {isEn ? 'System RAM' : 'RAM do Sistema'}
              </span>
              <span className="font-mono-geist font-semibold text-white">
                {sysUsedMb} / {telemetry?.systemTotalMb ?? 0} MB ({sysUsedPct}%)
              </span>
            </div>
            <div className="flex items-center justify-between rounded-xl bg-black/50 px-3 py-2">
              <span className="flex items-center gap-2 text-neutral-400">
                <Activity size={13} />
                {isEn ? 'Error Log Lines' : 'Registros em errors.log'}
              </span>
              <span className="font-mono-geist font-semibold text-white">
                {metrics?.errorLogLinesCount ?? 0}
              </span>
            </div>
          </div>
        </section>

        {/* Card Top 5 Músicas */}
        <section className="echo-card rounded-2xl p-4 space-y-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-sm font-semibold text-white">
              <Music2 size={15} className="texto-neon" />
              <span>{isEn ? 'Top Tracks' : 'Mais Tocadas'}</span>
            </div>
            <span className="font-mono-geist text-[11px] text-neutral-400">
              {state?.totalPlaysRecorded ?? 0}x / {state?.totalUniqueTracks ?? 0}
            </span>
          </div>
          {topTracks.length === 0 ? (
            <div className="py-8 text-center text-xs text-neutral-500">
              {isEn ? 'No plays recorded yet.' : 'Nenhuma música contabilizada ainda.'}
            </div>
          ) : (
            <div className="space-y-2">
              {topTracks.map((trk, i) => {
                const label = trk.trackName
                  ? trk.artistName
                    ? `${trk.trackName} — ${trk.artistName}`
                    : trk.trackName
                  : trk.trackId
                return (
                  <div key={trk.trackId} className="group space-y-1">
                    <div className="flex items-center justify-between gap-2 text-[11px]">
                      <span className="truncate text-neutral-200" title={label}>
                        <span className="mr-1.5 font-mono-geist text-neutral-500">#{i + 1}</span>
                        {label}
                      </span>
                      <div className="flex items-center gap-1.5 shrink-0">
                        <span className="font-mono-geist font-semibold text-white">
                          {trk.count}x
                        </span>
                        <button
                          type="button"
                          title={isEn ? 'Remove from history' : 'Remover do histórico'}
                          onClick={async () => {
                            const r = await api.removePlayHistoryTrack(trk.trackId)
                            if (r.ok) {
                              setTopTracks((prev) => prev.filter((x) => x.trackId !== trk.trackId))
                              void refreshState()
                              notify(isEn ? 'Entry removed.' : 'Registro removido do histórico.', 'ok')
                            }
                          }}
                          className="opacity-0 group-hover:opacity-100 rounded p-0.5 text-neutral-500 hover:bg-red-500/15 hover:text-red-300 transition-opacity"
                        >
                          <Trash2 size={11} />
                        </button>
                      </div>
                    </div>
                    <div className="h-1 w-full overflow-hidden rounded-full bg-white/10">
                      <div
                        className="h-full bg-emerald-400/80"
                        style={{ width: `${Math.max(8, Math.round((trk.count / maxPlayCount) * 100))}%` }}
                      />
                    </div>
                  </div>
                )
              })}
            </div>
          )}
        </section>

        {/* Card Log Ao Vivo */}
        <section className="echo-card rounded-2xl p-4 space-y-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-sm font-semibold text-white">
              <Terminal size={15} className="texto-neon" />
              <span>{isEn ? 'Live Engine Feed' : 'Eventos Ao Vivo'}</span>
            </div>
            <button
              type="button"
              onClick={() => navigate('/logs')}
              className="text-[11px] text-emerald-400 hover:underline"
            >
              {isEn ? 'Full Logs' : 'Ver tudo'}
            </button>
          </div>
          <div className="max-h-[155px] space-y-1 overflow-y-auto rounded-xl border border-white/10 bg-black/75 p-2.5 font-mono-geist text-[11px]">
            {(state?.logs || []).slice(-8).reverse().map((line, idx) => (
              <div key={`${idx}-${line}`} className="truncate text-neutral-300">
                {line}
              </div>
            ))}
            {(!state?.logs || state.logs.length === 0) && (
              <div className="py-6 text-center text-neutral-600">
                {isEn ? 'No events yet.' : 'Nenhum evento ainda.'}
              </div>
            )}
          </div>
        </section>
      </div>
    </div>
  )
}
