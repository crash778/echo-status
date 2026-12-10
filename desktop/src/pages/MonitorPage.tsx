import { useCallback, useEffect, useState } from 'react'
import {
  Camera,
  Cast,
  Headphones,
  MicOff,
  Plus,
  Power,
  Radio,
  ShieldAlert,
  Trash2,
  UserPlus,
  Users,
  VolumeX,
} from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'
import { formatCallDuration } from '@/lib/performance'
import type { CallMonitorStatus } from '@/types/echo'

const EVENT_BADGES: Record<string, { pt: string; en: string; cls: string }> = {
  join: { pt: 'Entrou na call', en: 'Joined call', cls: 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300' },
  leave: { pt: 'Saiu da call', en: 'Left call', cls: 'border-red-500/40 bg-red-500/15 text-red-300' },
  move: { pt: 'Trocou de canal', en: 'Moved channel', cls: 'border-sky-500/40 bg-sky-500/15 text-sky-300' },
  mute: { pt: 'Mutou mic', en: 'Muted mic', cls: 'border-amber-500/40 bg-amber-500/15 text-amber-200' },
  unmute: { pt: 'Desmutou mic', en: 'Unmuted mic', cls: 'border-emerald-500/30 bg-emerald-500/10 text-emerald-300' },
  deaf: { pt: 'Ensurdeceu áudio', en: 'Deafened', cls: 'border-amber-500/40 bg-amber-500/15 text-amber-200' },
  undeaf: { pt: 'Reativou áudio', en: 'Undeafened', cls: 'border-emerald-500/30 bg-emerald-500/10 text-emerald-300' },
  camera_on: { pt: 'Ligou câmera', en: 'Camera ON', cls: 'border-purple-500/40 bg-purple-500/15 text-purple-200' },
  camera_off: { pt: 'Desligou câmera', en: 'Camera OFF', cls: 'border-white/10 bg-white/5 text-neutral-400' },
  screen_on: { pt: 'Abriu transmissão', en: 'Started stream', cls: 'border-sky-500/45 bg-sky-500/15 text-sky-200' },
  screen_off: { pt: 'Fechou transmissão', en: 'Stopped stream', cls: 'border-white/10 bg-white/5 text-neutral-400' },
}

export function MonitorPage() {
  const { state, lang, notify } = useEcho()
  const isEn = lang === 'en'
  const myRole = (state?.chat?.myRole || '').toLowerCase()
  const authRole = (state?.currentUser?.role || '').toLowerCase()
  const canAccessStaff = Boolean(
    state?.isRootOwner ||
      state?.hasDevAccess ||
      myRole === 'dono' ||
      myRole === 'adm' ||
      myRole === 'staff' ||
      authRole === 'dono' ||
      authRole === 'dev' ||
      authRole === 'adm' ||
      authRole === 'staff',
  )

  const [status, setStatus] = useState<CallMonitorStatus | null>(null)
  const [userIdInput, setUserIdInput] = useState('')
  const [labelInput, setLabelInput] = useState('')
  const [filterMode, setFilterMode] = useState<'all' | 'Discord' | 'EchoStatus'>('all')
  const [busy, setBusy] = useState(false)
  const [nowMs, setNowMs] = useState(() => Date.now())

  const refreshMonitor = useCallback(async () => {
    const res = await api.getMonitorStatus()
    if (res.ok && res.data?.ok) {
      setStatus(res.data)
      setNowMs(Date.now())
    }
  }, [])

  useEffect(() => {
    void refreshMonitor()
    const id = window.setInterval(() => {
      if (typeof document !== 'undefined' && document.hidden) return
      void refreshMonitor()
    }, 2200)
    return () => window.clearInterval(id)
  }, [refreshMonitor])

  useEffect(() => {
    const id = window.setInterval(() => setNowMs(Date.now()), 1000)
    return () => window.clearInterval(id)
  }, [])

  if (!canAccessStaff) {
    return (
      <div className="echo-card rounded-2xl border-red-500/35 p-8 text-center space-y-2">
        <ShieldAlert size={28} className="mx-auto text-red-400" />
        <h1 className="text-base font-bold text-white">
          {isEn ? 'Staff Exclusive Feature' : 'Monitor Exclusivo da Staff'}
        </h1>
        <p className="text-xs text-neutral-400">
          {isEn
            ? 'Call Monitor is available only for Staff, ADM, Dono or DEV users.'
            : 'O Monitor de Calls agora faz parte da categoria Staff (necessário cargo Staff, ADM, Dono ou DEV).'}
        </p>
      </div>
    )
  }

  const onToggleGateway = async () => {
    setBusy(true)
    try {
      const next = !status?.discordRunning
      const res = await api.toggleMonitor(next)
      if (res.ok && res.data?.ok) {
        setStatus(res.data)
        notify(
          next
            ? isEn
              ? 'Discord Gateway Call Monitor started!'
              : 'Monitor de Calls do Discord ativado!'
            : isEn
              ? 'Discord Call Monitor paused.'
              : 'Monitor do Discord pausado.',
          next ? 'ok' : 'info',
        )
      } else {
        notify(res.data?.error || (isEn ? 'Failed to toggle monitor.' : 'Erro ao alternar monitor.'), 'error')
      }
    } finally {
      setBusy(false)
    }
  }

  const onToggleWatchAll = async () => {
    const next = !(status?.watchAll ?? true)
    const res = await api.addMonitorTarget('', '', next)
    if (res.ok && res.data?.ok) setStatus(res.data)
  }

  const onAddTarget = async () => {
    const uid = userIdInput.trim()
    if (!/^\d{15,22}$/.test(uid)) {
      notify(isEn ? 'Enter a valid Discord User ID (15-22 digits).' : 'Informe um User ID do Discord válido (15-22 dígitos).', 'error')
      return
    }
    const res = await api.addMonitorTarget(uid, labelInput.trim())
    if (res.ok && res.data?.ok) {
      setStatus(res.data)
      setUserIdInput('')
      setLabelInput('')
      notify(isEn ? 'User added to Call Monitor.' : 'Usuário adicionado ao monitoramento.', 'ok')
    } else {
      notify(res.data?.error || 'Erro ao adicionar.', 'error')
    }
  }

  const onRemoveTarget = async (uid: string) => {
    const res = await api.removeMonitorTarget(uid)
    if (res.ok && res.data?.ok) setStatus(res.data)
  }

  const onClearHistory = async () => {
    const res = await api.clearMonitorHistory()
    if (res.ok && res.data?.ok) {
      setStatus(res.data)
      notify(isEn ? 'Monitor history cleared.' : 'Histórico limpo.', 'info')
    }
  }

  const sessions = (status?.activeSessions || []).filter((s) => filterMode === 'all' || s.source === filterMode)
  const events = (status?.events || []).filter((e) => filterMode === 'all' || e.source === filterMode)
  const targets = status?.targets || []

  return (
    <div className="space-y-4">
      <section className="echo-card rounded-2xl p-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <div className="flex items-center gap-2">
              <Radio size={18} className="texto-neon" />
              <h1 className="text-lg font-bold text-white">
                {isEn ? 'Live Call Monitor' : 'Monitor de Calls em Tempo Real'}
              </h1>
              <span
                className={`rounded-full border px-2.5 py-0.5 text-[10px] font-bold ${
                  status?.discordConnected
                    ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-300'
                    : status?.discordRunning
                      ? 'border-amber-500/40 bg-amber-500/15 text-amber-200'
                      : 'border-white/10 bg-black/50 text-neutral-400'
                }`}
              >
                {status?.discordConnected
                  ? isEn
                    ? 'Gateway Connected'
                    : 'Gateway Conectado'
                  : status?.discordStatus || (isEn ? 'EchoStatus Rooms Only' : 'Somente Salas EchoStatus')}
              </span>
            </div>
            <p className="mt-1 text-xs text-neutral-400">
              {isEn
                ? 'Tracks real-time voice joins, leaves, mutes, camera and screen share across EchoStatus rooms and your Discord servers.'
                : 'Registra entradas, saídas, mutes, câmera e abertura de transmissão nas salas do EchoStatus e servidores da sua conta Discord.'}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              disabled={busy}
              onClick={() => void onToggleGateway()}
              className={`flex items-center gap-1.5 rounded-xl border px-3.5 py-2 text-xs font-semibold transition-all ${
                status?.discordRunning
                  ? 'border-red-500/45 bg-red-500/15 text-red-200 hover:bg-red-500/25'
                  : 'border-emerald-500/45 bg-emerald-500/15 text-emerald-200 hover:bg-emerald-500/25'
              }`}
            >
              <Power size={13} />
              <span>
                {status?.discordRunning
                  ? isEn
                    ? 'Disconnect Discord Gateway'
                    : 'Desligar Monitor Discord'
                  : isEn
                    ? 'Monitor Discord Servers'
                    : 'Monitorar Servidores Discord'}
              </span>
            </button>
          </div>
        </div>
      </section>

      {/* Calls Ativas Agora */}
      <section className="echo-card rounded-2xl p-4 space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <Headphones size={16} className="texto-neon" />
            <h2 className="text-sm font-semibold text-white">
              {isEn ? `Active Voice Sessions (${sessions.length})` : `Em Call Agora (${sessions.length})`}
            </h2>
          </div>

          <div className="inline-flex rounded-xl border border-white/10 bg-black/60 p-0.5 text-[11px]">
            {(['all', 'Discord', 'EchoStatus'] as const).map((mode) => (
              <button
                key={mode}
                type="button"
                onClick={() => setFilterMode(mode)}
                className={`rounded-lg px-2.5 py-1 font-medium ${
                  filterMode === mode ? 'bg-emerald-500/20 text-emerald-300' : 'text-neutral-400 hover:text-white'
                }`}
              >
                {mode === 'all' ? (isEn ? 'All' : 'Tudo') : mode}
              </button>
            ))}
          </div>
        </div>

        {sessions.length === 0 ? (
          <div className="rounded-xl border border-dashed border-white/10 bg-black/45 p-5 text-center text-xs text-neutral-500">
            {isEn
              ? 'No active call sessions detected right now.'
              : 'Nenhuma pessoa em chamada detectada no momento.'}
          </div>
        ) : (
          <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-3">
            {sessions.map((s) => {
              const elapsedSec = Math.max(0, Math.floor((nowMs - s.startedAtMs) / 1000))
              return (
                <div
                  key={s.key}
                  className="rounded-xl border border-white/10 bg-black/60 p-3 flex items-start justify-between gap-2"
                >
                  <div className="min-w-0">
                    <div className="flex items-center gap-1.5">
                      <span className="truncate text-xs font-bold text-white">{s.displayName}</span>
                      <span className="rounded bg-white/10 px-1.5 py-0.5 text-[9px] font-mono-geist text-neutral-300">
                        {s.source}
                      </span>
                    </div>
                    <div className="truncate text-[11px] text-neutral-400 mt-0.5">
                      {s.guildName} · {s.channelName}
                    </div>
                    <div className="mt-1.5 flex items-center gap-2 text-[10px] text-neutral-400 font-mono-geist">
                      <span className="text-emerald-300">{formatCallDuration(elapsedSec)}</span>
                      {s.selfMute && <MicOff size={11} className="text-red-400" />}
                      {s.selfDeaf && <VolumeX size={11} className="text-amber-300" />}
                      {s.selfVideo && <Camera size={11} className="text-purple-300" />}
                      {s.selfStream && <Cast size={11} className="text-sky-300" />}
                    </div>
                  </div>
                </div>
              )
            })}
          </div>
        )}
      </section>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-[340px_1fr]">
        {/* Alvos Monitorados */}
        <section className="echo-card rounded-2xl p-4 space-y-3 h-fit">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Users size={15} className="texto-neon" />
              <h2 className="text-sm font-semibold text-white">
                {isEn ? 'Watched Users' : 'Filtro de Usuários'}
              </h2>
            </div>
            <button
              type="button"
              onClick={() => void onToggleWatchAll()}
              className={`rounded-lg border px-2 py-0.5 text-[10px] font-semibold ${
                status?.watchAll ?? true
                  ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                  : 'border-sky-500/40 bg-sky-500/15 text-sky-300'
              }`}
            >
              {status?.watchAll ?? true
                ? isEn
                  ? 'All Server Users'
                  : 'Todos os Servidores'
                : isEn
                  ? 'Targets Only'
                  : 'Só Alvos'}
            </button>
          </div>

          <div className="space-y-2">
            <input
              type="text"
              value={userIdInput}
              onChange={(e) => setUserIdInput(e.target.value)}
              placeholder="User ID Discord (ex: 123456...)"
              className="w-full rounded-lg border border-white/10 bg-black/70 px-2.5 py-1.5 font-mono-geist text-xs text-white placeholder-neutral-600 focus:border-emerald-400/50 focus:outline-none"
            />
            <input
              type="text"
              value={labelInput}
              onChange={(e) => setLabelInput(e.target.value)}
              placeholder={isEn ? 'Friendly label (optional)' : 'Apelido amigável (opcional)'}
              className="w-full rounded-lg border border-white/10 bg-black/70 px-2.5 py-1.5 text-xs text-white placeholder-neutral-600 focus:border-emerald-400/50 focus:outline-none"
            />
            <button
              type="button"
              onClick={() => void onAddTarget()}
              className="flex w-full items-center justify-center gap-1.5 rounded-xl border border-emerald-500/40 bg-emerald-500/15 px-3 py-1.5 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/25"
            >
              <UserPlus size={13} />
              <span>{isEn ? 'Watch User ID' : 'Adicionar Alvo'}</span>
            </button>
          </div>

          {targets.length > 0 && (
            <div className="space-y-1.5 border-t border-white/10 pt-2">
              {targets.map((t) => (
                <div
                  key={t.userId}
                  className="flex items-center justify-between gap-2 rounded-lg border border-white/10 bg-black/50 px-2.5 py-1.5 text-xs"
                >
                  <div className="min-w-0">
                    <div className="truncate font-semibold text-white">{t.label}</div>
                    <div className="font-mono-geist text-[10px] text-neutral-500">{t.userId}</div>
                  </div>
                  <button
                    type="button"
                    onClick={() => void onRemoveTarget(t.userId)}
                    className="rounded p-1 text-red-300 hover:bg-red-500/15"
                  >
                    <Trash2 size={12} />
                  </button>
                </div>
              ))}
            </div>
          )}
        </section>

        {/* Timeline de Eventos */}
        <section className="echo-card rounded-2xl p-4 space-y-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Plus size={15} className="texto-neon" />
              <h2 className="text-sm font-semibold text-white">
                {isEn ? `Call Event Log (${events.length})` : `Histórico de Eventos (${events.length})`}
              </h2>
            </div>
            {events.length > 0 && (
              <button
                type="button"
                onClick={() => void onClearHistory()}
                className="flex items-center gap-1 rounded-lg border border-white/10 bg-white/5 px-2.5 py-1 text-[11px] text-neutral-300 hover:bg-white/10"
              >
                <Trash2 size={11} />
                <span>{isEn ? 'Clear' : 'Limpar'}</span>
              </button>
            )}
          </div>

          {events.length === 0 ? (
            <div className="rounded-xl border border-dashed border-white/10 bg-black/40 p-8 text-center text-xs text-neutral-500">
              {isEn
                ? 'Voice activity events will appear here in real time.'
                : 'Os eventos de entrada, saída, mute e transmissão aparecerão aqui ao vivo.'}
            </div>
          ) : (
            <div className="max-h-[430px] overflow-y-auto space-y-1.5 pr-1">
              {events.map((ev) => {
                const badge = EVENT_BADGES[ev.eventType] || {
                  pt: ev.eventType,
                  en: ev.eventType,
                  cls: 'border-white/10 bg-white/5 text-neutral-300',
                }
                const when = new Date(ev.timestampMs).toLocaleTimeString([], {
                  hour: '2-digit',
                  minute: '2-digit',
                  second: '2-digit',
                })
                return (
                  <div
                    key={ev.id}
                    className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-white/10 bg-black/55 px-3 py-2 text-xs"
                  >
                    <div className="flex items-center gap-2 min-w-0">
                      <span className="font-mono-geist text-[10px] text-neutral-500">{when}</span>
                      <span className="font-semibold text-white truncate">{ev.displayName}</span>
                      <span className={`rounded-full border px-2 py-0.5 text-[10px] font-semibold ${badge.cls}`}>
                        {isEn ? badge.en : badge.pt}
                      </span>
                    </div>
                    <span className="truncate text-[11px] text-neutral-400">
                      {ev.guildName} · {ev.channelName}
                    </span>
                  </div>
                )
              })}
            </div>
          )}
        </section>
      </div>
    </div>
  )
}
