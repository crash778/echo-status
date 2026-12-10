import { useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import {
  Activity,
  Archive,
  BarChart3,
  ChevronDown,
  ChevronRight,
  Code2,
  Copy,
  Disc3,
  FileText,
  Gamepad2,
  Home,
  Lock,
  LogOut,
  MessagesSquare,
  Music2,
  Palette,
  PanelLeftClose,
  PanelLeftOpen,
  Plus,
  Radio,
  Settings,
  Shield,
  Terminal,
  Trash2,
  UserCheck,
  UserCircle2,
  Users,
} from 'lucide-react'
import { api } from '@/lib/api'
import { localizeBackendText } from '@/lib/i18n'
import { useEcho } from '@/context/EchoContext'
import { LanguageSwitch } from '@/components/layout/LanguageSwitch'
import { UserAvatar } from '@/components/ui/UserAvatar'

interface SidebarProps {
  collapsed: boolean
  onToggleCollapse: () => void
}

export function Sidebar({ collapsed, onToggleCollapse }: SidebarProps) {
  const location = useLocation()
  const navigate = useNavigate()
  const { state, lang, t, notify, refreshState } = useEcho()

  const myRole = (state?.chat?.myRole || '').toLowerCase()
  const authRole = (state?.currentUser?.role || '').toLowerCase()
  const canSeeDevCategory = Boolean(
    state?.isRootOwner ||
      state?.hasDevAccess ||
      state?.currentUser?.uid === 0 ||
      state?.currentUser?.isOwner ||
      authRole === 'dev' ||
      authRole === 'dono',
  )
  const isStaffUser = Boolean(
    canSeeDevCategory ||
      myRole === 'dono' ||
      myRole === 'adm' ||
      myRole === 'staff' ||
      authRole === 'adm' ||
      authRole === 'staff',
  )

  const [openSections, setOpenSections] = useState<Record<string, boolean>>({
    dev: true,
    principal: true,
    staff: true,
    personalizacao: true,
    sistema: true,
  })
  const [accountsDrawerOpen, setAccountsDrawerOpen] = useState(false)
  const [switchingAccount, setSwitchingAccount] = useState<string | null>(null)

  const sections = [
    ...(canSeeDevCategory
      ? [
          {
            id: 'dev',
            title: 'DEV',
            items: [
              {
                label: lang === 'en' ? 'DEV Panel' : 'Painel DEV',
                href: '/dev-lab',
                icon: Code2,
                help:
                  lang === 'en'
                    ? 'Exclusive DEV panel: manage names, roles, UIDs, invites and email verification'
                    : 'Categoria exclusiva DEV: troque nomes, cargos, UIDs, gere invites e configure e-mails',
                liveTag: 'DEV',
              },
            ],
          },
        ]
      : []),
    {
      id: 'principal',
      title: t.sidebar.sections.principal,
      items: [
        { label: t.routes['/'], href: '/', icon: Home, help: t.help.navOverview },
        { label: t.routes['/letras'], href: '/letras', icon: Music2, help: t.help.navLyrics },
        {
          label: t.routes['/wrapped'],
          href: '/wrapped',
          icon: BarChart3,
          help:
            lang === 'en'
              ? 'Personal stats: listening hours, top tracks, artists and games'
              : 'Seu resumo Echo Wrapped: horas ouvindo música, artistas e jogos',
        },
        {
          label: t.routes['/chat'],
          href: '/chat',
          icon: MessagesSquare,
          help: t.help.navChat,
          badge: state?.chat?.unreadCount ?? 0,
        },
        { label: t.routes['/perfil'], href: '/perfil', icon: UserCircle2, help: t.help.navProfile },
      ],
    },
    {
      id: 'personalizacao',
      title: t.sidebar.sections.personalizacao,
      items: [
        { label: t.routes['/aparencia'], href: '/aparencia', icon: Palette, help: t.help.navAppearance },
        { label: t.routes['/rpc'], href: '/rpc', icon: Gamepad2, help: t.help.navRpc },
        { label: t.routes['/clonagem'], href: '/clonagem', icon: Copy, help: t.help.navCloner },
        {
          label: lang === 'en' ? 'Clear DM' : 'Limpar DM',
          href: '/clonagem?tab=clear-dm',
          icon: Trash2,
          help:
            lang === 'en'
              ? 'Delete your DM messages by user ID and time period (BrunnoClear)'
              : 'Limpe suas mensagens em DM por ID do usuário e filtro de tempo (BrunnoClear)',
        },
        {
          label: lang === 'en' ? 'Leave Servers' : 'Sair de Servidores',
          href: '/clonagem?tab=leave-guilds',
          icon: LogOut,
          help:
            lang === 'en'
              ? 'Leave selected Discord servers in bulk while protecting servers you own'
              : 'Saia de vários servidores do Discord em massa mantendo os que você é Dono protegidos',
        },
        { label: t.routes['/pacote'], href: '/pacote', icon: Archive, help: t.help.navPackage },
      ],
    },
    {
      id: 'sistema',
      title: t.sidebar.sections.sistema,
      items: [
        { label: t.routes['/contas'], href: '/contas', icon: Users, help: t.help.navAccounts },
        { label: t.routes['/configuracoes'], href: '/configuracoes', icon: Settings, help: t.help.navSettings },
        { label: t.routes['/logs'], href: '/logs', icon: FileText, help: t.help.navLogs },
      ],
    },
    ...(isStaffUser
      ? [
          {
            id: 'staff',
            title: t.sidebar.sections.staff,
            items: [
              {
                label: t.routes['/staff-logs'],
                href: '/staff-logs',
                icon: Shield,
                help: 'Central de auditoria da Staff, ações de moderação e logs do sistema',
              },
              {
                label: t.routes['/monitor'],
                href: '/monitor',
                icon: Radio,
                help: t.help.navMonitor,
              },
              { label: t.routes['/status'], href: '/status', icon: Activity, help: t.help.navStatus },
            ],
          },
        ]
      : []),
  ]

  const switchProfileMode = async (mode: 'discord' | 'custom') => {
    if (!activeAccount || activeAccount.profileMode === mode) return
    const res = await api.updateProfile({
      accountName: activeAccount.name,
      profileMode: mode,
    })
    if (res.ok) {
      notify(mode === 'custom' ? t.toasts.profileModeCustom : t.toasts.profileModeDiscord, 'ok')
      await refreshState()
    }
  }

  const toggleSection = (id: string) => {
    setOpenSections((prev) => ({ ...prev, [id]: !prev[id] }))
  }

  const switchAccount = async (name: string) => {
    setSwitchingAccount(name)
    try {
      const res = await api.selectAccount(name)
      if (res.ok && res.data.ok) {
        notify(t.toasts.switchedTo(name), 'ok')
        setAccountsDrawerOpen(false)
        await refreshState()
      } else {
        notify(res.data?.error || t.toasts.accountSelectError, 'error')
      }
    } finally {
      setSwitchingAccount(null)
    }
  }

  const openCmd = async () => {
    const res = await api.openCmd()
    if (res.ok) {
      notify(t.toasts.openCmdDone, 'info')
      await refreshState()
    } else {
      notify(t.toasts.openCmdFail, 'error')
    }
  }

  const activeAccount = state?.accounts.find(
    (a) => state.activeAccount && a.name.toLowerCase() === state.activeAccount.toLowerCase(),
  )
  const activeDisplayName = activeAccount?.globalName || state?.activeAccount || t.sidebar.noAccount

  return (
    <aside
      className={`fixed top-0 left-0 bottom-0 z-30 flex flex-col border-r border-white/10 bg-[#050505]/95 backdrop-blur-xl transition-all duration-300 ease-out ${
        collapsed ? 'w-[72px]' : 'w-64'
      }`}
    >
      {/* Cabecalho Sidebar */}
      <div className="app-drag flex h-14 shrink-0 items-center justify-between border-b border-white/10 px-3.5">
        <Link to="/" className="app-no-drag flex items-center gap-2.5 overflow-hidden">
          <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl border border-white/15 bg-white/5 borda-neon">
            <Disc3
              size={17}
              className={`texto-neon ${state?.isPlaying && !state?.paused ? 'animate-spin' : ''}`}
              style={{ animationDuration: '4s' }}
            />
          </div>
          {!collapsed && (
            <div className="min-w-0 animate-in fade-in-0 duration-200">
              <div className="flex items-center gap-1.5">
                <span className="truncate text-sm font-bold tracking-wider text-white">ECHOSTATUS</span>
                {state?.isDevBuild && (
                  <span className="rounded border border-violet-400/60 bg-violet-500/20 px-1 py-0.2 text-[9px] font-bold text-violet-200">
                    DEV
                  </span>
                )}
              </div>
              <div className="font-mono-geist text-[10px] text-neutral-500">
                {state?.currentUser && state.currentUser.uid >= 0
                  ? `${t.sidebar.subtitle} · UID #${state.currentUser.uid}`
                  : t.sidebar.subtitle}
              </div>
            </div>
          )}
        </Link>

        <button
          type="button"
          onClick={onToggleCollapse}
          data-help={t.help.sidebarToggle}
          className="app-no-drag flex h-7 w-7 shrink-0 items-center justify-center rounded-lg text-neutral-400 transition-colors hover:bg-white/10 hover:text-white"
        >
          {collapsed ? <PanelLeftOpen size={15} /> : <PanelLeftClose size={15} />}
        </button>
      </div>

      {/* Lista de Navegacao com Accordion Suave */}
      <nav className="flex-1 overflow-y-auto px-2.5 py-3 space-y-3">
        {sections.map((sec) => {
          const isOpen = openSections[sec.id] !== false
          return (
            <div key={sec.id} className="space-y-1">
              {!collapsed && (
                <button
                  type="button"
                  onClick={() => toggleSection(sec.id)}
                  className="flex w-full items-center justify-between rounded-lg px-2 py-1 text-[10px] font-semibold uppercase tracking-widest text-neutral-500 transition-colors hover:text-neutral-300"
                >
                  <span>{sec.title}</span>
                  <ChevronDown
                    size={13}
                    className={`transition-transform duration-250 ${isOpen ? 'rotate-0' : '-rotate-90'}`}
                  />
                </button>
              )}

              <div
                className={`grid transition-all duration-300 ease-out ${
                  collapsed || isOpen ? 'grid-rows-[1fr] opacity-100' : 'grid-rows-[0fr] opacity-0'
                }`}
              >
                <div className="overflow-hidden space-y-1">
                  {sec.items.map((item) => {
                    const Icon = item.icon
                    const active = item.href.includes('?')
                      ? location.pathname + location.search === item.href
                      : location.pathname === item.href &&
                        !location.search.includes('tab=clear-dm') &&
                        !location.search.includes('tab=leave-guilds')
                    return (
                      <Link
                        key={item.href}
                        to={item.href}
                        data-help={item.help}
                        className={`group relative flex items-center gap-3 rounded-xl px-2.5 py-2 text-[13px] font-medium transition-all duration-150 ${
                          collapsed ? 'justify-center px-0' : ''
                        } ${
                          active
                            ? 'bg-white/[0.08] text-white borda-neon'
                            : 'text-neutral-400 hover:bg-white/[0.04] hover:text-neutral-100'
                        }`}
                      >
                        <Icon
                          size={17}
                          className={`shrink-0 transition-transform duration-150 group-hover:scale-105 ${
                            active ? 'texto-neon' : 'text-neutral-400 group-hover:text-white'
                          }`}
                        />
                        {!collapsed && <span className="truncate flex-1">{item.label}</span>}
                        {!collapsed && 'badge' in item && (item.badge ?? 0) > 0 && (
                          <span className="rounded-full bg-emerald-500/20 px-1.5 py-0.5 font-mono-geist text-[10px] font-bold text-emerald-300 border border-emerald-500/35">
                            {(item.badge ?? 0) > 99 ? '99+' : item.badge}
                          </span>
                        )}
                        {!collapsed && 'liveTag' in item && item.liveTag && (
                          <span className="rounded-full bg-red-500/20 px-1.5 py-0.5 font-mono-geist text-[9px] font-bold text-red-300 border border-red-500/40 animate-pulse">
                            {item.liveTag}
                          </span>
                        )}
                        {collapsed && (('badge' in item && (item.badge ?? 0) > 0) || ('liveTag' in item && item.liveTag)) && (
                          <span className={`absolute right-2 top-2 h-2 w-2 rounded-full ${'liveTag' in item && item.liveTag ? 'bg-red-400 animate-pulse' : 'bg-emerald-400'}`} />
                        )}
                        {!collapsed && active && (
                          <ChevronRight size={14} className="text-neutral-500 opacity-80" />
                        )}
                      </Link>
                    )
                  })}
                </div>
              </div>
            </div>
          )
        })}

        {/* Atalho direto para a versao CMD classica */}
        <div className="pt-2 border-t border-white/10">
          <button
            type="button"
            onClick={() => void openCmd()}
            data-help={t.help.sidebarOpenCmd}
            className={`flex w-full items-center gap-3 rounded-xl border border-white/10 bg-white/[0.02] px-2.5 py-2 text-[12px] font-medium text-neutral-300 transition-all hover:border-white/25 hover:bg-white/[0.07] hover:text-white ${
              collapsed ? 'justify-center px-0' : ''
            }`}
          >
            <Terminal size={15} className="shrink-0 text-neutral-400" />
            {!collapsed && <span className="truncate">{t.sidebar.openCmd}</span>}
          </button>
        </div>
      </nav>

      {/* Switcher de Contas, Mini Perfil (Foto/Banner/Bio) e Idioma (PT | EN) no canto inferior esquerdo */}
      <div className="relative border-t border-white/10 p-2.5 space-y-2.5">
        {accountsDrawerOpen && !collapsed && (
          <div className="overflow-hidden rounded-xl border border-white/10 bg-neutral-950/95 shadow-2xl animate-in fade-in-0 slide-in-from-bottom-2 duration-200">
            {activeAccount && (
              <div className="border-b border-white/10">
                <div
                  className="h-12 w-full bg-cover bg-center"
                  style={{
                    backgroundImage: activeAccount.bannerUrl ? `url(${activeAccount.bannerUrl})` : undefined,
                    backgroundColor: activeAccount.bannerColor || '#141414',
                  }}
                />
                <div className="px-2.5 pb-2.5">
                  <div className="-mt-5 mb-1.5 flex items-end justify-between">
                    <UserAvatar
                      name={activeDisplayName}
                      avatarUrl={activeAccount.avatarUrl}
                      size="md"
                      rounded="full"
                      onlineDot
                      dotActive={!!state?.discordConnected}
                      dotBorderClass="border-neutral-950"
                      className="ring-2 ring-neutral-950"
                    />
                    <button
                      type="button"
                      onClick={() => {
                        setAccountsDrawerOpen(false)
                        navigate('/perfil')
                      }}
                      data-help={t.help.sidebarEditProfile}
                      className="rounded-lg border border-white/15 bg-white/10 px-2 py-1 text-[10px] font-semibold text-white hover:bg-white/20"
                    >
                      {t.profile.editFromSidebar}
                    </button>
                  </div>
                  <div className="streamer-sensitive truncate text-xs font-semibold text-white">{activeDisplayName}</div>
                  {activeAccount.bio && (
                    <p className="mt-0.5 line-clamp-2 text-[10px] leading-snug text-neutral-400">
                      {activeAccount.bio}
                    </p>
                  )}
                  {/* Pill rapida Discord | Personalizado */}
                  <div className="mt-2 grid grid-cols-2 gap-1 rounded-lg border border-white/10 bg-black/70 p-0.5">
                    <button
                      type="button"
                      onClick={() => void switchProfileMode('discord')}
                      data-help={t.help.profModeDiscord}
                      className={`rounded-md py-1 text-[10px] font-semibold transition-colors ${
                        activeAccount.profileMode !== 'custom'
                          ? 'bg-white text-black'
                          : 'text-neutral-400 hover:text-white'
                      }`}
                    >
                      {t.profile.modeDiscord}
                    </button>
                    <button
                      type="button"
                      onClick={() => void switchProfileMode('custom')}
                      data-help={t.help.profModeCustom}
                      className={`rounded-md py-1 text-[10px] font-semibold transition-colors ${
                        activeAccount.profileMode === 'custom'
                          ? 'bg-white text-black'
                          : 'text-neutral-400 hover:text-white'
                      }`}
                    >
                      {t.profile.modeCustom}
                    </button>
                  </div>
                </div>
              </div>
            )}

            <div className="p-1.5">
              <div className="px-2 py-1 text-[10px] font-semibold uppercase tracking-wider text-neutral-500">
                {t.sidebar.discordProfiles} ({state?.accountCount ?? 0})
              </div>
              <div className="max-h-32 space-y-1 overflow-y-auto">
                {(state?.accounts ?? []).map((acc) => {
                  const isCur =
                    !!state?.activeAccount &&
                    state.activeAccount.toLowerCase() === acc.name.toLowerCase()
                  return (
                    <button
                      key={acc.name}
                      type="button"
                      disabled={switchingAccount !== null}
                      onClick={() => void switchAccount(acc.name)}
                      className={`flex w-full items-center justify-between rounded-lg px-2 py-1.5 text-xs transition-colors ${
                        isCur
                          ? 'bg-white/10 text-white'
                          : 'text-neutral-400 hover:bg-white/5 hover:text-white'
                      }`}
                    >
                      <div className="flex items-center gap-2 min-w-0">
                        <UserAvatar
                          name={acc.globalName || acc.name}
                          avatarUrl={acc.avatarUrl}
                          size="xs"
                          rounded="full"
                        />
                        <span className="streamer-sensitive truncate">{acc.name}</span>
                      </div>
                      {switchingAccount === acc.name ? (
                        <span className="h-3 w-3 animate-spin rounded-full border border-white/30 border-t-white" />
                      ) : isCur ? (
                        <UserCheck size={13} className="text-emerald-400 shrink-0" />
                      ) : null}
                    </button>
                  )
                })}
              </div>
              <button
                type="button"
                onClick={() => {
                  setAccountsDrawerOpen(false)
                  navigate('/contas')
                }}
                data-help={t.help.sidebarManageAccounts}
                className="mt-1 flex w-full items-center gap-1.5 rounded-lg border-t border-white/10 px-2 py-1.5 text-xs font-medium text-neutral-300 transition-colors hover:bg-white/5 hover:text-white"
              >
                <Plus size={13} />
                <span>{t.sidebar.manageAccounts}</span>
              </button>
            </div>
          </div>
        )}

        <button
          type="button"
          onClick={() => {
            if (collapsed) {
              navigate('/perfil')
            } else {
              setAccountsDrawerOpen((v) => !v)
            }
          }}
          data-help={t.help.sidebarAccountBtn}
          className={`flex w-full items-center gap-2.5 rounded-xl border border-white/10 bg-white/[0.03] p-2 text-left transition-all hover:border-white/20 hover:bg-white/[0.06] ${
            collapsed ? 'justify-center' : ''
          }`}
        >
          <UserAvatar
            name={activeDisplayName}
            avatarUrl={activeAccount?.avatarUrl}
            size="sm"
            rounded="full"
            onlineDot
            dotActive={!!state?.discordConnected}
            dotBorderClass="border-[#050505]"
          />

          {!collapsed && (
            <>
              <div className="min-w-0 flex-1">
                <div className="streamer-sensitive truncate text-xs font-medium text-white">{activeDisplayName}</div>
                <div className="streamer-sensitive truncate text-[10px] text-neutral-400">
                  {activeAccount?.displayUsername || activeAccount?.username
                    ? `@${activeAccount.displayUsername || activeAccount.username}`
                    : localizeBackendText(state?.discordState, lang) || t.sidebar.waitingProfile}
                </div>
              </div>
              <ChevronDown
                size={14}
                className={`shrink-0 text-neutral-500 transition-transform duration-200 ${
                  accountsDrawerOpen ? 'rotate-180' : ''
                }`}
              />
            </>
          )}
        </button>

        {/* Seletor PT (BR) / EN bem no canto inferior esquerdo */}
        <div className={`flex ${collapsed ? 'justify-center' : 'justify-start'}`}>
          <LanguageSwitch compact={collapsed} />
        </div>
      </div>
    </aside>
  )
}
