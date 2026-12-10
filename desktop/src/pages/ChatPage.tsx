import { useCallback, useEffect, useRef, useState } from 'react'
import {
  AlertTriangle,
  Ban,
  Bell,
  Check,
  Circle,
  Copy,
  Eraser,
  Gamepad2,
  Hash,
  History,
  Languages,
  Lock,
  Megaphone,
  MessagesSquare,
  Mic,
  Music2,
  Plus,
  Radio,
  Send,
  Settings2,
  Shield,
  ShieldCheck,
  SlidersHorizontal,
  Terminal,
  Trash2,
  Unlock,
  UserMinus,
  Users,
  VolumeX,
  X,
} from 'lucide-react'
import { api } from '@/lib/api'
import { localizeBackendText } from '@/lib/i18n'
import { playSoundEffect } from '@/lib/soundboard'
import { useEcho } from '@/context/EchoContext'
import {
  appendKeywordAlertHit,
  clearKeywordAlertHits,
  findMatchedKeyword,
  loadKeywordAlertHits,
  loadKeywordAlertsConfig,
  saveKeywordAlertsConfig,
  type KeywordAlertHit,
  type KeywordAlertsConfig,
} from '@/lib/keywordAlerts'
import { RoleBadge, DevBadge } from '@/components/ui/RoleBadge'
import { UserAvatar } from '@/components/ui/UserAvatar'
import type {
  ChatAuditEntryItem,
  ChatMessageItem,
  ChatPeerItem,
  ChatRole,
  ChatSummary,
} from '@/types/echo'

const SINGLE_ROOM = 'geral'
const DEFAULT_RELAY = 'https://ntfy.sh'

function roleRank(role?: ChatRole | string): number {
  const r = (role || '').toLowerCase()
  if (r === 'dono') return 3
  if (r === 'adm') return 2
  if (r === 'staff') return 1
  return 0
}

function fmtDuration(sec: number): string {
  const m = String(Math.floor(sec / 60)).padStart(2, '0')
  const s = String(sec % 60).padStart(2, '0')
  return `${m}:${s}`
}

interface SlashCommandSpec {
  cmd: string
  usage: string
  descPt: string
  descEn: string
  minRank: number
  rootOnly?: boolean
}

const SLASH_COMMANDS: SlashCommandSpec[] = [
  { cmd: '/clear', usage: '/clear [local]', descPt: 'Limpa o chat inteiro (ADM/Dono) ou seu feed local', descEn: 'Clear entire chat (ADM/Owner) or local feed', minRank: 0 },
  { cmd: '/ajuda', usage: '/ajuda', descPt: 'Lista os comandos disponíveis para seu cargo', descEn: 'List commands available for your role', minRank: 0 },
  { cmd: '/anuncio', usage: '/anuncio <mensagem|off>', descPt: 'Publica ou remove o anúncio no topo do EchoStatus', descEn: 'Publish or remove the top EchoStatus announcement banner', minRank: 1 },
  { cmd: '/mute', usage: '/mute <nome> [min|perm]', descPt: 'Silencia um usuário temporariamente ou fixo', descEn: 'Mute a user temporarily or permanently', minRank: 1 },
  { cmd: '/unmute', usage: '/unmute <nome>', descPt: 'Remove o silêncio do usuário', descEn: 'Unmute a user', minRank: 1 },
  { cmd: '/warn', usage: '/warn <nome> <motivo>', descPt: 'Envia uma advertência oficial', descEn: 'Send an official warning', minRank: 1 },
  { cmd: '/nick', usage: '/nick <nome> <apelido>', descPt: 'Altera ou limpa o apelido forçado', descEn: 'Change or clear a forced nickname', minRank: 1 },
  { cmd: '/kick', usage: '/kick <nome>', descPt: 'Remove e expulsa o usuário da sala', descEn: 'Kick user from the room', minRank: 2 },
  { cmd: '/lock', usage: '/lock', descPt: 'Trava o envio de mensagens para membros comuns', descEn: 'Lock chat for regular members', minRank: 2 },
  { cmd: '/unlock', usage: '/unlock', descPt: 'Destrava o chat da comunidade', descEn: 'Unlock community chat', minRank: 2 },
  { cmd: '/slowmode', usage: '/slowmode <seg|0>', descPt: 'Define tempo mínimo entre mensagens (segundos)', descEn: 'Set slowmode cooldown in seconds', minRank: 2 },
  { cmd: '/ban', usage: '/ban <nome>', descPt: 'Bane permanentemente da comunidade', descEn: 'Ban user permanently', minRank: 3 },
  { cmd: '/unban', usage: '/unban <nome>', descPt: 'Remove o banimento do usuário', descEn: 'Unban user', minRank: 3 },
  { cmd: '/cargo', usage: '/cargo <nome> <membro|staff|adm|dono>', descPt: 'Define cargo colorido (Dono=Azul, Staff=Amarelo, ADM=Vermelho)', descEn: 'Assign colored role (Owner=Blue, Staff=Yellow, ADM=Red)', minRank: 3 },
  { cmd: '/dev', usage: '/dev <nome> <on|off>', descPt: 'Concede ou remove acesso DEV (Criador)', descEn: 'Grant or revoke DEV access (Root Owner)', minRank: 3, rootOnly: true },
]

function fmtTime(ms: number): string {
  if (!ms || ms <= 0) return ''
  const d = new Date(ms)
  const hh = String(d.getHours()).padStart(2, '0')
  const mm = String(d.getMinutes()).padStart(2, '0')
  return `${hh}:${mm}`
}

