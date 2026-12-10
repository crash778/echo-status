import { useEffect, useState } from 'react'
import {
  Archive,
  Clock,
  FileArchive,
  FolderOpen,
  Gamepad2,
  Hash,
  Loader2,
  MessageSquare,
  ShieldCheck,
  Sparkles,
  Trash2,
  Users,
} from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'
import type { PackageAnalyzeStatus, PackageStats, SavedPackageMeta } from '@/types/echo'

export function PackagePage() {
  const { lang, notify } = useEcho()
  const isEn = lang === 'en'

  const [zipPath, setZipPath] = useState('')
  const [status, setStatus] = useState<PackageAnalyzeStatus | null>(null)
  const [stats, setStats] = useState<PackageStats | null>(null)
  const [savedList, setSavedList] = useState<SavedPackageMeta[]>([])
  const [busy, setBusy] = useState(false)

  const loadSaved = async () => {
    const res = await api.listSavedPackages()
    if (res.ok && res.data?.items) {
      setSavedList(res.data.items)
    }
  }

  useEffect(() => {
    void loadSaved()
    void api.getPackageStatus().then((res) => {
      if (res.ok && res.data?.status) {
        setStatus(res.data.status)
        if (res.data.status.result) setStats(res.data.status.result)
      }
    })
  }, [])

  useEffect(() => {
    if (!status?.running) return
    const id = window.setInterval(async () => {
      const res = await api.getPackageStatus()
      if (res.ok && res.data?.status) {
        setStatus(res.data.status)
        if (!res.data.status.running) {
          if (res.data.status.result) {
            setStats(res.data.status.result)
            void loadSaved()
            notify(isEn ? 'Discord package analyzed!' : 'Pacote do Discord analisado com sucesso!', 'ok')
          } else if (res.data.status.errorMessage) {
            notify(res.data.status.errorMessage, 'error')
          }
        }
      }
    }, 550)
    return () => window.clearInterval(id)
  }, [isEn, notify, status?.running])

  const onPickZip = async () => {
    const picked = await window.electronAPI?.app?.pickZipFile?.()
    if (picked) setZipPath(picked)
  }

  const onStartAnalyze = async () => {
    if (!zipPath.trim()) {
      notify(isEn ? 'Select the Discord .zip package first.' : 'Selecione o arquivo .zip do pacote Discord.', 'error')
      return
    }
    setBusy(true)
    try {
      const res = await api.analyzePackageZip(zipPath.trim(), true)
      if (res.ok && res.data?.ok) {
        setStatus(res.data.status)
      } else {
        notify(res.data?.error || 'Erro iniciando análise.', 'error')
      }
    } finally {
      setBusy(false)
    }
  }

  const onOpenSaved = async (id: string) => {
    const res = await api.viewSavedPackage(id)
    if (res.ok && res.data?.stats) {
      setStats(res.data.stats)
    }
  }

  const onDeleteSaved = async (id: string) => {
    const res = await api.deleteSavedPackage(id)
    if (res.ok) {
      void loadSaved()
    }
  }

  const maxHour = stats ? Math.max(1, ...stats.messages.byHour) : 1

  return (
    <div className="space-y-4">
      <section className="echo-card rounded-2xl p-4 space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <div className="flex items-center gap-2">
              <FileArchive size={18} className="texto-neon" />
              <h1 className="text-lg font-bold text-white">
                {isEn ? 'Discord Data Package Analyzer' : 'Analisador do Pacote de Dados (ZIP)'}
              </h1>
              <span className="inline-flex items-center gap-1 rounded-full border border-emerald-500/35 bg-emerald-500/10 px-2 py-0.5 text-[10px] font-semibold text-emerald-300">
                <ShieldCheck size={10} />
                <span>100% Offline</span>
              </span>
            </div>
            <p className="mt-1 text-xs text-neutral-400">
              {isEn
                ? 'Inspect your official Discord data export .zip locally: top friends/DMs, peak hours, top words, custom emojis, games & spending.'
                : 'Analise seu arquivo .zip oficial do Discord sem enviar nada para fora: top DMs/canais, horários de pico, palavras, emojis e jogos.'}
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <input
            type="text"
            value={zipPath}
            onChange={(e) => setZipPath(e.target.value)}
            placeholder={isEn ? 'Path to Discord package.zip...' : 'Caminho do arquivo package.zip do Discord...'}
            className="flex-1 min-w-[260px] rounded-xl border border-white/10 bg-black/70 px-3 py-2 font-mono-geist text-xs text-white placeholder-neutral-500 focus:border-emerald-400/50 focus:outline-none"
          />
          <button
            type="button"
            onClick={() => void onPickZip()}
            className="flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/10 px-3.5 py-2 text-xs font-semibold text-white hover:bg-white/15"
          >
            <FolderOpen size={13} />
            <span>{isEn ? 'Browse ZIP' : 'Escolher ZIP'}</span>
          </button>
          <button
            type="button"
            disabled={busy || Boolean(status?.running)}
            onClick={() => void onStartAnalyze()}
            className="flex items-center gap-1.5 rounded-xl border border-emerald-500/45 bg-emerald-500/20 px-4 py-2 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/30 disabled:opacity-50"
          >
            {status?.running ? <Loader2 size={13} className="animate-spin" /> : <Sparkles size={13} />}
            <span>{status?.running ? `${status.progress}%` : isEn ? 'Analyze Package' : 'Analisar Pacote'}</span>
          </button>
        </div>

        {status?.running && (
          <div className="space-y-1">
            <div className="flex justify-between text-[11px] text-neutral-400">
              <span>{status.message}</span>
              <span className="font-mono-geist text-emerald-300">{status.progress}%</span>
            </div>
            <div className="h-1.5 w-full overflow-hidden rounded-full bg-white/10">
              <div
                className="h-full bg-emerald-400 transition-all duration-200"
                style={{ width: `${status.progress}%` }}
              />
            </div>
          </div>
        )}
      </section>

      {savedList.length > 0 && (
        <section className="echo-card rounded-2xl p-4 space-y-2.5">
          <div className="flex items-center gap-2 text-xs font-semibold text-neutral-300">
            <Archive size={14} className="texto-neon" />
            <span>{isEn ? 'Saved Analyses' : 'Análises Salvas'}</span>
          </div>
          <div className="flex flex-wrap gap-2">
            {savedList.map((item) => (
              <div
                key={item.id}
                className="flex items-center gap-2 rounded-xl border border-white/10 bg-black/55 px-3 py-1.5 text-xs"
              >
                <button
                  type="button"
                  onClick={() => void onOpenSaved(item.id)}
                  className="text-left hover:text-emerald-300"
                >
                  <span className="font-semibold text-white">{item.displayName}</span>{' '}
                  <span className="text-[11px] text-neutral-400">
                    ({item.totalMessages.toLocaleString()} msgs)
                  </span>
                </button>
                <button
                  type="button"
                  onClick={() => void onDeleteSaved(item.id)}
                  className="rounded p-0.5 text-neutral-500 hover:text-red-300"
                >
                  <Trash2 size={11} />
                </button>
              </div>
            ))}
          </div>
        </section>
      )}

      {stats && (
        <div className="space-y-4">
          {/* Resumo da Conta */}
          <section className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <div className="echo-card rounded-2xl p-4 flex items-center gap-3">
              {stats.account.avatarDataUrl ? (
                <img
                  src={stats.account.avatarDataUrl}
                  alt=""
                  className="h-11 w-11 rounded-full object-cover border border-white/15"
                />
              ) : (
                <div className="flex h-11 w-11 items-center justify-center rounded-full bg-emerald-500/20 text-emerald-300 font-bold">
                  {stats.account.displayName.slice(0, 1).toUpperCase()}
                </div>
              )}
              <div className="min-w-0">
                <div className="truncate text-sm font-bold text-white">{stats.account.displayName}</div>
                <div className="truncate font-mono-geist text-[11px] text-neutral-400">
                  @{stats.account.username}
                </div>
              </div>
            </div>

            <div className="echo-card rounded-2xl p-4 space-y-1">
              <div className="flex items-center gap-1.5 text-xs text-neutral-400">
                <MessageSquare size={13} className="texto-neon" />
                <span>{isEn ? 'Messages Sent' : 'Mensagens Enviadas'}</span>
              </div>
              <div className="font-mono-geist text-2xl font-bold text-white">
                {stats.messages.totalMessages.toLocaleString()}
              </div>
              <div className="text-[11px] text-neutral-500">
                {stats.messages.averageWords} {isEn ? 'words/msg avg' : 'palavras por msg'}
              </div>
            </div>

            <div className="echo-card rounded-2xl p-4 space-y-1">
              <div className="flex items-center gap-1.5 text-xs text-neutral-400">
                <Users size={13} className="texto-neon" />
                <span>{isEn ? 'Servers & Channels' : 'Servidores & Canais'}</span>
              </div>
              <div className="font-mono-geist text-2xl font-bold text-white">
                {stats.servers.count} <span className="text-xs text-neutral-400">servs</span>
              </div>
              <div className="text-[11px] text-neutral-500">
                {stats.messages.channelsVisited} {isEn ? 'chats visited' : 'conversas registradas'}
              </div>
            </div>

            <div className="echo-card rounded-2xl p-4 space-y-1">
              <div className="flex items-center gap-1.5 text-xs text-neutral-400">
                <Sparkles size={13} className="texto-neon" />
                <span>{isEn ? 'Activity & Billing' : 'Eventos & Gastos'}</span>
              </div>
              <div className="font-mono-geist text-xl font-bold text-white">
                {stats.billing.totalSpent > 0
                  ? `${stats.billing.currency} ${stats.billing.totalSpent.toFixed(2)}`
                  : `${stats.activity.totalEvents.toLocaleString()} ev`}
              </div>
              <div className="text-[11px] text-neutral-500">
                {stats.messages.totalLinks.toLocaleString()} links · {stats.billing.supportTickets} tickets
              </div>
            </div>
          </section>

          {/* Horario de Pico + Top Canais */}
          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
            <section className="echo-card rounded-2xl p-4 space-y-3">
              <div className="flex items-center gap-2">
                <Clock size={15} className="texto-neon" />
                <h2 className="text-sm font-semibold text-white">
                  {isEn ? 'Activity by Hour (UTC)' : 'Horários de Pico (00h–23h UTC)'}
                </h2>
              </div>
              <div className="flex h-36 items-end gap-1 pt-2">
                {stats.messages.byHour.map((count, hour) => {
                  const pct = Math.max(4, Math.round((count / maxHour) * 100))
                  return (
                    <div key={hour} className="flex flex-1 flex-col items-center gap-1 group">
                      <div
                        title={`${String(hour).padStart(2, '0')}h: ${count.toLocaleString()} msgs`}
                        className="w-full rounded-t bg-emerald-400/75 group-hover:bg-emerald-300 transition-all"
                        style={{ height: `${pct}%` }}
                      />
                      <span className="font-mono-geist text-[9px] text-neutral-500">
                        {hour % 3 === 0 ? hour : ''}
                      </span>
                    </div>
                  )
                })}
              </div>
            </section>

            <section className="echo-card rounded-2xl p-4 space-y-3">
              <div className="flex items-center gap-2">
                <Hash size={15} className="texto-neon" />
                <h2 className="text-sm font-semibold text-white">
                  {isEn ? 'Top DMs & Channels' : 'Top Conversas (DMs e Canais)'}
                </h2>
              </div>
              <div className="max-h-44 overflow-y-auto space-y-1.5 pr-1">
                {stats.messages.topChannels.map((ch, idx) => (
                  <div
                    key={ch.id}
                    className="flex items-center justify-between gap-2 rounded-lg bg-black/55 px-3 py-1.5 text-xs"
                  >
                    <span className="truncate text-neutral-200">
                      <span className="font-mono-geist text-neutral-500 mr-2">#{idx + 1}</span>
                      {ch.name}
                    </span>
                    <span className="font-mono-geist font-semibold text-emerald-300">
                      {ch.messages.toLocaleString()}
                    </span>
                  </div>
                ))}
              </div>
            </section>
          </div>

          {/* Top Palavras + Top Jogos + Top Emojis */}
          <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
            <section className="echo-card rounded-2xl p-4 space-y-2.5">
              <h2 className="text-sm font-semibold text-white">
                {isEn ? 'Most Used Words' : 'Palavras Mais Usadas'}
              </h2>
              <div className="flex flex-wrap gap-1.5">
                {stats.messages.topWords.map((w) => (
                  <span
                    key={w.key}
                    className="rounded-lg border border-white/10 bg-black/60 px-2.5 py-1 text-xs text-neutral-200"
                  >
                    {w.key} <span className="font-mono-geist text-emerald-400">×{w.count}</span>
                  </span>
                ))}
              </div>
            </section>

            <section className="echo-card rounded-2xl p-4 space-y-2.5">
              <div className="flex items-center gap-2">
                <Gamepad2 size={15} className="texto-neon" />
                <h2 className="text-sm font-semibold text-white">
                  {isEn ? 'Top Detected Games' : 'Jogos & Apps na Atividade'}
                </h2>
              </div>
              {stats.activity.topGames.length === 0 ? (
                <p className="text-xs text-neutral-500">
                  {isEn ? 'No game activity logs present.' : 'Sem eventos de jogos no pacote.'}
                </p>
              ) : (
                <div className="space-y-1.5">
                  {stats.activity.topGames.map((g) => (
                    <div key={g.id} className="flex items-center justify-between gap-2 text-xs">
                      <div className="flex items-center gap-2 min-w-0">
                        {g.iconUrl && <img src={g.iconUrl} alt="" className="h-5 w-5 rounded" />}
                        <span className="truncate text-neutral-200">{g.name}</span>
                      </div>
                      <span className="font-mono-geist text-emerald-300">{g.events}</span>
                    </div>
                  ))}
                </div>
              )}
            </section>

            <section className="echo-card rounded-2xl p-4 space-y-2.5">
              <h2 className="text-sm font-semibold text-white">
                {isEn ? 'Top Custom Emojis' : 'Top Emojis Customizados'}
              </h2>
              {stats.messages.topEmojis.length === 0 ? (
                <p className="text-xs text-neutral-500">
                  {isEn ? 'No custom emojis counted.' : 'Nenhum emoji customizado registrado.'}
                </p>
              ) : (
                <div className="flex flex-wrap gap-2">
                  {stats.messages.topEmojis.map((em) => (
                    <div
                      key={em.id}
                      className="flex items-center gap-1.5 rounded-lg border border-white/10 bg-black/55 px-2 py-1 text-xs"
                    >
                      {em.url && <img src={em.url} alt="" className="h-4 w-4" />}
                      <span className="text-neutral-300">:{em.name}:</span>
                      <span className="font-mono-geist text-emerald-400">{em.count}</span>
                    </div>
                  ))}
                </div>
              )}
            </section>
          </div>
        </div>
      )}
    </div>
  )
}
