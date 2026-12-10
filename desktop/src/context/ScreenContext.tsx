import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useRef,
  useState,
  type ReactNode,
} from 'react'
import { api } from '@/lib/api'
import {
  applyPerfModeToDocument,
  clampMicGain,
  formatRoomDisplayCode,
  generateCallRoomCode,
  getPttVirtualKey,
  loadPerfMode,
  loadPttSettings,
  normalizeRoomCodeInput,
  savePerfMode,
  savePttSettings,
  type PerfMode,
} from '@/lib/performance'
import { useEcho } from '@/context/EchoContext'
import type { HotkeyConfig } from '@/types/echo'

interface VoicePeerNodes {
  pc: RTCPeerConnection
  gain: GainNode
  audioEl: HTMLAudioElement
}

interface ScreenContextValue {
  perfMode: PerfMode
  setPerfMode: (mode: PerfMode) => void
  callRoomModalOpen: boolean
  callRoomModalReason: 'call' | 'manage'
  openCallRoomModal: (reason?: 'call' | 'manage') => void
  closeCallRoomModal: () => void
  createCallRoom: (opts?: { password?: string; joinVoiceAfter?: boolean }) => Promise<string | null>
  joinCallRoomByCode: (
    rawCode: string,
    opts?: { password?: string; joinVoiceAfter?: boolean },
  ) => Promise<string | null>
  inVoiceCall: boolean
  voiceMuted: boolean
  callElapsedSec: number
  micGain: number
  setMicGain: (gain: number) => void
  pttEnabled: boolean
  setPttEnabled: (enabled: boolean) => void
  pttKey: string
  setPttKey: (code: string) => void
  pttActive: boolean
  peerVolumes: Record<string, number>
  joinVoiceCall: (bypassRoomPrompt?: boolean) => Promise<void>
  leaveVoiceCall: () => Promise<void>
  toggleVoiceMute: () => Promise<void>
  setPeerVolume: (peerId: string, volume: number) => void
  hotkeys: HotkeyConfig | null
  updateHotkeys: (patch: Partial<HotkeyConfig>) => Promise<void>
}

const ScreenContext = createContext<ScreenContextValue | null>(null)

const RTC_CONFIG: RTCConfiguration = {
  iceServers: [
    { urls: 'stun:stun.l.google.com:19302' },
    { urls: 'stun:stun1.l.google.com:19302' },
    { urls: 'stun:stun.cloudflare.com:3478' },
    { urls: 'stun:global.stun.twilio.com:3478' },
  ],
  iceCandidatePoolSize: 2,
}

async function waitForIceGathering(pc: RTCPeerConnection, timeoutMs = 350): Promise<void> {
  if (pc.iceGatheringState === 'complete') return
  await new Promise<void>((resolve) => {
    let settled = false
    const finish = () => {
      if (settled) return
      settled = true
      clearTimeout(timer)
      pc.removeEventListener('icegatheringstatechange', onChange)
      resolve()
    }
    const onChange = () => {
      if (pc.iceGatheringState === 'complete') finish()
    }
    const timer = setTimeout(finish, timeoutMs)
    pc.addEventListener('icegatheringstatechange', onChange)
  })
}

