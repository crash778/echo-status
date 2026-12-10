import { useEffect, useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { CheckCircle2, Music2, Sparkles, X } from 'lucide-react'
import { useEcho } from '@/context/EchoContext'
import { api } from '@/lib/api'

export function LyricsFoundChatBox() {
  const navigate = useNavigate()
  const { state, lang, refreshState } = useEcho()
  const [dismissedIds, setDismissedIds] = useState<string[]>([])
  const notifiedIdRef = useRef('')

  const notice = state?.aiStatus?.foundNotice ?? null
  const isEn = lang === 'en'

  useEffect(() => {
    if (!notice?.id || notifiedIdRef.current === notice.id) return
    notifiedIdRef.current = notice.id
    try {
      if (typeof Notification !== 'undefined' && Notification.permission === 'granted') {
        const trackTitle = notice.artistName ? `${notice.trackName} — ${notice.artistName}` : notice.trackName
        new Notification(isEn ? 'EchoStatus AI found lyrics!' : 'EchoStatus IA achou a letra da música!', {
          body: `${trackTitle} (${notice.lineCount} ${isEn ? 'lines' : 'versos'} · ${notice.sourceLabel})`,
        })
      }
    } catch {
      // ignore desktop notification restrictions
    }
  }, [notice?.id, notice?.trackName, notice?.artistName, notice?.lineCount, notice?.sourceLabel, isEn])

  if (!notice || !notice.id || dismissedIds.includes(notice.id)) {
    return null
  }

  const trackLabel = notice.artistName ? `${notice.trackName} — ${notice.artistName}` : notice.trackName

  const dismiss = async () => {
    setDismissedIds((prev) => (prev.includes(notice.id) ? prev : [...prev, notice.id]))
    try {
      await api.dismissAiFoundNotice(notice.id)
      void refreshState()
    } catch {
      // ignore
    }
  }

  const openLyrics = async () => {
    await dismiss()
    navigate('/letras')
  }

  return (
    <div
      role="dialog"
      aria-live="polite"
      data-testid="lyrics-found-chatbox"
      className="fixed bottom-6 right-6 z-[9986] w-[400px] max-w-[calc(100vw-2rem)] rounded-2xl border border-emerald-400/50 bg-neutral-950/95 p-4 shadow-2xl shadow-black/95 backdrop-blur-md animate-in fade-in-0 slide-in-from-bottom-4 duration-200"
    >
      {/* Cabeçalho estilo Chat Box */}
      <div className="mb-3 flex items-center justify-between gap-2">
        <div className="flex items-center gap-2.5 min-w-0">
          <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl border border-emerald-400/45 bg-emerald-500/20 text-emerald-300">
            <Sparkles size={16} />
          </div>
          <div className="min-w-0">
            <div className="text-[10px] font-semibold uppercase tracking-wider text-emerald-300">
              {isEn ? 'EchoStatus AI • Lyrics Found' : 'EchoStatus IA • Letra Encontrada'}
            </div>
            <h3 className="truncate text-xs font-bold text-white">
              {isEn ? 'Found the song lyrics!' : 'Achou a letra da música!'}
            </h3>
          </div>
        </div>

        <button
          type="button"
          onClick={() => void dismiss()}
          className="rounded-lg p-1 text-neutral-500 transition-colors hover:bg-white/10 hover:text-white"
          title={isEn ? 'Dismiss' : 'Fechar'}
        >
          <X size={15} />
        </button>
      </div>

      {/* Balão estilo Chat Box */}
      <div className="space-y-2 rounded-xl rounded-tl-sm border border-emerald-400/30 bg-emerald-500/[0.09] px-3.5 py-3 text-xs leading-relaxed text-neutral-100">
        <div className="flex items-start gap-2">
          <CheckCircle2 size={15} className="mt-0.5 shrink-0 text-emerald-400" />
          <p>
            {isEn ? (
              <>
                Finished analyzing <span className="font-semibold text-white">{trackLabel}</span>: synced{' '}
                <span className="font-semibold text-emerald-300">{notice.lineCount} lines</span> via{' '}
                <span className="font-medium text-emerald-200">{notice.sourceLabel}</span>.
              </>
            ) : (
              <>
                Achei a letra de <span className="font-semibold text-white">{trackLabel}</span>:{' '}
                <span className="font-semibold text-emerald-300">{notice.lineCount} versos sincronizados</span> via{' '}
                <span className="font-medium text-emerald-200">{notice.sourceLabel}</span>!
              </>
            )}
          </p>
        </div>
        {notice.previewLine && (
          <div className="truncate rounded-lg border border-white/10 bg-black/45 px-2.5 py-1.5 font-mono-geist text-[11px] text-emerald-200/90">
            “{notice.previewLine}”
          </div>
        )}
      </div>

      <div className="mt-3 flex flex-wrap items-center justify-end gap-2">
        <button
          type="button"
          onClick={() => void dismiss()}
          className="rounded-xl border border-white/10 bg-white/5 px-3 py-1.5 text-[11px] font-medium text-neutral-300 hover:bg-white/10 hover:text-white"
        >
          {isEn ? 'Close' : 'Fechar'}
        </button>
        <button
          type="button"
          onClick={() => void openLyrics()}
          className="flex items-center gap-1.5 rounded-xl border border-emerald-400/50 bg-emerald-400 px-3 py-1.5 text-[11px] font-bold text-black hover:bg-emerald-300"
        >
          <Music2 size={12} />
          <span>{isEn ? 'View Lyrics' : 'Ver Letra Agora'}</span>
        </button>
      </div>
    </div>
  )
}
