import React, { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { Camera, Monitor, RefreshCw, RotateCcw, Save, Sparkles, UserCircle2 } from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'
import { UserAvatar } from '@/components/ui/UserAvatar'

function readAndShrinkImage(file: File, maxW: number, maxH: number): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onerror = () => reject(new Error('Falha ao ler imagem.'))
    reader.onload = () => {
      const result = String(reader.result || '')
      if (file.type === 'image/gif' && result.length <= 1600000) {
        resolve(result)
        return
      }
      const img = new Image()
      img.onerror = () => resolve(result.slice(0, 1800000))
      img.onload = () => {
        const scale = Math.min(1, maxW / img.width, maxH / img.height)
        const w = Math.max(1, Math.round(img.width * scale))
        const h = Math.max(1, Math.round(img.height * scale))
        const canvas = document.createElement('canvas')
        canvas.width = w
        canvas.height = h
        const ctx = canvas.getContext('2d')
        if (!ctx) {
          resolve(result)
          return
        }
        ctx.drawImage(img, 0, 0, w, h)
        resolve(canvas.toDataURL('image/png', 0.92))
      }
      img.src = result
    }
    reader.readAsDataURL(file)
  })
}

export function ProfilePage() {
  const { state, t, refreshState, notify } = useEcho()
  const avatarInputRef = useRef<HTMLInputElement | null>(null)
  const bannerInputRef = useRef<HTMLInputElement | null>(null)

  const activeAcc = state?.accounts.find(
    (a) => state.activeAccount && a.name.toLowerCase() === state.activeAccount.toLowerCase(),
  )

  const [displayNameDraft, setDisplayNameDraft] = useState('')
  const [handleDraft, setHandleDraft] = useState('')
  const [bioDraft, setBioDraft] = useState('')
  const [bannerColorDraft, setBannerColorDraft] = useState('#141414')
  const [saving, setSaving] = useState(false)
  const [syncing, setSyncing] = useState(false)

  useEffect(() => {
    if (!activeAcc) return
    setDisplayNameDraft(activeAcc.customDisplayName || activeAcc.discordGlobalName || activeAcc.name || '')
    setHandleDraft(activeAcc.customHandle || activeAcc.username || '')
    setBioDraft(activeAcc.customBio || activeAcc.discordBio || '')
    setBannerColorDraft(activeAcc.customBannerColor || activeAcc.discordBannerColor || '#141414')
  }, [
    activeAcc?.name,
    activeAcc?.customDisplayName,
    activeAcc?.customHandle,
    activeAcc?.customBio,
    activeAcc?.customBannerColor,
    activeAcc?.discordGlobalName,
    activeAcc?.discordBio,
    activeAcc?.discordBannerColor,
    activeAcc?.username,
  ])

  if (!activeAcc) {
    return (
      <div className="echo-card rounded-2xl p-8 text-center space-y-3">
        <UserCircle2 size={34} className="mx-auto text-neutral-500" />
        <h1 className="text-lg font-bold text-white">{t.profile.noActiveTitle}</h1>
        <p className="text-xs text-neutral-400">{t.profile.noActiveDesc}</p>
        <div className="pt-2">
          <Link
            to="/contas"
            data-help={t.help.sidebarManageAccounts}
            className="inline-flex items-center rounded-xl bg-white px-4 py-2 text-xs font-semibold text-black hover:bg-neutral-200"
          >
            {t.profile.goAccounts}
          </Link>
        </div>
      </div>
    )
  }

  const mode: 'discord' | 'custom' = activeAcc.profileMode === 'custom' ? 'custom' : 'discord'

  const switchMode = async (nextMode: 'discord' | 'custom') => {
    if (nextMode === mode || saving) return
    setSaving(true)
    try {
      const res = await api.updateProfile({
        accountName: activeAcc.name,
        profileMode: nextMode,
      })
      if (res.ok) {
        notify(
          nextMode === 'custom' ? t.toasts.profileModeCustom : t.toasts.profileModeDiscord,
          'ok',
        )
        await refreshState()
      } else {
        notify(res.data?.error || t.toasts.profileError, 'error')
      }
    } finally {
      setSaving(false)
    }
  }

  const handleAvatarUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return
    setSaving(true)
    try {
      const dataUrl = await readAndShrinkImage(file, 360, 360)
      const res = await api.updateProfile({
        accountName: activeAcc.name,
        profileMode: 'custom',
        customAvatarDataUrl: dataUrl,
      })
      if (res.ok) {
        notify(t.toasts.profileSaved, 'ok')
        await refreshState()
      } else {
        notify(res.data?.error || t.toasts.profileError, 'error')
      }
    } finally {
      setSaving(false)
    }
  }

  const handleBannerUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return
    setSaving(true)
    try {
      const dataUrl = await readAndShrinkImage(file, 960, 360)
      const res = await api.updateProfile({
        accountName: activeAcc.name,
        profileMode: 'custom',
        customBannerDataUrl: dataUrl,
      })
      if (res.ok) {
        notify(t.toasts.profileSaved, 'ok')
        await refreshState()
      } else {
        notify(res.data?.error || t.toasts.profileError, 'error')
      }
    } finally {
      setSaving(false)
    }
  }

  const saveCustomFields = async () => {
    setSaving(true)
    try {
      const res = await api.updateProfile({
        accountName: activeAcc.name,
        profileMode: 'custom',
        customDisplayName: displayNameDraft,
        customHandle: handleDraft,
        customBio: bioDraft,
        customBannerColor: bannerColorDraft,
      })
      if (res.ok) {
        notify(t.toasts.profileSaved, 'ok')
        await refreshState()
      } else {
        notify(res.data?.error || t.toasts.profileError, 'error')
      }
    } finally {
      setSaving(false)
    }
  }

  const syncFromDiscord = async () => {
    setSyncing(true)
    try {
      const res = await api.refreshProfile()
      if (res.ok) {
        notify(t.toasts.profileSynced, 'ok')
        await refreshState()
      } else {
        notify(res.data?.error || t.toasts.profileError, 'error')
      }
    } finally {
      setSyncing(false)
    }
  }

  const clearCustomData = async () => {
    setSaving(true)
    try {
      const res = await api.updateProfile({
        accountName: activeAcc.name,
        resetCustom: true,
      })
      if (res.ok) {
        notify(t.toasts.profileRestored, 'info')
        await refreshState()
      }
    } finally {
      setSaving(false)
    }
  }

  const shownDisplayName =
    mode === 'custom'
      ? displayNameDraft.trim() || activeAcc.globalName || activeAcc.name
      : activeAcc.discordGlobalName || activeAcc.globalName || activeAcc.name
  const shownHandle =
    mode === 'custom'
      ? handleDraft.trim().replace(/^@+/, '') || activeAcc.displayUsername || activeAcc.username
      : activeAcc.username
  const shownBio = mode === 'custom' ? bioDraft : activeAcc.bio || ''
  const shownBannerColor =
    mode === 'custom'
      ? bannerColorDraft || activeAcc.bannerColor || '#141414'
      : activeAcc.bannerColor || '#141414'

  return (
    <div className="space-y-5">
      {/* Cabecalho com seletor segmentado Discord | Personalizado igual ao PT | EN */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-lg font-bold text-white">{t.profile.title}</h1>
          <p className="text-xs text-neutral-400">{t.profile.subtitle}</p>
        </div>

        <div className="flex flex-wrap items-center gap-2.5">
          {/* Seletor estilo PT / EN */}
          <div
            role="group"
            aria-label="Modo do Perfil"
            className="inline-flex items-center rounded-xl border border-white/10 bg-black/80 p-0.5 backdrop-blur-md"
          >
            <button
              type="button"
              disabled={saving}
              onClick={() => void switchMode('discord')}
              data-help={t.help.profModeDiscord}
              className={`rounded-[10px] px-3 py-1.5 text-xs font-semibold transition-all duration-150 ${
                mode === 'discord'
                  ? 'bg-white text-black shadow-sm'
                  : 'text-neutral-400 hover:text-white'
              }`}
            >
              {t.profile.modeDiscord}
            </button>
            <button
              type="button"
              disabled={saving}
              onClick={() => void switchMode('custom')}
              data-help={t.help.profModeCustom}
              className={`rounded-[10px] px-3 py-1.5 text-xs font-semibold transition-all duration-150 ${
                mode === 'custom'
                  ? 'bg-white text-black shadow-sm'
                  : 'text-neutral-400 hover:text-white'
              }`}
            >
              {t.profile.modeCustom}
            </button>
          </div>

          <button
            type="button"
            disabled={syncing}
            onClick={() => void syncFromDiscord()}
            data-help={t.help.profSyncDiscord}
            className="flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3 py-2 text-xs font-medium text-neutral-200 hover:bg-white/10 disabled:opacity-50"
          >
            <RefreshCw size={13} className={syncing ? 'animate-spin' : ''} />
            <span>{t.profile.syncDiscord}</span>
          </button>
        </div>
      </div>

      {/* Inputs ocultos de upload */}
      <input
        ref={avatarInputRef}
        type="file"
        accept="image/png,image/jpeg,image/webp,image/gif"
        onChange={(e) => void handleAvatarUpload(e)}
        className="hidden"
      />
      <input
        ref={bannerInputRef}
        type="file"
        accept="image/png,image/jpeg,image/webp,image/gif"
        onChange={(e) => void handleBannerUpload(e)}
        className="hidden"
      />

      <div className="grid gap-5 lg:grid-cols-12">
        {/* Card Visual de Perfil (Banner + Foto + Bio — sem status) */}
        <section className="echo-card borda-neon overflow-hidden rounded-2xl lg:col-span-7">
          <div
            className="group relative h-44 w-full overflow-hidden border-b border-white/10"
            style={{
              background: activeAcc.bannerUrl
                ? '#0a0a0a'
                : `linear-gradient(135deg, ${shownBannerColor} 0%, rgba(10,10,10,0.95) 100%)`,
            }}
          >
            {activeAcc.bannerUrl && (
              <img src={activeAcc.bannerUrl} alt="Banner" className="h-full w-full object-cover" />
            )}
            <div className="absolute inset-0 bg-gradient-to-t from-black/70 via-transparent to-transparent" />

            {mode === 'custom' && (
              <button
                type="button"
                onClick={() => bannerInputRef.current?.click()}
                data-help={t.help.profUploadBanner}
                className="absolute top-3 right-3 flex items-center gap-1.5 rounded-xl border border-white/20 bg-black/70 px-3 py-1.5 text-xs font-medium text-white backdrop-blur-md transition-all hover:bg-black/90"
              >
                <Camera size={13} />
                <span>{t.profile.uploadBanner}</span>
              </button>
            )}
          </div>

          <div className="px-6 pb-6">
            <div className="-mt-11 mb-4 flex items-end justify-between">
              <div className="group relative inline-block">
                <UserAvatar
                  name={shownDisplayName}
                  avatarUrl={activeAcc.avatarUrl}
                  size="xl"
                  rounded="full"
                  onlineDot
                  dotActive={!!state?.discordConnected}
                  dotBorderClass="border-[#0a0a0a]"
                  className="ring-4 ring-[#0a0a0a] shadow-2xl"
                />
                {mode === 'custom' && (
                  <button
                    type="button"
                    onClick={() => avatarInputRef.current?.click()}
                    data-help={t.help.profUploadAvatar}
                    className="absolute inset-0 flex items-center justify-center rounded-full bg-black/65 opacity-0 transition-opacity group-hover:opacity-100"
                  >
                    <Camera size={18} className="text-white" />
                  </button>
                )}
              </div>

              <div className="flex flex-wrap items-center gap-2 pb-1">
                <span className="inline-flex items-center gap-1 rounded-full border border-white/15 bg-white/10 px-2.5 py-0.5 text-[10px] font-semibold text-white">
                  {mode === 'custom' ? (
                    <Sparkles size={11} className="texto-neon" />
                  ) : (
                    <Monitor size={11} className="text-neutral-300" />
                  )}
                  <span>
                    {mode === 'custom' ? t.profile.customActiveBadge : t.profile.discordActiveBadge}
                  </span>
                </span>
                <span
                  className={`rounded-full border px-2.5 py-0.5 text-[10px] font-semibold ${
                    state?.discordConnected
                      ? 'border-emerald-500/35 bg-emerald-500/15 text-emerald-300'
                      : 'border-white/10 bg-white/5 text-neutral-400'
                  }`}
                >
                  {state?.discordConnected ? t.profile.connectedBadge : t.profile.disconnectedBadge}
                </span>
              </div>
            </div>

            <div className="space-y-0.5">
              <div className="flex flex-wrap items-center gap-2">
                <h2 className="streamer-sensitive text-xl font-bold tracking-tight text-white">{shownDisplayName}</h2>
                <span className="streamer-sensitive rounded-md border border-white/10 bg-white/5 px-2 py-0.5 font-mono-geist text-[10px] text-neutral-300">
                  {activeAcc.name}
                </span>
              </div>
              {shownHandle && (
                <div className="streamer-sensitive font-mono-geist text-xs text-neutral-400">@{shownHandle}</div>
              )}
            </div>

            <div className="mt-5 rounded-xl border border-white/10 bg-black/60 p-4">
              <div className="mb-1.5 text-[10px] font-semibold uppercase tracking-wider text-neutral-500">
                {t.profile.aboutTitle}
              </div>
              <p className="whitespace-pre-wrap text-sm leading-relaxed text-neutral-200">
                {shownBio.trim() || <span className="text-neutral-600">{t.profile.bioEmpty}</span>}
              </p>
            </div>
          </div>
        </section>

        {/* Painel Direito: Modo Discord vs Modo Personalizado Local */}
        <section className="echo-card rounded-2xl p-5 lg:col-span-5 space-y-4">
          {mode === 'discord' ? (
            <div className="flex h-full flex-col justify-between gap-4">
              <div className="space-y-3">
                <div className="flex items-center gap-2">
                  <Monitor size={16} className="texto-neon" />
                  <h2 className="text-sm font-semibold text-white">{t.profile.discordModeTitle}</h2>
                </div>
                <p className="text-xs leading-relaxed text-neutral-400">
                  {t.profile.discordModeDesc}
                </p>

                <div className="rounded-xl border border-white/10 bg-black/50 p-3.5 space-y-2 text-xs">
                  <div className="flex justify-between">
                    <span className="text-neutral-500">{t.profile.displayNameLabel}</span>
                    <span className="streamer-sensitive font-medium text-white">
                      {activeAcc.discordGlobalName || activeAcc.name}
                    </span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-neutral-500">{t.profile.handleLabel}</span>
                    <span className="streamer-sensitive font-mono-geist text-neutral-300">
                      {activeAcc.username ? `@${activeAcc.username}` : '—'}
                    </span>
                  </div>
                </div>
              </div>

              <div className="space-y-2">
                <button
                  type="button"
                  disabled={syncing}
                  onClick={() => void syncFromDiscord()}
                  data-help={t.help.profSyncDiscord}
                  className="flex w-full items-center justify-center gap-2 rounded-xl bg-white py-2.5 text-xs font-semibold text-black hover:bg-neutral-200 disabled:opacity-50"
                >
                  <RefreshCw size={14} className={syncing ? 'animate-spin' : ''} />
                  <span>{t.profile.syncDiscord}</span>
                </button>
                <button
                  type="button"
                  onClick={() => void switchMode('custom')}
                  data-help={t.help.profModeCustom}
                  className="flex w-full items-center justify-center gap-2 rounded-xl border border-white/15 bg-white/5 py-2.5 text-xs font-medium text-neutral-200 hover:bg-white/10"
                >
                  <Sparkles size={14} className="texto-neon" />
                  <span>{t.profile.modeCustom}</span>
                </button>
              </div>
            </div>
          ) : (
            <div className="space-y-3.5">
              <div>
                <div className="flex items-center justify-between gap-2">
                  <h2 className="text-sm font-semibold text-white">{t.profile.customModeTitle}</h2>
                  {activeAcc.hasCustomOverrides && (
                    <button
                      type="button"
                      disabled={saving}
                      onClick={() => void clearCustomData()}
                      data-help={t.help.profClearCustom}
                      className="flex items-center gap-1 rounded-lg border border-white/10 px-2 py-1 text-[10px] text-neutral-400 hover:text-white"
                    >
                      <RotateCcw size={11} />
                      <span>{t.profile.restoreDiscord}</span>
                    </button>
                  )}
                </div>
                <p className="mt-1 text-xs text-neutral-400">{t.profile.customModeDesc}</p>
              </div>

              <div className="grid grid-cols-2 gap-2">
                <button
                  type="button"
                  onClick={() => avatarInputRef.current?.click()}
                  data-help={t.help.profUploadAvatar}
                  className="flex items-center justify-center gap-2 rounded-xl border border-white/15 bg-white/5 py-2 text-xs font-medium text-white transition-colors hover:bg-white/10"
                >
                  <Camera size={14} />
                  <span>{t.profile.uploadAvatar}</span>
                </button>
                <button
                  type="button"
                  onClick={() => bannerInputRef.current?.click()}
                  data-help={t.help.profUploadBanner}
                  className="flex items-center justify-center gap-2 rounded-xl border border-white/15 bg-white/5 py-2 text-xs font-medium text-white transition-colors hover:bg-white/10"
                >
                  <Camera size={14} />
                  <span>{t.profile.uploadBanner}</span>
                </button>
              </div>

              <div className="grid grid-cols-2 gap-2.5">
                <div>
                  <label className="mb-1 block text-[11px] text-neutral-400">
                    {t.profile.displayNameLabel}
                  </label>
                  <input
                    type="text"
                    maxLength={40}
                    value={displayNameDraft}
                    onChange={(e) => setDisplayNameDraft(e.target.value)}
                    placeholder={t.profile.displayNamePlaceholder}
                    data-help={t.help.profDisplayName}
                    className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-emerald-500/50"
                  />
                </div>
                <div>
                  <label className="mb-1 block text-[11px] text-neutral-400">
                    {t.profile.handleLabel}
                  </label>
                  <input
                    type="text"
                    maxLength={32}
                    value={handleDraft}
                    onChange={(e) => setHandleDraft(e.target.value)}
                    placeholder={t.profile.handlePlaceholder}
                    data-help={t.help.profHandle}
                    className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-xs text-white outline-none focus:border-emerald-500/50"
                  />
                </div>
              </div>

              <div>
                <label className="mb-1 block text-[11px] text-neutral-400">
                  {t.profile.bannerColorLabel}
                </label>
                <div
                  data-help={t.help.profBannerColor}
                  className="flex items-center gap-2 rounded-xl border border-white/10 bg-black/70 px-3 py-1.5"
                >
                  <input
                    type="color"
                    value={bannerColorDraft}
                    onChange={(e) => setBannerColorDraft(e.target.value.toUpperCase())}
                    className="h-6 w-6 cursor-pointer rounded border-0 bg-transparent p-0"
                  />
                  <input
                    type="text"
                    value={bannerColorDraft}
                    onChange={(e) => setBannerColorDraft(e.target.value.toUpperCase())}
                    className="w-full bg-transparent font-mono-geist text-xs text-white outline-none"
                  />
                </div>
              </div>

              <div>
                <div className="mb-1 flex items-center justify-between text-[11px] text-neutral-400">
                  <label htmlFor="profile-bio-input">{t.profile.bioLabel}</label>
                  <span className="font-mono-geist text-neutral-500">{bioDraft.length}/190</span>
                </div>
                <textarea
                  id="profile-bio-input"
                  rows={3}
                  maxLength={190}
                  value={bioDraft}
                  onChange={(e) => setBioDraft(e.target.value)}
                  placeholder={t.profile.bioPlaceholder}
                  data-help={t.help.profBio}
                  className="w-full resize-none rounded-xl border border-white/10 bg-black/70 p-2.5 text-xs text-white placeholder:text-neutral-600 outline-none focus:border-emerald-500/50"
                />
              </div>

              <button
                type="button"
                disabled={saving}
                onClick={() => void saveCustomFields()}
                data-help={t.help.profSaveCustom}
                className="flex w-full items-center justify-center gap-2 rounded-xl bg-white py-2.5 text-xs font-semibold text-black transition-colors hover:bg-neutral-200 disabled:opacity-50"
              >
                <Save size={14} />
                <span>{t.profile.saveProfile}</span>
              </button>
            </div>
          )}
        </section>
      </div>
    </div>
  )
}