export function ScreenProvider({ children }: { children: ReactNode }) {
  const { state, lang, notify, refreshState } = useEcho()

  const [perfMode, setPerfModeState] = useState<PerfMode>(() => {
    const m = loadPerfMode()
    applyPerfModeToDocument(m)
    return m
  })
  const [callRoomModalOpen, setCallRoomModalOpen] = useState(false)
  const [callRoomModalReason, setCallRoomModalReason] = useState<'call' | 'manage'>('manage')

  const [inVoiceCall, setInVoiceCall] = useState(false)
  const [voiceMuted, setVoiceMuted] = useState(false)
  const [callElapsedSec, setCallElapsedSec] = useState(0)
  const [micGain, setMicGainState] = useState<number>(() => loadPttSettings().micGain)
  const [pttEnabled, setPttEnabledState] = useState<boolean>(() => loadPttSettings().enabled)
  const [pttKey, setPttKeyState] = useState<string>(() => loadPttSettings().keyCode)
  const [pttActive, setPttActiveState] = useState(false)
  const [peerVolumes, setPeerVolumesState] = useState<Record<string, number>>({})
  const [hotkeys, setHotkeys] = useState<HotkeyConfig | null>(null)

  const voiceStreamRef = useRef<MediaStream | null>(null)
  const voiceAudioCtxRef = useRef<AudioContext | null>(null)
  const voicePeersRef = useRef<Map<string, VoicePeerNodes>>(new Map())
  const pendingVoiceIceRef = useRef<Map<string, RTCIceCandidateInit[]>>(new Map())
  const inVoiceCallRef = useRef(false)
  const voiceMutedRef = useRef(false)
  const peerVolumesRef = useRef<Record<string, number>>({})
  const myClientIdRef = useRef('')
  const perfModeRef = useRef<PerfMode>(perfMode)
  const otherOnlinePeersRef = useRef(0)
  const currentRoomRef = useRef('geral')
  const lastSignalActivityRef = useRef(0)
  const rawMicStreamRef = useRef<MediaStream | null>(null)
  const outgoingMicGainRef = useRef<GainNode | null>(null)
  const micGainRef = useRef(micGain)
  const pttEnabledRef = useRef(pttEnabled)
  const pttActiveRef = useRef(pttActive)
  const pttKeyRef = useRef(pttKey)
  const preGamePerfModeRef = useRef<PerfMode | null>(null)

  micGainRef.current = micGain
  pttEnabledRef.current = pttEnabled
  pttActiveRef.current = pttActive
  pttKeyRef.current = pttKey

  useEffect(() => {
    perfModeRef.current = perfMode
    applyPerfModeToDocument(perfMode)
  }, [perfMode])

  useEffect(() => {
    const peers = state?.chat?.peers || []
    otherOnlinePeersRef.current = peers.filter((p) => !p.isSelf && p.isOnline).length
    currentRoomRef.current = state?.chat?.roomCode || 'geral'
  }, [state?.chat?.peers, state?.chat?.roomCode])

  useEffect(() => {
    inVoiceCallRef.current = inVoiceCall
  }, [inVoiceCall])
  useEffect(() => {
    voiceMutedRef.current = voiceMuted
  }, [voiceMuted])
  useEffect(() => {
    peerVolumesRef.current = peerVolumes
  }, [peerVolumes])
  useEffect(() => {
    if (state?.chat?.clientId) myClientIdRef.current = state.chat.clientId
  }, [state?.chat?.clientId])

  useEffect(() => {
    void window.electronAPI?.hotkeys?.get().then(setHotkeys).catch(() => {})
  }, [])

  const setPerfMode = useCallback((mode: PerfMode) => {
    setPerfModeState(savePerfMode(mode))
    perfModeRef.current = mode
  }, [])

  const openCallRoomModal = useCallback((reason: 'call' | 'manage' = 'manage') => {
    setCallRoomModalReason(reason)
    setCallRoomModalOpen(true)
  }, [])

  const closeCallRoomModal = useCallback(() => {
    setCallRoomModalOpen(false)
  }, [])

  const closeVoicePeer = useCallback((peerId: string) => {
    pendingVoiceIceRef.current.delete(peerId)
    const node = voicePeersRef.current.get(peerId)
    if (!node) return
    voicePeersRef.current.delete(peerId)
    try {
      node.pc.close()
    } catch {
      // ignore
    }
    try {
      node.audioEl.srcObject = null
    } catch {
      // ignore
    }
    try {
      node.gain.disconnect()
    } catch {
      // ignore
    }
  }, [])

  const getOrCreateVoicePeer = useCallback((peerId: string): VoicePeerNodes | null => {
    const existing = voicePeersRef.current.get(peerId)
    if (existing) return existing
    if (!voiceStreamRef.current) return null

    const pc = new RTCPeerConnection(RTC_CONFIG)
    for (const track of voiceStreamRef.current.getTracks()) {
      pc.addTrack(track, voiceStreamRef.current)
    }
    pc.onicecandidate = (ev) => {
      if (ev.candidate) {
        void api.sendRtcSignal(peerId, 'voice-ice', JSON.stringify(ev.candidate)).catch(() => {})
      }
    }

    if (!voiceAudioCtxRef.current) {
      voiceAudioCtxRef.current = new AudioContext()
    }
    const ctx = voiceAudioCtxRef.current
    if (ctx.state === 'suspended') void ctx.resume().catch(() => {})
    const gain = ctx.createGain()
    const savedVol = peerVolumesRef.current[peerId]
    gain.gain.value = savedVol !== undefined ? savedVol : 1.0
    gain.connect(ctx.destination)

    const audioEl = new Audio()
    audioEl.autoplay = true
    audioEl.muted = true

    pc.ontrack = (ev) => {
      const remStream = ev.streams?.[0] || new MediaStream([ev.track])
      audioEl.srcObject = remStream
      try {
        const src = ctx.createMediaStreamSource(remStream)
        src.connect(gain)
      } catch {
        audioEl.muted = false
        void audioEl.play().catch(() => {})
      }
    }

    const nodes: VoicePeerNodes = { pc, gain, audioEl }
    voicePeersRef.current.set(peerId, nodes)
    return nodes
  }, [])

  const leaveVoiceCall = useCallback(async () => {
    for (const peerId of Array.from(voicePeersRef.current.keys())) {
      void api.sendRtcSignal(peerId, 'voice-leave', '{}').catch(() => {})
      closeVoicePeer(peerId)
    }
    if (rawMicStreamRef.current) {
      for (const t of rawMicStreamRef.current.getTracks()) {
        try {
          t.stop()
        } catch {
          // ignore
        }
      }
      rawMicStreamRef.current = null
    }
    if (outgoingMicGainRef.current) {
      try {
        outgoingMicGainRef.current.disconnect()
      } catch {
        // ignore
      }
      outgoingMicGainRef.current = null
    }
    if (voiceStreamRef.current) {
      for (const t of voiceStreamRef.current.getTracks()) {
        try {
          t.stop()
        } catch {
          // ignore
        }
      }
      voiceStreamRef.current = null
    }
    inVoiceCallRef.current = false
    setInVoiceCall(false)
    setVoiceMuted(false)
    setPttActiveState(false)
    setCallElapsedSec(0)
    if (voiceAudioCtxRef.current) {
      try {
        void voiceAudioCtxRef.current.close()
      } catch {
        // ignore
      }
      voiceAudioCtxRef.current = null
    }
    await api.updateVoicePresence(false, false).catch(() => {})
    await refreshState()
  }, [closeVoicePeer, refreshState])

  const syncOutgoingMicLevel = useCallback(() => {
    const gated = voiceMutedRef.current || (pttEnabledRef.current && !pttActiveRef.current)
    const gainValue = gated ? 0 : clampMicGain(micGainRef.current)
    if (outgoingMicGainRef.current) {
      outgoingMicGainRef.current.gain.value = gainValue
    }
    if (voiceStreamRef.current) {
      for (const t of voiceStreamRef.current.getAudioTracks()) {
        t.enabled = !gated
      }
    }
  }, [])

  const setMicGain = useCallback(
    (gain: number) => {
      const clamped = clampMicGain(gain)
      micGainRef.current = clamped
      setMicGainState(clamped)
      savePttSettings({ micGain: clamped })
      syncOutgoingMicLevel()
    },
    [syncOutgoingMicLevel],
  )

  const setPttEnabled = useCallback(
    (enabled: boolean) => {
      pttEnabledRef.current = enabled
      setPttEnabledState(enabled)
      if (!enabled) {
        pttActiveRef.current = false
        setPttActiveState(false)
      }
      savePttSettings({ enabled })
      syncOutgoingMicLevel()
    },
    [syncOutgoingMicLevel],
  )

  const setPttKey = useCallback((code: string) => {
    const clean = (code || 'KeyV').trim()
    pttKeyRef.current = clean
    setPttKeyState(clean)
    savePttSettings({ keyCode: clean })
  }, [])

  const joinVoiceCall = useCallback(
    async (bypassRoomPrompt = false) => {
      if (inVoiceCallRef.current) return
      if (!bypassRoomPrompt && currentRoomRef.current === 'geral' && otherOnlinePeersRef.current < 1) {
        openCallRoomModal('call')
        return
      }
      try {
        const mic = await navigator.mediaDevices.getUserMedia({
          audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true },
          video: false,
        })
        rawMicStreamRef.current = mic
        let outStream = mic
        try {
          if (!voiceAudioCtxRef.current) {
            voiceAudioCtxRef.current = new AudioContext()
          }
          const ctx = voiceAudioCtxRef.current
          if (ctx.state === 'suspended') void ctx.resume().catch(() => {})
          const src = ctx.createMediaStreamSource(mic)
          const gainNode = ctx.createGain()
          const dest = ctx.createMediaStreamDestination()
          src.connect(gainNode)
          gainNode.connect(dest)
          outgoingMicGainRef.current = gainNode
          outStream = dest.stream
        } catch {
          outgoingMicGainRef.current = null
        }

        voiceStreamRef.current = outStream
        inVoiceCallRef.current = true
        voiceMutedRef.current = false
        syncOutgoingMicLevel()
        lastSignalActivityRef.current = Date.now()
        setInVoiceCall(true)
        setVoiceMuted(false)
        setCallElapsedSec(0)
        await api.updateVoicePresence(true, false).catch(() => {})
        await api.sendRtcSignal('', 'voice-join', '{}').catch(() => {})
        await refreshState()
        notify(
          lang === 'en'
            ? `Joined voice call in #${formatRoomDisplayCode(currentRoomRef.current)}!`
            : `Você entrou na Call da sala #${formatRoomDisplayCode(currentRoomRef.current)}!`,
          'ok',
        )
      } catch {
        notify(
          lang === 'en'
            ? 'Microphone permission or device not found.'
            : 'Não foi possível acessar o microfone para entrar na call.',
          'error',
        )
      }
    },
    [lang, notify, openCallRoomModal, refreshState, syncOutgoingMicLevel],
  )

  const createCallRoom = useCallback(
    async (opts?: { password?: string; joinVoiceAfter?: boolean }): Promise<string | null> => {
      const generated = generateCallRoomCode()
      const res = await api.updateChatConfig({
        roomCode: generated,
        password: opts?.password?.trim() || '',
      })
      if (!res.ok || !res.data.ok) {
        notify(
          lang === 'en' ? 'Could not create call room.' : 'Não foi possível criar a sala de chamada.',
          'error',
        )
        return null
      }
      const finalCode = res.data.roomCode || generated
      const display = formatRoomDisplayCode(finalCode)
      try {
        if (window.electronAPI?.clipboard?.writeText) {
          await window.electronAPI.clipboard.writeText(display)
        } else {
          await navigator.clipboard.writeText(display)
        }
      } catch {
        // ignore clipboard unavailability
      }
      await refreshState()
      notify(
        lang === 'en'
          ? `Room created: ${display} (code copied!)`
          : `Sala criada: ${display} (código copiado — mande para seu amigo!)`,
        'ok',
      )
      if (opts?.joinVoiceAfter && !inVoiceCallRef.current) {
        await joinVoiceCall(true)
      }
      return finalCode
    },
    [joinVoiceCall, lang, notify, refreshState],
  )

  const joinCallRoomByCode = useCallback(
    async (
      rawCode: string,
      opts?: { password?: string; joinVoiceAfter?: boolean },
    ): Promise<string | null> => {
      const normalized = normalizeRoomCodeInput(rawCode)
      if (!normalized) {
        notify(lang === 'en' ? 'Enter a valid room code.' : 'Digite o código da sala.', 'error')
        return null
      }
      const res = await api.updateChatConfig({
        roomCode: normalized,
        password: opts?.password?.trim() || '',
      })
      if (!res.ok || !res.data.ok) {
        notify(
          lang === 'en' ? 'Failed to join room.' : 'Não foi possível entrar na sala.',
          'error',
        )
        return null
      }
      const finalCode = res.data.roomCode || normalized
      await refreshState()
      notify(
        lang === 'en'
          ? `Connected to room #${formatRoomDisplayCode(finalCode)}`
          : `Conectado na sala #${formatRoomDisplayCode(finalCode)}!`,
        'ok',
      )
      if (opts?.joinVoiceAfter && !inVoiceCallRef.current) {
        await joinVoiceCall(true)
      }
      return finalCode
    },
    [joinVoiceCall, lang, notify, refreshState],
  )

  const toggleVoiceMute = useCallback(async () => {
    if (!inVoiceCallRef.current || !voiceStreamRef.current) return
    const nextMuted = !voiceMutedRef.current
    voiceMutedRef.current = nextMuted
    setVoiceMuted(nextMuted)
    syncOutgoingMicLevel()
    await api.updateVoicePresence(true, nextMuted).catch(() => {})
    await refreshState()
  }, [refreshState, syncOutgoingMicLevel])

  useEffect(() => {
    if (!inVoiceCall) {
      setCallElapsedSec(0)
      return
    }
    const id = window.setInterval(() => {
      setCallElapsedSec((s) => s + 1)
    }, 1000)
    return () => window.clearInterval(id)
  }, [inVoiceCall])

  useEffect(() => {
    if (!inVoiceCall || !pttEnabled) {
      if (pttActiveRef.current) {
        pttActiveRef.current = false
        setPttActiveState(false)
        syncOutgoingMicLevel()
      }
      return
    }

    const updatePttState = (pressed: boolean) => {
      if (pttActiveRef.current === pressed) return
      pttActiveRef.current = pressed
      setPttActiveState(pressed)
      syncOutgoingMicLevel()
    }

    const matchKeyboard = (e: KeyboardEvent) => {
      const code = pttKeyRef.current
      return e.code === code || (code === 'AltLeft' && e.key === 'Alt')
    }
    const onKeyDown = (e: KeyboardEvent) => {
      if (matchKeyboard(e)) updatePttState(true)
    }
    const onKeyUp = (e: KeyboardEvent) => {
      if (matchKeyboard(e)) updatePttState(false)
    }
    const onMouseDown = (e: MouseEvent) => {
      if ((pttKeyRef.current === 'Mouse4' && e.button === 3) || (pttKeyRef.current === 'Mouse5' && e.button === 4)) {
        updatePttState(true)
      }
    }
    const onMouseUp = (e: MouseEvent) => {
      if ((pttKeyRef.current === 'Mouse4' && e.button === 3) || (pttKeyRef.current === 'Mouse5' && e.button === 4)) {
        updatePttState(false)
      }
    }
    const onBlur = () => updatePttState(false)

    window.addEventListener('keydown', onKeyDown)
    window.addEventListener('keyup', onKeyUp)
    window.addEventListener('mousedown', onMouseDown)
    window.addEventListener('mouseup', onMouseUp)
    window.addEventListener('blur', onBlur)

    const vKey = getPttVirtualKey(pttKey)
    let pollBusy = false
    const globalPoll = window.setInterval(async () => {
      if (pollBusy || !pttEnabledRef.current || !inVoiceCallRef.current) return
      pollBusy = true
      try {
        const res = await api.getPttKeyState(vKey)
        if (res.ok && typeof res.data.pressed === 'boolean') {
          updatePttState(res.data.pressed)
        }
      } catch {
        // ignore transient poll errors
      } finally {
        pollBusy = false
      }
    }, 65)

    return () => {
      window.removeEventListener('keydown', onKeyDown)
      window.removeEventListener('keyup', onKeyUp)
      window.removeEventListener('mousedown', onMouseDown)
      window.removeEventListener('mouseup', onMouseUp)
      window.removeEventListener('blur', onBlur)
      window.clearInterval(globalPoll)
    }
  }, [inVoiceCall, pttEnabled, pttKey, syncOutgoingMicLevel])

  useEffect(() => {
    const autoGame = Boolean(state?.gameAutoMode && state?.activeGame?.detected)
    if (autoGame) {
      if (perfModeRef.current !== 'game') {
        preGamePerfModeRef.current = perfModeRef.current
        setPerfMode('game')
      }
    } else if (preGamePerfModeRef.current) {
      const restore = preGamePerfModeRef.current
      preGamePerfModeRef.current = null
      setPerfMode(restore)
    }
  }, [state?.gameAutoMode, state?.activeGame?.detected, setPerfMode])

  const setPeerVolume = useCallback((peerId: string, volume: number) => {
    const clamped = Math.max(0, Math.min(2, volume))
    setPeerVolumesState((prev) => ({ ...prev, [peerId]: clamped }))
    const node = voicePeersRef.current.get(peerId)
    if (node) node.gain.gain.value = clamped
  }, [])

  const updateHotkeys = useCallback(
    async (patch: Partial<HotkeyConfig>) => {
      const updated = await window.electronAPI.hotkeys.update(patch)
      setHotkeys(updated)
      notify(lang === 'en' ? 'Global shortcuts saved!' : 'Atalhos globais atualizados!', 'ok')
    },
    [lang, notify],
  )

  useEffect(() => {
    return window.electronAPI?.hotkeys?.onToggleVoiceMute?.(() => {
      if (inVoiceCallRef.current) {
        void toggleVoiceMute()
      }
    })
  }, [toggleVoiceMute])

  useEffect(() => {
    if (!inVoiceCall) return

    let stopped = false
    const handleSignal = async (fromId: string, signalType: string, payloadJson: string) => {
      try {
        if (signalType === 'voice-join' && inVoiceCallRef.current) {
          const myId = myClientIdRef.current
          if (myId && myId < fromId && !voicePeersRef.current.has(fromId)) {
            const nodes = getOrCreateVoicePeer(fromId)
            if (nodes) {
              const offer = await nodes.pc.createOffer()
              await nodes.pc.setLocalDescription(offer)
              await waitForIceGathering(nodes.pc, 350)
              await api.sendRtcSignal(fromId, 'voice-offer', JSON.stringify(nodes.pc.localDescription || offer))
            }
          }
          return
        }

        if (signalType === 'voice-offer' && inVoiceCallRef.current && payloadJson) {
          const nodes = getOrCreateVoicePeer(fromId)
          if (nodes) {
            const desc = JSON.parse(payloadJson) as RTCSessionDescriptionInit
            await nodes.pc.setRemoteDescription(new RTCSessionDescription(desc))
            const vQueued = pendingVoiceIceRef.current.get(fromId)
            if (vQueued && vQueued.length > 0) {
              pendingVoiceIceRef.current.delete(fromId)
              for (const c of vQueued) {
                try {
                  await nodes.pc.addIceCandidate(new RTCIceCandidate(c))
                } catch {
                  // ignore
                }
              }
            }
            const answer = await nodes.pc.createAnswer()
            await nodes.pc.setLocalDescription(answer)
            await waitForIceGathering(nodes.pc, 320)
            await api.sendRtcSignal(fromId, 'voice-answer', JSON.stringify(nodes.pc.localDescription || answer))
          }
          return
        }

        if (signalType === 'voice-answer' && inVoiceCallRef.current && payloadJson) {
          const nodes = voicePeersRef.current.get(fromId)
          if (nodes) {
            const desc = JSON.parse(payloadJson) as RTCSessionDescriptionInit
            await nodes.pc.setRemoteDescription(new RTCSessionDescription(desc))
            const vQueued = pendingVoiceIceRef.current.get(fromId)
            if (vQueued && vQueued.length > 0) {
              pendingVoiceIceRef.current.delete(fromId)
              for (const c of vQueued) {
                try {
                  await nodes.pc.addIceCandidate(new RTCIceCandidate(c))
                } catch {
                  // ignore
                }
              }
            }
          }
          return
        }

        if (signalType === 'voice-ice' && inVoiceCallRef.current && payloadJson) {
          const nodes = voicePeersRef.current.get(fromId)
          if (nodes) {
            const cand = JSON.parse(payloadJson) as RTCIceCandidateInit
            if (nodes.pc.remoteDescription) {
              await nodes.pc.addIceCandidate(new RTCIceCandidate(cand))
            } else {
              const cur = pendingVoiceIceRef.current.get(fromId) || []
              cur.push(cand)
              pendingVoiceIceRef.current.set(fromId, cur)
            }
          }
          return
        }

        if (signalType === 'voice-leave') {
          closeVoicePeer(fromId)
        }
      } catch {
        // ignore transient WebRTC handshake errors
      }
    }

    let timer: ReturnType<typeof setTimeout> | null = null
    lastSignalActivityRef.current = Date.now()

    const getPollDelay = () => {
      const recentlyActive = Date.now() - lastSignalActivityRef.current < 12_000
      if (recentlyActive) return 380
      if (typeof document !== 'undefined' && document.hidden && perfModeRef.current === 'game') {
        return 1800
      }
      return 1150
    }

    const tick = async () => {
      if (stopped) return
      try {
        const res = await api.drainRtcSignals()
        if (res.ok && res.data.signals?.length) {
          lastSignalActivityRef.current = Date.now()
          for (const sig of res.data.signals) {
            await handleSignal(sig.fromSenderId, sig.signalType, sig.payloadJson)
          }
        }
      } catch {
        // ignore
      }
      if (!stopped) {
        timer = setTimeout(() => {
          void tick()
        }, getPollDelay())
      }
    }

    timer = setTimeout(() => {
      void tick()
    }, 250)

    return () => {
      stopped = true
      if (timer) clearTimeout(timer)
    }
  }, [closeVoicePeer, getOrCreateVoicePeer, inVoiceCall])

  return (
    <ScreenContext.Provider
      value={{
        perfMode,
        setPerfMode,
        callRoomModalOpen,
        callRoomModalReason,
        openCallRoomModal,
        closeCallRoomModal,
        createCallRoom,
        joinCallRoomByCode,
        inVoiceCall,
        voiceMuted,
        callElapsedSec,
        micGain,
        setMicGain,
        pttEnabled,
        setPttEnabled,
        pttKey,
        setPttKey,
        pttActive,
        peerVolumes,
        joinVoiceCall,
        leaveVoiceCall,
        toggleVoiceMute,
        setPeerVolume,
        hotkeys,
        updateHotkeys,
      }}
    >
      {children}
    </ScreenContext.Provider>
  )
}

export function useScreen(): ScreenContextValue {
  const ctx = useContext(ScreenContext)
  if (!ctx) throw new Error('useScreen deve estar dentro de ScreenProvider')
  return ctx
}
