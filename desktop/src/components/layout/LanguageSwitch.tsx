import { useEcho } from '@/context/EchoContext'

interface LanguageSwitchProps {
  compact?: boolean
}

export function LanguageSwitch({ compact = false }: LanguageSwitchProps) {
  const { lang, setLang, t } = useEcho()

  return (
    <div
      role="group"
      aria-label="Idioma / Language"
      className={`app-no-drag inline-flex items-center rounded-xl border border-white/10 bg-black/80 p-0.5 backdrop-blur-md ${
        compact ? 'flex-col w-full' : 'flex-row'
      }`}
    >
      <button
        type="button"
        onClick={() => setLang('pt')}
        data-help={t.help.langPt}
        className={`flex items-center justify-center gap-1 rounded-[10px] px-2.5 py-1 text-[11px] font-semibold tracking-wide transition-all duration-150 ${
          compact ? 'w-full py-1' : ''
        } ${
          lang === 'pt'
            ? 'bg-white text-black shadow-sm'
            : 'text-neutral-400 hover:text-white'
        }`}
      >
        <span>PT</span>
        {!compact && <span className="text-[9px] opacity-60">BR</span>}
      </button>

      <button
        type="button"
        onClick={() => setLang('en')}
        data-help={t.help.langEn}
        className={`flex items-center justify-center rounded-[10px] px-2.5 py-1 text-[11px] font-semibold tracking-wide transition-all duration-150 ${
          compact ? 'w-full py-1' : ''
        } ${
          lang === 'en'
            ? 'bg-white text-black shadow-sm'
            : 'text-neutral-400 hover:text-white'
        }`}
      >
        <span>EN</span>
      </button>
    </div>
  )
}
