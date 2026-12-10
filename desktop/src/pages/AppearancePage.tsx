import { useEffect, useState } from 'react'
import { Check, Palette, Sparkles } from 'lucide-react'
import { api } from '@/lib/api'
import { ECHO_PRESETS } from '@/lib/theme-presets'
import { useEcho } from '@/context/EchoContext'

export function AppearancePage() {
  const { state, t, refreshState, notify } = useEcho()
  const [accentHex, setAccentHex] = useState('#FFFFFF')
  const [secondaryHex, setSecondaryHex] = useState('#22C55E')
  const [rgbMode, setRgbMode] = useState(false)
  const [rgbSpeed, setRgbSpeed] = useState(4)

  useEffect(() => {
    if (!state?.config) return
    setAccentHex(state.config.AccentHex || '#FFFFFF')
    setSecondaryHex(state.config.SecondaryHex || '#22C55E')
    setRgbMode(state.config.RgbMode)
    setRgbSpeed(state.config.RgbSpeed || 4)
  }, [state?.config])

  const applyPreset = async (key: string, label: string) => {
    const res = await api.applyPreset(key)
    if (res.ok) {
      notify(t.toasts.themeApplied(label), 'ok')
      await refreshState()
    }
  }

  const saveCustomColors = async () => {
    const res = await api.updateConfig({
      PresetName: 'Custom',
      AccentHex: accentHex,
      SecondaryHex: secondaryHex,
      RgbMode: rgbMode,
      RgbSpeed: rgbSpeed,
    })
    if (res.ok) {
      notify(t.toasts.customColorsApplied, 'ok')
      await refreshState()
    }
  }

  const toggleExtra = async (
    key: 'PlayCounterInStatus' | 'TimezoneInStatus' | 'VisualizerInStatus',
  ) => {
    if (!state) return
    const res = await api.updateConfig({ [key]: !state.config[key] })
    if (res.ok) {
      notify(t.toasts.statusFormatUpdated, 'ok')
      await refreshState()
    }
  }

  return (
    <div className="space-y-5">
      <div>
        <h1 className="text-lg font-bold text-white">{t.appearance.title}</h1>
        <p className="text-xs text-neutral-400">{t.appearance.subtitle}</p>
      </div>

      {/* Galeria de Presets */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex items-center gap-2">
          <Palette size={16} className="texto-neon" />
          <h2 className="text-sm font-semibold text-white">{t.appearance.galleryTitle}</h2>
        </div>

        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          {ECHO_PRESETS.map((preset) => {
            const loc = t.appearance.presets[preset.key]
            const displayName = loc?.name ?? preset.name
            const displayDesc = loc?.description ?? preset.description
            const active =
              (state?.config.PresetName || '').toLowerCase() === preset.name.toLowerCase()
            return (
              <button
                key={preset.key}
                type="button"
                onClick={() => void applyPreset(preset.key, displayName)}
                data-help={t.help.appPresetCard}
                className={`group rounded-2xl border p-4 text-left transition-all ${
                  active
                    ? 'border-white/30 bg-white/[0.08] borda-neon'
                    : 'border-white/10 bg-black/60 hover:border-white/25 hover:bg-white/[0.04]'
                }`}
              >
                <div className="flex items-center justify-between">
                  <div className="flex items-center gap-2">
                    <span
                      className="h-4 w-4 rounded-full border border-white/20"
                      style={{ background: preset.secondaryHex }}
                    />
                    <span
                      className="h-4 w-4 rounded-full border border-white/20"
                      style={{ background: preset.accentHex }}
                    />
                    <span className="text-sm font-semibold text-white">{displayName}</span>
                  </div>
                  {active && <Check size={15} className="text-emerald-400" />}
                </div>
                <p className="mt-2 text-xs text-neutral-400">{displayDesc}</p>
              </button>
            )
          })}
        </div>
      </section>

      {/* Personalizacao HEX & RGB */}
      <div className="grid gap-5 lg:grid-cols-2">
        <section className="echo-card rounded-2xl p-5 space-y-4">
          <div className="flex items-center gap-2">
            <Sparkles size={16} className="texto-neon" />
            <h2 className="text-sm font-semibold text-white">{t.appearance.hexRgbTitle}</h2>
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="mb-1 block text-xs text-neutral-400">{t.appearance.accentLabel}</label>
              <div
                data-help={t.help.appAccentHex}
                className="flex items-center gap-2 rounded-xl border border-white/10 bg-black/70 px-2.5 py-1.5"
              >
                <input
                  type="color"
                  value={accentHex}
                  onChange={(e) => setAccentHex(e.target.value.toUpperCase())}
                  className="h-7 w-7 cursor-pointer rounded border-0 bg-transparent p-0"
                />
                <input
                  type="text"
                  value={accentHex}
                  onChange={(e) => setAccentHex(e.target.value.toUpperCase())}
                  className="w-full bg-transparent font-mono-geist text-xs text-white outline-none"
                />
              </div>
            </div>

            <div>
              <label className="mb-1 block text-xs text-neutral-400">{t.appearance.glowLabel}</label>
              <div
                data-help={t.help.appSecondaryHex}
                className="flex items-center gap-2 rounded-xl border border-white/10 bg-black/70 px-2.5 py-1.5"
              >
                <input
                  type="color"
                  value={secondaryHex}
                  onChange={(e) => setSecondaryHex(e.target.value.toUpperCase())}
                  className="h-7 w-7 cursor-pointer rounded border-0 bg-transparent p-0"
                />
                <input
                  type="text"
                  value={secondaryHex}
                  onChange={(e) => setSecondaryHex(e.target.value.toUpperCase())}
                  className="w-full bg-transparent font-mono-geist text-xs text-white outline-none"
                />
              </div>
            </div>
          </div>

          <div className="flex items-center justify-between rounded-xl border border-white/10 bg-black/50 p-3">
            <div>
              <div className="text-xs font-semibold text-white">{t.appearance.rgbTitle}</div>
              <div className="text-[11px] text-neutral-500">{t.appearance.rgbSubtitle}</div>
            </div>
            <button
              type="button"
              onClick={() => setRgbMode((v) => !v)}
              data-help={t.help.appRgbToggle}
              className={`rounded-full px-3 py-1 text-xs font-semibold transition-colors ${
                rgbMode ? 'bg-emerald-500 text-black' : 'bg-white/10 text-neutral-300'
              }`}
            >
              {rgbMode ? t.appearance.rgbOn : t.appearance.rgbOff}
            </button>
          </div>

          {rgbMode && (
            <div className="space-y-1">
              <div className="flex justify-between text-xs text-neutral-400">
                <span>{t.appearance.rgbSpeed}</span>
                <span className="font-mono-geist text-white">{rgbSpeed}/10</span>
              </div>
              <input
                type="range"
                min={1}
                max={10}
                value={rgbSpeed}
                onChange={(e) => setRgbSpeed(Number(e.target.value))}
                data-help={t.help.appRgbSpeed}
                className="w-full accent-emerald-400"
              />
            </div>
          )}

          <button
            type="button"
            onClick={() => void saveCustomColors()}
            data-help={t.help.appSaveColors}
            className="w-full rounded-xl bg-white py-2.5 text-xs font-semibold text-black hover:bg-neutral-200"
          >
            {t.appearance.applyCustom}
          </button>
        </section>

        {/* Extras exibidos no Status do Discord */}
        <section className="echo-card rounded-2xl p-5 space-y-3">
          <h2 className="text-sm font-semibold text-white">{t.appearance.extrasTitle}</h2>
          <p className="text-xs text-neutral-400">{t.appearance.extrasSubtitle}</p>

          {[
            {
              key: 'PlayCounterInStatus' as const,
              title: t.appearance.playCounterTitle,
              desc: t.appearance.playCounterDesc,
              help: t.help.appExtraCounter,
              enabled: !!state?.config.PlayCounterInStatus,
            },
            {
              key: 'TimezoneInStatus' as const,
              title: t.appearance.timezoneTitle,
              desc: t.appearance.timezoneDesc,
              help: t.help.appExtraTimezone,
              enabled: !!state?.config.TimezoneInStatus,
            },
            {
              key: 'VisualizerInStatus' as const,
              title: t.appearance.visualizerTitle,
              desc: t.appearance.visualizerDesc,
              help: t.help.appExtraVisualizer,
              enabled: !!state?.config.VisualizerInStatus,
            },
          ].map((item) => (
            <button
              key={item.key}
              type="button"
              onClick={() => void toggleExtra(item.key)}
              data-help={item.help}
              className="flex w-full items-center justify-between rounded-xl border border-white/10 bg-black/50 p-3.5 text-left transition-colors hover:border-white/20"
            >
              <div>
                <div className="text-xs font-semibold text-white">{item.title}</div>
                <div className="mt-0.5 text-[11px] text-neutral-500">{item.desc}</div>
              </div>
              <span
                className={`rounded-full px-2.5 py-1 text-[11px] font-semibold ${
                  item.enabled
                    ? 'bg-emerald-500/20 text-emerald-300 border border-emerald-500/30'
                    : 'bg-white/5 text-neutral-500 border border-white/10'
                }`}
              >
                {item.enabled ? t.appearance.activePill : t.appearance.hiddenPill}
              </span>
            </button>
          ))}
        </section>
      </div>
    </div>
  )
}
