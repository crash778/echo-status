import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Command } from 'cmdk'
import {
  Activity,
  Archive,
  BarChart3,
  Code2,
  Copy,
  Cpu,
  EyeOff,
  FileText,
  Gamepad2,
  Home,
  Lock,
  LogOut,
  MessagesSquare,
  Music2,
  Palette,
  Pause,
  PictureInPicture2,
  Play,
  Radio,
  RefreshCw,
  Search,
  Settings,
  Shield,
  Terminal,
  Trash2,
  UserCircle2,
  Users,
  X,
} from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'

export function CommandPalette() {
  const navigate = useNavigate()
  const { state, t, refreshState, notify, lockSession, streamerMode, toggleStreamerMode } = useEcho()
  const [open, setOpen] = useState(false)

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        setOpen((v) => !v)
      } else if (e.key === 'Escape') {
        setOpen(false)
      }
    }
    const onOpen = () => setOpen(true)
    window.addEventListener('keydown', onKey)
    window.addEventListener('open-command-palette', onOpen)
    return () => {
      window.removeEventListener('keydown', onKey)
      window.removeEventListener('open-command-palette', onOpen)
    }
  }, [])

  if (!open) return null

  const go = (href: string) => {
    setOpen(false)
    navigate(href)
  }

  const runAction = async (fn: () => Promise<void>) => {
    setOpen(false)
    await fn()
  }

  const itemCls =
    'flex cursor-pointer items-center gap-3 rounded-xl px-3 py-2.5 text-sm text-neutral-200 transition-colors data-[selected=true]:bg-white/10 data-[selected=true]:text-white'

  return (
    <div className="fixed inset-0 z-[9998] flex items-start justify-center p-4 pt-[12vh]">
      <div
        className="absolute inset-0 bg-black/75 backdrop-blur-sm animate-in fade-in-0 duration-150"
        onClick={() => setOpen(false)}
      />
      <Command
        label="Command palette"
        loop
        className="relative z-10 w-full max-w-xl overflow-hidden rounded-2xl border border-white/10 bg-neutral-950/95 shadow-2xl shadow-black/80 backdrop-blur-xl animate-in fade-in-0 zoom-in-95 duration-150"
      >
        <div className="flex items-center gap-3 border-b border-white/10 px-4">
          <Search size={16} className="text-neutral-500" />
          <Command.Input
            autoFocus
            placeholder={t.palette.placeholder}
            className="h-12 flex-1 bg-transparent text-sm text-white outline-none placeholder:text-neutral-500"
          />
          <button
            type="button"
            onClick={() => setOpen(false)}
            aria-label={t.palette.closeLabel}
            className="rounded-lg p-1 text-neutral-500 hover:bg-white/10 hover:text-white"
          >
            <X size={15} />
          </button>
        </div>

        <Command.List className="max-h-[54vh] overflow-y-auto p-2">
          <Command.Empty className="py-8 text-center text-sm text-neutral-500">
            {t.palette.empty}
          </Command.Empty>

          <Command.Group
            heading={t.palette.groupNav}
            className="mb-2 [&_[cmdk-group-heading]]:px-2.5 [&_[cmdk-group-heading]]:py-1.5 [&_[cmdk-group-heading]]:text-[10px] [&_[cmdk-group-heading]]:font-semibold [&_[cmdk-group-heading]]:uppercase [&_[cmdk-group-heading]]:tracking-wider [&_[cmdk-group-heading]]:text-neutral-500"
          >
            <Command.Item value="Visao Geral Overview home inicio dashboard" onSelect={() => go('/')} className={itemCls}>
              <Home size={16} className="text-neutral-400" />
              <span>{t.routes['/']}</span>
            </Command.Item>
            {state?.isDevBuild && (
              <Command.Item value="Dev Lab DEV Exclusivo Simulador Telemetria" onSelect={() => go('/dev-lab')} className={itemCls}>
                <Code2 size={16} className="text-violet-400" />
                <span>{t.routes['/dev-lab']}</span>
              </Command.Item>
            )}
            {(state?.isRootOwner || state?.hasDevAccess || ['staff', 'adm', 'dono'].includes((state?.chat?.myRole || '').toLowerCase())) && (
              <>
                <Command.Item value="Staff Logs Auditoria Moderacao Erros Sistema" onSelect={() => go('/staff-logs')} className={itemCls}>
                  <Shield size={16} className="text-amber-300" />
                  <span>{t.routes['/staff-logs']}</span>
                </Command.Item>
                <Command.Item value="Monitor Calls Discord Gateway Voz Realtime Audio Staff" onSelect={() => go('/monitor')} className={itemCls}>
                  <Radio size={16} className="text-neutral-400" />
                  <span>{t.routes['/monitor']}</span>
                </Command.Item>
                <Command.Item value="Painel Status Metricas Telemetria CPU RAM Saude Realtime" onSelect={() => go('/status')} className={itemCls}>
                  <Activity size={16} className="text-neutral-400" />
                  <span>{t.routes['/status']}</span>
                </Command.Item>
              </>
            )}
            <Command.Item value="Echo Wrapped Estatisticas Musica Jogos Horas Top Faixas" onSelect={() => go('/wrapped')} className={itemCls}>
              <BarChart3 size={16} className="text-emerald-400" />
              <span>{t.routes['/wrapped'] || 'Echo Wrapped'}</span>
            </Command.Item>
            <Command.Item value="Letras Tradutor Lyrics Translator karaoke offset" onSelect={() => go('/letras')} className={itemCls}>
              <Music2 size={16} className="text-neutral-400" />
              <span>{t.routes['/letras']}</span>
            </Command.Item>
            <Command.Item value="Chat Comunidade Community Mensagens Conversar Amigos" onSelect={() => go('/chat')} className={itemCls}>
              <MessagesSquare size={16} className="text-neutral-400" />
              <span>{t.routes['/chat']}</span>
            </Command.Item>
            <Command.Item value="Meu Perfil Profile foto avatar banner bio" onSelect={() => go('/perfil')} className={itemCls}>
              <UserCircle2 size={16} className="text-neutral-400" />
              <span>{t.routes['/perfil']}</span>
            </Command.Item>
            <Command.Item value="Aparencia Temas Appearance Themes cores colors rgb hex" onSelect={() => go('/aparencia')} className={itemCls}>
              <Palette size={16} className="text-neutral-400" />
              <span>{t.routes['/aparencia']}</span>
            </Command.Item>
            <Command.Item value="Rich Presence RPC atividade jogo discord status botoes" onSelect={() => go('/rpc')} className={itemCls}>
              <Gamepad2 size={16} className="text-neutral-400" />
              <span>{t.routes['/rpc']}</span>
            </Command.Item>
            <Command.Item value="Clonador Servidor Perfil Scraper Icones Backup BrunnoClear" onSelect={() => go('/clonagem')} className={itemCls}>
              <Copy size={16} className="text-neutral-400" />
              <span>{t.routes['/clonagem']}</span>
            </Command.Item>
            <Command.Item value="Limpar DM Apagar Mensagens Discord Tempo ID BrunnoClear" onSelect={() => go('/clonagem?tab=clear-dm')} className={itemCls}>
              <Trash2 size={16} className="text-rose-400" />
              <span>Limpar DM (Discord)</span>
            </Command.Item>
            <Command.Item value="Sair de Servidores em Massa Discord Guilds Bulk Leave" onSelect={() => go('/clonagem?tab=leave-guilds')} className={itemCls}>
              <LogOut size={16} className="text-amber-400" />
              <span>Sair de Servidores em Massa</span>
            </Command.Item>
            <Command.Item value="Pacote Dados Discord ZIP Analisador Offline Estatisticas Mensagens" onSelect={() => go('/pacote')} className={itemCls}>
              <Archive size={16} className="text-neutral-400" />
              <span>{t.routes['/pacote']}</span>
            </Command.Item>
            <Command.Item value="Contas Discord Accounts tokens perfis profiles" onSelect={() => go('/contas')} className={itemCls}>
              <Users size={16} className="text-neutral-400" />
              <span>{t.routes['/contas']}</span>
            </Command.Item>
            <Command.Item value="Configuracoes Settings windows eco stealth timer" onSelect={() => go('/configuracoes')} className={itemCls}>
              <Settings size={16} className="text-neutral-400" />
              <span>{t.routes['/configuracoes']}</span>
            </Command.Item>
            <Command.Item value="Changelog Logs historico history erros errors" onSelect={() => go('/logs')} className={itemCls}>
              <FileText size={16} className="text-neutral-400" />
              <span>{t.routes['/logs']}</span>
            </Command.Item>
          </Command.Group>

          <Command.Group
            heading={t.palette.groupActions}
            className="[&_[cmdk-group-heading]]:px-2.5 [&_[cmdk-group-heading]]:py-1.5 [&_[cmdk-group-heading]]:text-[10px] [&_[cmdk-group-heading]]:font-semibold [&_[cmdk-group-heading]]:uppercase [&_[cmdk-group-heading]]:tracking-wider [&_[cmdk-group-heading]]:text-neutral-500"
          >
            <Command.Item
              value="Pausar Retomar Letras Pause Resume sincronia sync"
              onSelect={() =>
                void runAction(async () => {
                  const res = await api.togglePause()
                  if (res.ok) {
                    notify(res.data.paused ? t.toasts.syncPaused : t.toasts.syncResumed, 'info')
                    await refreshState()
                  }
                })
              }
              className={itemCls}
            >
              {state?.paused ? <Play size={16} className="text-emerald-400" /> : <Pause size={16} className="text-amber-400" />}
              <span>{state?.paused ? t.palette.resumeSync : t.palette.pauseSync}</span>
            </Command.Item>

            <Command.Item
              value="Ressincronizar Resync Letra atual lyrics"
              onSelect={() =>
                void runAction(async () => {
                  await api.resync()
                  notify(t.toasts.resyncDone, 'ok')
                })
              }
              className={itemCls}
            >
              <RefreshCw size={16} className="text-neutral-400" />
              <span>{t.palette.resyncNow}</span>
            </Command.Item>

            <Command.Item
              value="Segundo Plano Background Bandeja Tray Minimizar Ocultar"
              onSelect={() => {
                setOpen(false)
                void window.electronAPI.window.hideToTray()
              }}
              className={itemCls}
            >
              <PictureInPicture2 size={16} className="text-emerald-400" />
              <span>{t.palette.sendToBackground}</span>
            </Command.Item>

            <Command.Item
              value="Alternar Modo Economia CPU Eco Saver"
              onSelect={() =>
                void runAction(async () => {
                  const next = !state?.config.EcoMode
                  await api.updateConfig({ EcoMode: next })
                  notify(next ? t.toasts.ecoOn : t.toasts.ecoOff, 'ok')
                  await refreshState()
                })
              }
              className={itemCls}
            >
              <Cpu size={16} className="text-neutral-400" />
              <span>{state?.config.EcoMode ? t.palette.disableEco : t.palette.enableEco}</span>
            </Command.Item>

            <Command.Item
              value="Music Player In-Game CS2 Jogos Floating Lyrics HUD Card Alt Shift K"
              onSelect={() =>
                void runAction(async () => {
                  await window.electronAPI.musicOverlay.toggle()
                })
              }
              className={itemCls}
            >
              <Music2 size={16} className="text-emerald-400" />
              <span>Alternar Music Player In-Game (Floating Lyrics · Alt+Shift+K)</span>
            </Command.Item>

            <Command.Item
              value="Travar Destravar Mover Card Musica In-Game Alt Shift U"
              onSelect={() =>
                void runAction(async () => {
                  const cur = await window.electronAPI.musicOverlay.getConfig()
                  await window.electronAPI.musicOverlay.setClickThrough(!cur.clickThrough)
                })
              }
              className={itemCls}
            >
              <Lock size={16} className="text-amber-400" />
              <span>Travar/Destravar Card do Music Player (Alt+Shift+U)</span>
            </Command.Item>

            <Command.Item
              value="Abrir Versao CMD Open Terminal Classico"
              onSelect={() =>
                void runAction(async () => {
                  await api.openCmd()
                  notify(t.toasts.openCmdDone, 'info')
                  await refreshState()
                })
              }
              className={itemCls}
            >
              <Terminal size={16} className="text-neutral-400" />
              <span>{t.palette.openCmd}</span>
            </Command.Item>

            <Command.Item
              value="Modo Streamer Privacidade Ocultar Dados Tokens Blur"
              onSelect={() =>
                void runAction(async () => {
                  const next = !streamerMode
                  toggleStreamerMode()
                  notify(
                    next
                      ? 'Modo Streamer ativado: dados sensíveis borrados.'
                      : 'Modo Streamer desativado.',
                    'info',
                  )
                })
              }
              className={itemCls}
            >
              <EyeOff size={16} className="text-amber-300" />
              <span>{streamerMode ? 'Desativar Modo Streamer' : 'Ativar Modo Streamer (Privacidade)'}</span>
            </Command.Item>

            <Command.Item
              value="Bloquear Sessao Lock Screen Login Panico"
              onSelect={() => void runAction(lockSession)}
              className={itemCls}
            >
              <Lock size={16} className="text-neutral-400" />
              <span>{t.palette.lockSession}</span>
            </Command.Item>
          </Command.Group>
        </Command.List>
      </Command>
    </div>
  )
}
