import { useEffect, useState } from 'react'
import {
  Check,
  Copy,
  Headphones,
  KeyRound,
  Lock,
  Plus,
  Users,
  X,
} from 'lucide-react'
import { useEcho } from '@/context/EchoContext'
import { useScreen } from '@/context/ScreenContext'
import { formatRoomDisplayCode } from '@/lib/performance'

export function CallRoomModal() {
  const { state, lang, notify } = useEcho()
  const {
    callRoomModalOpen,
    callRoomModalReason,
    closeCallRoomModal,
    createCallRoom,
    joinCallRoomByCode,
    joinVoiceCall,
    inVoiceCall,
  } = useScreen()

  const [joinCode, setJoinCode] = useState('')
  const [joinPass, setJoinPass] = useState('')
  const [createPass, setCreatePass] = useState('')
  const [autoVoice, setAutoVoice] = useState(true)
  const [busy, setBusy] = useState(false)
  const [copiedCode, setCopiedCode] = useState(false)

  useEffect(() => {
    if (!callRoomModalOpen) return
    setAutoVoice(callRoomModalReason === 'call')
    setCopiedCode(false)
  }, [callRoomModalOpen, callRoomModalReason])

  if (!callRoomModalOpen) return null

  const currentRoom = state?.chat?.roomCode || 'geral'
  const displayCode = formatRoomDisplayCode(currentRoom)
  const peers = state?.chat?.peers || []
  const otherOnlinePeers = peers.filter((p) => !p.isSelf && p.isOnline)
  const hasFriend = otherOnlinePeers.length > 0
  const isCustomRoom = currentRoom !== 'geral'
  const isEn = lang === 'en'

  const copyCodeNow = async () => {
    try {
      if (window.electronAPI?.clipboard?.writeText) {
        await window.electronAPI.clipboard.writeText(displayCode)
      } else {
        await navigator.clipboard.writeText(displayCode)
      }
      setCopiedCode(true)
      notify(
        isEn ? `Room code ${displayCode} copied!` : `Código ${displayCode} copiado! Envie ao seu amigo.`,
        'ok',
      )
      setTimeout(() => setCopiedCode(false), 1800)
    } catch {
      notify(displayCode, 'info')
    }
  }

  const handleCreate = async () => {
    setBusy(true)
    try {
      const created = await createCallRoom({
        password: createPass,
        joinVoiceAfter: autoVoice,
      })
      if (created) {
        setCopiedCode(true)
        setTimeout(() => setCopiedCode(false), 2200)
      }
    } finally {
      setBusy(false)
    }
  }

  const handleJoin = async () => {
    if (!joinCode.trim()) {
      notify(isEn ? 'Paste your friend room code first.' : 'Cole o código da sala do seu amigo.', 'error')
      return
    }
    setBusy(true)
    try {
      const joined = await joinCallRoomByCode(joinCode, {
        password: joinPass,
        joinVoiceAfter: autoVoice,
      })
      if (joined) {
        setJoinCode('')
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="fixed inset-0 z-[9970] flex items-center justify-center p-4">
      <div
        className="absolute inset-0 bg-black/80"
        onClick={closeCallRoomModal}
      />
      <div className="relative z-10 w-full max-w-xl rounded-2xl border border-white/15 bg-neutral-950 p-5 shadow-2xl shadow-black/95 space-y-4">
        <div className="flex items-start justify-between gap-3">
          <div>
            <div className="flex items-center gap-2">
              <Headphones size={18} className="texto-neon" />
              <h2 className="text-base font-bold text-white">
                {isEn ? 'Voice Call Room' : 'Sala da Chamada de Voz'}
              </h2>
            </div>
            <p className="mt-1 text-xs text-neutral-400">
              {isEn
                ? 'Create a room code to send to your friend, or paste their room code to join together.'
                : 'Crie uma sala para pegar o código e enviar ao seu amigo, ou cole o código dele para entrar.'}
            </p>
          </div>
          <button
            type="button"
            onClick={closeCallRoomModal}
            className="rounded-lg p-1.5 text-neutral-400 hover:bg-white/10 hover:text-white"
          >
            <X size={16} />
          </button>
        </div>

        {/* Estado atual da Sala */}
        <div
          className={`rounded-xl border p-3.5 ${
            hasFriend
              ? 'border-emerald-500/45 bg-emerald-500/10'
              : 'border-white/10 bg-black/70'
          }`}
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="space-y-0.5">
              <div className="text-[10px] uppercase tracking-wider text-neutral-400">
                {isCustomRoom
                  ? isEn
                    ? 'Active Room Code'
                    : 'Código da Sala Atual'
                  : isEn
                    ? 'Current Room (Public)'
                    : 'Sala Atual (Pública)'}
              </div>
              <div className="flex items-center gap-2">
                <span className="font-mono-geist text-lg font-bold tracking-wider text-white">
                  {displayCode}
                </span>
                {isCustomRoom && (
                  <button
                    type="button"
                    onClick={() => void copyCodeNow()}
                    className="inline-flex items-center gap-1 rounded-lg border border-emerald-500/40 bg-emerald-500/15 px-2.5 py-1 text-[11px] font-semibold text-emerald-300 hover:bg-emerald-500/25"
                  >
                    {copiedCode ? <Check size={12} /> : <Copy size={12} />}
                    <span>
                      {copiedCode
                        ? isEn
                          ? 'Copied!'
                          : 'Copiado!'
                        : isEn
                          ? 'Copy Code'
                          : 'Copiar Código'}
                    </span>
                  </button>
                )}
              </div>
            </div>

            <div className="flex items-center gap-1.5 rounded-full border border-white/10 bg-black/60 px-3 py-1 text-xs">
              <Users size={13} className={hasFriend ? 'text-emerald-400' : 'text-amber-300'} />
              <span className={hasFriend ? 'font-semibold text-emerald-300' : 'text-amber-200'}>
                {hasFriend
                  ? isEn
                    ? `${otherOnlinePeers.length} friend(s) in room`
                    : `${otherOnlinePeers.length} amigo(s) na sala`
                  : isEn
                    ? 'Waiting for friend...'
                    : 'Aguardando amigo entrar...'}
              </span>
            </div>
          </div>

          {hasFriend && !inVoiceCall && (
            <div className="mt-3 flex flex-wrap items-center gap-2 border-t border-white/10 pt-2.5">
              <button
                type="button"
                onClick={() => void joinVoiceCall(true)}
                className="flex items-center gap-1.5 rounded-xl border border-emerald-500/45 bg-emerald-500/20 px-3 py-1.5 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/30"
              >
                <Headphones size={13} />
                <span>{isEn ? 'Join Voice Call' : 'Entrar na Call de Voz'}</span>
              </button>
            </div>
          )}
        </div>

        {/* Criar Sala ou Entrar com Código */}
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div className="rounded-xl border border-white/10 bg-black/60 p-3.5 space-y-2.5">
            <div className="flex items-center gap-2 text-xs font-bold text-white">
              <Plus size={14} className="texto-neon" />
              <span>{isEn ? 'Create New Room' : 'Criar Sala'}</span>
            </div>
            <p className="text-[11px] leading-relaxed text-neutral-400">
              {isEn
                ? 'Generates a unique room code and copies it so you can send it to your friend.'
                : 'Gera um código exclusivo e copia na hora para você mandar para seu amigo.'}
            </p>
            <input
              type="password"
              value={createPass}
              onChange={(e) => setCreatePass(e.target.value)}
              placeholder={isEn ? 'Optional password' : 'Senha opcional (privada)'}
              className="w-full rounded-lg border border-white/10 bg-black/80 px-2.5 py-1.5 text-xs text-white placeholder-neutral-600 focus:border-emerald-400/50 focus:outline-none"
            />
            <button
              type="button"
              disabled={busy}
              onClick={() => void handleCreate()}
              className="flex w-full items-center justify-center gap-1.5 rounded-xl border border-emerald-500/45 bg-emerald-500/20 px-3 py-2 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/30 disabled:opacity-50"
            >
              <Plus size={13} />
              <span>{isEn ? 'Create & Copy Code' : 'Criar Sala & Copiar Código'}</span>
            </button>
          </div>

          <div className="rounded-xl border border-white/10 bg-black/60 p-3.5 space-y-2.5">
            <div className="flex items-center gap-2 text-xs font-bold text-white">
              <KeyRound size={14} className="text-sky-400" />
              <span>{isEn ? 'Join with Friend Code' : 'Entrar com Código'}</span>
            </div>
            <input
              type="text"
              value={joinCode}
              onChange={(e) => setJoinCode(e.target.value.toUpperCase())}
              onKeyDown={(e) => {
                if (e.key === 'Enter') void handleJoin()
              }}
              placeholder={isEn ? 'Code (e.g. ECHO-7K4M)' : 'Código (ex: ECHO-7K4M)'}
              className="w-full rounded-lg border border-white/10 bg-black/80 px-2.5 py-1.5 font-mono-geist text-xs uppercase text-white placeholder-neutral-600 focus:border-sky-400/50 focus:outline-none"
            />
            <input
              type="password"
              value={joinPass}
              onChange={(e) => setJoinPass(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') void handleJoin()
              }}
              placeholder={isEn ? 'Password (if room has one)' : 'Senha (se a sala tiver)'}
              className="w-full rounded-lg border border-white/10 bg-black/80 px-2.5 py-1.5 text-xs text-white placeholder-neutral-600 focus:border-sky-400/50 focus:outline-none"
            />
            <button
              type="button"
              disabled={busy}
              onClick={() => void handleJoin()}
              className="flex w-full items-center justify-center gap-1.5 rounded-xl border border-sky-500/45 bg-sky-500/20 px-3 py-2 text-xs font-semibold text-sky-200 hover:bg-sky-500/30 disabled:opacity-50"
            >
              <Lock size={13} />
              <span>{isEn ? 'Join Room' : 'Entrar na Sala'}</span>
            </button>
          </div>
        </div>

        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-white/10 pt-3 text-[11px] text-neutral-400">
          <label className="inline-flex cursor-pointer items-center gap-2 select-none">
            <input
              type="checkbox"
              checked={autoVoice}
              onChange={(e) => setAutoVoice(e.target.checked)}
              className="h-3.5 w-3.5 accent-emerald-500"
            />
            <span>
              {isEn
                ? 'Connect microphone automatically when creating/joining'
                : 'Entrar na Call de Voz automaticamente ao criar/entrar'}
            </span>
          </label>

          {callRoomModalReason === 'call' && !inVoiceCall && (
            <button
              type="button"
              onClick={() => {
                closeCallRoomModal()
                void joinVoiceCall(true)
              }}
              className="text-neutral-300 underline-offset-2 hover:text-white hover:underline"
            >
              {isEn ? 'Join #GERAL anyway' : 'Entrar mesmo assim em #GERAL'}
            </button>
          )}
        </div>
      </div>
    </div>
  )
}
