import { useCallback, useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import {
  AlertTriangle,
  Archive,
  Ban,
  CheckCircle2,
  Clock,
  Copy,
  Download,
  FileJson,
  FolderOpen,
  History,
  Image as ImageIcon,
  Loader2,
  Lock,
  LogOut,
  Plus,
  RefreshCw,
  Search,
  Server,
  Shield,
  Sparkles,
  Trash2,
  UserCheck,
  XCircle,
} from 'lucide-react'
import { api } from '@/lib/api'
import {
  computeClearDmWindow,
  type ClearDmCustomMode,
  type ClearDmTimePreset,
} from '@/lib/clearDmTime'
import { useEcho } from '@/context/EchoContext'
import type {
  ClearDmStatus,
  CloneServerStatus,
  DiscordGuildItem,
  InspectedUserProfile,
  LeaveGuildsStatus,
  ScrapedMediaItem,
} from '@/types/echo'

interface GuildSelectorProps {
  label: string
  value: string
  onChange: (val: string) => void
  guilds: DiscordGuildItem[]
  onlyManageable?: boolean
  loadingGuilds: boolean
  isEn: boolean
  placeholder: string
}

function GuildSelector({
  label,
  value,
  onChange,
  guilds,
  onlyManageable = false,
  loadingGuilds,
  isEn,
  placeholder,
}: GuildSelectorProps) {
  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')

  const visible = guilds
    .filter((g) => (onlyManageable ? g.canManage : true))
    .filter(
      (g) =>
        g.name.toLowerCase().includes(query.toLowerCase()) ||
        g.id.includes(query.trim()),
    )

  const selected = guilds.find((g) => g.id === value.trim())

  return (
    <div className="space-y-2">
      <label className="text-[11px] font-medium uppercase tracking-wider text-neutral-400">
        {label}
      </label>
      <div className="flex gap-2">
        <input
          type="text"
          value={value}
          onChange={(e) => onChange(e.target.value)}
          placeholder={placeholder}
          className="h-10 flex-1 rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-xs text-white outline-none focus:border-emerald-500/50"
        />
        <button
          type="button"
          onClick={() => setOpen((v) => !v)}
          className="flex h-10 items-center gap-1.5 rounded-xl border border-white/15 bg-white/10 px-3 text-xs font-medium text-white hover:bg-white/20"
        >
          <Server size={13} />
          <span>{isEn ? 'Servers' : 'Servidores'}</span>
        </button>
      </div>

      {selected && (
        <div className="flex items-center gap-2 rounded-xl border border-white/10 bg-white/[0.04] px-3 py-1.5 text-xs">
          {selected.iconUrl ? (
            <img src={selected.iconUrl} alt="" className="h-6 w-6 rounded-lg object-cover" />
          ) : (
            <div className="flex h-6 w-6 items-center justify-center rounded-lg bg-white/10 text-[10px] font-bold">
              {selected.name.charAt(0)}
            </div>
          )}
          <span className="truncate font-medium text-white">{selected.name}</span>
          {selected.owner && (
            <span className="ml-auto rounded border border-emerald-500/35 bg-emerald-500/15 px-1.5 py-0.5 text-[10px] text-emerald-300">
              {isEn ? 'Owner' : 'Dono'}
            </span>
          )}
        </div>
      )}

      {open && (
        <div className="rounded-xl border border-white/15 bg-[#080808] p-2 space-y-2 shadow-xl">
          <div className="flex items-center gap-2 rounded-lg border border-white/10 bg-black/70 px-2.5 py-1.5">
            <Search size={12} className="text-neutral-500" />
            <input
              type="text"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder={isEn ? 'Search server or ID...' : 'Buscar servidor ou ID...'}
              className="flex-1 bg-transparent text-xs text-white outline-none"
            />
          </div>
          <div className="max-h-48 overflow-y-auto space-y-1">
            {loadingGuilds ? (
              <div className="flex justify-center py-4">
                <Loader2 size={15} className="animate-spin text-neutral-400" />
              </div>
            ) : visible.length === 0 ? (
              <div className="py-4 text-center text-[11px] text-neutral-500">
                {isEn ? 'No matching servers' : 'Nenhum servidor encontrado'}
              </div>
            ) : (
              visible.map((g) => (
                <button
                  key={g.id}
                  type="button"
                  onClick={() => {
                    onChange(g.id)
                    setOpen(false)
                  }}
                  className="flex w-full items-center gap-2.5 rounded-lg px-2 py-1.5 text-left hover:bg-white/10"
                >
                  {g.iconUrl ? (
                    <img src={g.iconUrl} alt="" className="h-7 w-7 shrink-0 rounded-lg object-cover" />
                  ) : (
                    <div className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-white/10 text-xs font-bold text-neutral-300">
                      {g.name.charAt(0)}
                    </div>
                  )}
                  <div className="min-w-0 flex-1">
                    <div className="truncate text-xs font-medium text-white">{g.name}</div>
                    <div className="font-mono-geist text-[10px] text-neutral-500">{g.id}</div>
                  </div>
                  {g.canManage && (
                    <span className="rounded border border-white/10 bg-white/5 px-1.5 py-0.5 text-[10px] text-neutral-400">
                      Admin
                    </span>
                  )}
                </button>
              ))
            )}
          </div>
        </div>
      )}
    </div>
  )
}

type ClonerTab = 'server' | 'profile' | 'tools' | 'clearDm' | 'leaveGuilds'

export function ClonerPage() {
  const { state, lang, notify, refreshState } = useEcho()
  const isEn = lang === 'en'
  const [searchParams, setSearchParams] = useSearchParams()

  const paramTab = searchParams.get('tab')
  const [tab, setTab] = useState<ClonerTab>(() =>
    paramTab === 'clear-dm' ? 'clearDm' : paramTab === 'leave-guilds' ? 'leaveGuilds' : 'server',
  )

  useEffect(() => {
    if (paramTab === 'clear-dm') {
      setTab('clearDm')
    } else if (paramTab === 'leave-guilds') {
      setTab('leaveGuilds')
    }
  }, [paramTab])

  const selectTab = (next: ClonerTab) => {
    setTab(next)
    if (next === 'clearDm') {
      setSearchParams({ tab: 'clear-dm' }, { replace: true })
    } else if (next === 'leaveGuilds') {
      setSearchParams({ tab: 'leave-guilds' }, { replace: true })
    } else if (searchParams.has('tab')) {
      setSearchParams({}, { replace: true })
    }
  }
  const [guilds, setGuilds] = useState<DiscordGuildItem[]>([])
  const [loadingGuilds, setLoadingGuilds] = useState(false)

  // Clonar Servidor
  const [sourceGuildId, setSourceGuildId] = useState('')
  const [targetGuildId, setTargetGuildId] = useState('')
  const [newGuildName, setNewGuildName] = useState('')
  const [creatingGuild, setCreatingGuild] = useState(false)
  const [cloneOpts, setCloneOpts] = useState({
    cloneBasics: true,
    cloneRoles: true,
    cloneChannels: true,
    cloneEmojis: true,
    cloneStickers: true,
  })
  const [cloneStatus, setCloneStatus] = useState<CloneServerStatus | null>(null)
  const [startingClone, setStartingClone] = useState(false)

  // Clonar Perfil (sem @username)
  const [inspectId, setInspectId] = useState('')
  const [inspecting, setInspecting] = useState(false)
  const [inspected, setInspected] = useState<InspectedUserProfile | null>(null)
  const [cloningProfile, setCloningProfile] = useState(false)
  const [profileOpts, setProfileOpts] = useState({
    cloneDisplayName: true,
    cloneAvatar: true,
    cloneBanner: true,
    cloneBannerColor: true,
    cloneBio: true,
  })

  // Extrator & Backup
  const [scrapeGuildId, setScrapeGuildId] = useState('')
  const [scraping, setScraping] = useState(false)
  const [scrapeResult, setScrapeResult] = useState<{
    guildName: string
    folderPath: string
    count: number
    items: ScrapedMediaItem[]
  } | null>(null)

  const [backupChannelId, setBackupChannelId] = useState('')
  const [backupMax, setBackupMax] = useState(300)
  const [backingUp, setBackingUp] = useState(false)
  const [backupResult, setBackupResult] = useState<{
    channelName: string
    count: number
    jsonPath: string
    txtPath: string
    folderPath: string
  } | null>(null)

  // Limpar DM (BrunnoClear-V2)
  const [clearTargetId, setClearTargetId] = useState('')
  const [clearPreset, setClearPreset] = useState<ClearDmTimePreset>('all')
  const [clearCustomMode, setClearCustomMode] = useState<ClearDmCustomMode>('relative')
  const [clearCustomVal, setClearCustomVal] = useState(24)
  const [clearCustomUnit, setClearCustomUnit] = useState<'hours' | 'days'>('hours')
  const [clearFromDate, setClearFromDate] = useState('')
  const [clearToDate, setClearToDate] = useState('')
  const [clearDelayMs, setClearDelayMs] = useState(700)
  const [clearBackupFirst, setClearBackupFirst] = useState(false)
  const [startingClearDm, setStartingClearDm] = useState(false)
  const [clearDmStatus, setClearDmStatus] = useState<ClearDmStatus | null>(null)

  // Sair de Servidores em Massa
  const [leaveSearch, setLeaveSearch] = useState('')
  const [leaveHideOwned, setLeaveHideOwned] = useState(true)
  const [leaveSelectedIds, setLeaveSelectedIds] = useState<string[]>([])
  const [leaveDelayMs, setLeaveDelayMs] = useState(900)
  const [startingLeaveGuilds, setStartingLeaveGuilds] = useState(false)
  const [leaveGuildsStatus, setLeaveGuildsStatus] = useState<LeaveGuildsStatus | null>(null)

  const loadGuilds = useCallback(async () => {
    if (!state?.activeAccount) return
    setLoadingGuilds(true)
    try {
      const res = await api.listDiscordGuilds()
      if (res.ok && res.data?.guilds) {
        setGuilds(res.data.guilds)
      }
    } finally {
      setLoadingGuilds(false)
    }
  }, [state?.activeAccount])

  useEffect(() => {
    void loadGuilds()
  }, [loadGuilds])

  useEffect(() => {
    let active = true
    const poll = async () => {
      try {
        const res = await api.getCloneServerStatus()
        if (active && res.ok && res.data?.status) {
          setCloneStatus(res.data.status)
        }
      } catch {
        // ignore
      }
    }
    void poll()
    const id = setInterval(() => {
      if (cloneStatus?.running) void poll()
    }, 1000)
    return () => {
      active = false
      clearInterval(id)
    }
  }, [cloneStatus?.running])

  const handleCreateTargetGuild = async () => {
    setCreatingGuild(true)
    try {
      const res = await api.createDiscordGuild(newGuildName.trim() || 'Servidor Clonado')
      if (res.ok && res.data?.guild) {
        setTargetGuildId(res.data.guild.id)
        setNewGuildName('')
        notify(
          isEn ? `Server "${res.data.guild.name}" created!` : `Servidor "${res.data.guild.name}" criado!`,
          'ok',
        )
        await loadGuilds()
      } else {
        notify(res.data?.error || 'Erro ao criar servidor.', 'error')
      }
    } finally {
      setCreatingGuild(false)
    }
  }

  const handleStartClone = async () => {
    if (!sourceGuildId.trim() || !targetGuildId.trim()) return
    setStartingClone(true)
    try {
      const res = await api.startCloneServer({
        sourceGuildId: sourceGuildId.trim(),
        targetGuildId: targetGuildId.trim(),
        ...cloneOpts,
      })
      if (res.ok && res.data?.status) {
        setCloneStatus(res.data.status)
        notify(isEn ? 'Server cloning started!' : 'Clonagem do servidor iniciada!', 'ok')
      } else {
        notify(res.data?.error || 'Erro iniciando clonagem.', 'error')
      }
    } finally {
      setStartingClone(false)
    }
  }

  const handleInspectProfile = async () => {
    if (!inspectId.trim()) return
    setInspecting(true)
    try {
      const res = await api.inspectDiscordProfile(inspectId.trim())
      if (res.ok && res.data?.profile) {
        setInspected(res.data.profile)
      } else {
        notify(res.data?.error || 'Usuário não encontrado.', 'error')
      }
    } finally {
      setInspecting(false)
    }
  }

  const handleApplyProfileClone = async (target: 'local' | 'discord') => {
    if (!inspected) return
    setCloningProfile(true)
    try {
      const res = await api.cloneDiscordProfile({
        userId: inspected.id,
        target,
        ...profileOpts,
      })
      if (res.ok) {
        notify(
          res.data?.note ||
            (isEn ? 'Profile cloned (username preserved)!' : 'Perfil clonado (seu @usuário foi mantido)!'),
          'ok',
        )
        await refreshState()
      } else {
        notify(res.data?.error || 'Falha ao clonar perfil.', 'error')
      }
    } finally {
      setCloningProfile(false)
    }
  }

  const handleScrapeMedia = async () => {
    const id = scrapeGuildId.trim() || sourceGuildId.trim()
    if (!id) return
    setScraping(true)
    try {
      const res = await api.scrapeServerMedia(id)
      if (res.ok && res.data) {
        setScrapeResult(res.data)
        notify(
          isEn ? `Extracted ${res.data.count} files!` : `${res.data.count} arquivos extraídos na pasta!`,
          'ok',
        )
      } else {
        notify(res.data?.error || 'Erro extraindo mídias.', 'error')
      }
    } finally {
      setScraping(false)
    }
  }

  const handleExportJson = async () => {
    const id = scrapeGuildId.trim() || sourceGuildId.trim()
    if (!id) return
    const res = await api.exportServerJson(id)
    if (res.ok && res.data) {
      notify(
        isEn
          ? `Saved structure JSON (${res.data.channelsCount} channels)`
          : `Estrutura salva em JSON (${res.data.channelsCount} canais)!`,
        'ok',
      )
    } else {
      notify(res.data?.error || 'Erro ao exportar JSON.', 'error')
    }
  }

  useEffect(() => {
    let active = true
    const pollClear = async () => {
      try {
        const res = await api.getClearDmStatus()
        if (active && res.ok && res.data?.status) {
          setClearDmStatus(res.data.status)
        }
      } catch {
        // ignore
      }
    }
    void pollClear()
    const id = setInterval(() => {
      if (clearDmStatus?.running) void pollClear()
    }, 900)
    return () => {
      active = false
      clearInterval(id)
    }
  }, [clearDmStatus?.running])

  useEffect(() => {
    let active = true
    const pollLeave = async () => {
      try {
        const res = await api.getLeaveGuildsStatus()
        if (active && res.ok && res.data?.status) {
          setLeaveGuildsStatus(res.data.status)
          if (!res.data.status.running && res.data.status.leftCount > 0) {
            void loadGuilds()
          }
        }
      } catch {
        // ignore
      }
    }
    void pollLeave()
    const id = setInterval(() => {
      if (leaveGuildsStatus?.running) void pollLeave()
    }, 900)
    return () => {
      active = false
      clearInterval(id)
    }
  }, [leaveGuildsStatus?.running, loadGuilds])

  const handleStartLeaveGuilds = async () => {
    if (leaveSelectedIds.length === 0) return
    setStartingLeaveGuilds(true)
    try {
      const res = await api.startLeaveGuilds(leaveSelectedIds, leaveDelayMs)
      if (res.ok && res.data?.status) {
        setLeaveGuildsStatus(res.data.status)
        setLeaveSelectedIds([])
        notify(
          isEn ? 'Bulk server leave started!' : 'Saída em massa dos servidores iniciada!',
          'ok',
        )
      } else {
        notify(res.data?.error || (isEn ? 'Failed to start bulk leave.' : 'Erro ao iniciar saída.'), 'error')
      }
    } finally {
      setStartingLeaveGuilds(false)
    }
  }

  const handleStartClearDm = async () => {
    const cleanId = clearTargetId.trim()
    if (!cleanId) return
    const win = computeClearDmWindow(
      {
        preset: clearPreset,
        customMode: clearCustomMode,
        customValue: clearCustomVal,
        customUnit: clearCustomUnit,
        fromDate: clearFromDate,
        toDate: clearToDate,
      },
      Date.now(),
      isEn,
    )
    if (!win.valid) {
      notify(win.error || (isEn ? 'Invalid time range.' : 'Filtro de tempo inválido.'), 'error')
      return
    }
    setStartingClearDm(true)
    try {
      const res = await api.startClearDm({
        targetId: cleanId,
        afterUtcMs: win.afterUtcMs,
        beforeUtcMs: win.beforeUtcMs,
        timeFilterLabel: win.label,
        delayMs: clearDelayMs,
        backupBeforeDelete: clearBackupFirst,
      })
      if (res.ok && res.data?.status) {
        setClearDmStatus(res.data.status)
        notify(isEn ? 'DM cleanup started!' : 'Limpeza de DM iniciada!', 'ok')
      } else {
        notify(res.data?.error || (isEn ? 'Failed to start DM cleanup.' : 'Erro ao iniciar limpeza.'), 'error')
      }
    } finally {
      setStartingClearDm(false)
    }
  }

  const clearTimePreview = computeClearDmWindow(
    {
      preset: clearPreset,
      customMode: clearCustomMode,
      customValue: clearCustomVal,
      customUnit: clearCustomUnit,
      fromDate: clearFromDate,
      toDate: clearToDate,
    },
    Date.now(),
    isEn,
  )

  const handleBackupChannel = async () => {
    if (!backupChannelId.trim()) return
    setBackingUp(true)
    try {
      const res = await api.backupChannelMessages(backupChannelId.trim(), backupMax)
      if (res.ok && res.data) {
        setBackupResult(res.data)
        notify(
          isEn ? `Saved ${res.data.count} messages!` : `Backup de ${res.data.count} mensagens salvo!`,
          'ok',
        )
      } else {
        notify(res.data?.error || 'Erro ao fazer backup.', 'error')
      }
    } finally {
      setBackingUp(false)
    }
  }

  const clonePct =
    cloneStatus && cloneStatus.totalSteps > 0
      ? Math.min(100, Math.round((cloneStatus.step / cloneStatus.totalSteps) * 100))
      : 0

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-lg font-bold text-white">
            {isEn ? 'Cloner & BrunnoClear Tools' : 'Clonador & Ferramentas Discord'}
          </h1>
          <p className="text-xs text-neutral-400">
            {isEn
              ? 'Server Cloner, Profile Cloner (never touches your @username), Icon/Emoji Extractor, and Channel Backup.'
              : 'Clone servidores completos, copie perfis sem alterar seu @usuário, extraia ícones/emojis e faça backup de canais.'}
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-1 rounded-xl border border-white/10 bg-black/70 p-1">
          {[
            { id: 'server' as const, label: isEn ? 'Clone Server' : 'Clonar Servidor', icon: Copy },
            { id: 'profile' as const, label: isEn ? 'Clone Profile' : 'Clonar Perfil', icon: UserCheck },
            { id: 'tools' as const, label: isEn ? 'Media & Backup' : 'Mídias & Backup', icon: Archive },
            { id: 'clearDm' as const, label: isEn ? 'Clear DM' : 'Limpar DM', icon: Trash2 },
            { id: 'leaveGuilds' as const, label: isEn ? 'Leave Servers' : 'Sair de Servidores', icon: LogOut },
          ].map((item) => {
            const Icon = item.icon
            const active = tab === item.id
            return (
              <button
                key={item.id}
                type="button"
                onClick={() => selectTab(item.id)}
                className={`flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-xs font-medium transition-colors ${
                  active ? 'bg-white text-black font-semibold' : 'text-neutral-400 hover:text-white'
                }`}
              >
                <Icon size={13} />
                <span>{item.label}</span>
              </button>
            )
          })}
        </div>
      </div>

      {!state?.activeAccount && (
        <div className="flex items-center gap-3 rounded-2xl border border-amber-500/30 bg-amber-500/10 px-4 py-3 text-xs text-amber-200">
          <AlertTriangle size={16} className="shrink-0 text-amber-400" />
          <span>
            {isEn
              ? 'Connect or select a Discord account under Accounts first.'
              : 'Conecte ou selecione uma conta Discord ativa na aba Contas para usar essas ferramentas.'}
          </span>
        </div>
      )}

      {/* ABA 1: CLONAR SERVIDOR */}
      {tab === 'server' && (
        <div className="space-y-4">
          <section className="echo-card rounded-2xl p-5 space-y-5">
            <div className="flex items-center justify-between gap-2">
              <div className="flex items-center gap-3">
                <div className="flex h-10 w-10 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                  <Copy size={18} className="texto-neon" />
                </div>
                <div>
                  <h2 className="text-sm font-semibold text-white">
                    {isEn ? 'Server Cloner (BrunnoClear Engine)' : 'Clonar Servidor (Base BrunnoClear)'}
                  </h2>
                  <p className="text-xs text-neutral-400">
                    {isEn
                      ? 'Copies roles, permissions, categories, channels, emojis & stickers.'
                      : 'Copia nome, ícone, cargos+permissões, categorias, canais, emojis e stickers.'}
                  </p>
                </div>
              </div>
              <button
                type="button"
                onClick={() => void loadGuilds()}
                className="flex h-8 items-center gap-1.5 rounded-lg border border-white/10 bg-white/5 px-2.5 text-xs text-neutral-300 hover:bg-white/15"
              >
                <RefreshCw size={12} className={loadingGuilds ? 'animate-spin' : ''} />
                <span>{isEn ? 'Refresh' : 'Atualizar'}</span>
              </button>
            </div>

            <div className="grid gap-5 lg:grid-cols-2">
              <GuildSelector
                label={isEn ? 'Source Server ID' : 'Servidor Origem (Copiar de)'}
                value={sourceGuildId}
                onChange={setSourceGuildId}
                guilds={guilds}
                loadingGuilds={loadingGuilds}
                isEn={isEn}
                placeholder="ID do servidor original"
              />

              <div className="space-y-2">
                <GuildSelector
                  label={isEn ? 'Target Server ID' : 'Servidor Destino (Substituir)'}
                  value={targetGuildId}
                  onChange={setTargetGuildId}
                  guilds={guilds}
                  onlyManageable
                  loadingGuilds={loadingGuilds}
                  isEn={isEn}
                  placeholder="ID do servidor destino (Admin)"
                />
                <div className="flex gap-2 pt-1">
                  <input
                    type="text"
                    value={newGuildName}
                    onChange={(e) => setNewGuildName(e.target.value)}
                    placeholder={isEn ? 'Or create empty server name...' : 'Ou criar servidor novo vazio...'}
                    className="h-8 flex-1 rounded-lg border border-white/10 bg-black/60 px-2.5 text-[11px] text-white outline-none focus:border-emerald-500/50"
                  />
                  <button
                    type="button"
                    disabled={creatingGuild || !state?.activeAccount}
                    onClick={() => void handleCreateTargetGuild()}
                    className="flex h-8 items-center gap-1 rounded-lg border border-emerald-500/35 bg-emerald-500/15 px-2.5 text-[11px] font-medium text-emerald-300 hover:bg-emerald-500/25 disabled:opacity-40"
                  >
                    {creatingGuild ? <Loader2 size={12} className="animate-spin" /> : <Plus size={12} />}
                    <span>{isEn ? 'Create Empty' : 'Criar Novo'}</span>
                  </button>
                </div>
              </div>
            </div>

            <div className="flex flex-wrap gap-2">
              {[
                { key: 'cloneBasics' as const, label: isEn ? 'Name & Icon' : 'Nome & Ícone' },
                { key: 'cloneRoles' as const, label: isEn ? 'Roles & Perms' : 'Cargos & Permissões' },
                { key: 'cloneChannels' as const, label: isEn ? 'Categories & Channels' : 'Categorias & Canais' },
                { key: 'cloneEmojis' as const, label: 'Emojis' },
                { key: 'cloneStickers' as const, label: 'Stickers' },
              ].map((opt) => (
                <button
                  key={opt.key}
                  type="button"
                  onClick={() => setCloneOpts((prev) => ({ ...prev, [opt.key]: !prev[opt.key] }))}
                  className={`rounded-lg border px-3 py-1.5 text-[11px] font-medium transition-colors ${
                    cloneOpts[opt.key]
                      ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                      : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
                  }`}
                >
                  {opt.label}
                </button>
              ))}
            </div>

            <div className="flex items-start gap-2.5 rounded-xl border border-amber-500/30 bg-amber-500/[0.08] p-3 text-xs text-amber-200">
              <AlertTriangle size={15} className="shrink-0 mt-0.5 text-amber-400" />
              <span>
                {isEn
                  ? 'Selected items on the Target Server will be wiped and replaced cleanly with the Source Server layout.'
                  : 'Atenção: os canais, cargos, emojis e stickers selecionados no Servidor Destino serão substituídos pelos do servidor de origem.'}
              </span>
            </div>

            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                disabled={
                  startingClone ||
                  cloneStatus?.running ||
                  !state?.activeAccount ||
                  !sourceGuildId.trim() ||
                  !targetGuildId.trim()
                }
                onClick={() => void handleStartClone()}
                className="flex h-10 flex-1 items-center justify-center gap-2 rounded-xl border border-emerald-500/45 bg-emerald-500/20 px-4 text-xs font-semibold text-white hover:bg-emerald-500/35 disabled:opacity-40"
              >
                {startingClone || cloneStatus?.running ? (
                  <Loader2 size={15} className="animate-spin" />
                ) : (
                  <Copy size={15} />
                )}
                <span>{isEn ? 'Start Server Clone' : 'Iniciar Clonagem do Servidor'}</span>
              </button>

              {cloneStatus?.running && (
                <button
                  type="button"
                  onClick={() => void api.cancelCloneServer()}
                  className="flex h-10 items-center gap-1.5 rounded-xl border border-red-500/40 bg-red-500/15 px-4 text-xs font-semibold text-red-200 hover:bg-red-500/25"
                >
                  <XCircle size={14} />
                  <span>{isEn ? 'Cancel' : 'Cancelar'}</span>
                </button>
              )}
            </div>
          </section>

          {cloneStatus && cloneStatus.phase !== 'idle' && (
            <section className="echo-card rounded-2xl p-5 space-y-3">
              <div className="flex items-center justify-between gap-2">
                <div className="flex items-center gap-2">
                  {cloneStatus.running ? (
                    <Loader2 size={16} className="animate-spin text-emerald-400" />
                  ) : cloneStatus.phase === 'completed' ? (
                    <CheckCircle2 size={16} className="text-emerald-400" />
                  ) : (
                    <XCircle size={16} className="text-red-400" />
                  )}
                  <span className="text-sm font-semibold text-white">
                    {cloneStatus.sourceGuildName} → {cloneStatus.targetGuildName}
                  </span>
                </div>
                <span className="font-mono-geist text-xs text-emerald-300">
                  {cloneStatus.step}/{cloneStatus.totalSteps} ({clonePct}%)
                </span>
              </div>

              <div className="h-2 w-full overflow-hidden rounded-full bg-white/10">
                <div
                  className="h-full bg-emerald-400 transition-all duration-300"
                  style={{ width: `${Math.max(4, clonePct)}%` }}
                />
              </div>

              <div className="text-xs text-neutral-300">{cloneStatus.message}</div>
              {cloneStatus.errorMessage && (
                <div className="rounded-lg border border-red-500/30 bg-red-950/40 px-3 py-2 text-xs text-red-200">
                  {cloneStatus.errorMessage}
                </div>
              )}

              <div className="grid grid-cols-3 sm:grid-cols-6 gap-2 pt-1 font-mono-geist text-[11px]">
                <div className="rounded-lg bg-black/60 p-2 text-center">
                  <div className="text-[10px] text-neutral-500">{isEn ? 'Roles' : 'Cargos'}</div>
                  <div className="font-bold text-white">{cloneStatus.rolesCreated}</div>
                </div>
                <div className="rounded-lg bg-black/60 p-2 text-center">
                  <div className="text-[10px] text-neutral-500">{isEn ? 'Categories' : 'Categ.'}</div>
                  <div className="font-bold text-white">{cloneStatus.categoriesCreated}</div>
                </div>
                <div className="rounded-lg bg-black/60 p-2 text-center">
                  <div className="text-[10px] text-neutral-500">{isEn ? 'Channels' : 'Canais'}</div>
                  <div className="font-bold text-white">{cloneStatus.channelsCreated}</div>
                </div>
                <div className="rounded-lg bg-black/60 p-2 text-center">
                  <div className="text-[10px] text-neutral-500">Emojis</div>
                  <div className="font-bold text-white">{cloneStatus.emojisCreated}</div>
                </div>
                <div className="rounded-lg bg-black/60 p-2 text-center">
                  <div className="text-[10px] text-neutral-500">Stickers</div>
                  <div className="font-bold text-white">{cloneStatus.stickersCreated}</div>
                </div>
                <div className="rounded-lg bg-black/60 p-2 text-center">
                  <div className="text-[10px] text-neutral-500">{isEn ? 'Errors' : 'Erros'}</div>
                  <div className={`font-bold ${cloneStatus.errors > 0 ? 'text-amber-300' : 'text-white'}`}>
                    {cloneStatus.errors}
                  </div>
                </div>
              </div>
            </section>
          )}
        </div>
      )}

      {/* ABA 2: CLONAR PERFIL (SEM @USUARIO) */}
      {tab === 'profile' && (
        <div className="space-y-4">
          <section className="echo-card rounded-2xl p-5 space-y-4">
            <div className="flex items-center gap-3">
              <div className="flex h-10 w-10 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                <UserCheck size={18} className="texto-neon" />
              </div>
              <div>
                <h2 className="text-sm font-semibold text-white">
                  {isEn ? 'Clone User Profile (Username Protected)' : 'Clonar Perfil Discord (Sem Clonar @usuário)'}
                </h2>
                <p className="text-xs text-neutral-400">
                  {isEn
                    ? 'Copies display name, avatar, banner, accent color, and bio — never alters your @username.'
                    : 'Copia Nome de Exibição, Avatar, Banner, Cor e Bio — seu @nome_de_usuário próprio nunca é alterado.'}
                </p>
              </div>
            </div>

            <div className="flex items-center gap-2 rounded-xl border border-emerald-500/30 bg-emerald-500/10 px-3 py-2 text-[11px] text-emerald-200">
              <Lock size={13} className="shrink-0 text-emerald-400" />
              <span>
                {isEn
                  ? 'Protected: the target @username is shown for inspection only and is strictly excluded from cloning.'
                  : 'Garantia: o @usuário do alvo aparece só para conferência e nunca é copiado ou enviado nas alterações.'}
              </span>
            </div>

            <div className="flex gap-2">
              <input
                type="text"
                value={inspectId}
                onChange={(e) => setInspectId(e.target.value)}
                placeholder={isEn ? 'Paste Discord User ID (e.g. 123456789012345678)...' : 'Cole o User ID do Discord (ex: 123456789012345678)...'}
                className="streamer-sensitive h-10 flex-1 rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-xs text-white outline-none focus:border-emerald-500/50"
              />
              <button
                type="button"
                disabled={inspecting || !state?.activeAccount || !inspectId.trim()}
                onClick={() => void handleInspectProfile()}
                className="flex h-10 items-center gap-1.5 rounded-xl border border-white/15 bg-white/10 px-4 text-xs font-semibold text-white hover:bg-white/20 disabled:opacity-40"
              >
                {inspecting ? <Loader2 size={14} className="animate-spin" /> : <Search size={14} />}
                <span>{isEn ? 'Inspect' : 'Buscar Perfil'}</span>
              </button>
            </div>

            {inspected && (
              <div className="space-y-4 pt-2">
                {/* Preview card estilo Discord */}
                <div className="overflow-hidden rounded-2xl border border-white/15 bg-[#111214]">
                  <div
                    className="h-24 w-full bg-cover bg-center"
                    style={{
                      backgroundColor: inspected.bannerColor || '#1e1f22',
                      backgroundImage: inspected.bannerUrl ? `url(${inspected.bannerUrl})` : undefined,
                    }}
                  />
                  <div className="px-5 pb-5">
                    <div className="-mt-10 flex items-end justify-between gap-3">
                      <div className="h-20 w-20 overflow-hidden rounded-full border-4 border-[#111214] bg-[#2b2d31]">
                        {inspected.avatarUrl ? (
                          <img src={inspected.avatarUrl} alt="" className="h-full w-full object-cover" />
                        ) : (
                          <div className="flex h-full w-full items-center justify-center text-lg font-bold text-white">
                            {(inspected.globalName || inspected.username).charAt(0)}
                          </div>
                        )}
                      </div>
                      <div className="flex flex-wrap gap-1.5 pb-1">
                        {inspected.badges.map((b) => (
                          <span
                            key={b}
                            className="rounded-md border border-white/15 bg-white/10 px-2 py-0.5 text-[10px] font-medium text-neutral-200"
                          >
                            {b}
                          </span>
                        ))}
                      </div>
                    </div>

                    <div className="mt-3 space-y-1">
                      <div className="text-base font-bold text-white">
                        {inspected.globalName || inspected.username}
                      </div>
                      <div className="flex items-center gap-2 font-mono-geist text-xs text-neutral-400">
                        <span className="streamer-sensitive">@{inspected.username}</span>
                        <span className="inline-flex items-center gap-1 rounded border border-amber-500/30 bg-amber-500/10 px-1.5 py-0.5 text-[10px] text-amber-300">
                          <Lock size={9} />
                          {isEn ? 'Not cloned' : 'Não clonado'}
                        </span>
                      </div>
                      {inspected.pronouns && (
                        <div className="text-[11px] text-neutral-400">{inspected.pronouns}</div>
                      )}
                      {inspected.bio && (
                        <p className="mt-2 rounded-xl border border-white/5 bg-black/40 p-3 text-xs whitespace-pre-wrap text-neutral-200">
                          {inspected.bio}
                        </p>
                      )}
                    </div>
                  </div>
                </div>

                {/* Checkboxes do que copiar */}
                <div className="flex flex-wrap gap-2">
                  {[
                    { key: 'cloneDisplayName' as const, label: isEn ? 'Display Name' : 'Nome de Exibição' },
                    { key: 'cloneAvatar' as const, label: 'Avatar' },
                    { key: 'cloneBanner' as const, label: 'Banner' },
                    { key: 'cloneBannerColor' as const, label: isEn ? 'Accent Color' : 'Cor do Banner' },
                    { key: 'cloneBio' as const, label: 'Bio / Sobre Mim' },
                  ].map((opt) => (
                    <button
                      key={opt.key}
                      type="button"
                      onClick={() => setProfileOpts((p) => ({ ...p, [opt.key]: !p[opt.key] }))}
                      className={`rounded-lg border px-3 py-1.5 text-[11px] font-medium transition-colors ${
                        profileOpts[opt.key]
                          ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                          : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
                      }`}
                    >
                      {opt.label}
                    </button>
                  ))}
                </div>

                <div className="grid gap-3 sm:grid-cols-2">
                  <button
                    type="button"
                    disabled={cloningProfile}
                    onClick={() => void handleApplyProfileClone('local')}
                    className="flex h-10 items-center justify-center gap-2 rounded-xl border border-emerald-500/40 bg-emerald-500/15 px-4 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/25 disabled:opacity-40"
                  >
                    <Sparkles size={14} />
                    <span>
                      {isEn
                        ? 'Apply to Local EchoStatus Profile'
                        : 'Clonar para Perfil Personalizado Local'}
                    </span>
                  </button>
                  <button
                    type="button"
                    disabled={cloningProfile}
                    onClick={() => void handleApplyProfileClone('discord')}
                    className="flex h-10 items-center justify-center gap-2 rounded-xl border border-sky-500/40 bg-sky-500/15 px-4 text-xs font-semibold text-sky-200 hover:bg-sky-500/25 disabled:opacity-40"
                  >
                    <Shield size={14} />
                    <span>
                      {isEn
                        ? 'Apply to My Real Discord Account'
                        : 'Clonar na Minha Conta Discord Real'}
                    </span>
                  </button>
                </div>
              </div>
            )}
          </section>
        </div>
      )}

      {/* ABA 3: EXTRATOR DE ICONES / EMOJIS + BACKUP */}
      {tab === 'tools' && (
        <div className="grid gap-4 lg:grid-cols-2">
          {/* Extrator de Icones/Emojis/Stickers + JSON */}
          <section className="echo-card rounded-2xl p-5 space-y-4">
            <div className="flex items-center gap-3">
              <div className="flex h-10 w-10 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                <ImageIcon size={18} className="texto-neon" />
              </div>
              <div>
                <h2 className="text-sm font-semibold text-white">
                  {isEn ? 'Server Icon & Emoji Pack Extractor' : 'Extrator de Ícones, Emojis & Stickers'}
                </h2>
                <p className="text-xs text-neutral-400">
                  {isEn
                    ? 'Downloads icon, banner, all custom emojis, and stickers to Pictures, or exports JSON backup.'
                    : 'Baixa ícone, banner, emojis e stickers direto para Imagens ou exporta backup JSON da estrutura.'}
                </p>
              </div>
            </div>

            <GuildSelector
              label={isEn ? 'Select Server' : 'Selecionar Servidor'}
              value={scrapeGuildId}
              onChange={setScrapeGuildId}
              guilds={guilds}
              loadingGuilds={loadingGuilds}
              isEn={isEn}
              placeholder="ID do servidor"
            />

            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                disabled={scraping || !state?.activeAccount || !(scrapeGuildId.trim() || sourceGuildId.trim())}
                onClick={() => void handleScrapeMedia()}
                className="flex h-9 flex-1 items-center justify-center gap-1.5 rounded-xl border border-emerald-500/40 bg-emerald-500/15 px-3 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/25 disabled:opacity-40"
              >
                {scraping ? <Loader2 size={13} className="animate-spin" /> : <Download size={13} />}
                <span>{isEn ? 'Download Pack' : 'Baixar Ícones & Emojis'}</span>
              </button>
              <button
                type="button"
                disabled={!state?.activeAccount || !(scrapeGuildId.trim() || sourceGuildId.trim())}
                onClick={() => void handleExportJson()}
                className="flex h-9 items-center gap-1.5 rounded-xl border border-white/15 bg-white/10 px-3 text-xs font-medium text-white hover:bg-white/20 disabled:opacity-40"
              >
                <FileJson size={13} />
                <span>{isEn ? 'Export JSON' : 'Backup JSON'}</span>
              </button>
            </div>

            {scrapeResult && (
              <div className="space-y-2.5 border-t border-white/10 pt-3">
                <div className="flex items-center justify-between gap-2 text-xs">
                  <span className="truncate text-emerald-300 font-medium">
                    {scrapeResult.guildName} ({scrapeResult.count})
                  </span>
                  <button
                    type="button"
                    onClick={() => void api.openOutputFolder(scrapeResult.folderPath)}
                    className="flex items-center gap-1 rounded-lg border border-white/15 bg-white/10 px-2.5 py-1 text-[11px] text-white hover:bg-white/20"
                  >
                    <FolderOpen size={12} />
                    <span>{isEn ? 'Open Folder' : 'Abrir Pasta'}</span>
                  </button>
                </div>
                <div className="grid grid-cols-6 sm:grid-cols-8 gap-1.5 max-h-36 overflow-y-auto">
                  {scrapeResult.items.slice(0, 48).map((it, idx) => (
                    <div
                      key={`${idx}-${it.name}`}
                      title={`${it.kind}: ${it.name}`}
                      className="flex aspect-square items-center justify-center rounded-lg border border-white/10 bg-black/60 p-1"
                    >
                      <img src={it.url} alt={it.name} className="max-h-full max-w-full object-contain" />
                    </div>
                  ))}
                </div>
              </div>
            )}
          </section>

          {/* Backup de Canal / DM */}
          <section className="echo-card rounded-2xl p-5 space-y-4">
            <div className="flex items-center gap-3">
              <div className="flex h-10 w-10 items-center justify-center rounded-xl border border-white/10 bg-white/5">
                <Archive size={18} className="texto-neon" />
              </div>
              <div>
                <h2 className="text-sm font-semibold text-white">
                  {isEn ? 'Channel / DM Message Backup' : 'Backup de Canal ou DM (BrunnoClear)'}
                </h2>
                <p className="text-xs text-neutral-400">
                  {isEn
                    ? 'Saves recent message history as JSON + readable TXT inside Downloads.'
                    : 'Salva o histórico de mensagens de um canal ou DM em JSON + TXT legível em Downloads.'}
                </p>
              </div>
            </div>

            <div className="space-y-3">
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-neutral-400">
                  {isEn ? 'Channel or DM ID' : 'ID do Canal ou DM'}
                </label>
                <input
                  type="text"
                  value={backupChannelId}
                  onChange={(e) => setBackupChannelId(e.target.value)}
                  placeholder="123456789012345678"
                  className="h-10 w-full rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-xs text-white outline-none focus:border-emerald-500/50"
                />
              </div>

              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="text-xs text-neutral-400">
                  {isEn ? 'Max messages:' : 'Limite de mensagens:'}
                </span>
                <div className="flex gap-1.5">
                  {[100, 300, 500, 1000].map((n) => (
                    <button
                      key={n}
                      type="button"
                      onClick={() => setBackupMax(n)}
                      className={`rounded-lg border px-2.5 py-1 text-[11px] font-mono-geist font-semibold ${
                        backupMax === n
                          ? 'border-emerald-500/40 bg-emerald-500/20 text-emerald-300'
                          : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
                      }`}
                    >
                      {n}
                    </button>
                  ))}
                </div>
              </div>

              <button
                type="button"
                disabled={backingUp || !state?.activeAccount || !backupChannelId.trim()}
                onClick={() => void handleBackupChannel()}
                className="flex h-10 w-full items-center justify-center gap-2 rounded-xl border border-sky-500/40 bg-sky-500/15 px-4 text-xs font-semibold text-sky-200 hover:bg-sky-500/25 disabled:opacity-40"
              >
                {backingUp ? <Loader2 size={14} className="animate-spin" /> : <Archive size={14} />}
                <span>{isEn ? 'Export Channel Backup' : 'Gerar Backup TXT + JSON'}</span>
              </button>
            </div>

            {backupResult && (
              <div className="rounded-xl border border-white/10 bg-black/50 p-3 space-y-2 text-xs">
                <div className="flex items-center justify-between">
                  <span className="font-semibold text-emerald-300">
                    #{backupResult.channelName} · {backupResult.count} {isEn ? 'messages' : 'mensagens'}
                  </span>
                  <button
                    type="button"
                    onClick={() => void api.openOutputFolder(backupResult.folderPath)}
                    className="flex items-center gap-1 rounded-lg border border-white/15 bg-white/10 px-2.5 py-1 text-[11px] text-white hover:bg-white/20"
                  >
                    <FolderOpen size={12} />
                    <span>{isEn ? 'Open Downloads' : 'Abrir Pasta'}</span>
                  </button>
                </div>
                <p className="truncate font-mono-geist text-[10px] text-neutral-400">{backupResult.txtPath}</p>
              </div>
            )}
          </section>
        </div>
      )}

      {/* ABA 4: LIMPAR DM (BRUNNOCLEAR-V2) */}
      {tab === 'clearDm' && (
        <div className="space-y-4">
          <section className="echo-card rounded-2xl p-5 space-y-5">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex items-center gap-3">
                <div className="flex h-10 w-10 items-center justify-center rounded-xl border border-rose-500/35 bg-rose-500/15">
                  <Trash2 size={18} className="text-rose-300" />
                </div>
                <div>
                  <h2 className="text-sm font-semibold text-white">
                    {isEn ? 'Clear Discord DM (BrunnoClear)' : 'Limpar DM do Discord (BrunnoClear)'}
                  </h2>
                  <p className="text-xs text-neutral-400">
                    {isEn
                      ? 'Paste the user ID or DM channel ID, choose a time period, and delete only your own sent messages.'
                      : 'Informe o ID da pessoa (ou da DM), selecione o período por tempo e apague apenas suas mensagens com proteção de rate limit.'}
                  </p>
                </div>
              </div>

              {clearDmStatus?.running && (
                <button
                  type="button"
                  onClick={() => void api.cancelClearDm()}
                  className="flex items-center gap-1.5 rounded-xl border border-red-500/45 bg-red-500/15 px-3 py-1.5 text-xs font-semibold text-red-200 hover:bg-red-500/25"
                >
                  <Ban size={13} />
                  <span>{isEn ? 'Cancel' : 'Cancelar'}</span>
                </button>
              )}
            </div>

            <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
              <div className="space-y-1.5 lg:col-span-2">
                <label className="text-[11px] font-medium uppercase tracking-wider text-neutral-400">
                  {isEn ? 'User ID or DM Channel ID' : 'ID da Pessoa ou Canal da DM'}
                </label>
                <input
                  type="text"
                  value={clearTargetId}
                  disabled={clearDmStatus?.running}
                  onChange={(e) => setClearTargetId(e.target.value)}
                  placeholder="123456789012345678"
                  className="streamer-sensitive h-10 w-full rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-xs text-white outline-none focus:border-rose-500/50 disabled:opacity-50"
                />
                <p className="text-[11px] text-neutral-500">
                  {isEn
                    ? 'Tip: Enable Developer Mode in Discord → right click the user → Copy User ID.'
                    : 'Dica: No Discord, ative Modo Desenvolvedor → clique direito na pessoa → Copiar ID do usuário.'}
                </p>
              </div>

              <div className="space-y-1.5">
                <label className="text-[11px] font-medium uppercase tracking-wider text-neutral-400">
                  {isEn ? 'Delete Delay (Rate Limit)' : 'Delay por Mensagem'}
                </label>
                <div className="grid grid-cols-4 gap-1.5">
                  {[400, 700, 1000, 1500].map((ms) => (
                    <button
                      key={ms}
                      type="button"
                      disabled={clearDmStatus?.running}
                      onClick={() => setClearDelayMs(ms)}
                      className={`h-10 rounded-xl border font-mono-geist text-[11px] font-semibold transition-colors ${
                        clearDelayMs === ms
                          ? 'border-rose-500/50 bg-rose-500/20 text-rose-200'
                          : 'border-white/10 bg-black/55 text-neutral-400 hover:text-white'
                      }`}
                    >
                      {ms}ms
                    </button>
                  ))}
                </div>
              </div>
            </div>

            {/* Filtro por Tempo */}
            <div className="rounded-xl border border-white/10 bg-black/50 p-4 space-y-3">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex items-center gap-2 text-xs font-semibold text-white">
                  <Clock size={14} className="text-rose-300" />
                  <span>{isEn ? 'Select Period (Time Filter)' : 'Selecionar por Tempo'}</span>
                </div>
                <span className="rounded-full border border-white/10 bg-white/5 px-2.5 py-0.5 text-[11px] text-neutral-300">
                  {clearTimePreview.label}
                </span>
              </div>

              <div className="flex flex-wrap gap-2">
                {(
                  [
                    ['all', isEn ? 'All history' : 'Todo o histórico'],
                    ['1h', isEn ? 'Last 1 hour' : 'Última 1 hora'],
                    ['24h', isEn ? 'Last 24 hours' : 'Últimas 24 horas'],
                    ['7d', isEn ? 'Last 7 days' : 'Últimos 7 dias'],
                    ['30d', isEn ? 'Last 30 days' : 'Últimos 30 dias'],
                    ['custom', isEn ? 'Custom range' : 'Personalizado'],
                  ] as const
                ).map(([key, label]) => (
                  <button
                    key={key}
                    type="button"
                    disabled={clearDmStatus?.running}
                    onClick={() => setClearPreset(key)}
                    className={`rounded-xl border px-3 py-1.5 text-xs font-medium transition-colors ${
                      clearPreset === key
                        ? 'border-rose-500/55 bg-rose-500/20 text-white'
                        : 'border-white/10 bg-white/[0.03] text-neutral-400 hover:bg-white/[0.08] hover:text-white'
                    }`}
                  >
                    {label}
                  </button>
                ))}
              </div>

              {clearPreset === 'custom' && (
                <div className="border-t border-white/10 pt-3 space-y-3">
                  <div className="flex gap-2">
                    <button
                      type="button"
                      onClick={() => setClearCustomMode('relative')}
                      className={`rounded-lg border px-2.5 py-1 text-[11px] font-semibold ${
                        clearCustomMode === 'relative'
                          ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-200'
                          : 'border-white/10 bg-white/5 text-neutral-400'
                      }`}
                    >
                      {isEn ? 'Last N hours / days' : 'Últimas X horas / dias'}
                    </button>
                    <button
                      type="button"
                      onClick={() => setClearCustomMode('dates')}
                      className={`rounded-lg border px-2.5 py-1 text-[11px] font-semibold ${
                        clearCustomMode === 'dates'
                          ? 'border-emerald-500/45 bg-emerald-500/15 text-emerald-200'
                          : 'border-white/10 bg-white/5 text-neutral-400'
                      }`}
                    >
                      {isEn ? 'Between dates' : 'Intervalo de datas (De → Até)'}
                    </button>
                  </div>

                  {clearCustomMode === 'relative' ? (
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="text-xs text-neutral-400">{isEn ? 'Delete from last' : 'Apagar das últimas'}</span>
                      <input
                        type="number"
                        min={1}
                        max={36500}
                        value={clearCustomVal}
                        onChange={(e) => setClearCustomVal(Math.max(1, Number(e.target.value) || 1))}
                        className="h-9 w-24 rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-xs text-white outline-none focus:border-rose-500/50"
                      />
                      <select
                        value={clearCustomUnit}
                        onChange={(e) => setClearCustomUnit(e.target.value === 'hours' ? 'hours' : 'days')}
                        className="h-9 rounded-xl border border-white/10 bg-neutral-950 px-3 text-xs text-white outline-none focus:border-rose-500/50"
                      >
                        <option value="hours">{isEn ? 'Hours' : 'Horas'}</option>
                        <option value="days">{isEn ? 'Days' : 'Dias'}</option>
                      </select>
                    </div>
                  ) : (
                    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                      <label className="space-y-1 text-xs">
                        <span className="text-[11px] text-neutral-400">{isEn ? 'From (optional):' : 'De (opcional):'}</span>
                        <input
                          type="datetime-local"
                          value={clearFromDate}
                          onChange={(e) => setClearFromDate(e.target.value)}
                          className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-rose-500/50"
                        />
                      </label>
                      <label className="space-y-1 text-xs">
                        <span className="text-[11px] text-neutral-400">{isEn ? 'Until (optional):' : 'Até (opcional):'}</span>
                        <input
                          type="datetime-local"
                          value={clearToDate}
                          onChange={(e) => setClearToDate(e.target.value)}
                          className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-rose-500/50"
                        />
                      </label>
                    </div>
                  )}
                </div>
              )}
            </div>

            <button
              type="button"
              disabled={clearDmStatus?.running}
              onClick={() => setClearBackupFirst((v) => !v)}
              className={`flex w-full items-center justify-between rounded-xl border px-4 py-3 text-xs transition-colors ${
                clearBackupFirst
                  ? 'border-emerald-500/45 bg-emerald-500/12 text-emerald-200'
                  : 'border-white/10 bg-black/45 text-neutral-300 hover:bg-white/[0.04]'
              }`}
            >
              <div className="flex items-center gap-3 text-left">
                <Archive size={16} className="shrink-0 text-emerald-300" />
                <div>
                  <div className="font-semibold text-white">
                    {isEn ? 'Backup conversation before deleting' : 'Fazer backup TXT + JSON antes de apagar'}
                  </div>
                  <div className="text-[11px] text-neutral-400">
                    {isEn
                      ? 'Exports up to 1,000 messages into Downloads/EchoStatus_Backups first.'
                      : 'Salva o histórico da conversa em Downloads/EchoStatus_Backups antes de limpar.'}
                  </div>
                </div>
              </div>
              <span className="font-mono-geist text-[11px] font-bold">
                {clearBackupFirst ? 'ON' : 'OFF'}
              </span>
            </button>

            <button
              type="button"
              disabled={startingClearDm || clearDmStatus?.running || !state?.activeAccount || !clearTargetId.trim()}
              onClick={() => void handleStartClearDm()}
              className="flex h-11 w-full items-center justify-center gap-2 rounded-xl border border-rose-500/50 bg-rose-500/20 px-4 text-xs font-bold text-white hover:bg-rose-500/30 disabled:opacity-40"
            >
              {startingClearDm || clearDmStatus?.running ? (
                <Loader2 size={15} className="animate-spin" />
              ) : (
                <Trash2 size={15} />
              )}
              <span>
                {clearDmStatus?.running
                  ? isEn ? 'Clearing DM...' : 'Limpando DM em andamento...'
                  : isEn ? 'Start DM Cleanup' : 'Iniciar Limpeza de DM'}
              </span>
            </button>
          </section>

          {/* Progresso ao Vivo */}
          {clearDmStatus && clearDmStatus.phase !== 'idle' && (
            <section className="echo-card rounded-2xl p-5 space-y-4">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex items-center gap-3">
                  {clearDmStatus.targetAvatarUrl ? (
                    <img
                      src={clearDmStatus.targetAvatarUrl}
                      alt=""
                      className="h-11 w-11 rounded-full border border-white/15 object-cover"
                    />
                  ) : (
                    <div className="flex h-11 w-11 items-center justify-center rounded-full border border-white/15 bg-rose-500/15 text-sm font-bold text-rose-200">
                      {(clearDmStatus.targetUsername || '?').charAt(0).toUpperCase()}
                    </div>
                  )}
                  <div>
                    <div className="flex items-center gap-2">
                      <span className="text-sm font-semibold text-white">
                        {clearDmStatus.targetUsername || clearDmStatus.targetId}
                      </span>
                      <span className="rounded-full border border-white/10 bg-white/5 px-2 py-0.5 text-[10px] text-neutral-300">
                        {clearDmStatus.timeFilterLabel}
                      </span>
                    </div>
                    <p className="text-xs text-neutral-400">{clearDmStatus.message}</p>
                  </div>
                </div>

                {clearDmStatus.totalToDelete > 0 && (
                  <div className="font-mono-geist text-lg font-bold text-white">
                    {Math.min(
                      100,
                      Math.round(
                        ((clearDmStatus.deletedCount + clearDmStatus.failedCount) /
                          clearDmStatus.totalToDelete) *
                          100,
                      ),
                    )}
                    %
                  </div>
                )}
              </div>

              {clearDmStatus.totalToDelete > 0 && (
                <div className="h-2 w-full overflow-hidden rounded-full bg-white/10">
                  <div
                    className="h-full bg-rose-500 transition-all duration-300"
                    style={{
                      width: `${Math.min(
                        100,
                        Math.round(
                          ((clearDmStatus.deletedCount + clearDmStatus.failedCount) /
                            clearDmStatus.totalToDelete) *
                            100,
                        ),
                      )}%`,
                    }}
                  />
                </div>
              )}

              <div className="grid grid-cols-2 gap-3 sm:grid-cols-4 text-xs">
                <div className="rounded-xl border border-white/10 bg-black/50 p-3">
                  <div className="text-[10px] uppercase text-neutral-500">Analisadas</div>
                  <div className="mt-1 font-mono-geist text-base font-bold text-white">
                    {clearDmStatus.scannedCount.toLocaleString()}
                  </div>
                </div>
                <div className="rounded-xl border border-white/10 bg-black/50 p-3">
                  <div className="text-[10px] uppercase text-neutral-500">Suas mensagens</div>
                  <div className="mt-1 font-mono-geist text-base font-bold text-sky-300">
                    {clearDmStatus.foundCount.toLocaleString()}
                  </div>
                </div>
                <div className="rounded-xl border border-white/10 bg-black/50 p-3">
                  <div className="text-[10px] uppercase text-neutral-500">Apagadas</div>
                  <div className="mt-1 font-mono-geist text-base font-bold text-emerald-300">
                    {clearDmStatus.deletedCount.toLocaleString()}
                  </div>
                </div>
                <div className="rounded-xl border border-white/10 bg-black/50 p-3">
                  <div className="text-[10px] uppercase text-neutral-500">Tempo</div>
                  <div className="mt-1 font-mono-geist text-base font-bold text-neutral-200">
                    {clearDmStatus.elapsedSec}s
                  </div>
                </div>
              </div>

              {clearDmStatus.errorMessage && (
                <div className="flex items-center gap-2 rounded-xl border border-red-500/35 bg-red-500/10 p-3 text-xs text-red-300">
                  <XCircle size={15} className="shrink-0" />
                  <span>{clearDmStatus.errorMessage}</span>
                </div>
              )}

              {clearDmStatus.backupFolderPath && (
                <div className="flex items-center justify-between gap-2 rounded-xl border border-emerald-500/30 bg-emerald-500/10 px-3 py-2 text-xs">
                  <span className="truncate font-mono-geist text-[11px] text-emerald-200">
                    {clearDmStatus.backupTxtPath || clearDmStatus.backupFolderPath}
                  </span>
                  <button
                    type="button"
                    onClick={() => void api.openOutputFolder(clearDmStatus.backupFolderPath)}
                    className="flex shrink-0 items-center gap-1 rounded-lg border border-white/15 bg-white/10 px-2.5 py-1 text-[11px] text-white hover:bg-white/20"
                  >
                    <FolderOpen size={12} />
                    <span>{isEn ? 'Open Folder' : 'Abrir Backup'}</span>
                  </button>
                </div>
              )}
            </section>
          )}

          {/* Histórico Recente da Sessão */}
          {clearDmStatus?.history && clearDmStatus.history.length > 0 && (
            <section className="echo-card rounded-2xl p-5 space-y-3">
              <div className="flex items-center gap-2 text-xs font-semibold text-white">
                <History size={14} className="text-rose-300" />
                <span>{isEn ? 'Recent DM Cleanups' : 'Limpezas recentes nesta sessão'}</span>
              </div>
              <div className="divide-y divide-white/10">
                {clearDmStatus.history.map((item) => (
                  <div key={item.id} className="flex items-center justify-between gap-3 py-2.5 text-xs">
                    <div className="flex items-center gap-2.5 min-w-0">
                      {item.targetAvatarUrl ? (
                        <img src={item.targetAvatarUrl} alt="" className="h-8 w-8 rounded-full object-cover" />
                      ) : (
                        <div className="flex h-8 w-8 items-center justify-center rounded-full bg-white/10 font-bold text-neutral-300">
                          {(item.targetUsername || '?').charAt(0).toUpperCase()}
                        </div>
                      )}
                      <div className="min-w-0">
                        <div className="streamer-sensitive truncate font-semibold text-white">{item.targetUsername || item.targetId}</div>
                        <div className="text-[11px] text-neutral-500">
                          {item.timeFilterLabel} · {item.durationSec}s · {item.scannedCount} analisadas
                        </div>
                      </div>
                    </div>
                    <div className="shrink-0 text-right font-mono-geist font-bold text-rose-300">
                      {item.deletedCount} msgs
                    </div>
                  </div>
                ))}
              </div>
            </section>
          )}
        </div>
      )}

      {/* ABA 5: SAIR DE SERVIDORES EM MASSA */}
      {tab === 'leaveGuilds' && (
        <div className="space-y-4">
          <section className="echo-card rounded-2xl p-5 space-y-5">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex items-center gap-3">
                <div className="flex h-10 w-10 items-center justify-center rounded-xl border border-amber-500/35 bg-amber-500/15">
                  <LogOut size={18} className="text-amber-300" />
                </div>
                <div>
                  <h2 className="text-sm font-semibold text-white">
                    {isEn ? 'Leave Servers in Bulk' : 'Sair de Servidores em Massa'}
                  </h2>
                  <p className="text-xs text-neutral-400">
                    {isEn
                      ? 'Select unwanted servers and leave cleanly with rate-limit delay. Servers you own stay protected.'
                      : 'Marque os servidores para sair em lote com proteção anti rate-limit. Servidores que você é Dono ficam travados por segurança.'}
                  </p>
                </div>
              </div>

              <div className="flex items-center gap-2">
                <button
                  type="button"
                  disabled={loadingGuilds}
                  onClick={() => void loadGuilds()}
                  className="flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/10 px-3 py-1.5 text-xs font-medium text-white hover:bg-white/20 disabled:opacity-40"
                >
                  <RefreshCw size={13} className={loadingGuilds ? 'animate-spin' : ''} />
                  <span>{isEn ? 'Refresh' : 'Atualizar'}</span>
                </button>
                {leaveGuildsStatus?.running && (
                  <button
                    type="button"
                    onClick={() => void api.cancelLeaveGuilds()}
                    className="flex items-center gap-1.5 rounded-xl border border-red-500/45 bg-red-500/15 px-3 py-1.5 text-xs font-semibold text-red-200 hover:bg-red-500/25"
                  >
                    <Ban size={13} />
                    <span>{isEn ? 'Cancel' : 'Cancelar'}</span>
                  </button>
                )}
              </div>
            </div>

            {(() => {
              const filtered = guilds.filter((g) => {
                if (leaveHideOwned && g.owner) return false
                const q = leaveSearch.trim().toLowerCase()
                if (!q) return true
                return g.name.toLowerCase().includes(q) || g.id.includes(q)
              })
              const nonOwnedIds = filtered.filter((g) => !g.owner).map((g) => g.id)
              const leaveProcessed = leaveGuildsStatus
                ? leaveGuildsStatus.leftCount +
                  leaveGuildsStatus.skippedCount +
                  leaveGuildsStatus.failedCount
                : 0
              const leavePct =
                leaveGuildsStatus && leaveGuildsStatus.total > 0
                  ? Math.min(100, Math.round((leaveProcessed / leaveGuildsStatus.total) * 100))
                  : 0

              return (
                <>
                  <div className="flex flex-wrap items-center justify-between gap-3">
                    <div className="flex flex-1 min-w-[220px] items-center gap-2 rounded-xl border border-white/10 bg-black/70 px-3 h-10">
                      <Search size={14} className="text-neutral-500" />
                      <input
                        type="text"
                        value={leaveSearch}
                        onChange={(e) => setLeaveSearch(e.target.value)}
                        placeholder={isEn ? 'Filter servers by name or ID...' : 'Filtrar servidor por nome ou ID...'}
                        className="w-full bg-transparent text-xs text-white outline-none placeholder:text-neutral-600"
                      />
                    </div>

                    <div className="flex flex-wrap items-center gap-2">
                      <button
                        type="button"
                        onClick={() => setLeaveHideOwned((v) => !v)}
                        className={`rounded-xl border px-3 py-2 text-[11px] font-medium ${
                          leaveHideOwned
                            ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-200'
                            : 'border-white/10 bg-white/5 text-neutral-400 hover:text-white'
                        }`}
                      >
                        {isEn ? 'Hide owned servers' : 'Ocultar meus próprios'}
                      </button>

                      <button
                        type="button"
                        disabled={leaveGuildsStatus?.running || nonOwnedIds.length === 0}
                        onClick={() => setLeaveSelectedIds(nonOwnedIds)}
                        className="rounded-xl border border-white/15 bg-white/10 px-3 py-2 text-[11px] font-medium text-white hover:bg-white/20 disabled:opacity-40"
                      >
                        {isEn ? `Select visible (${nonOwnedIds.length})` : `Selecionar todos (${nonOwnedIds.length})`}
                      </button>

                      {leaveSelectedIds.length > 0 && (
                        <button
                          type="button"
                          onClick={() => setLeaveSelectedIds([])}
                          className="rounded-xl border border-white/10 bg-black/60 px-3 py-2 text-[11px] text-neutral-400 hover:text-white"
                        >
                          {isEn ? 'Clear selection' : 'Limpar'}
                        </button>
                      )}
                    </div>
                  </div>

                  <div className="max-h-72 overflow-y-auto rounded-xl border border-white/10 bg-black/60 divide-y divide-white/5">
                    {filtered.length === 0 ? (
                      <div className="p-6 text-center text-xs text-neutral-500">
                        {loadingGuilds
                          ? isEn
                            ? 'Loading Discord servers...'
                            : 'Carregando servidores do Discord...'
                          : isEn
                            ? 'No servers match the current filter.'
                            : 'Nenhum servidor encontrado com esse filtro.'}
                      </div>
                    ) : (
                      filtered.map((g) => {
                        const checked = leaveSelectedIds.includes(g.id)
                        return (
                          <button
                            key={g.id}
                            type="button"
                            disabled={g.owner || leaveGuildsStatus?.running}
                            onClick={() =>
                              setLeaveSelectedIds((prev) =>
                                prev.includes(g.id)
                                  ? prev.filter((id) => id !== g.id)
                                  : [...prev, g.id],
                              )
                            }
                            className={`flex w-full items-center justify-between gap-3 px-3.5 py-2.5 text-left transition-colors ${
                              g.owner
                                ? 'opacity-50 cursor-not-allowed'
                                : checked
                                  ? 'bg-amber-500/12'
                                  : 'hover:bg-white/5'
                            }`}
                          >
                            <div className="flex items-center gap-3 min-w-0">
                              <div
                                className={`flex h-4 w-4 shrink-0 items-center justify-center rounded border text-[10px] font-bold ${
                                  g.owner
                                    ? 'border-white/10 bg-white/5 text-neutral-500'
                                    : checked
                                      ? 'border-amber-400 bg-amber-400 text-black'
                                      : 'border-white/25 bg-black/60'
                                }`}
                              >
                                {checked ? '✓' : ''}
                              </div>
                              {g.iconUrl ? (
                                <img src={g.iconUrl} alt="" className="h-7 w-7 rounded-lg object-cover shrink-0" />
                              ) : (
                                <div className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-white/10 text-[11px] font-bold text-neutral-300">
                                  {g.name.charAt(0).toUpperCase()}
                                </div>
                              )}
                              <div className="min-w-0">
                                <div className="truncate text-xs font-medium text-white">{g.name}</div>
                                <div className="streamer-sensitive font-mono-geist text-[10px] text-neutral-500">
                                  {g.id}
                                </div>
                              </div>
                            </div>

                            {g.owner ? (
                              <span className="inline-flex items-center gap-1 rounded border border-emerald-500/35 bg-emerald-500/15 px-2 py-0.5 text-[10px] font-semibold text-emerald-300">
                                <Lock size={10} />
                                {isEn ? 'Owner (protected)' : 'Dono (protegido)'}
                              </span>
                            ) : (
                              <span className="text-[11px] text-neutral-400">
                                {checked ? (isEn ? 'Selected' : 'Marcado') : ''}
                              </span>
                            )}
                          </button>
                        )
                      })
                    )}
                  </div>

                  <div className="flex flex-wrap items-center justify-between gap-3 pt-1">
                    <div className="flex items-center gap-2">
                      <span className="text-xs text-neutral-400">
                        {isEn ? 'Delay:' : 'Intervalo:'}
                      </span>
                      {[500, 900, 1500, 2500].map((ms) => (
                        <button
                          key={ms}
                          type="button"
                          disabled={leaveGuildsStatus?.running}
                          onClick={() => setLeaveDelayMs(ms)}
                          className={`rounded-lg border px-2.5 py-1 font-mono-geist text-[11px] font-semibold ${
                            leaveDelayMs === ms
                              ? 'border-amber-400/50 bg-amber-500/20 text-amber-200'
                              : 'border-white/10 bg-black/60 text-neutral-400 hover:text-white'
                          }`}
                        >
                          {ms}ms
                        </button>
                      ))}
                    </div>

                    <button
                      type="button"
                      disabled={
                        startingLeaveGuilds ||
                        leaveGuildsStatus?.running ||
                        !state?.activeAccount ||
                        leaveSelectedIds.length === 0
                      }
                      onClick={() => void handleStartLeaveGuilds()}
                      className="flex h-10 items-center gap-2 rounded-xl border border-amber-500/50 bg-amber-500/20 px-5 text-xs font-semibold text-amber-100 hover:bg-amber-500/30 disabled:opacity-40"
                    >
                      {startingLeaveGuilds || leaveGuildsStatus?.running ? (
                        <Loader2 size={14} className="animate-spin" />
                      ) : (
                        <LogOut size={14} />
                      )}
                      <span>
                        {isEn
                          ? `Leave ${leaveSelectedIds.length} Selected Server(s)`
                          : `Sair de ${leaveSelectedIds.length} Servidor(es)`}
                      </span>
                    </button>
                  </div>

                  {leaveGuildsStatus && (leaveGuildsStatus.running || leaveGuildsStatus.total > 0) && (
                    <div className="rounded-xl border border-white/10 bg-black/55 p-4 space-y-2.5">
                      <div className="flex items-center justify-between text-xs">
                        <span className="font-semibold text-white">
                          {leaveGuildsStatus.message || leaveGuildsStatus.currentGuildName}
                        </span>
                        <span className="font-mono-geist text-amber-300">{leavePct}%</span>
                      </div>
                      <div className="h-2 overflow-hidden rounded-full bg-white/10">
                        <div
                          className="h-full bg-amber-400 transition-all duration-300"
                          style={{ width: `${leavePct}%` }}
                        />
                      </div>
                      <div className="flex flex-wrap items-center gap-4 text-[11px] text-neutral-400">
                        <span>
                          {isEn ? 'Left' : 'Saiu de'}:{' '}
                          <strong className="text-emerald-300">{leaveGuildsStatus.leftCount}</strong>
                        </span>
                        <span>
                          {isEn ? 'Skipped (owned)' : 'Ignorados (dono)'}:{' '}
                          <strong className="text-white">{leaveGuildsStatus.skippedCount}</strong>
                        </span>
                        <span>
                          {isEn ? 'Errors' : 'Erros'}:{' '}
                          <strong className={leaveGuildsStatus.failedCount > 0 ? 'text-red-300' : 'text-white'}>
                            {leaveGuildsStatus.failedCount}
                          </strong>
                        </span>
                      </div>
                      {leaveGuildsStatus.errorMessage && (
                        <div className="text-xs text-red-300">{leaveGuildsStatus.errorMessage}</div>
                      )}
                    </div>
                  )}
                </>
              )
            })()}
          </section>
        </div>
      )}
    </div>
  )
}
