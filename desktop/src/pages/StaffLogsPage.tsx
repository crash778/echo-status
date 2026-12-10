import { useCallback, useEffect, useMemo, useState } from 'react'
import {
  Activity,
  AlertCircle,
  Copy,
  History,
  RefreshCw,
  Shield,
  ShieldAlert,
  Trash2,
  Users,
} from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'
import type { BackendMetrics, ChatAuditEntryItem, ChatPeerItem } from '@/types/echo'

function fmtStamp(ms: number, locale: string): string {
  if (!ms || ms <= 0) return '—'
  return new Date(ms).toLocaleString(locale, {
    dateStyle: 'short',
    timeStyle: 'medium',
  })
}

export function StaffLogsPage() {
  const { state, lang, notify, refreshState } = useEcho()
  const isEn = lang === 'en'

  const myRole = (state?.chat?.myRole || '').toLowerCase()
  const authRole = (state?.currentUser?.role || '').toLowerCase()
  const isStaffOrHigher = Boolean(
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
  const canClearAudit = Boolean(state?.isRootOwner || myRole === 'dono' || authRole === 'dono')

  const [tab, setTab] = useState<'audit' | 'engine' | 'members'>('audit')
  const [search, setSearch] = useState('')
  const [actionFilter, setActionFilter] = useState('all')
  const [errorLines, setErrorLines] = useState<string[]>([])
  const [metrics, setMetrics] = useState<BackendMetrics | null>(null)
  const [busy, setBusy] = useState(false)

  const loadSystemLogs = useCallback(async () => {
    const [errRes, metRes] = await Promise.all([api.getErrorLogs(), api.getMetrics()])
    if (errRes.ok && errRes.data.lines) setErrorLines(errRes.data.lines)
    if (metRes.ok && metRes.data.ok) setMetrics(metRes.data)
  }, [])

  useEffect(() => {
    if (!isStaffOrHigher) return
    void loadSystemLogs()
    const id = window.setInterval(() => {
      if (typeof document !== 'undefined' && document.hidden) return
      void loadSystemLogs()
    }, 3500)
    return () => window.clearInterval(id)
  }, [isStaffOrHigher, loadSystemLogs])

  const auditLog: ChatAuditEntryItem[] = state?.chat?.auditLog ?? []
  const peers: ChatPeerItem[] = state?.chat?.peers ?? []

  const filteredAudit = useMemo(() => {
    const q = search.trim().toLowerCase()
    return auditLog.filter((e) => {
      if (actionFilter !== 'all' && e.action.toLowerCase() !== actionFilter) return false
      if (!q) return true
      return (
        e.actorName.toLowerCase().includes(q) ||
        e.targetName.toLowerCase().includes(q) ||
        e.action.toLowerCase().includes(q) ||
        e.reason.toLowerCase().includes(q) ||
        e.value.toLowerCase().includes(q)
      )
    })
  }, [actionFilter, auditLog, search])

  const filteredErrors = useMemo(() => {
    const q = search.trim().toLowerCase()
    if (!q) return errorLines
    return errorLines.filter((line) => line.toLowerCase().includes(q))
  }, [errorLines, search])

  if (!isStaffOrHigher) {
    return (
      <div className="echo-card rounded-2xl border-red-500/35 p-8 text-center space-y-2">
        <ShieldAlert size={28} className="mx-auto text-red-400" />
        <h1 className="text-base font-bold text-white">
          {isEn ? 'Staff Access Required' : 'Área Restrita da Staff'}
        </h1>
        <p className="text-xs text-neutral-400">
          {isEn
            ? 'Only Staff, ADM, Dono or DEV users can view Staff Logs and moderation audit events.'
            : 'Apenas usuários com cargo Staff, ADM, Dono ou DEV podem acessar a central de Logs da Staff.'}
        </p>
      </div>
    )
  }

  const copyAllLogs = async () => {
    const dump = {
      roomCode: state?.chat?.roomCode || 'geral',
      roomLocked: Boolean(state?.chat?.roomLocked),
      slowModeSec: state?.chat?.slowModeSec || 0,
      auditCount: auditLog.length,
      auditLog: auditLog.slice(0, 60),
      engineErrors: errorLines.slice(-80),
      metrics,
    }
    try {
      const txt = JSON.stringify(dump, null, 2)
      if (window.electronAPI?.clipboard?.writeText) {
        await window.electronAPI.clipboard.writeText(txt)
      } else {
        await navigator.clipboard.writeText(txt)
      }
      notify(isEn ? 'Staff logs copied!' : 'Logs da Staff copiadas!', 'ok')
    } catch {
      notify(isEn ? 'Clipboard unavailable.' : 'Área de transferência indisponível.', 'error')
    }
  }

  const clearAudit = async () => {
    if (!canClearAudit) return
    setBusy(true)
    try {
      const res = await api.moderateChat({ action: 'auditclear', targetSenderId: '' })
      if (res.ok) {
        await refreshState()
        notify(isEn ? 'Audit log cleared.' : 'Auditoria da sala limpa.', 'info')
      }
    } finally {
      setBusy(false)
    }
  }

  const clearEngineLogs = async () => {
    const res = await api.clearErrorLogs()
    if (res.ok) {
      setErrorLines([])
      notify(isEn ? 'Engine logs cleared.' : 'Logs do motor limpas.', 'info')
    }
  }

  return (
    <div className="space-y-4">
      <section className="echo-card rounded-2xl border-amber-500/30 p-5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <Shield size={18} className="text-amber-300" />
              <h1 className="text-lg font-bold text-white">
                {isEn ? 'Staff Logs & Audit Center' : 'Central de Logs & Auditoria da Staff'}
              </h1>
              <span className="rounded-full border border-amber-400/45 bg-amber-500/15 px-2.5 py-0.5 text-[10px] font-bold text-amber-200">
                {state?.isRootOwner ? 'ROOT OWNER' : (myRole || 'DEV').toUpperCase()}
              </span>
            </div>
            <p className="mt-1 text-xs text-neutral-400">
              {isEn
                ? 'Centralized moderation logs (bans, mutes, roles, DEV grants), system errors, Discord rate limits and online room telemetry.'
                : 'Todas as logs centralizadas em um lugar: ações da Staff (ban, mute, cargos, cargo DEV), logs de erros do sistema, 429 do Discord e membros ativos.'}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={() => void Promise.all([refreshState(), loadSystemLogs()])}
              className="inline-flex items-center gap-1.5 rounded-xl border border-white/10 bg-white/5 px-3 py-1.5 text-xs font-medium text-neutral-200 hover:bg-white/10"
            >
              <RefreshCw size={12} />
              <span>{isEn ? 'Refresh' : 'Atualizar'}</span>
            </button>
            <button
              type="button"
              onClick={() => void copyAllLogs()}
              className="inline-flex items-center gap-1.5 rounded-xl border border-amber-400/45 bg-amber-500/15 px-3 py-1.5 text-xs font-semibold text-amber-200 hover:bg-amber-500/25"
            >
              <Copy size={12} />
              <span>{isEn ? 'Copy Snapshot' : 'Copiar Logs JSON'}</span>
            </button>
          </div>
        </div>
      </section>

      {/* Cards Resumo */}
      <section className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        <div className="echo-card rounded-2xl p-3.5">
          <div className="text-[11px] text-neutral-400">{isEn ? 'Staff Actions (30d)' : 'Ações Staff (30d)'}</div>
          <div className="mt-1 font-mono-geist text-xl font-bold text-amber-300">{auditLog.length}</div>
        </div>
        <div className="echo-card rounded-2xl p-3.5">
          <div className="text-[11px] text-neutral-400">{isEn ? 'Engine Error Logs' : 'Linhas de Erro/Sistema'}</div>
          <div className="mt-1 font-mono-geist text-xl font-bold text-red-300">{errorLines.length}</div>
        </div>
        <div className="echo-card rounded-2xl p-3.5">
          <div className="text-[11px] text-neutral-400">{isEn ? 'Discord 429 / HTTP Err' : 'Rate Limits 429 / HTTP'}</div>
          <div className="mt-1 font-mono-geist text-xl font-bold text-white">
            {metrics ? `${metrics.rateLimitsHit} / ${metrics.httpErrorCount}` : '0 / 0'}
          </div>
        </div>
        <div className="echo-card rounded-2xl p-3.5">
          <div className="text-[11px] text-neutral-400">{isEn ? 'Online in Room' : 'Membros na Sala'}</div>
          <div className="mt-1 font-mono-geist text-xl font-bold text-emerald-300">
            {peers.filter((p) => p.isOnline).length} / {peers.length}
          </div>
        </div>
      </section>

      {/* Abas + Busca */}
      <section className="echo-card rounded-2xl p-4 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="inline-flex rounded-xl border border-white/10 bg-black/70 p-1 text-xs">
            {(
              [
                ['audit', History, isEn ? `Moderation Audit (${auditLog.length})` : `Auditoria da Staff (${auditLog.length})`],
                ['engine', AlertCircle, isEn ? `System & Errors (${errorLines.length})` : `Logs do Sistema (${errorLines.length})`],
                ['members', Users, isEn ? `Active Members (${peers.length})` : `Membros & Cargos (${peers.length})`],
              ] as const
            ).map(([id, Icon, label]) => (
              <button
                key={id}
                type="button"
                onClick={() => setTab(id)}
                className={`flex items-center gap-1.5 rounded-lg px-3 py-1.5 font-semibold transition-colors ${
                  tab === id ? 'bg-amber-400 text-black' : 'text-neutral-400 hover:text-white'
                }`}
              >
                <Icon size={13} />
                <span>{label}</span>
              </button>
            ))}
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {tab === 'audit' && (
              <select
                value={actionFilter}
                onChange={(e) => setActionFilter(e.target.value)}
                className="rounded-xl border border-white/10 bg-black/75 px-3 py-1.5 text-xs text-white outline-none focus:border-amber-400/60"
              >
                <option value="all">{isEn ? 'All Actions' : 'Todas ações'}</option>
                {['mute', 'unmute', 'kick', 'ban', 'unban', 'role', 'set-dev', 'nick', 'warn', 'delete', 'lock', 'slow'].map((act) => (
                  <option key={act} value={act}>
                    {act.toUpperCase()}
                  </option>
                ))}
              </select>
            )}
            <input
              type="text"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder={isEn ? 'Filter logs by user, action...' : 'Filtrar por membro, ação, motivo...'}
              className="w-56 rounded-xl border border-white/10 bg-black/75 px-3 py-1.5 text-xs text-white placeholder-neutral-500 outline-none focus:border-amber-400/60"
            />
          </div>
        </div>

        {tab === 'audit' && (
          <div className="space-y-3">
            <div className="flex items-center justify-between text-[11px] text-neutral-400">
              <span>
                {isEn
                  ? `Showing ${filteredAudit.length} event(s) in #${state?.chat?.roomCode || 'geral'}`
                  : `Exibindo ${filteredAudit.length} registro(s) em #${state?.chat?.roomCode || 'geral'}`}
              </span>
              {canClearAudit && auditLog.length > 0 && (
                <button
                  type="button"
                  disabled={busy}
                  onClick={() => void clearAudit()}
                  className="inline-flex items-center gap-1 rounded-lg border border-red-500/35 bg-red-500/15 px-2.5 py-1 text-[11px] font-semibold text-red-200 hover:bg-red-500/25"
                >
                  <Trash2 size={11} />
                  <span>{isEn ? 'Clear Audit' : 'Limpar Auditoria'}</span>
                </button>
              )}
            </div>

            {filteredAudit.length === 0 ? (
              <div className="rounded-xl border border-dashed border-white/10 p-8 text-center text-xs text-neutral-500">
                {isEn ? 'No moderation logs matching this filter.' : 'Nenhuma ação administrativa registrada para este filtro.'}
              </div>
            ) : (
              <div className="max-h-[430px] space-y-2 overflow-y-auto pr-1">
                {filteredAudit.map((entry) => (
                  <div
                    key={entry.id + entry.timestampMs}
                    className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-white/10 bg-black/60 px-3.5 py-2.5 text-xs"
                  >
                    <div className="space-y-0.5">
                      <div className="flex flex-wrap items-center gap-1.5">
                        <span className="rounded border border-amber-400/40 bg-amber-500/15 px-1.5 py-0.5 font-mono-geist text-[10px] font-bold text-amber-200">
                          {entry.action.toUpperCase()}
                        </span>
                        <span className="font-semibold text-white">{entry.actorName}</span>
                        {entry.actorRole && (
                          <span className="text-[10px] text-neutral-400">({entry.actorRole.toUpperCase()})</span>
                        )}
                        {entry.targetName && (
                          <span className="text-neutral-300">→ {entry.targetName}</span>
                        )}
                        {entry.value && (
                          <span className="font-mono-geist text-[11px] text-emerald-300">[{entry.value}]</span>
                        )}
                      </div>
                      {entry.reason && (
                        <div className="text-[11px] text-neutral-400">
                          {isEn ? 'Reason:' : 'Motivo:'} {entry.reason}
                        </div>
                      )}
                    </div>
                    <span className="font-mono-geist text-[10px] text-neutral-500">
                      {fmtStamp(entry.timestampMs, isEn ? 'en-US' : 'pt-BR')}
                    </span>
                  </div>
                ))}
              </div>
            )}
          </div>
        )}

        {tab === 'engine' && (
          <div className="space-y-3">
            <div className="flex items-center justify-between text-[11px] text-neutral-400">
              <div className="flex items-center gap-2">
                <Activity size={13} className="text-emerald-400" />
                <span>
                  {metrics
                    ? `CPU ${metrics.backendCpuPct.toFixed(1)}% · RAM ${metrics.backendRamMb.toFixed(0)} MB · Uptime ${metrics.backendUptimeSec}s`
                    : 'EchoStatus Engine Logs'}
                </span>
              </div>
              {errorLines.length > 0 && (
                <button
                  type="button"
                  onClick={() => void clearEngineLogs()}
                  className="inline-flex items-center gap-1 rounded-lg border border-red-500/35 bg-red-500/15 px-2.5 py-1 text-[11px] font-semibold text-red-200 hover:bg-red-500/25"
                >
                  <Trash2 size={11} />
                  <span>{isEn ? 'Clear Logs' : 'Limpar Logs'}</span>
                </button>
              )}
            </div>
            <div className="max-h-[430px] overflow-y-auto rounded-xl border border-white/10 bg-black/80 p-3 font-mono-geist text-xs">
              {filteredErrors.length === 0 ? (
                <div className="py-8 text-center text-neutral-600">
                  {isEn ? 'No system error logs recorded.' : 'Nenhum erro ou log crítico do motor registrado.'}
                </div>
              ) : (
                filteredErrors.map((line, i) => (
                  <div key={`${i}-${line}`} className="py-0.5 text-neutral-300 break-all">
                    {line}
                  </div>
                ))
              )}
            </div>
          </div>
        )}

        {tab === 'members' && (
          <div className="max-h-[430px] space-y-2 overflow-y-auto pr-1">
            {peers.length === 0 ? (
              <div className="rounded-xl border border-dashed border-white/10 p-8 text-center text-xs text-neutral-500">
                {isEn ? 'No members synced in this room yet.' : 'Nenhum membro carregado nesta sala ainda.'}
              </div>
            ) : (
              peers.map((p) => (
                <div
                  key={p.senderId}
                  className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-white/10 bg-black/60 px-3.5 py-2.5 text-xs"
                >
                  <div>
                    <div className="flex flex-wrap items-center gap-1.5">
                      <span
                        className={`h-2 w-2 rounded-full ${p.isOnline ? 'bg-emerald-400' : 'bg-neutral-600'}`}
                      />
                      <span className="font-semibold text-white">{p.forcedNickname || p.displayName}</span>
                      {p.role && (
                        <span className="rounded border border-amber-400/40 bg-amber-500/15 px-1.5 py-0.5 text-[9px] font-bold text-amber-200">
                          {p.role.toUpperCase()}
                        </span>
                      )}
                      {p.isDev && (
                        <span className="rounded border border-violet-400/50 bg-violet-500/20 px-1.5 py-0.5 text-[9px] font-bold text-violet-200">
                          DEV
                        </span>
                      )}
                      {p.isMuted && (
                        <span className="rounded border border-amber-500/40 bg-amber-500/15 px-1.5 py-0.5 text-[9px] font-bold text-amber-300">
                          MUTADO
                        </span>
                      )}
                      {p.isBanned && (
                        <span className="rounded border border-red-500/45 bg-red-500/20 px-1.5 py-0.5 text-[9px] font-bold text-red-300">
                          BANIDO
                        </span>
                      )}
                    </div>
                    <div className="mt-0.5 font-mono-geist text-[10px] text-neutral-500">
                      ID: {p.senderId} {p.inVoiceCall ? '· Em Call de Voz' : ''}
                    </div>
                  </div>
                  <span className="font-mono-geist text-[10px] text-neutral-500">
                    {fmtStamp(p.lastSeenMs, isEn ? 'en-US' : 'pt-BR')}
                  </span>
                </div>
              ))
            )}
          </div>
        )}
      </section>
    </div>
  )
}
