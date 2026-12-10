import React, { useEffect, useRef, useState } from 'react'
import {
  AlertCircle,
  CheckCircle2,
  Crown,
  Eye,
  EyeOff,
  KeyRound,
  Lock,
  Mail,
  Minus,
  Music2,
  RefreshCw,
  Server,
  ShieldCheck,
  Sparkles,
  UserPlus,
  X,
} from 'lucide-react'
import { api } from '@/lib/api'
import { localizeBackendText } from '@/lib/i18n'
import { useEcho } from '@/context/EchoContext'
import { LanguageSwitch } from '@/components/layout/LanguageSwitch'
import type { AuthServerStatus } from '@/types/echo'

type AuthMode = 'login' | 'register' | 'bootstrap-owner' | 'verify-code'

interface PendingChallenge {
  challengeId: string
  maskedEmail: string
  hwidChanged: boolean
  fromMode: 'login' | 'register'
  devPreviewCode?: string
}

export function LoginGateScreen() {
  const { handleLoginSuccess, lang, t } = useEcho()
  const isEn = lang === 'en'

  const [mode, setMode] = useState<AuthMode>('login')
  const [isDevBuild, setIsDevBuild] = useState(false)
  const [serverStatus, setServerStatus] = useState<AuthServerStatus | null>(null)
  const [hwidPreview, setHwidPreview] = useState('')
  const [ownerDiscord, setOwnerDiscord] = useState('crashvh.')
  const [showServerBox, setShowServerBox] = useState(false)
  const [serverUrlDraft, setServerUrlDraft] = useState('')
  const [savingServer, setSavingServer] = useState(false)

  // Login fields
  const [loginInput, setLoginInput] = useState('')
  const [loginPass, setLoginPass] = useState('')

  // Register / Bootstrap Owner fields
  const [regName, setRegName] = useState('')
  const [regEmail, setRegEmail] = useState('')
  const [regPass, setRegPass] = useState('')
  const [regInvite, setRegInvite] = useState('')

  // Common UI state
  const [rememberMe, setRememberMe] = useState(true)
  const [showPass, setShowPass] = useState(false)
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [infoMsg, setInfoMsg] = useState<string | null>(null)
  const [shakeKey, setShakeKey] = useState(0)

  // 6-digit verification challenge state
  const [pending, setPending] = useState<PendingChallenge | null>(null)
  const [otpDigits, setOtpDigits] = useState<string[]>(['', '', '', '', '', ''])
  const [resendCooldown, setResendCooldown] = useState(0)
  const otpRefs = useRef<Array<HTMLInputElement | null>>([])

  const loadStatus = async () => {
    try {
      const res = await api.authStatus()
      if (res.ok && res.data) {
        const devFlag = Boolean(res.data.isDevBuild)
        setIsDevBuild(devFlag)
        if (devFlag) {
          setMode((cur) => (cur === 'register' ? 'login' : cur))
        }
        if (res.data.serverStatus) {
          setServerStatus(res.data.serverStatus)
          setServerUrlDraft(res.data.serverStatus.serverUrl || '')
          if (res.data.serverStatus.reachable && !res.data.serverStatus.hasOwner) {
            setMode('bootstrap-owner')
          }
        }
        if (res.data.hwidPreview) setHwidPreview(res.data.hwidPreview)
        if (res.data.ownerDiscord) setOwnerDiscord(res.data.ownerDiscord)
      }
    } catch {
      // ignore initial check errors
    }
  }

  useEffect(() => {
    void loadStatus()
  }, [])

  useEffect(() => {
    if (resendCooldown <= 0) return
    const id = window.setTimeout(() => setResendCooldown((c) => Math.max(0, c - 1)), 1000)
    return () => window.clearTimeout(id)
  }, [resendCooldown])

  const saveServerUrl = async () => {
    if (!serverUrlDraft.trim() || savingServer) return
    setSavingServer(true)
    setError(null)
    try {
      const res = await api.setAuthServerUrl(serverUrlDraft.trim())
      if (res.ok && res.data.serverStatus) {
        setServerStatus(res.data.serverStatus)
        setServerUrlDraft(res.data.serverStatus.serverUrl || serverUrlDraft.trim())
        if (res.data.serverStatus.reachable && !res.data.serverStatus.hasOwner) {
          setMode('bootstrap-owner')
        } else if (mode === 'bootstrap-owner' && res.data.serverStatus.hasOwner) {
          setMode('login')
        }
        setShowServerBox(false)
      }
    } finally {
      setSavingServer(false)
    }
  }

  const enterOtpStep = (challenge: PendingChallenge) => {
    setPending(challenge)
    setOtpDigits(['', '', '', '', '', ''])
    setResendCooldown(30)
    setError(null)
    setInfoMsg(
      challenge.hwidChanged
        ? isEn
          ? `New PC, format or motherboard detected. Enter the 6-digit code sent to ${challenge.maskedEmail}.`
          : `Novo dispositivo, formatação ou troca de placa-mãe detectada. Digite o código de 6 dígitos enviado para ${challenge.maskedEmail}.`
        : isEn
          ? `Verification email sent to ${challenge.maskedEmail}. Enter the 6-digit code below.`
          : `Enviamos um e-mail com o código de 6 dígitos para ${challenge.maskedEmail}.`,
    )
    setMode('verify-code')
    window.setTimeout(() => otpRefs.current[0]?.focus(), 60)
  }

  const handleLoginSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (submitting) return
    setError(null)
    setInfoMsg(null)
    setSubmitting(true)
    try {
      const res = await api.login(loginInput.trim(), loginPass, rememberMe)
      if (res.ok && res.data.ok && res.data.authenticated) {
        await handleLoginSuccess()
        return
      }
      if (res.ok && res.data.verificationRequired && res.data.challengeId) {
        enterOtpStep({
          challengeId: res.data.challengeId,
          maskedEmail: res.data.maskedEmail || 'seu e-mail',
          hwidChanged: Boolean(res.data.hwidChanged),
          fromMode: 'login',
          devPreviewCode: res.data.devPreviewCode,
        })
        return
      }
      setError(res.data?.error ? localizeBackendText(res.data.error, lang) : t.login.invalidFallback)
      setShakeKey((k) => k + 1)
    } catch {
      setError(t.login.bridgeError)
      setShakeKey((k) => k + 1)
    } finally {
      setSubmitting(false)
    }
  }

  const handleRegisterSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (submitting) return
    setError(null)
    setInfoMsg(null)
    const cleanInvite = regInvite.trim().toLowerCase()
    if (!/^[0-9a-f]{48}$/.test(cleanInvite)) {
      setError(
        isEn
          ? 'Invalid invite format (48 hex characters expected).'
          : 'Código de invite inválido (cole os 48 caracteres recebidos).',
      )
      setShakeKey((k) => k + 1)
      return
    }
    setSubmitting(true)
    try {
      const res = await api.register({
        username: regName.trim(),
        email: regEmail.trim(),
        password: regPass,
        inviteCode: cleanInvite,
        rememberMe,
      })
      if (res.ok && res.data.ok && res.data.verificationRequired && res.data.challengeId) {
        enterOtpStep({
          challengeId: res.data.challengeId,
          maskedEmail: res.data.maskedEmail || regEmail.trim(),
          hwidChanged: false,
          fromMode: 'register',
          devPreviewCode: res.data.devPreviewCode,
        })
        return
      }
      setError(res.data?.error ? localizeBackendText(res.data.error, lang) : t.login.invalidFallback)
      setShakeKey((k) => k + 1)
    } catch {
      setError(t.login.bridgeError)
      setShakeKey((k) => k + 1)
    } finally {
      setSubmitting(false)
    }
  }

  const handleBootstrapOwnerSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (submitting) return
    setError(null)
    setSubmitting(true)
    try {
      const res = await api.bootstrapOwner({
        username: regName.trim(),
        email: regEmail.trim(),
        password: regPass,
        rememberMe,
      })
      if (res.ok && res.data.ok && res.data.authenticated) {
        await handleLoginSuccess()
        return
      }
      setError(res.data?.error || (isEn ? 'Failed to create UID 0 owner.' : 'Falha ao criar conta UID 0.'))
      setShakeKey((k) => k + 1)
    } finally {
      setSubmitting(false)
    }
  }

  const submitOtpCode = async (overrideCode?: string) => {
    if (!pending || submitting) return
    const fullCode = overrideCode || otpDigits.join('')
    if (!/^\d{6}$/.test(fullCode)) {
      setError(isEn ? 'Enter all 6 digits from your email.' : 'Digite os 6 dígitos enviados no e-mail.')
      setShakeKey((k) => k + 1)
      return
    }
    setError(null)
    setSubmitting(true)
    try {
      const res = await api.verifyEmailCode({
        challengeId: pending.challengeId,
        code: fullCode,
        rememberMe,
      })
      if (res.ok && res.data.ok && res.data.authenticated) {
        await handleLoginSuccess()
        return
      }
      setError(res.data?.error || (isEn ? 'Invalid verification code.' : 'Código de verificação inválido.'))
      setShakeKey((k) => k + 1)
      if (res.data?.attemptsExhausted) {
        setMode(pending.fromMode)
        setPending(null)
      }
    } finally {
      setSubmitting(false)
    }
  }

  const handleOtpChange = (index: number, raw: string) => {
    const clean = raw.replace(/\D/g, '')
    if (clean.length > 1) {
      const next = [...otpDigits]
      for (let i = 0; i < 6 && i < clean.length; i++) {
        next[i] = clean[i]
      }
      setOtpDigits(next)
      const nextFocus = Math.min(5, clean.length - 1)
      otpRefs.current[nextFocus]?.focus()
      if (next.every((d) => d.length === 1)) {
        void submitOtpCode(next.join(''))
      }
      return
    }
    const next = [...otpDigits]
    next[index] = clean
    setOtpDigits(next)
    if (clean && index < 5) {
      otpRefs.current[index + 1]?.focus()
    }
    if (next.every((d) => d.length === 1)) {
      void submitOtpCode(next.join(''))
    }
  }

  const handleOtpKeyDown = (index: number, e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Backspace' && !otpDigits[index] && index > 0) {
      otpRefs.current[index - 1]?.focus()
    }
  }

  const handleResend = async () => {
    if (!pending || resendCooldown > 0 || submitting) return
    setError(null)
    const res = await api.resendVerificationCode(pending.challengeId)
    if (res.ok) {
      setResendCooldown(30)
      if (res.data.devPreviewCode) {
        setPending((prev) => (prev ? { ...prev, devPreviewCode: res.data.devPreviewCode } : prev))
      }
      setInfoMsg(isEn ? 'A fresh 6-digit code was sent to your email.' : 'Novo código de 6 dígitos enviado para seu e-mail!')
    } else {
      setError(res.data?.error || (isEn ? 'Could not resend right now.' : 'Não foi possível reenviar agora.'))
      if (res.data?.retryAfterSeconds) setResendCooldown(res.data.retryAfterSeconds)
    }
  }

  return (
    <div className="relative flex h-screen w-screen items-center justify-center overflow-hidden bg-black text-white select-none">
      {/* Orbs radiantes no fundo escuro */}
      <div className="pointer-events-none fixed inset-0 overflow-hidden">
        <div
          className="bloom-orb"
          style={{
            width: 540,
            height: 540,
            top: '-18%',
            left: '-10%',
            background: 'rgba(34, 197, 94, 0.14)',
          }}
        />
        <div
          className="bloom-orb"
          style={{
            width: 460,
            height: 460,
            bottom: '-18%',
            right: '-8%',
            background: 'rgba(255, 255, 255, 0.06)',
            animationDelay: '-4s',
          }}
        />
        <div className="bloom-grid" />
      </div>

      {/* Barra de controles superior */}
      <div className="app-drag fixed top-0 left-0 right-0 z-20 flex h-11 items-center justify-between px-4">
        <div className="flex items-center gap-2 text-xs text-neutral-500">
          <Music2 size={14} className="text-emerald-400" />
          <span className="font-medium tracking-wide text-neutral-400">EchoStatus v2.8</span>
        </div>
        <div className="app-no-drag flex items-center gap-1">
          <button
            type="button"
            onClick={() => void window.electronAPI.window.minimize()}
            aria-label={t.login.minimize}
            className="flex h-8 w-8 items-center justify-center rounded-lg text-neutral-400 transition-colors hover:bg-white/10 hover:text-white"
          >
            <Minus size={15} />
          </button>
          <button
            type="button"
            onClick={() => void window.electronAPI.window.close()}
            aria-label={t.login.close}
            className="flex h-8 w-8 items-center justify-center rounded-lg text-neutral-400 transition-colors hover:bg-red-500/20 hover:text-red-400"
          >
            <X size={15} />
          </button>
        </div>
      </div>

      {/* Card principal de login / registro / verificacao */}
      <div
        key={shakeKey}
        className="relative z-10 w-full max-w-[435px] mx-4 rounded-2xl border border-white/10 bg-neutral-950/92 p-6 shadow-2xl shadow-black/90 backdrop-blur-xl animate-in fade-in-0 zoom-in-95 duration-300 max-h-[90vh] overflow-y-auto"
      >
        <div className="mb-4 flex flex-col items-center text-center">
          <div className="mb-3 flex h-11 w-11 items-center justify-center rounded-2xl border border-emerald-500/25 bg-emerald-500/10 shadow-[0_0_24px_rgba(34,197,94,0.18)]">
            {mode === 'verify-code' ? (
              <Mail size={20} className="text-emerald-400" />
            ) : mode === 'bootstrap-owner' ? (
              <Crown size={20} className="text-amber-300" />
            ) : mode === 'register' ? (
              <UserPlus size={20} className="text-emerald-400" />
            ) : (
              <Lock size={20} className="text-emerald-400" />
            )}
          </div>
          <h1 className="text-lg font-semibold tracking-tight text-white">EchoStatus</h1>
          <p className="mt-1 text-xs text-neutral-400">
            {mode === 'bootstrap-owner'
              ? isEn
                ? 'First setup: create the Owner account (UID #0).'
                : 'Primeira inicialização: crie a conta do Dono (UID #0).'
              : mode === 'verify-code'
                ? isEn
                  ? 'Confirm your email with the 6-digit verification code.'
                  : 'Confirme seu e-mail com o código de 6 dígitos.'
                : mode === 'register'
                  ? isEn
                    ? 'Create your account with an Invite code and email verification.'
                    : 'Crie sua conta usando um Invite válido e confirmação por e-mail.'
                  : isEn
                    ? 'Sign in with your account (Remember-Me binds to this PC HWID).'
                    : 'Entre na sua conta para liberar o EchoStatus.'}
          </p>
        </div>

        {/* Status do Servidor Auth + Editor Rápido */}
        <div className="mb-4 rounded-xl border border-white/10 bg-black/50 px-3 py-2 text-[11px]">
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-1.5 min-w-0">
              <Server size={12} className={serverStatus?.reachable ? 'text-emerald-400' : 'text-amber-400'} />
              <span className={serverStatus?.reachable ? 'text-emerald-300 font-medium' : 'text-amber-300 font-medium'}>
                {serverStatus?.reachable
                  ? isEn ? 'Auth Server Online' : 'Servidor Online'
                  : isEn ? 'Auth Server Offline' : 'Servidor Offline'}
              </span>
              {hwidPreview && (
                <span className="truncate font-mono-geist text-[10px] text-neutral-500">
                  · HWID {hwidPreview}
                </span>
              )}
            </div>
            <button
              type="button"
              onClick={() => setShowServerBox((v) => !v)}
              className="shrink-0 text-[10px] font-semibold text-neutral-400 hover:text-white"
            >
              {showServerBox ? (isEn ? 'Close' : 'Fechar') : (isEn ? 'Server URL' : 'Servidor')}
            </button>
          </div>
          {showServerBox && (
            <div className="mt-2 flex items-center gap-1.5 pt-2 border-t border-white/10">
              <input
                type="text"
                value={serverUrlDraft}
                onChange={(e) => setServerUrlDraft(e.target.value)}
                placeholder="http://127.0.0.1:47890"
                className="h-8 flex-1 rounded-lg border border-white/10 bg-black/80 px-2.5 font-mono-geist text-[11px] text-white outline-none focus:border-emerald-500/50"
              />
              <button
                type="button"
                disabled={savingServer}
                onClick={() => void saveServerUrl()}
                className="h-8 rounded-lg bg-white px-2.5 text-[11px] font-semibold text-black hover:bg-neutral-200 disabled:opacity-50"
              >
                {savingServer ? '...' : isEn ? 'Save' : 'Salvar'}
              </button>
            </div>
          )}
        </div>

        {/* Abas Entrar | Registrar (oculto na Build DEV exclusiva do Dono UID #0) */}
        {(mode === 'login' || mode === 'register') && isDevBuild && (
          <div className="mb-4 flex items-center gap-2 rounded-xl border border-violet-400/45 bg-violet-500/15 px-3 py-2 text-xs text-violet-200">
            <Crown size={14} className="shrink-0 text-violet-300" />
            <span>
              {isEn
                ? 'DEV Build · Restricted exclusively to Owner (UID #0)'
                : 'DEV Build · Acesso exclusivo do Dono (UID #0)'}
            </span>
          </div>
        )}
        {(mode === 'login' || mode === 'register') && !isDevBuild && (
          <div className="mb-4 grid grid-cols-2 gap-1.5 rounded-xl border border-white/10 bg-black/60 p-1">
            <button
              type="button"
              onClick={() => {
                setMode('login')
                setError(null)
                setInfoMsg(null)
              }}
              className={`rounded-lg py-1.5 text-xs font-semibold transition-all ${
                mode === 'login'
                  ? 'bg-white text-black shadow'
                  : 'text-neutral-400 hover:text-white'
              }`}
            >
              {isEn ? 'Sign In' : 'Entrar (Login)'}
            </button>
            <button
              type="button"
              onClick={() => {
                setMode('register')
                setError(null)
                setInfoMsg(null)
              }}
              className={`rounded-lg py-1.5 text-xs font-semibold transition-all ${
                mode === 'register'
                  ? 'bg-white text-black shadow'
                  : 'text-neutral-400 hover:text-white'
              }`}
            >
              {isEn ? 'Register' : 'Registrar (Invite)'}
            </button>
          </div>
        )}

        {/* MODO: LOGIN */}
        {mode === 'login' && (
          <form onSubmit={handleLoginSubmit} className="space-y-3.5">
            <div className="space-y-1">
              <label htmlFor="login-user" className="block text-xs font-medium text-neutral-300">
                {isEn ? 'Username or Email' : 'Nome ou E-mail'}
              </label>
              <input
                id="login-user"
                type="text"
                autoFocus
                autoComplete="off"
                spellCheck={false}
                value={loginInput}
                onChange={(e) => setLoginInput(e.target.value)}
                placeholder={isEn ? 'Enter username or email...' : 'Digite seu nome ou e-mail...'}
                className="h-10 w-full rounded-xl border border-white/10 bg-black/70 px-3.5 text-sm text-white placeholder:text-neutral-600 outline-none transition-all focus:border-emerald-500/50"
              />
            </div>

            <div className="space-y-1">
              <label htmlFor="login-pass" className="block text-xs font-medium text-neutral-300">
                {t.login.passLabel}
              </label>
              <div className="relative">
                <input
                  id="login-pass"
                  type={showPass ? 'text' : 'password'}
                  autoComplete="off"
                  value={loginPass}
                  onChange={(e) => setLoginPass(e.target.value)}
                  placeholder="••••••••••••"
                  className="h-10 w-full rounded-xl border border-white/10 bg-black/70 pl-3.5 pr-10 text-sm text-white placeholder:text-neutral-600 outline-none transition-all focus:border-emerald-500/50"
                />
                <button
                  type="button"
                  tabIndex={-1}
                  onClick={() => setShowPass((v) => !v)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 rounded-md p-1 text-neutral-500 hover:text-neutral-200"
                >
                  {showPass ? <EyeOff size={16} /> : <Eye size={16} />}
                </button>
              </div>
            </div>

            <label className="flex items-start gap-2.5 rounded-xl border border-white/10 bg-white/[0.02] px-3 py-2 cursor-pointer">
              <input
                type="checkbox"
                checked={rememberMe}
                onChange={(e) => setRememberMe(e.target.checked)}
                className="mt-0.5 h-4 w-4 accent-emerald-500 rounded"
              />
              <div className="text-[11px] leading-snug">
                <div className="font-semibold text-neutral-200">
                  {isEn ? 'Remember me' : 'Lembre de mim'}
                </div>
                <div className="text-[10px] text-neutral-500">
                  {isEn
                    ? 'Auto-login on this PC. Formatting or changing motherboard invalidates it and requires email verification.'
                    : 'Entra direto neste PC. Se formatar ou trocar a placa-mãe, pede login + código no e-mail.'}
                </div>
              </div>
            </label>

            {error && (
              <div className="flex items-start gap-2 rounded-xl border border-red-500/30 bg-red-500/10 px-3 py-2 text-xs text-red-300">
                <AlertCircle size={15} className="mt-0.5 shrink-0 text-red-400" />
                <span>{error}</span>
              </div>
            )}

            <button
              type="submit"
              disabled={submitting}
              className="flex h-10 w-full items-center justify-center gap-2 rounded-xl bg-white text-sm font-semibold text-black shadow-lg shadow-white/10 transition-all hover:bg-neutral-200 disabled:opacity-50"
            >
              {submitting ? (
                <span className="h-4 w-4 animate-spin rounded-full border-2 border-black/30 border-t-black" />
              ) : (
                <>
                  <ShieldCheck size={16} />
                  <span>{t.login.submit}</span>
                </>
              )}
            </button>
          </form>
        )}

        {/* MODO: REGISTRAR POR INVITE */}
        {mode === 'register' && (
          <form onSubmit={handleRegisterSubmit} className="space-y-3">
            <div className="space-y-1">
              <label className="block text-xs font-medium text-neutral-300">
                {isEn ? 'Name (Username)' : 'Nome'}
              </label>
              <input
                type="text"
                autoFocus
                autoComplete="off"
                spellCheck={false}
                value={regName}
                onChange={(e) => setRegName(e.target.value)}
                placeholder={isEn ? 'Your username...' : 'Seu nome de usuário...'}
                className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-sm text-white placeholder:text-neutral-600 outline-none focus:border-emerald-500/50"
              />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-medium text-neutral-300">
                {isEn ? 'Email (for 6-digit verification)' : 'E-mail (para receber o código de verificação)'}
              </label>
              <input
                type="email"
                autoComplete="off"
                value={regEmail}
                onChange={(e) => setRegEmail(e.target.value)}
                placeholder="seuemail@gmail.com"
                className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-sm text-white placeholder:text-neutral-600 outline-none focus:border-emerald-500/50"
              />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-medium text-neutral-300">
                {t.login.passLabel}
              </label>
              <div className="relative">
                <input
                  type={showPass ? 'text' : 'password'}
                  autoComplete="off"
                  value={regPass}
                  onChange={(e) => setRegPass(e.target.value)}
                  placeholder={isEn ? 'Minimum 6 characters' : 'Mínimo 6 caracteres'}
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/70 pl-3 pr-10 text-sm text-white placeholder:text-neutral-600 outline-none focus:border-emerald-500/50"
                />
                <button
                  type="button"
                  tabIndex={-1}
                  onClick={() => setShowPass((v) => !v)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 rounded-md p-1 text-neutral-500 hover:text-neutral-200"
                >
                  {showPass ? <EyeOff size={15} /> : <Eye size={15} />}
                </button>
              </div>
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-medium text-neutral-300">
                {isEn ? 'Invite Code (48 chars)' : 'Código de Invite'}
              </label>
              <input
                type="text"
                autoComplete="off"
                spellCheck={false}
                value={regInvite}
                onChange={(e) => setRegInvite(e.target.value)}
                placeholder="a271447f1508925e253f08e6717bbce44e23203278269fda"
                className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 font-mono-geist text-[11px] text-emerald-300 placeholder:text-neutral-600 outline-none focus:border-emerald-500/50"
              />
              <div className="flex items-center gap-2 rounded-lg border border-white/10 bg-white/[0.03] px-2.5 py-1.5 text-[11px] text-neutral-400">
                <KeyRound size={12} className="shrink-0 text-emerald-400" />
                <span>
                  {isEn ? 'Need an invite? Message on Discord: ' : 'Caso queira invite, mande mensagem no Discord para: '}
                  <strong className="font-mono-geist text-white">{ownerDiscord}</strong>
                </span>
              </div>
            </div>

            <label className="flex items-center gap-2 text-xs text-neutral-300 cursor-pointer">
              <input
                type="checkbox"
                checked={rememberMe}
                onChange={(e) => setRememberMe(e.target.checked)}
                className="h-4 w-4 accent-emerald-500 rounded"
              />
              <span>{isEn ? 'Remember me on this PC' : 'Lembre de mim neste PC'}</span>
            </label>

            {error && (
              <div className="flex items-start gap-2 rounded-xl border border-red-500/30 bg-red-500/10 px-3 py-2 text-xs text-red-300">
                <AlertCircle size={15} className="mt-0.5 shrink-0 text-red-400" />
                <span>{error}</span>
              </div>
            )}

            <button
              type="submit"
              disabled={submitting}
              className="flex h-10 w-full items-center justify-center gap-2 rounded-xl bg-emerald-400 text-sm font-semibold text-black transition-all hover:bg-emerald-300 disabled:opacity-50"
            >
              {submitting ? (
                <span className="h-4 w-4 animate-spin rounded-full border-2 border-black/30 border-t-black" />
              ) : (
                <>
                  <Mail size={15} />
                  <span>{isEn ? 'Send 6-Digit Verification Code' : 'Enviar Código de 6 Dígitos no E-mail'}</span>
                </>
              )}
            </button>
          </form>
        )}

        {/* MODO: BOOTSTRAP DONO INICIAL UID 0 (somente quando servidor tem 0 usuarios) */}
        {mode === 'bootstrap-owner' && (
          <form onSubmit={handleBootstrapOwnerSubmit} className="space-y-3">
            <div className="rounded-xl border border-amber-400/35 bg-amber-500/10 p-3 text-[11px] text-amber-200 flex items-start gap-2">
              <Sparkles size={14} className="shrink-0 mt-0.5 text-amber-300" />
              <span>
                {isEn
                  ? 'This server has no Owner account yet. Registering here creates UID #0 with full invite and UID controls.'
                  : 'Este servidor ainda não tem conta do Dono. O cadastro abaixo cria o UID #0 com permissão total para gerar invites e gerenciar usuários.'}
              </span>
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-medium text-neutral-300">
                {isEn ? 'Owner Name (UID #0)' : 'Nome do Dono (UID #0)'}
              </label>
              <input
                type="text"
                autoFocus
                value={regName}
                onChange={(e) => setRegName(e.target.value)}
                placeholder="Ex: Dono"
                className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-sm text-white outline-none focus:border-amber-400/60"
              />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-medium text-neutral-300">E-mail</label>
              <input
                type="email"
                value={regEmail}
                onChange={(e) => setRegEmail(e.target.value)}
                placeholder="dono@gmail.com"
                className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-sm text-white outline-none focus:border-amber-400/60"
              />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-medium text-neutral-300">{t.login.passLabel}</label>
              <input
                type={showPass ? 'text' : 'password'}
                value={regPass}
                onChange={(e) => setRegPass(e.target.value)}
                placeholder="••••••••••••"
                className="h-9 w-full rounded-xl border border-white/10 bg-black/70 px-3 text-sm text-white outline-none focus:border-amber-400/60"
              />
            </div>

            {error && (
              <div className="flex items-start gap-2 rounded-xl border border-red-500/30 bg-red-500/10 px-3 py-2 text-xs text-red-300">
                <AlertCircle size={15} className="mt-0.5 shrink-0 text-red-400" />
                <span>{error}</span>
              </div>
            )}

            <button
              type="submit"
              disabled={submitting}
              className="flex h-10 w-full items-center justify-center gap-2 rounded-xl bg-amber-400 text-sm font-semibold text-black hover:bg-amber-300 disabled:opacity-50"
            >
              <Crown size={15} />
              <span>{isEn ? 'Create UID #0 & Enter' : 'Criar Dono UID #0 & Entrar'}</span>
            </button>
          </form>
        )}

        {/* MODO: VERIFICACAO DE 6 DIGITOS NO E-MAIL */}
        {mode === 'verify-code' && pending && (
          <div className="space-y-4">
            {infoMsg && (
              <div className="flex items-start gap-2 rounded-xl border border-emerald-500/30 bg-emerald-500/10 px-3 py-2.5 text-xs text-emerald-200">
                <CheckCircle2 size={15} className="mt-0.5 shrink-0 text-emerald-400" />
                <span>{infoMsg}</span>
              </div>
            )}

            {pending.devPreviewCode && (
              <div className="rounded-xl border border-violet-400/40 bg-violet-500/15 px-3 py-2 text-center text-xs text-violet-200">
                <span>{isEn ? 'Local test mailbox code: ' : 'Modo Teste Local · Código gerado: '}</span>
                <strong className="font-mono-geist text-sm tracking-widest text-white">
                  {pending.devPreviewCode}
                </strong>
              </div>
            )}

            <div className="grid grid-cols-6 gap-2 py-1">
              {otpDigits.map((digit, idx) => (
                <input
                  key={idx}
                  ref={(el) => {
                    otpRefs.current[idx] = el
                  }}
                  type="text"
                  inputMode="numeric"
                  maxLength={6}
                  value={digit}
                  onChange={(e) => handleOtpChange(idx, e.target.value)}
                  onKeyDown={(e) => handleOtpKeyDown(idx, e)}
                  className="h-12 w-full rounded-xl border border-white/15 bg-black/80 text-center font-mono-geist text-xl font-bold text-emerald-300 outline-none focus:border-emerald-400 focus:ring-2 focus:ring-emerald-500/20"
                />
              ))}
            </div>

            {error && (
              <div className="flex items-start gap-2 rounded-xl border border-red-500/30 bg-red-500/10 px-3 py-2 text-xs text-red-300">
                <AlertCircle size={15} className="mt-0.5 shrink-0 text-red-400" />
                <span>{error}</span>
              </div>
            )}

            <button
              type="button"
              disabled={submitting}
              onClick={() => void submitOtpCode()}
              className="flex h-10 w-full items-center justify-center gap-2 rounded-xl bg-emerald-400 text-sm font-semibold text-black hover:bg-emerald-300 disabled:opacity-50"
            >
              {submitting ? (
                <span className="h-4 w-4 animate-spin rounded-full border-2 border-black/30 border-t-black" />
              ) : (
                <>
                  <ShieldCheck size={16} />
                  <span>{isEn ? 'Verify 6-Digit Code' : 'Verificar Código e Entrar'}</span>
                </>
              )}
            </button>

            <div className="flex items-center justify-between text-xs pt-1">
              <button
                type="button"
                disabled={resendCooldown > 0}
                onClick={() => void handleResend()}
                className="inline-flex items-center gap-1.5 text-neutral-300 hover:text-white disabled:text-neutral-600"
              >
                <RefreshCw size={12} />
                <span>
                  {resendCooldown > 0
                    ? isEn ? `Resend in ${resendCooldown}s` : `Reenviar em ${resendCooldown}s`
                    : isEn ? 'Resend code' : 'Reenviar código'}
                </span>
              </button>

              <button
                type="button"
                onClick={() => {
                  setMode(pending.fromMode)
                  setPending(null)
                  setError(null)
                }}
                className="text-neutral-400 hover:text-white"
              >
                {isEn ? 'Back' : 'Voltar'}
              </button>
            </div>
          </div>
        )}
      </div>

      {/* Seletor de idioma PT (BR) | EN fixado no canto inferior esquerdo */}
      <div className="fixed bottom-4 left-4 z-20 animate-in fade-in-0 duration-300">
        <LanguageSwitch />
      </div>
    </div>
  )
}
