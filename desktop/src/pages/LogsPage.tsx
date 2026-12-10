import { useCallback, useEffect, useState } from 'react'
import { AlertCircle, BarChart3, FileText, RefreshCw, Trash2 } from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'
import type { ChangelogEntry, PlayHistoryItem } from '@/types/echo'

export function LogsPage() {
  const { t, notify } = useEcho()
  const [tab, setTab] = useState<'changelog' | 'history' | 'errors'>('changelog')
  const [changelog, setChangelog] = useState<ChangelogEntry[]>([])
  const [history, setHistory] = useState<{
    totalPlays: number
    totalUniqueTracks: number
    items: PlayHistoryItem[]
  }>({ totalPlays: 0, totalUniqueTracks: 0, items: [] })
  const [errorLines, setErrorLines] = useState<string[]>([])

  const loadAll = useCallback(async () => {
    const [cl, ph, err] = await Promise.all([
      api.getChangelog(),
      api.getPlayHistory(),
      api.getErrorLogs(),
    ])
    if (cl.ok && cl.data.entries) setChangelog(cl.data.entries)
    if (ph.ok && ph.data.items) {
      setHistory({
        totalPlays: ph.data.totalPlays,
        totalUniqueTracks: ph.data.totalUniqueTracks,
        items: ph.data.items,
      })
    }
    if (err.ok && err.data.lines) setErrorLines(err.data.lines)
  }, [])

  useEffect(() => {
    void loadAll()
  }, [loadAll])

  const clearErrors = async () => {
    const res = await api.clearErrorLogs()
    if (res.ok) {
      setErrorLines([])
      notify(t.toasts.logsCleared, 'info')
    }
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-lg font-bold text-white">{t.logs.title}</h1>
          <p className="text-xs text-neutral-400">{t.logs.subtitle}</p>
        </div>

        <div className="flex items-center gap-1 rounded-xl border border-white/10 bg-black/70 p-1">
          {[
            { id: 'changelog' as const, label: t.logs.tabChangelog, icon: FileText, help: t.help.logTabChangelog },
            { id: 'history' as const, label: t.logs.tabHistory, icon: BarChart3, help: t.help.logTabHistory },
            { id: 'errors' as const, label: t.logs.tabErrors, icon: AlertCircle, help: t.help.logTabErrors },
          ].map((tb) => {
            const Icon = tb.icon
            const active = tab === tb.id
            return (
              <button
                key={tb.id}
                type="button"
                onClick={() => setTab(tb.id)}
                data-help={tb.help}
                className={`flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-xs font-medium transition-colors ${
                  active ? 'bg-white text-black font-semibold' : 'text-neutral-400 hover:text-white'
                }`}
              >
                <Icon size={13} />
                <span>{tb.label}</span>
              </button>
            )
          })}
        </div>
      </div>

      {tab === 'changelog' && (
        <div className="space-y-3 animate-in fade-in-0 duration-200">
          {changelog.map((entry) => (
            <section
              key={entry.version}
              className={`echo-card rounded-2xl p-5 space-y-3 ${
                entry.bigUpdate ? 'border-yellow-400/25' : ''
              }`}
            >
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex flex-wrap items-center gap-2.5">
                  <span className="rounded-lg border border-white/15 bg-white/10 px-2.5 py-1 font-mono-geist text-xs font-bold text-white">
                    {entry.version}
                  </span>
                  {entry.bigUpdate && (
                    <span
                      aria-label="BIG UPDATE!"
                      className="inline-flex items-center rounded-lg border border-yellow-400/45 bg-yellow-400/10 px-2.5 py-0.5 font-mono-geist text-xs font-extrabold tracking-wider select-none"
                    >
                      {'BIG UPDATE!'.split('').map((ch, idx) => (
                        <span
                          key={idx}
                          className="big-update-letter"
                          style={{
                            animationDelay: `${idx * 75}ms`,
                            width: ch === ' ' ? '0.35rem' : undefined,
                          }}
                        >
                          {ch === ' ' ? '\u00A0' : ch}
                        </span>
                      ))}
                    </span>
                  )}
                </div>
                <span className="font-mono-geist text-xs text-neutral-500">{entry.date}</span>
              </div>
              {entry.added.length > 0 && (
                <ul className="space-y-1 text-xs text-emerald-300/90">
                  {entry.added.map((line) => (
                    <li key={line}>+ {line}</li>
                  ))}
                </ul>
              )}
              {entry.changed.length > 0 && (
                <ul className="space-y-1 text-xs text-neutral-300">
                  {entry.changed.map((line) => (
                    <li key={line}>~ {line}</li>
                  ))}
                </ul>
              )}
              {entry.removed.length > 0 && (
                <ul className="space-y-1 text-xs text-red-300/80">
                  {entry.removed.map((line) => (
                    <li key={line}>- {line}</li>
                  ))}
                </ul>
              )}
            </section>
          ))}
        </div>
      )}

      {tab === 'history' && (
        <section className="echo-card rounded-2xl p-5 space-y-4 animate-in fade-in-0 duration-200">
          <div className="flex flex-wrap items-center justify-between gap-2 border-b border-white/10 pb-3">
            <span className="text-sm font-semibold text-white">{t.logs.statsTitle}</span>
            <span className="font-mono-geist text-xs text-neutral-400">
              {t.logs.statsSummary(history.totalPlays, history.totalUniqueTracks)}
            </span>
          </div>
          {history.items.length === 0 ? (
            <div className="py-10 text-center text-xs text-neutral-500">{t.logs.emptyHistory}</div>
          ) : (
            <div className="max-h-[420px] space-y-1.5 overflow-y-auto pr-1">
              {history.items.map((item, idx) => (
                <div
                  key={item.trackId}
                  className="flex items-center justify-between rounded-xl border border-white/5 bg-black/50 px-3.5 py-2.5"
                >
                  <div className="flex items-center gap-3 min-w-0">
                    <span className="w-6 font-mono-geist text-xs text-neutral-500">#{idx + 1}</span>
                    <span className="truncate text-xs text-neutral-200">{item.trackId}</span>
                  </div>
                  <span className="rounded-full bg-white/10 px-2.5 py-0.5 font-mono-geist text-xs font-semibold text-white">
                    {item.count}x
                  </span>
                </div>
              ))}
            </div>
          )}
        </section>
      )}

      {tab === 'errors' && (
        <section className="echo-card rounded-2xl p-5 space-y-4 animate-in fade-in-0 duration-200">
          <div className="flex items-center justify-between">
            <span className="text-sm font-semibold text-white">{t.logs.errorsTitle}</span>
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={() => void loadAll()}
                data-help={t.help.logRefresh}
                className="flex items-center gap-1 rounded-lg border border-white/10 bg-white/5 px-2.5 py-1.5 text-xs text-neutral-300 hover:bg-white/10"
              >
                <RefreshCw size={12} />
                <span>{t.logs.refresh}</span>
              </button>
              <button
                type="button"
                onClick={() => void clearErrors()}
                data-help={t.help.logClear}
                className="flex items-center gap-1 rounded-lg border border-red-500/30 bg-red-500/10 px-2.5 py-1.5 text-xs text-red-300 hover:bg-red-500/20"
              >
                <Trash2 size={12} />
                <span>{t.logs.clear}</span>
              </button>
            </div>
          </div>
          <div className="max-h-[420px] overflow-y-auto rounded-xl border border-white/10 bg-black/80 p-3 font-mono-geist text-xs">
            {errorLines.length === 0 ? (
              <div className="py-8 text-center text-neutral-600">{t.logs.emptyErrors}</div>
            ) : (
              errorLines.map((line, i) => (
                <div key={`${i}-${line}`} className="py-0.5 text-neutral-300 break-all">
                  {line}
                </div>
              ))
            )}
          </div>
        </section>
      )}
    </div>
  )
}
