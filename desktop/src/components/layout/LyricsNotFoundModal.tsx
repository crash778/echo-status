import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { FileText, MessageSquareWarning, Search, X } from 'lucide-react'
import { useEcho } from '@/context/EchoContext'

export function LyricsNotFoundModal() {
  const navigate = useNavigate()
  const { state, t } = useEcho()
  const [dismissedKeys, setDismissedKeys] = useState<string[]>([])

  const trackName = state?.trackName?.trim() ?? ''
  const trackKey = state?.currentTrackId || (trackName ? `${trackName}::${state?.artistName ?? ''}` : '')
  const shouldShow =
    Boolean(state?.lyricsNotFound) &&
    Boolean(trackName) &&
    !state?.hasCustomLyrics &&
    (state?.lyrics?.length ?? 0) === 0 &&
    Boolean(trackKey) &&
    !dismissedKeys.includes(trackKey)

  if (!shouldShow) {
    return null
  }

  const trackLabel = state?.artistName ? `${trackName} — ${state.artistName}` : trackName

  const dismiss = () => {
    setDismissedKeys((prev) => (prev.includes(trackKey) ? prev : [...prev, trackKey]))
  }

  const goTo = (tab: 'search' | 'custom') => {
    dismiss()
    navigate(`/letras?tab=${tab}`)
  }

  return (
    <div
      role="dialog"
      aria-live="polite"
      className="fixed bottom-6 right-6 z-[9985] w-[390px] max-w-[calc(100vw-2rem)] rounded-2xl border border-amber-400/45 bg-neutral-950/95 p-4 shadow-2xl shadow-black/95 backdrop-blur-md animate-in fade-in-0 slide-in-from-bottom-4 duration-200"
    >
      {/* Cabeçalho estilo Chat Box */}
      <div className="mb-3 flex items-center justify-between gap-2">
        <div className="flex items-center gap-2.5 min-w-0">
          <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl border border-amber-400/35 bg-amber-400/15 text-amber-300">
            <MessageSquareWarning size={16} />
          </div>
          <div className="min-w-0">
            <div className="text-[10px] font-semibold uppercase tracking-wider text-amber-300/90">
              {t.lyrics.notFoundAlert.assistantBadge}
            </div>
            <h3 className="truncate text-xs font-bold text-white">{t.lyrics.notFoundAlert.title}</h3>
          </div>
        </div>

        <button
          type="button"
          onClick={dismiss}
          data-help={t.help.notFoundDismiss}
          className="rounded-lg p-1 text-neutral-500 transition-colors hover:bg-white/10 hover:text-white"
        >
          <X size={15} />
        </button>
      </div>

      {/* Balão de mensagem */}
      <div className="rounded-xl rounded-tl-sm border border-amber-400/25 bg-amber-500/[0.08] px-3.5 py-3 text-xs leading-relaxed text-neutral-100">
        {t.lyrics.notFoundAlert.message(trackLabel)}
      </div>

      {/* Ações rápidas */}
      <div className="mt-3 flex flex-wrap items-center justify-end gap-2">
        <button
          type="button"
          onClick={dismiss}
          data-help={t.help.notFoundDismiss}
          className="rounded-xl border border-white/10 bg-white/5 px-3 py-1.5 text-[11px] font-medium text-neutral-300 hover:bg-white/10 hover:text-white"
        >
          {t.lyrics.notFoundAlert.closeBtn}
        </button>
        <button
          type="button"
          onClick={() => goTo('search')}
          data-help={t.help.notFoundSearch}
          className="flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/10 px-3 py-1.5 text-[11px] font-medium text-white hover:bg-white/15"
        >
          <Search size={12} />
          <span>{t.lyrics.notFoundAlert.searchBtn}</span>
        </button>
        <button
          type="button"
          onClick={() => goTo('custom')}
          data-help={t.help.notFoundPaste}
          className="flex items-center gap-1.5 rounded-xl border border-amber-400/45 bg-amber-400 px-3 py-1.5 text-[11px] font-semibold text-black hover:bg-amber-300"
        >
          <FileText size={12} />
          <span>{t.lyrics.notFoundAlert.pasteBtn}</span>
        </button>
      </div>
    </div>
  )
}