export function ChatPage() {
  const { state, lang, t, refreshState, notify } = useEcho()

  const [chatInfo, setChatInfo] = useState<ChatSummary | undefined>(state?.chat)
  const [messages, setMessages] = useState<ChatMessageItem[]>([])
  const [showSettings, setShowSettings] = useState(false)
  const [showMembers, setShowMembers] = useState(true)
  const [drawerTab, setDrawerTab] = useState<'members' | 'audit'>('members')
  const [selectedPeerModId, setSelectedPeerModId] = useState<string | null>(null)
  const [nickInput, setNickInput] = useState('')
  const [warnInput, setWarnInput] = useState('')
  const [confirmClearStep, setConfirmClearStep] = useState(false)
  const [modBusy, setModBusy] = useState(false)

  const [showAlerts, setShowAlerts] = useState(false)
  const [alertsCfg, setAlertsCfg] = useState<KeywordAlertsConfig>(() => loadKeywordAlertsConfig())
  const [alertHits, setAlertHits] = useState<KeywordAlertHit[]>(() => loadKeywordAlertHits())
  const [newKeywordInput, setNewKeywordInput] = useState('')

  // Gravador de Mensagem de Voz (Microfone)
  const [isRecVoiceMsg, setIsRecVoiceMsg] = useState(false)
  const [voiceRecSec, setVoiceRecSec] = useState(0)
  const [sendingVoice, setSendingVoice] = useState(false)

  const voiceRecRef = useRef<{
    recorder: MediaRecorder
    stream: MediaStream
    chunks: Blob[]
    timer: number
    startedAt: number
    canceled: boolean
  } | null>(null)
  const msgAlertBootDoneRef = useRef(false)
  const alertedMsgIdsRef = useRef<Set<string>>(new Set())
  const alertsCfgRef = useRef<KeywordAlertsConfig>(alertsCfg)
  alertsCfgRef.current = alertsCfg
  const lastChatSigRef = useRef('')
  const normalizedRoomRef = useRef(false)

  const [nicknameDraft, setNicknameDraft] = useState(state?.chat?.nickname || '')
  const [relayDraft, setRelayDraft] = useState(state?.chat?.relayBaseUrl || DEFAULT_RELAY)
  const [shareTrackDraft, setShareTrackDraft] = useState(state?.chat?.shareNowPlaying ?? true)
  const [prefsSyncedOnce, setPrefsSyncedOnce] = useState(false)

  const [messageText, setMessageText] = useState('')
  const [sending, setSending] = useState(false)
  const [savingConfig, setSavingConfig] = useState(false)
  const [copiedInvite, setCopiedInvite] = useState(false)
  const [showRadar, setShowRadar] = useState(true)

  const feedRef = useRef<HTMLDivElement | null>(null)
  const inputRef = useRef<HTMLInputElement | null>(null)
  const stickBottomRef = useRef(true)
  const prevMsgCountRef = useRef(0)

  const scrollToBottom = useCallback(() => {
    const el = feedRef.current
    if (!el) return
    el.scrollTop = el.scrollHeight
  }, [])

  const fetchChat = useCallback(async () => {
    try {
      const res = await api.getChatMessages(true)
      if (res.ok && res.data.ok) {
        const d = res.data
        const nextMsgs = d.messages ?? []
        const peerSig = (d.peers || [])
          .map(
            (p) =>
              `${p.senderId}:${p.isOnline}:${p.isMuted}:${p.isBanned}:${p.role}:${p.isDev}:${p.playingTrack || ''}:${p.playingGame || ''}:${p.handle || ''}`,
          )
          .join(',')
        const lastMsg = nextMsgs[nextMsgs.length - 1]
        const chatSig = `${d.roomCode}|${d.status}|${(d.peers || []).length}|${d.roomLocked}|${d.slowModeSec}|${d.myRole}|${d.announcement?.id || ''}|${d.announcement?.text || ''}|${nextMsgs.length}|${lastMsg?.id || ''}|${lastMsg?.translatedText || ''}|${peerSig}`

        if (!normalizedRoomRef.current && (d.roomCode !== SINGLE_ROOM || d.hasPassword)) {
          normalizedRoomRef.current = true
          void api.updateChatConfig({ roomCode: SINGLE_ROOM, password: '' }).then(() => refreshState())
        } else {
          normalizedRoomRef.current = true
        }

        if (!msgAlertBootDoneRef.current) {
          for (const m of nextMsgs) {
            alertedMsgIdsRef.current.add(m.id)
          }
          msgAlertBootDoneRef.current = true
        } else {
          for (const m of nextMsgs) {
            if (!m.isSelf && m.msgKind !== 'mod' && !alertedMsgIdsRef.current.has(m.id)) {
              alertedMsgIdsRef.current.add(m.id)
              const cfg = alertsCfgRef.current
              const hitKw = findMatchedKeyword(m.text, cfg)
              if (hitKw) {
                const updatedHits = appendKeywordAlertHit({
                  id: m.id,
                  keyword: hitKw,
                  author: m.displayName,
                  text: m.text,
                  ts: m.sentAtMs || Date.now(),
                })
                setAlertHits(updatedHits)
                notify(`Alerta "${hitKw}" — ${m.displayName}: ${m.text.slice(0, 60)}`, 'info')
                if (cfg.sound) playSoundEffect('alert')
              }
            }
          }
        }
        if (chatSig !== lastChatSigRef.current) {
          lastChatSigRef.current = chatSig
          setChatInfo(d)
          setMessages(nextMsgs)
        }
        if (!prefsSyncedOnce) {
          setNicknameDraft(d.nickname || '')
          setRelayDraft(d.relayBaseUrl || DEFAULT_RELAY)
          setShareTrackDraft(d.shareNowPlaying ?? true)
          setPrefsSyncedOnce(true)
        }
      }
    } catch {
      // ignore transient poll hiccups
    }
  }, [notify, prefsSyncedOnce, refreshState])

  useEffect(() => {
    void fetchChat().then(() => {
      void refreshState()
    })
    const timer = window.setInterval(() => {
      if (typeof document !== 'undefined' && document.hidden) return
      void fetchChat()
    }, 2200)
    return () => window.clearInterval(timer)
  }, [fetchChat, refreshState])

  useEffect(() => {
    if (messages.length !== prevMsgCountRef.current) {
      prevMsgCountRef.current = messages.length
      if (stickBottomRef.current) {
        requestAnimationFrame(scrollToBottom)
      }
    }
  }, [messages.length, scrollToBottom])

  const onFeedScroll = () => {
    const el = feedRef.current
    if (!el) return
    const distFromBottom = el.scrollHeight - el.scrollTop - el.clientHeight
    stickBottomRef.current = distFromBottom < 120
  }

  const savePrefs = async () => {
    setSavingConfig(true)
    try {
      const res = await api.updateChatConfig({
        nickname: nicknameDraft,
        relayBaseUrl: relayDraft,
        shareNowPlaying: shareTrackDraft,
      })
      if (res.ok && res.data.ok) {
        setChatInfo(res.data)
        setRelayDraft(res.data.relayBaseUrl)
        setNicknameDraft(res.data.nickname)
        setShareTrackDraft(res.data.shareNowPlaying)
        notify(t.toasts.chatPrefsSaved, 'ok')
        await fetchChat()
        await refreshState()
      }
    } finally {
      setSavingConfig(false)
    }
  }

  const sendMessage = async () => {
    const trimmed = messageText.trim()
    if (!trimmed) {
      notify(t.toasts.chatEmptyMsg, 'error')
      return
    }
    setSending(true)
    try {
      if (trimmed.startsWith('/')) {
        const res = await api.executeChatCommand(trimmed)
        if (res.ok && res.data.ok) {
          setMessageText('')
          setChatInfo(res.data)
          if (res.data.clearLocalOnly) {
            setMessages([])
          }
          if (res.data.notice) {
            notify(res.data.notice, 'ok')
          }
          stickBottomRef.current = true
          lastChatSigRef.current = ''
          await fetchChat()
          await refreshState()
          requestAnimationFrame(scrollToBottom)
        } else {
          notify(
            res.data?.error ? localizeBackendText(res.data.error, lang) : 'Erro ao executar comando.',
            'error',
          )
        }
        return
      }

      const res = await api.sendChatMessage(trimmed)
      if (res.ok && res.data.ok) {
        setMessageText('')
        stickBottomRef.current = true
        await fetchChat()
        requestAnimationFrame(scrollToBottom)
      } else {
        notify(
          res.data?.error ? localizeBackendText(res.data.error, lang) : t.toasts.chatSendFail,
          'error',
        )
      }
    } catch {
      notify(t.toasts.chatSendFail, 'error')
    } finally {
      setSending(false)
    }
  }

  const copyInvite = async () => {
    const inviteText = `EchoStatus Chat -> #${SINGLE_ROOM}`
    try {
      if (window.electronAPI?.clipboard?.writeText) {
        await window.electronAPI.clipboard.writeText(inviteText)
      } else {
        await navigator.clipboard.writeText(inviteText)
      }
      setCopiedInvite(true)
      notify(t.toasts.chatInviteCopied, 'ok')
      window.setTimeout(() => setCopiedInvite(false), 1800)
    } catch {
      notify(t.toasts.chatInviteCopied, 'info')
    }
  }

  const activeAccount = state?.accounts.find(
    (a) => state.activeAccount && a.name.toLowerCase() === state.activeAccount.toLowerCase(),
  )
  const effectiveSenderName =
    (chatInfo?.nickname || '').trim() ||
    activeAccount?.globalName ||
    activeAccount?.username ||
    state?.activeAccount ||
    'EchoUser'
  const activeTrackLabel =
    chatInfo?.shareNowPlaying && state?.isPlaying && !state?.paused && state?.trackName
      ? state.artistName
        ? `${state.trackName} — ${state.artistName}`
        : state.trackName
      : undefined

  const currentRoom = SINGLE_ROOM
  const isConnected = !!chatInfo?.connected
  const autoTranslateChat = state?.config?.AutoTranslateChat ?? true
  const chatTargetLang = state?.config?.ChatTranslateLang?.toLowerCase() === 'en' ? 'en' : 'pt'

  const toggleChatTranslation = async () => {
    const next = !autoTranslateChat
    const res = await api.updateConfig({ AutoTranslateChat: next })
    if (res.ok) {
      notify(next ? t.toasts.chatTransOn : t.toasts.chatTransOff, 'ok')
      await refreshState()
      await fetchChat()
    }
  }

  const setChatTranslateLang = async (nextLang: 'pt' | 'en') => {
    if (chatTargetLang === nextLang && autoTranslateChat) return
    const res = await api.updateConfig({ AutoTranslateChat: true, ChatTranslateLang: nextLang })
    if (res.ok) {
      notify(t.toasts.chatTransLangSet(nextLang), 'ok')
      await refreshState()
      await fetchChat()
    }
  }

  const myRole = (chatInfo?.myRole || '') as ChatRole
  const myRank = roleRank(myRole)
  const myIsRootOwner = Boolean(chatInfo?.myIsRootOwner || state?.isRootOwner)
  const myIsDev = Boolean(chatInfo?.myIsDev || myIsRootOwner)
  const roomLocked = !!chatInfo?.roomLocked
  const slowModeSec = chatInfo?.slowModeSec ?? 0
  const myMutedUntil = chatInfo?.myMutedUntilMs ?? 0
  const isMutedNow = myMutedUntil === Number.MAX_SAFE_INTEGER || myMutedUntil > Date.now()
  const myBanned = !!chatInfo?.myBanned
  const peers: ChatPeerItem[] = chatInfo?.peers ?? []

  const auditEntries: ChatAuditEntryItem[] = chatInfo?.auditLog ?? []
  const auditDays = chatInfo?.auditRetentionDays ?? 30

  const startVoiceRecording = async () => {
    if (voiceRecRef.current || isRecVoiceMsg) return
    try {
      const mic = await navigator.mediaDevices.getUserMedia({
        audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true },
        video: false,
      })
      const mime = MediaRecorder.isTypeSupported('audio/webm;codecs=opus')
        ? 'audio/webm;codecs=opus'
        : 'audio/webm'
      const mr = new MediaRecorder(mic, { mimeType: mime, audioBitsPerSecond: 16_000 })
      const chunks: Blob[] = []
      const startedAt = Date.now()
      mr.ondataavailable = (ev) => {
        if (ev.data && ev.data.size > 0) chunks.push(ev.data)
      }
      const timer = window.setInterval(() => {
        const elapsed = Math.floor((Date.now() - startedAt) / 1000)
        setVoiceRecSec(elapsed)
        if (elapsed >= 45) {
          void finishVoiceRecording(false)
        }
      }, 250)
      voiceRecRef.current = { recorder: mr, stream: mic, chunks, timer, startedAt, canceled: false }
      setVoiceRecSec(0)
      setIsRecVoiceMsg(true)
      mr.start(250)
    } catch {
      notify(
        lang === 'en' ? 'Could not access microphone.' : 'Não foi possível acessar o microfone.',
        'error',
      )
    }
  }

  const finishVoiceRecording = async (cancel: boolean) => {
    const h = voiceRecRef.current
    if (!h) return
    voiceRecRef.current = null
    h.canceled = cancel
    window.clearInterval(h.timer)
    setIsRecVoiceMsg(false)
    setVoiceRecSec(0)

    const durMs = Math.max(300, Date.now() - h.startedAt)
    try {
      if (h.recorder.state !== 'inactive') {
        await new Promise<void>((resolve) => {
          h.recorder.addEventListener('stop', () => resolve(), { once: true })
          h.recorder.stop()
        })
      }
    } catch {
      // ignore
    }
    for (const tr of h.stream.getTracks()) {
      try {
        tr.stop()
      } catch {
        // ignore
      }
    }
    if (h.canceled || h.chunks.length === 0) return

    setSendingVoice(true)
    try {
      const blob = new Blob(h.chunks, { type: h.recorder.mimeType || 'audio/webm' })
      const dataUrl = await new Promise<string>((resolve, reject) => {
        const r = new FileReader()
        r.onload = () => resolve(typeof r.result === 'string' ? r.result : '')
        r.onerror = () => reject(new Error('read'))
        r.readAsDataURL(blob)
      })
      const res = await api.sendChatVoice(dataUrl, durMs)
      if (res.ok && res.data.ok) {
        stickBottomRef.current = true
        await fetchChat()
        requestAnimationFrame(scrollToBottom)
      } else {
        notify(
          res.data?.error ? localizeBackendText(res.data.error, lang) : 'Falha ao enviar áudio.',
          'error',
        )
      }
    } finally {
      setSendingVoice(false)
    }
  }

  const runModAction = async (
    action: string,
    targetSenderId = '',
    value = '',
    reason = '',
  ) => {
    setModBusy(true)
    try {
      const res = await api.moderateChat({ action, targetSenderId, value, reason })
      if (res.ok && res.data.ok) {
        setChatInfo(res.data)
        await fetchChat()
        await refreshState()
      } else {
        notify(
          res.data?.error ? localizeBackendText(res.data.error, lang) : 'Erro na moderação.',
          'error',
        )
      }
    } finally {
      setModBusy(false)
    }
  }

  return (
    <div className="flex h-[calc(100vh-116px)] flex-col gap-3">
      {/* Cabeçalho & Controle de Salas */}
      <section className="echo-card shrink-0 rounded-2xl p-4 space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <MessagesSquare size={17} className="texto-neon" />
              <h1 className="text-lg font-bold text-white">{t.chat.title}</h1>
              <span className="inline-flex items-center gap-1 rounded-lg border border-white/15 bg-white/10 px-2 py-0.5 font-mono-geist text-[11px] font-semibold text-white">
                <Hash size={11} className="texto-neon" />
                <span>{currentRoom}</span>
              </span>
              <RoleBadge role={myRole} />
              <DevBadge isDev={myIsDev} />
              <span
                className={`inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-[10px] font-semibold ${
                  isConnected
                    ? 'border-emerald-500/35 bg-emerald-500/15 text-emerald-300'
                    : 'border-amber-500/35 bg-amber-500/15 text-amber-300'
                }`}
              >
                <span
                  className={`h-1.5 w-1.5 rounded-full ${
                    isConnected ? 'bg-emerald-400' : 'bg-amber-400 animate-pulse'
                  }`}
                />
                <span>
                  {isConnected
                    ? t.chat.connectedBadge
                    : localizeBackendText(chatInfo?.status, lang) || t.chat.reconnectingBadge}
                </span>
              </span>
              <span className="inline-flex items-center gap-1 rounded-full border border-white/10 bg-black/50 px-2 py-0.5 text-[10px] font-medium text-neutral-300">
                <ShieldCheck size={11} className="texto-neon" />
                <span>{t.chat.encryptedBadge}</span>
              </span>
              {roomLocked && (
                <span className="inline-flex items-center gap-1 rounded-full border border-amber-500/40 bg-amber-500/15 px-2 py-0.5 text-[10px] font-semibold text-amber-300">
                  <Lock size={10} />
                  <span>{t.chatMod.lockRoom}</span>
                </span>
              )}
            </div>
            <p className="mt-1 text-xs text-neutral-400">{t.chat.subtitle}</p>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={() => setShowRadar((v) => !v)}
              className={`flex items-center gap-1.5 rounded-xl border px-3 py-1.5 text-xs font-medium transition-all ${
                showRadar
                  ? 'border-sky-500/40 bg-sky-500/15 text-sky-200'
                  : 'border-white/10 bg-white/5 text-neutral-200 hover:bg-white/10'
              }`}
            >
              <Radio size={13} />
              <span>Radar</span>
            </button>

            <button
              type="button"
              onClick={() => setShowMembers((v) => !v)}
              data-help={t.help.chatMembersBtn}
              className={`flex items-center gap-1.5 rounded-xl border px-3 py-1.5 text-xs font-medium transition-all ${
                showMembers
                  ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                  : 'border-white/10 bg-white/5 text-neutral-200 hover:bg-white/10'
              }`}
            >
              <Users size={13} />
              <span>
                {t.chatMod.membersBtn} ({peers.length})
              </span>
            </button>

            <div className="inline-flex items-center rounded-xl border border-white/10 bg-black/50 p-0.5">
              <button
                type="button"
                onClick={() => void toggleChatTranslation()}
                data-help={t.help.chatAutoTranslatePill}
                className={`flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs font-medium transition-all ${
                  autoTranslateChat
                    ? 'bg-emerald-500/15 text-emerald-300'
                    : 'text-neutral-400 hover:text-white'
                }`}
              >
                <Languages size={13} />
                <span>
                  {autoTranslateChat
                    ? t.chat.translateChipOn(chatTargetLang)
                    : t.chat.translateChipOff}
                </span>
              </button>
              {(['pt', 'en'] as const).map((code) => (
                <button
                  key={code}
                  type="button"
                  onClick={() => void setChatTranslateLang(code)}
                  data-help={t.help.setChatTranslateLang}
                  className={`rounded-lg px-2 py-1 text-[10px] font-bold uppercase transition-all ${
                    chatTargetLang === code && autoTranslateChat
                      ? 'bg-emerald-500/25 text-emerald-200 border border-emerald-500/40'
                      : 'text-neutral-500 hover:text-neutral-200 border border-transparent'
                  }`}
                >
                  {code.toUpperCase()}
                </button>
              ))}
            </div>

            <button
              type="button"
              onClick={() => void copyInvite()}
              data-help={t.help.chatCopyInvite}
              className="flex items-center gap-1.5 rounded-xl border border-white/10 bg-white/5 px-3 py-1.5 text-xs font-medium text-neutral-200 hover:bg-white/10 hover:text-white"
            >
              {copiedInvite ? <Check size={13} className="text-emerald-400" /> : <Copy size={13} />}
              <span>{t.chat.copyInviteBtn}</span>
            </button>

            <button
              type="button"
              onClick={() => setShowAlerts((v) => !v)}
              className={`flex items-center gap-1.5 rounded-xl border px-3 py-1.5 text-xs font-medium transition-all ${
                showAlerts || alertsCfg.enabled
                  ? 'border-amber-500/40 bg-amber-500/15 text-amber-200'
                  : 'border-white/10 bg-white/5 text-neutral-200 hover:bg-white/10'
              }`}
            >
              <Bell size={13} />
              <span>{lang === 'en' ? 'Alerts' : 'Alertas'}</span>
              {alertHits.length > 0 && (
                <span className="rounded-full bg-amber-500/30 px-1.5 text-[10px] font-bold">
                  {alertHits.length}
                </span>
              )}
            </button>

            <button
              type="button"
              onClick={() => setShowSettings((v) => !v)}
              data-help={t.help.chatSettingsToggle}
              className={`flex items-center gap-1.5 rounded-xl border px-3 py-1.5 text-xs font-medium transition-all ${
                showSettings
                  ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                  : 'border-white/10 bg-white/5 text-neutral-200 hover:bg-white/10'
              }`}
            >
              <Settings2 size={13} />
              <span>{t.chat.roomSettingsBtn}</span>
            </button>
          </div>
        </div>

        {/* Painel de Alertas de Palavra-Chave (BrunnoClear) */}
        {showAlerts && (
          <div className="rounded-xl border border-amber-500/30 bg-black/75 p-4 space-y-3 animate-in fade-in-0 duration-150">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2 text-xs font-semibold text-white">
                <Bell size={14} className="text-amber-300" />
                <span>
                  {lang === 'en'
                    ? 'Keyword Alerts in Chat (BrunnoClear)'
                    : 'Alertas de Palavras-Chave no Chat (BrunnoClear)'}
                </span>
              </div>
              <div className="flex items-center gap-2">
                <button
                  type="button"
                  onClick={() => {
                    const next = saveKeywordAlertsConfig({ ...alertsCfg, enabled: !alertsCfg.enabled })
                    setAlertsCfg(next)
                  }}
                  className={`rounded-lg border px-2.5 py-1 text-[11px] font-semibold ${
                    alertsCfg.enabled
                      ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                      : 'border-white/10 bg-white/5 text-neutral-400'
                  }`}
                >
                  {alertsCfg.enabled ? (lang === 'en' ? 'Active' : 'Ativo') : (lang === 'en' ? 'Off' : 'Desligado')}
                </button>
                <button
                  type="button"
                  onClick={() => setShowAlerts(false)}
                  className="rounded p-1 text-neutral-400 hover:bg-white/10 hover:text-white"
                >
                  <X size={13} />
                </button>
              </div>
            </div>

            <div className="flex gap-2">
              <input
                type="text"
                value={newKeywordInput}
                onChange={(e) => setNewKeywordInput(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' && newKeywordInput.trim()) {
                    const next = saveKeywordAlertsConfig({
                      ...alertsCfg,
                      enabled: true,
                      keywords: [...alertsCfg.keywords, newKeywordInput.trim()],
                    })
                    setAlertsCfg(next)
                    setNewKeywordInput('')
                  }
                }}
                placeholder={lang === 'en' ? 'Add keyword (e.g. giveaway, your nick)...' : 'Adicionar palavra-chave (ex: sorteio, seu nick)...'}
                className="h-9 flex-1 rounded-xl border border-white/10 bg-black/70 px-3 text-xs text-white outline-none focus:border-amber-400/50"
              />
              <button
                type="button"
                onClick={() => {
                  if (!newKeywordInput.trim()) return
                  const next = saveKeywordAlertsConfig({
                    ...alertsCfg,
                    enabled: true,
                    keywords: [...alertsCfg.keywords, newKeywordInput.trim()],
                  })
                  setAlertsCfg(next)
                  setNewKeywordInput('')
                }}
                className="flex h-9 items-center gap-1 rounded-xl border border-amber-500/40 bg-amber-500/15 px-3 text-xs font-medium text-amber-200 hover:bg-amber-500/25"
              >
                <Plus size={13} />
                <span>{lang === 'en' ? 'Add' : 'Adicionar'}</span>
              </button>
            </div>

            <div className="flex flex-wrap gap-1.5">
              {alertsCfg.keywords.map((kw) => (
                <span
                  key={kw}
                  className="inline-flex items-center gap-1 rounded-full border border-amber-500/30 bg-amber-500/10 px-2.5 py-0.5 text-[11px] text-amber-200"
                >
                  <span>{kw}</span>
                  <button
                    type="button"
                    onClick={() => {
                      const next = saveKeywordAlertsConfig({
                        ...alertsCfg,
                        keywords: alertsCfg.keywords.filter((x) => x !== kw),
                      })
                      setAlertsCfg(next)
                    }}
                    className="hover:text-white"
                  >
                    <X size={11} />
                  </button>
                </span>
              ))}
              <button
                type="button"
                onClick={() => setAlertsCfg(saveKeywordAlertsConfig({ ...alertsCfg, wholeWord: !alertsCfg.wholeWord }))}
                className={`rounded-full border px-2.5 py-0.5 text-[10px] ${
                  alertsCfg.wholeWord ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300' : 'border-white/10 text-neutral-400'
                }`}
              >
                {lang === 'en' ? 'Whole word' : 'Palavra exata'}
              </button>
              <button
                type="button"
                onClick={() => setAlertsCfg(saveKeywordAlertsConfig({ ...alertsCfg, sound: !alertsCfg.sound }))}
                className={`rounded-full border px-2.5 py-0.5 text-[10px] ${
                  alertsCfg.sound ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300' : 'border-white/10 text-neutral-400'
                }`}
              >
                {lang === 'en' ? 'Alert sound' : 'Som alerta'}
              </button>
            </div>

            {alertHits.length > 0 && (
              <div className="space-y-1.5 border-t border-white/10 pt-2">
                <div className="flex items-center justify-between text-[11px] text-neutral-400">
                  <span>{lang === 'en' ? 'Recent detections:' : 'Detecções recentes:'}</span>
                  <button
                    type="button"
                    onClick={() => {
                      clearKeywordAlertHits()
                      setAlertHits([])
                    }}
                    className="text-red-300 hover:underline"
                  >
                    {lang === 'en' ? 'Clear' : 'Limpar'}
                  </button>
                </div>
                <div className="max-h-28 overflow-y-auto space-y-1 text-[11px]">
                  {alertHits.slice(0, 8).map((h) => (
                    <div key={h.id} className="rounded-lg bg-black/50 px-2.5 py-1 text-neutral-300">
                      <span className="font-semibold text-amber-300">[{h.keyword}]</span>{' '}
                      <span className="text-white">{h.author}:</span> {h.text}
                    </div>
                  ))}
                </div>
              </div>
            )}
          </div>
        )}

        {/* Painel expansível: Preferências da Sala Única */}
        {showSettings && (
          <div className="rounded-xl border border-white/10 bg-black/55 p-4 space-y-4 animate-in fade-in-0 duration-150">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <label className="block space-y-1">
                <span className="text-[11px] font-medium text-neutral-400">
                  {t.chat.nicknameLabel}
                </span>
                <input
                  type="text"
                  value={nicknameDraft}
                  onChange={(e) => setNicknameDraft(e.target.value)}
                  placeholder={t.chat.nicknamePlaceholder}
                  data-help={t.help.chatNicknameInput}
                  className="w-full rounded-xl border border-white/10 bg-black/70 px-3 py-2 text-xs text-white placeholder-neutral-600 focus:border-emerald-400/50 focus:outline-none"
                />
              </label>

              <div className="space-y-1">
                <span className="text-[11px] font-medium text-neutral-400">
                  {t.chat.relayUrlLabel}
                </span>
                <div className="flex gap-2">
                  <input
                    type="text"
                    value={relayDraft}
                    onChange={(e) => setRelayDraft(e.target.value)}
                    data-help={t.help.chatRelayInput}
                    className="flex-1 rounded-xl border border-white/10 bg-black/70 px-3 py-2 font-mono-geist text-xs text-white focus:border-emerald-400/50 focus:outline-none"
                  />
                  <button
                    type="button"
                    onClick={() => setRelayDraft(DEFAULT_RELAY)}
                    className="rounded-xl border border-white/10 bg-white/5 px-3 py-2 text-[11px] text-neutral-300 hover:bg-white/10"
                  >
                    {t.chat.relayResetBtn}
                  </button>
                </div>
              </div>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-3">
              <button
                type="button"
                onClick={() => setShareTrackDraft((v) => !v)}
                data-help={t.help.chatShareTrackBtn}
                className={`flex items-center gap-2 rounded-xl border px-3 py-2 text-xs transition-all ${
                  shareTrackDraft
                    ? 'border-emerald-500/35 bg-emerald-500/12 text-emerald-300'
                    : 'border-white/10 bg-white/[0.03] text-neutral-400'
                }`}
              >
                <Music2 size={13} />
                <div className="text-left">
                  <div className="font-semibold">{t.chat.shareTrackLabel}</div>
                  <div className="text-[10px] text-neutral-500">{t.chat.shareTrackDesc}</div>
                </div>
              </button>

              <button
                type="button"
                disabled={savingConfig}
                onClick={() => void savePrefs()}
                data-help={t.help.chatSavePrefsBtn}
                className="flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/10 px-4 py-2 text-xs font-semibold text-white hover:bg-white/15 disabled:opacity-50"
              >
                <SlidersHorizontal size={12} />
                <span>{t.chat.savePrefsBtn}</span>
              </button>
            </div>
          </div>
        )}
      </section>

      {/* Radar da Comunidade (Quem está jogando, ouvindo música e @Discord) */}
      {showRadar && (
        <section className="echo-card shrink-0 rounded-2xl px-4 py-2.5">
          <div className="flex flex-wrap items-center justify-between gap-2 mb-2">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <Radio size={14} className="text-sky-300" />
              <span>{lang === 'en' ? 'Community Radar' : 'Radar da Comunidade'}</span>
              <span className="rounded-full border border-sky-500/30 bg-sky-500/10 px-2 py-0.5 font-mono-geist text-[10px] text-sky-300">
                {peers.filter((p) => p.isOnline).length} {lang === 'en' ? 'online' : 'online'}
              </span>
            </div>
            <span className="text-[10px] text-neutral-500">
              {lang === 'en'
                ? 'Live Discord handles, active games, and music tracks'
                : 'Users do Discord conectados, jogos abertos e músicas em tempo real'}
            </span>
          </div>

          {peers.filter((p) => p.isOnline).length === 0 ? (
            <div className="text-[11px] text-neutral-500 py-1">
              {lang === 'en' ? 'Waiting for connected peers...' : 'Aguardando membros online no radar...'}
            </div>
          ) : (
            <div className="flex gap-2 overflow-x-auto pb-1">
              {peers
                .filter((p) => p.isOnline)
                .map((peer) => {
                  const shown = peer.forcedNickname || peer.displayName
                  return (
                    <div
                      key={`radar-${peer.senderId}`}
                      className="flex shrink-0 items-center gap-2.5 rounded-xl border border-white/10 bg-black/55 px-3 py-1.5"
                    >
                      <UserAvatar
                        name={shown}
                        avatarUrl={peer.avatarUrl}
                        size="sm"
                        rounded="full"
                        onlineDot
                        dotActive
                        dotBorderClass="border-black"
                      />
                      <div className="min-w-0 space-y-0.5">
                        <div className="flex items-center gap-1">
                          <RoleBadge role={peer.role} />
                          <DevBadge isDev={peer.isDev} />
                          <span className="max-w-[120px] truncate text-xs font-semibold text-white">
                            {shown}
                          </span>
                          {peer.handle && (
                            <span className="streamer-sensitive font-mono-geist text-[10px] text-sky-300/80">
                              @{peer.handle}
                            </span>
                          )}
                        </div>
                        <div className="flex flex-wrap items-center gap-1.5 text-[10px]">
                          {peer.playingGame && (
                            <span className="inline-flex items-center gap-1 rounded border border-sky-500/30 bg-sky-500/10 px-1.5 py-0.2 text-sky-200">
                              <Gamepad2 size={10} />
                              <span className="max-w-[130px] truncate">{peer.playingGame}</span>
                            </span>
                          )}
                          {peer.playingTrack && (
                            <span className="inline-flex items-center gap-1 rounded border border-emerald-500/30 bg-emerald-500/10 px-1.5 py-0.2 text-emerald-200">
                              <Music2 size={10} />
                              <span className="max-w-[150px] truncate">{peer.playingTrack}</span>
                            </span>
                          )}
                          {!peer.playingGame && !peer.playingTrack && (
                            <span className="text-neutral-500">
                              {lang === 'en' ? 'In community chat' : 'No chat da comunidade'}
                            </span>
                          )}
                        </div>
                      </div>
                    </div>
                  )
                })}
            </div>
          )}
        </section>
      )}

      {/* Feed + Painel Membros/Moderação */}
      <div className="flex min-h-0 flex-1 gap-3">
        <section className="echo-card flex min-h-0 flex-1 flex-col rounded-2xl p-4">
          <div
            ref={feedRef}
            onScroll={onFeedScroll}
            className="flex-1 space-y-3 overflow-y-auto pr-1"
          >
            {messages.length === 0 ? (
              <div className="flex h-full flex-col items-center justify-center rounded-xl border border-dashed border-white/10 bg-black/40 p-8 text-center">
                <MessagesSquare size={28} className="mb-2 text-neutral-600" />
                <div className="text-sm font-medium text-neutral-300">{t.chat.emptyTitle}</div>
                <div className="mt-1 max-w-md text-xs text-neutral-500">{t.chat.emptyDesc}</div>
              </div>
            ) : (
              messages.map((msg) => {
                if (msg.msgKind === 'mod') {
                  return (
                    <div key={msg.id} className="flex justify-center py-0.5">
                      <span className="inline-flex items-center gap-1.5 rounded-full border border-amber-500/25 bg-amber-500/10 px-3 py-1 text-[11px] text-amber-200">
                        <Shield size={11} className="text-amber-400" />
                        <span>{msg.text}</span>
                        <span className="font-mono-geist text-[9px] text-amber-400/70">
                          {fmtTime(msg.sentAtMs)}
                        </span>
                      </span>
                    </div>
                  )
                }

                const isSelf = msg.isSelf
                const authorRank = roleRank(msg.senderRole)
                const msgPeer = peers.find((p) => p.senderId === msg.senderId)
                const canDeleteMsg = myRank >= 1 && (myRank >= 3 || myRank > authorRank)
                return (
                  <div
                    key={msg.id}
                    className={`group flex items-start gap-3 ${isSelf ? 'flex-row-reverse text-right' : ''}`}
                  >
                    <UserAvatar
                      name={msg.displayName || 'EU'}
                      avatarUrl={msg.avatarUrl}
                      size="sm"
                      rounded="full"
                    />

                    <div
                      className={`max-w-[78%] space-y-1 ${isSelf ? 'items-end flex flex-col' : ''}`}
                    >
                      <div
                        className={`flex flex-wrap items-center gap-1.5 text-[11px] ${
                          isSelf ? 'flex-row-reverse' : ''
                        }`}
                      >
                        <span className="inline-flex items-center gap-1.5">
                          <RoleBadge role={msg.senderRole} />
                          <DevBadge isDev={msgPeer?.isDev} />
                          <span className="font-semibold text-white">
                            {msg.displayName}
                            {isSelf ? ` (${t.chat.youTag})` : ''}
                          </span>
                        </span>
                        {msg.handle && (
                          <span className="streamer-sensitive text-neutral-500">@{msg.handle}</span>
                        )}
                        <span className="font-mono-geist text-[10px] text-neutral-600">
                          {fmtTime(msg.sentAtMs)}
                        </span>
                        {msg.playingTrack && (
                          <span className="inline-flex items-center gap-1 rounded-md border border-emerald-500/30 bg-emerald-500/10 px-1.5 py-0.5 text-[10px] text-emerald-300">
                            <Music2 size={9} />
                            <span className="max-w-[180px] truncate">{msg.playingTrack}</span>
                          </span>
                        )}
                        {canDeleteMsg && (
                          <button
                            type="button"
                            onClick={() => void runModAction('delete', msg.senderId, msg.id)}
                            data-help={t.help.chatDeleteMsg}
                            className="opacity-0 group-hover:opacity-100 rounded p-0.5 text-neutral-500 hover:bg-red-500/15 hover:text-red-300 transition-opacity"
                          >
                            <Trash2 size={11} />
                          </button>
                        )}
                      </div>

                      <div
                        className={`inline-block rounded-2xl border px-3.5 py-2 text-left text-xs leading-relaxed text-neutral-100 whitespace-pre-wrap break-words ${
                          isSelf
                            ? 'rounded-tr-sm border-emerald-500/35 bg-emerald-500/12'
                            : 'rounded-tl-sm border-white/10 bg-black/60'
                        }`}
                      >
                        {msg.msgKind === 'voice' ? (
                          <div className="space-y-1.5 min-w-[220px]">
                            <div className="flex items-center gap-1.5 text-[10px] font-semibold text-emerald-300">
                              <Mic size={11} />
                              <span>{msg.mediaLabel || 'Áudio de Voz'}</span>
                            </div>
                            {msg.mediaData ? (
                              <audio
                                controls
                                preload="metadata"
                                src={msg.mediaData}
                                className="h-8 w-56 max-w-full"
                              />
                            ) : (
                              <span className="text-[10px] text-neutral-500">
                                Áudio expirado da memória local.
                              </span>
                            )}
                          </div>
                        ) : msg.msgKind === 'sfx' ? (
                          <span className="text-neutral-400">[Som] {msg.text}</span>
                        ) : autoTranslateChat && msg.translatedText ? (
                          <div className="space-y-1">
                            <div>{msg.translatedText}</div>
                            <div className="flex items-center gap-1 border-t border-white/10 pt-1 text-[10px] text-neutral-400">
                              <Languages size={10} className="shrink-0 texto-neon" />
                              <span>
                                {t.chat.translatedOriginalTag(
                                  (msg.sourceLang || 'auto').toUpperCase(),
                                )}{' '}
                                {msg.text}
                              </span>
                            </div>
                          </div>
                        ) : (
                          msg.text
                        )}
                      </div>
                    </div>
                  </div>
                )
              })
            )}
          </div>

          {/* Avisos de Lock / Mute / Ban */}
          {(myBanned || isMutedNow || (roomLocked && myRank === 0) || slowModeSec > 0) && (
            <div className="mt-2 rounded-xl border border-amber-500/30 bg-amber-500/10 px-3 py-1.5 text-[11px] text-amber-200">
              {myBanned
                ? t.chatMod.bannedBanner
                : isMutedNow
                  ? t.chatMod.mutedBanner
                  : roomLocked && myRank === 0
                    ? t.chatMod.roomLockedBanner
                    : t.chatMod.slowModeBanner(slowModeSec)}
            </div>
          )}

          {/* Barra de Envio + Sugestões de Comandos Slash */}
          <div className="relative mt-3 border-t border-white/10 pt-3 space-y-2">
            {messageText.trimStart().startsWith('/') && (
              (() => {
                const token = messageText.trimStart().split(/\s+/)[0].toLowerCase()
                const matching = SLASH_COMMANDS.filter((c) => {
                  if (c.rootOnly && !myIsRootOwner) return false
                  if (myRank < c.minRank) return false
                  return c.cmd.startsWith(token) || token === '/'
                })
                if (matching.length === 0) return null
                return (
                  <div className="rounded-xl border border-white/15 bg-neutral-950/95 p-1.5 shadow-2xl space-y-0.5 max-h-48 overflow-y-auto">
                    <div className="flex items-center justify-between px-2 py-1 text-[10px] font-semibold uppercase tracking-wider text-neutral-500">
                      <span className="flex items-center gap-1">
                        <Terminal size={11} className="texto-neon" />
                        {lang === 'en' ? 'Slash Commands' : 'Comandos Disponíveis'}
                      </span>
                      <span>Tab / Clique para preencher</span>
                    </div>
                    {matching.map((spec) => (
                      <button
                        key={spec.cmd}
                        type="button"
                        onClick={() => {
                          setMessageText(spec.usage.includes('<') || spec.usage.includes('[') ? `${spec.cmd} ` : spec.cmd)
                          inputRef.current?.focus()
                        }}
                        className="flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-left text-xs hover:bg-white/10"
                      >
                        <div className="flex items-center gap-2 min-w-0">
                          {spec.cmd === '/anuncio' ? (
                            <Megaphone size={12} className="shrink-0 text-amber-300" />
                          ) : (
                            <Terminal size={12} className="shrink-0 text-emerald-300" />
                          )}
                          <span className="font-mono-geist font-bold text-white">{spec.usage}</span>
                        </div>
                        <span className="truncate text-[11px] text-neutral-400">
                          {lang === 'en' ? spec.descEn : spec.descPt}
                        </span>
                      </button>
                    ))}
                  </div>
                )
              })()
            )}
            <div className="flex items-center justify-between text-[11px] text-neutral-500">
              <span className="truncate">
                {t.chat.sendingAs(effectiveSenderName, activeTrackLabel)}
              </span>
              <span className="hidden sm:inline font-mono-geist text-[10px] text-neutral-600">
                /clear · /anuncio · /ajuda
              </span>
            </div>
            <div className="flex items-center gap-2">
              {isRecVoiceMsg ? (
                <div className="flex flex-1 items-center justify-between gap-2 rounded-xl border border-red-500/45 bg-red-500/15 px-3 py-2 text-xs">
                  <div className="flex items-center gap-2 text-red-200 font-semibold">
                    <Circle size={10} fill="currentColor" className="animate-pulse text-red-400" />
                    <span>
                      {lang === 'en' ? 'Recording voice' : 'Gravando microfone'}: {fmtDuration(voiceRecSec)}
                    </span>
                  </div>
                  <div className="flex items-center gap-1.5">
                    <button
                      type="button"
                      onClick={() => void finishVoiceRecording(true)}
                      className="rounded-lg border border-white/15 bg-black/50 px-2.5 py-1 text-[11px] text-neutral-300 hover:text-white"
                    >
                      Cancelar
                    </button>
                    <button
                      type="button"
                      onClick={() => void finishVoiceRecording(false)}
                      className="flex items-center gap-1 rounded-lg border border-emerald-500/50 bg-emerald-500/25 px-3 py-1 text-[11px] font-semibold text-white hover:bg-emerald-500/35"
                    >
                      <Send size={11} />
                      <span>Enviar Áudio</span>
                    </button>
                  </div>
                </div>
              ) : (
                <>
                  <button
                    type="button"
                    disabled={sendingVoice || myBanned || isMutedNow || (roomLocked && myRank === 0)}
                    onClick={() => void startVoiceRecording()}
                    data-help={
                      lang === 'en'
                        ? 'Record and send a voice message with your microphone'
                        : 'Grava e envia uma mensagem de áudio usando seu microfone'
                    }
                    className="flex shrink-0 items-center justify-center rounded-xl border border-white/10 bg-white/5 p-2.5 text-neutral-300 hover:border-emerald-500/45 hover:bg-emerald-500/15 hover:text-emerald-200 disabled:opacity-40"
                  >
                    <Mic size={14} />
                  </button>

                  <input
                    ref={inputRef}
                    type="text"
                    value={messageText}
                    disabled={myBanned || isMutedNow || (roomLocked && myRank === 0)}
                    onChange={(e) => setMessageText(e.target.value)}
                    onKeyDown={(e) => {
                      if (e.key === 'Tab' && messageText.trimStart().startsWith('/')) {
                        const token = messageText.trimStart().split(/\s+/)[0].toLowerCase()
                        const match = SLASH_COMMANDS.find((c) => {
                          if (c.rootOnly && !myIsRootOwner) return false
                          if (myRank < c.minRank) return false
                          return c.cmd.startsWith(token)
                        })
                        if (match) {
                          e.preventDefault()
                          setMessageText(
                            match.usage.includes('<') || match.usage.includes('[')
                              ? `${match.cmd} `
                              : match.cmd,
                          )
                        }
                        return
                      }
                      if (e.key === 'Enter' && !e.shiftKey) {
                        e.preventDefault()
                        void sendMessage()
                      }
                    }}
                    placeholder={
                      lang === 'en'
                        ? `${t.chat.messagePlaceholder} (or type / for commands)`
                        : `${t.chat.messagePlaceholder} (ou digite / para comandos)`
                    }
                    data-help={t.help.chatMessageInput}
                    className="flex-1 rounded-xl border border-white/10 bg-black/70 px-3.5 py-2.5 text-xs text-white placeholder-neutral-600 focus:border-emerald-400/50 focus:outline-none disabled:opacity-50"
                  />
                  <button
                    type="button"
                    disabled={sending || myBanned || isMutedNow || (roomLocked && myRank === 0)}
                    onClick={() => void sendMessage()}
                    data-help={t.help.chatSendBtn}
                    className="flex shrink-0 items-center gap-1.5 rounded-xl border border-emerald-500/45 bg-emerald-500/20 px-4 py-2.5 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/30 disabled:opacity-50"
                  >
                    <Send size={13} />
                    <span>{t.chat.sendBtn}</span>
                  </button>
                </>
              )}
            </div>
          </div>
        </section>

        {/* Painel Lateral: Membros, Auditoria (Auto-Limpeza 30d), Telas e Moderação */}
        {showMembers && (
          <aside className="echo-card flex w-80 shrink-0 flex-col rounded-2xl p-3.5 space-y-3 overflow-hidden">
            <div className="flex items-center justify-between">
              <div className="inline-flex rounded-lg border border-white/10 bg-black/55 p-0.5 text-[10px]">
                <button
                  type="button"
                  onClick={() => setDrawerTab('members')}
                  className={`flex items-center gap-1 rounded-md px-2 py-1 font-semibold ${
                    drawerTab === 'members'
                      ? 'bg-emerald-500/20 text-emerald-300'
                      : 'text-neutral-400 hover:text-white'
                  }`}
                >
                  <Users size={11} />
                  <span>Membros ({peers.length})</span>
                </button>
                <button
                  type="button"
                  onClick={() => setDrawerTab('audit')}
                  className={`flex items-center gap-1 rounded-md px-2 py-1 font-semibold ${
                    drawerTab === 'audit'
                      ? 'bg-amber-500/20 text-amber-200'
                      : 'text-neutral-400 hover:text-white'
                  }`}
                >
                  <History size={11} />
                  <span>Auditoria ({auditEntries.length})</span>
                </button>
              </div>
              <span className="text-[10px] text-neutral-500">
                <strong className="text-white">
                  {myRole ? myRole.toUpperCase() : t.chatMod.roleMember}
                </strong>
              </span>
            </div>

            {drawerTab === 'audit' ? (
              <div className="flex flex-1 flex-col min-h-0 space-y-2">
                <div className="flex items-center justify-between gap-2 rounded-lg border border-amber-500/25 bg-amber-500/10 px-2.5 py-1.5 text-[10px] text-amber-200">
                  <span>Auto-apagada a cada {auditDays} dias (1 mês)</span>
                  {myRank === 3 && auditEntries.length > 0 && (
                    <button
                      type="button"
                      disabled={modBusy}
                      onClick={() => void runModAction('auditclear')}
                      className="rounded border border-red-500/40 bg-red-500/20 px-1.5 py-0.5 text-[9px] font-bold text-red-200 hover:bg-red-500/35"
                    >
                      Limpar
                    </button>
                  )}
                </div>

                <div className="flex-1 space-y-1.5 overflow-y-auto pr-1 text-[10px]">
                  {auditEntries.length === 0 ? (
                    <div className="rounded-xl border border-dashed border-white/10 p-4 text-center text-neutral-500">
                      Nenhuma ação registrada nos últimos {auditDays} dias.
                    </div>
                  ) : (
                    auditEntries.map((e) => (
                      <div
                        key={e.id + e.timestampMs}
                        className="rounded-lg border border-white/10 bg-black/55 px-2.5 py-1.5 space-y-0.5"
                      >
                        <div className="flex items-center justify-between text-neutral-400">
                          <span className="font-semibold text-white">
                            {e.actorName}{' '}
                            {e.actorRole ? `(${e.actorRole.toUpperCase()})` : ''}
                          </span>
                          <span className="font-mono-geist text-[9px] text-neutral-500">
                            {new Date(e.timestampMs).toLocaleDateString()}{' '}
                            {fmtTime(e.timestampMs)}
                          </span>
                        </div>
                        <div className="text-neutral-300">
                          <span className="font-bold text-amber-300">{e.action.toUpperCase()}</span>
                          {e.targetName ? ` → ${e.targetName}` : ''}
                          {e.value ? ` [${e.value}]` : ''}
                          {e.reason ? ` (${e.reason})` : ''}
                        </div>
                      </div>
                    ))
                  )}
                </div>
              </div>
            ) : (
              <>

            {/* Controles da Sala (ADM + Dono apenas) */}
            {myRank >= 2 && (
              <div className="rounded-xl border border-white/10 bg-black/55 p-2.5 space-y-2">
                <div className="flex flex-wrap gap-1.5">
                  <button
                    type="button"
                    disabled={modBusy}
                    onClick={() => void runModAction(roomLocked ? 'unlock' : 'lock', '', roomLocked ? 'false' : 'true')}
                    data-help={t.help.chatLockBtn}
                    className={`flex flex-1 items-center justify-center gap-1 rounded-lg border px-2 py-1.5 text-[10px] font-semibold ${
                      roomLocked
                        ? 'border-amber-500/45 bg-amber-500/20 text-amber-200'
                        : 'border-white/10 bg-white/5 text-neutral-200 hover:bg-white/10'
                    }`}
                  >
                    {roomLocked ? <Unlock size={11} /> : <Lock size={11} />}
                    <span>{roomLocked ? t.chatMod.unlockRoom : t.chatMod.lockRoom}</span>
                  </button>

                  <button
                    type="button"
                    disabled={modBusy}
                    onClick={() => {
                      if (!confirmClearStep) {
                        setConfirmClearStep(true)
                        window.setTimeout(() => setConfirmClearStep(false), 3000)
                        return
                      }
                      setConfirmClearStep(false)
                      void runModAction('clear')
                    }}
                    data-help={t.help.chatClearBtn}
                    className={`flex items-center gap-1 rounded-lg border px-2.5 py-1.5 text-[10px] font-semibold ${
                      confirmClearStep
                        ? 'border-red-500/60 bg-red-500/25 text-red-200'
                        : 'border-white/10 bg-white/5 text-neutral-300 hover:bg-white/10'
                    }`}
                  >
                    <Eraser size={11} />
                    <span>{confirmClearStep ? t.chatMod.confirmClear : t.chatMod.clearChat}</span>
                  </button>
                </div>

                <div className="flex items-center justify-between gap-1 text-[10px]">
                  <span className="text-neutral-400">{t.chatMod.slowModeLabel}</span>
                  <div className="flex gap-1" data-help={t.help.chatSlowMode}>
                    {[0, 5, 15, 30].map((sec) => (
                      <button
                        key={sec}
                        type="button"
                        disabled={modBusy}
                        onClick={() => void runModAction('slowmode', '', String(sec))}
                        className={`rounded px-1.5 py-0.5 font-mono-geist text-[10px] border ${
                          slowModeSec === sec
                            ? 'border-emerald-500/45 bg-emerald-500/20 text-emerald-300'
                            : 'border-white/10 bg-black/50 text-neutral-400 hover:text-white'
                        }`}
                      >
                        {sec === 0 ? t.chatMod.slowOff : `${sec}s`}
                      </button>
                    ))}
                  </div>
                </div>
              </div>
            )}

            {/* Lista de Membros */}
            <div className="flex-1 space-y-2 overflow-y-auto pr-1">
              {peers.map((peer) => {
                const peerRank = roleRank(peer.role)
                const shownName = peer.forcedNickname || peer.displayName
                const canModerate = !peer.isSelf && (myIsRootOwner || (myRank >= 1 && (myRank >= 3 || myRank > peerRank)))
                const isExpanded = selectedPeerModId === peer.senderId
                return (
                  <div
                    key={peer.senderId}
                    className="rounded-xl border border-white/10 bg-black/50 p-2.5 space-y-2"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex items-center gap-2 min-w-0">
                        <UserAvatar
                          name={shownName}
                          avatarUrl={peer.avatarUrl}
                          size="sm"
                          rounded="full"
                        />
                        <div className="min-w-0">
                          <div className="flex flex-wrap items-center gap-1">
                            <RoleBadge role={peer.role} />
                            <DevBadge isDev={peer.isDev} />
                            <span className="truncate text-xs font-semibold text-white">
                              {shownName}
                            </span>
                            {peer.handle && (
                              <span className="streamer-sensitive font-mono-geist text-[10px] text-sky-300/80">
                                @{peer.handle}
                              </span>
                            )}
                          </div>
                          <div className="flex flex-wrap items-center gap-1 text-[10px] text-neutral-500">
                            {peer.isMuted && <span className="text-amber-400">Mutado</span>}
                            {peer.isBanned && <span className="text-red-400">Banido</span>}
                            {peer.playingGame && (
                              <span className="inline-flex items-center gap-0.5 truncate max-w-[140px] text-sky-300">
                                <Gamepad2 size={9} />
                                <span className="truncate">{peer.playingGame}</span>
                              </span>
                            )}
                            {peer.playingTrack && (
                              <span className="truncate max-w-[140px] text-emerald-400/90">
                                ♪ {peer.playingTrack}
                              </span>
                            )}
                          </div>
                        </div>
                      </div>

                      {canModerate && (
                        <button
                          type="button"
                          onClick={() => {
                            setSelectedPeerModId(isExpanded ? null : peer.senderId)
                            setNickInput(peer.forcedNickname || '')
                            setWarnInput('')
                          }}
                          data-help={t.help.chatModAction}
                          className={`rounded-lg border px-2 py-1 text-[10px] font-semibold ${
                            isExpanded
                              ? 'border-emerald-500/45 bg-emerald-500/20 text-emerald-200'
                              : 'border-white/10 bg-white/5 text-neutral-300 hover:bg-white/10'
                          }`}
                        >
                          {t.chatMod.manageBtn}
                        </button>
                      )}
                    </div>

                    {/* Painel Expandido de Moderação do Usuário */}
                    {isExpanded && canModerate && (
                      <div className="border-t border-white/10 pt-2 space-y-2 text-[10px]">
                        {/* Somente Criador Original (Root Owner) define cargo DEV — nem Dono nem ADM consegue */}
                        {myIsRootOwner && (
                          <div className="space-y-1 rounded-lg border border-violet-500/35 bg-violet-500/10 p-2">
                            <div className="flex items-center justify-between text-[10px] font-semibold text-violet-200">
                              <span>Cargo DEV (Exclusivo Você)</span>
                              <span className="text-[9px] text-violet-300/80">
                                {peer.isDev ? 'ATIVO' : 'DESLIGADO'}
                              </span>
                            </div>
                            <button
                              type="button"
                              disabled={modBusy}
                              onClick={() =>
                                void runModAction('set-dev', peer.senderId, peer.isDev ? '0' : '1')
                              }
                              className={`w-full rounded border py-1 text-[10px] font-bold transition-colors ${
                                peer.isDev
                                  ? 'border-red-500/45 bg-red-500/20 text-red-200 hover:bg-red-500/30'
                                  : 'border-violet-400/60 bg-violet-500/25 text-white hover:bg-violet-500/35'
                              }`}
                            >
                              {peer.isDev ? 'Remover Cargo DEV' : 'Dar Cargo DEV (Libera Dev .exe)'}
                            </button>
                          </div>
                        )}

                        {/* Somente Dono (myRank === 3) define os 3 cargos: Dono, ADM, Staff */}
                        {myRank === 3 && (
                          <div className="space-y-1">
                            <div className="text-neutral-400 font-medium">{t.chatMod.roleLabel}</div>
                            <div className="grid grid-cols-4 gap-1" data-help={t.help.chatRoleSelect}>
                              {(
                                [
                                  ['', 'Membro'],
                                  ['staff', 'STAFF'],
                                  ['adm', 'ADM'],
                                  ['dono', 'DONO'],
                                ] as const
                              ).map(([rCode, rLabel]) => (
                                <button
                                  key={rLabel}
                                  type="button"
                                  disabled={modBusy}
                                  onClick={() => void runModAction('role', peer.senderId, rCode)}
                                  className={`rounded border py-1 font-bold ${
                                    (peer.role || '') === rCode
                                      ? 'border-amber-400/60 bg-amber-500/25 text-amber-200'
                                      : 'border-white/10 bg-black/60 text-neutral-400 hover:text-white'
                                  }`}
                                >
                                  {rLabel}
                                </button>
                              ))}
                            </div>
                          </div>
                        )}

                        {/* Staff+: Mute / Unmute */}
                        <div className="flex flex-wrap gap-1">
                          {peer.isMuted ? (
                            <button
                              type="button"
                              disabled={modBusy}
                              onClick={() => void runModAction('unmute', peer.senderId)}
                              className="flex items-center gap-1 rounded border border-emerald-500/35 bg-emerald-500/15 px-2 py-1 text-emerald-300"
                            >
                              <VolumeX size={10} />
                              <span>{t.chatMod.unmute}</span>
                            </button>
                          ) : (
                            <>
                              <button
                                type="button"
                                disabled={modBusy}
                                onClick={() => void runModAction('mute', peer.senderId, '5')}
                                className="rounded border border-amber-500/35 bg-amber-500/15 px-2 py-1 text-amber-200"
                              >
                                {t.chatMod.mute5m}
                              </button>
                              <button
                                type="button"
                                disabled={modBusy}
                                onClick={() => void runModAction('mute', peer.senderId, '60')}
                                className="rounded border border-amber-500/35 bg-amber-500/15 px-2 py-1 text-amber-200"
                              >
                                {t.chatMod.mute60m}
                              </button>
                              <button
                                type="button"
                                disabled={modBusy}
                                onClick={() => void runModAction('mute', peer.senderId, 'perm')}
                                className="rounded border border-red-500/35 bg-red-500/15 px-2 py-1 text-red-200"
                              >
                                {t.chatMod.mutePerm}
                              </button>
                            </>
                          )}
                        </div>

                        {/* Staff+: Trocar Apelido */}
                        <div className="flex gap-1">
                          <input
                            type="text"
                            value={nickInput}
                            onChange={(e) => setNickInput(e.target.value)}
                            placeholder={t.chatMod.nickPlaceholder}
                            className="min-w-0 flex-1 rounded border border-white/10 bg-black/70 px-2 py-1 text-[10px] text-white outline-none focus:border-emerald-400/50"
                          />
                          <button
                            type="button"
                            disabled={modBusy}
                            onClick={() => void runModAction('nick', peer.senderId, nickInput)}
                            className="rounded border border-white/15 bg-white/10 px-2 py-1 font-semibold text-white hover:bg-white/20"
                          >
                            {t.chatMod.changeNick}
                          </button>
                        </div>

                        {/* Staff+: Advertir */}
                        <div className="flex gap-1">
                          <input
                            type="text"
                            value={warnInput}
                            onChange={(e) => setWarnInput(e.target.value)}
                            placeholder={t.chatMod.warnPlaceholder}
                            className="min-w-0 flex-1 rounded border border-white/10 bg-black/70 px-2 py-1 text-[10px] text-white outline-none focus:border-amber-400/50"
                          />
                          <button
                            type="button"
                            disabled={modBusy}
                            onClick={() => void runModAction('warn', peer.senderId, '', warnInput)}
                            className="flex items-center gap-1 rounded border border-amber-500/35 bg-amber-500/15 px-2 py-1 font-semibold text-amber-200"
                          >
                            <AlertTriangle size={10} />
                            <span>{t.chatMod.warn}</span>
                          </button>
                        </div>

                        {/* ADM+ Kick & Dono Ban */}
                        <div className="flex flex-wrap gap-1 pt-0.5">
                          {myRank >= 2 && (
                            <button
                              type="button"
                              disabled={modBusy}
                              onClick={() => void runModAction('kick', peer.senderId)}
                              className="flex flex-1 items-center justify-center gap-1 rounded border border-orange-500/40 bg-orange-500/15 px-2 py-1 font-semibold text-orange-200 hover:bg-orange-500/25"
                            >
                              <UserMinus size={10} />
                              <span>{t.chatMod.kick}</span>
                            </button>
                          )}

                          {myRank === 3 && (
                            <button
                              type="button"
                              disabled={modBusy}
                              onClick={() =>
                                void runModAction(peer.isBanned ? 'unban' : 'ban', peer.senderId)
                              }
                              className="flex flex-1 items-center justify-center gap-1 rounded border border-red-500/50 bg-red-500/20 px-2 py-1 font-semibold text-red-200 hover:bg-red-500/30"
                            >
                              <Ban size={10} />
                              <span>{peer.isBanned ? t.chatMod.unban : t.chatMod.ban}</span>
                            </button>
                          )}
                        </div>
                      </div>
                    )}
                  </div>
                )
              })}
            </div>
              </>
            )}
          </aside>
        )}
      </div>
    </div>
  )
}
