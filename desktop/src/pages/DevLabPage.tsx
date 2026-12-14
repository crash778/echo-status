import { useCallback, useEffect, useMemo, useState } from 'react'
import {
  Ban,
  Check,
  Code2,
  Copy,
  Crown,
  KeyRound,
  Mail,
  Plus,
  RefreshCw,
  Save,
  Search,
  Send,
  ShieldAlert,
  Sparkles,
  Users,
} from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'
import type { AuthUserInfo, InviteRecord, MailConfigSummary } from '@/types/echo'

interface UserEditDraft {
  username: string
  uid: string
  roles: string[]
}

const ROLE_OPTIONS = [
  { value: 'member', label: 'Membro' },
  { value: 'vip', label: 'VIP' },
  { value: 'staff', label: 'Staff' },
  { value: 'adm', label: 'ADM' },
  { value: 'dev', label: 'DEV' },
]

function normalizeRolesSelection(raw: string[], toggleValue: string): string[] {
  const val = toggleValue.toLowerCase()
  if (val === 'member') return ['member']
  const cur = new Set(raw.map((r) => r.toLowerCase()).filter((r) => r && r !== 'member'))
  if (cur.has(val)) cur.delete(val)
  else cur.add(val)
  return cur.size > 0 ? Array.from(cur) : ['member']
}

function getUserRolesList(u: AuthUserInfo): string[] {
  if (u.uid === 0 || u.isOwner) return ['dono']
  const list = Array.isArray(u.roles) && u.roles.length > 0 ? u.roles : [u.role || 'member']
  return list.map((r) => String(r || 'member').toLowerCase())
}

function roleBadgeStyle(role: string, isOwner: boolean): { label: string; cls: string } {
  const norm = (role || '').toLowerCase()
  if (isOwner || norm === 'dono') {
    return { label: 'DONO', cls: 'bg-amber-400/20 text-amber-300 border border-amber-400/35' }
  }
  if (norm === 'dev') {
    return { label: 'DEV', cls: 'bg-violet-500/20 text-violet-200 border border-violet-400/40' }
  }
  if (norm === 'adm') {
    return { label: 'ADM', cls: 'bg-rose-500/20 text-rose-200 border border-rose-400/40' }
  }
  if (norm === 'staff') {
    return { label: 'STAFF', cls: 'bg-sky-500/20 text-sky-200 border border-sky-400/40' }
  }
  if (norm === 'vip') {
    return { label: 'VIP', cls: 'bg-emerald-500/20 text-emerald-200 border border-emerald-400/40' }
  }
  return { label: 'MEMBRO', cls: 'bg-white/10 text-neutral-300 border border-white/15' }
}

export function DevLabPage() {
  const { state, lang, notify, refreshState } = useEcho()
  const isEn = lang === 'en'
  const myAuthRole = (state?.currentUser?.role || '').toLowerCase()
  const myAuthRoles = (state?.currentUser?.roles || (myAuthRole ? [myAuthRole] : [])).map((r) => r.toLowerCase())
  const actorIsRootOwner = Boolean(
    state?.isRootOwner || state?.currentUser?.uid === 0 || state?.currentUser?.isOwner,
  )
  const canAccessDev = Boolean(
    actorIsRootOwner || state?.hasDevAccess || myAuthRoles.includes('dev') || myAuthRoles.includes('dono'),
  )

  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [nextUid, setNextUid] = useState<number>(1)
  const [users, setUsers] = useState<AuthUserInfo[]>([])
  const [invites, setInvites] = useState<InviteRecord[]>([])
  const [mailCfg, setMailCfg] = useState<MailConfigSummary | null>(null)

  const [searchQuery, setSearchQuery] = useState('')
  const [swapIfTaken, setSwapIfTaken] = useState(true)
  const [drafts, setDrafts] = useState<Record<number, UserEditDraft>>({})
  const [busyUid, setBusyUid] = useState<number | null>(null)
  const [selectedUids, setSelectedUids] = useState<number[]>([])
  const [bulkRoles, setBulkRoles] = useState<string[]>(['vip'])
  const [bulkMode, setBulkMode] = useState<'set' | 'add' | 'remove'>('add')
  const [bulkBusy, setBulkBusy] = useState(false)

  // Criar Invite
  const [invLabel, setInvLabel] = useState('')
  const [invMaxUses, setInvMaxUses] = useState(1)
  const [creatingInvite, setCreatingInvite] = useState(false)
  const [copiedCode, setCopiedCode] = useState<string | null>(null)

  // E-mail & Mensagem de Verificacao
  const [showMailPanel, setShowMailPanel] = useState(false)
  const [mailMode, setMailMode] = useState('smtp')
  const [fromEmail, setFromEmail] = useState('')
  const [smtpHost, setSmtpHost] = useState('smtp.gmail.com')
  const [smtpPort, setSmtpPort] = useState(465)
  const [smtpUser, setSmtpUser] = useState('')
  const [smtpPass, setSmtpPass] = useState('')
  const [resendKey, setResendKey] = useState('')
  const [tplSubject, setTplSubject] = useState('')
  const [tplTitle, setTplTitle] = useState('')
  const [tplMessage, setTplMessage] = useState('')
  const [tplWelcomeText, setTplWelcomeText] = useState('')
  const [welcomeOnlyMail, setWelcomeOnlyMail] = useState(true)
  const [savingMail, setSavingMail] = useState(false)
  const [testEmailTo, setTestEmailTo] = useState('')

  const syncDraftsFromUsers = (list: AuthUserInfo[]) => {
    const nextDrafts: Record<number, UserEditDraft> = {}
    for (const u of list) {
      nextDrafts[u.uid] = {
        username: u.username,
        uid: String(u.uid),
        roles: getUserRolesList(u),
      }
    }
    setDrafts(nextDrafts)
  }

  const loadOverview = useCallback(async () => {
    if (!canAccessDev) {
      setLoading(false)
      return
    }
    setError(null)
    try {
      const res = await api.getAdminOverview()
      if (!res.ok || !res.data.ok) {
        setError(res.data?.error || (isEn ? 'Unable to load admin overview.' : 'Não foi possível carregar dados administrativos.'))
        return
      }
      const uList = res.data.users ?? []
      setUsers(uList)
      syncDraftsFromUsers(uList)
      setInvites(res.data.invites ?? [])
      setNextUid(res.data.nextUid ?? 1)
      if (res.data.mail) {
        setMailCfg(res.data.mail)
        setMailMode(res.data.mail.mode === 'unconfigured' ? 'smtp' : (res.data.mail.mode || 'smtp'))
        setWelcomeOnlyMail(Boolean(res.data.mail.welcomeOnly))
        setFromEmail(res.data.mail.fromEmail || '')
        setSmtpHost(res.data.mail.smtpHost || 'smtp.gmail.com')
        setSmtpPort(res.data.mail.smtpPort || 465)
        setSmtpUser(res.data.mail.smtpUser || '')
        setTplSubject(res.data.mail.template?.subject || '')
        setTplTitle(res.data.mail.template?.greetingTitle || '')
        setTplMessage(res.data.mail.template?.messageText || '')
        setTplWelcomeText(res.data.mail.template?.welcomeText || '')
      }
      } finally {
      setLoading(false)
    }
  }, [canAccessDev, isEn])

  useEffect(() => {
    void loadOverview()
  }, [loadOverview])

  const filteredUsers = useMemo(() => {
    const q = searchQuery.trim().toLowerCase()
    if (!q) return users
    return users.filter(
      (u) =>
        u.username.toLowerCase().includes(q) ||
        u.email.toLowerCase().includes(q) ||
        String(u.uid) === q ||
        `#${u.uid}` === q,
    )
  }, [searchQuery, users])

  const copyText = async (text: string) => {
    try {
      if (window.electronAPI?.clipboard?.writeText) {
        await window.electronAPI.clipboard.writeText(text)
      } else {
        await navigator.clipboard.writeText(text)
      }
      setCopiedCode(text)
      notify(isEn ? 'Invite copied!' : 'Invite copiado!', 'ok')
      window.setTimeout(() => setCopiedCode(null), 1800)
    } catch {
      notify(isEn ? 'Clipboard unavailable.' : 'Área de transferência indisponível.', 'error')
    }
  }

  const handleCreateInvite = async (e: React.FormEvent) => {
    e.preventDefault()
    if (creatingInvite) return
    setCreatingInvite(true)
    try {
      const res = await api.createAdminInvite(invLabel.trim(), invMaxUses)
      if (res.ok && res.data.invite) {
        setInvites((prev) => [res.data.invite!, ...prev])
        setInvLabel('')
        await copyText(res.data.invite.code)
      } else {
        notify(res.data?.error || (isEn ? 'Failed to create invite.' : 'Falha ao criar invite.'), 'error')
      }
    } finally {
      setCreatingInvite(false)
    }
  }

  const handleRevokeInvite = async (code: string) => {
    const res = await api.revokeAdminInvite(code)
    if (res.ok) {
      setInvites((prev) => prev.map((inv) => (inv.code === code ? { ...inv, revoked: true } : inv)))
      notify(isEn ? 'Invite revoked.' : 'Invite revogado.', 'info')
    } else {
      notify(res.data?.error || (isEn ? 'Failed to revoke invite.' : 'Erro ao revogar invite.'), 'error')
    }
  }

  const handleSaveUser = async (targetUid: number) => {
    const draft = drafts[targetUid]
    if (!draft) return
    const cleanName = draft.username.trim()
    const desiredUid = Number(draft.uid.trim())
    if (!cleanName) {
      notify(isEn ? 'Username cannot be empty.' : 'O nome não pode ficar vazio.', 'error')
      return
    }
    if (!Number.isInteger(desiredUid) || desiredUid < 0) {
      notify(isEn ? 'Invalid UID.' : 'UID inválido (use número >= 0).', 'error')
      return
    }
    setBusyUid(targetUid)
    try {
      const targetUser = users.find((x) => x.uid === targetUid)
      const isTargetOwner = targetUid === 0 || Boolean(targetUser?.isOwner)
      const res = await api.updateAdminUser({
        targetUid,
        newUid: desiredUid,
        newUsername: cleanName,
        ...(isTargetOwner ? {} : { newRoles: draft.roles }),
        swapIfTaken,
      })
      if (res.ok && res.data.users) {
        setUsers(res.data.users)
        syncDraftsFromUsers(res.data.users)
        await refreshState()
        notify(isEn ? `Updated UID #${desiredUid} (${cleanName})!` : `Usuário atualizado: UID #${desiredUid} (${cleanName})!`, 'ok')
      } else {
        notify(res.data?.error || (isEn ? 'Failed to update user.' : 'Falha ao atualizar usuário.'), 'error')
      }
    } finally {
      setBusyUid(null)
    }
  }

  const selectableFilteredUids = useMemo(
    () => filteredUsers.filter((u) => u.uid !== 0 && !u.isOwner).map((u) => u.uid),
    [filteredUsers],
  )

  const toggleSelectUser = (uid: number) => {
    setSelectedUids((prev) => (prev.includes(uid) ? prev.filter((x) => x !== uid) : [...prev, uid]))
  }

  const toggleSelectAllVisible = () => {
    if (selectableFilteredUids.length === 0) return
    const allSelected = selectableFilteredUids.every((uid) => selectedUids.includes(uid))
    if (allSelected) {
      setSelectedUids((prev) => prev.filter((uid) => !selectableFilteredUids.includes(uid)))
    } else {
      setSelectedUids((prev) => Array.from(new Set([...prev, ...selectableFilteredUids])))
    }
  }

  const handleBulkApplyRoles = async () => {
    if (selectedUids.length === 0) {
      notify(isEn ? 'Select at least 1 user first.' : 'Selecione pelo menos 1 usuário acima ou nos cards.', 'error')
      return
    }
    if (bulkRoles.length === 0) {
      notify(isEn ? 'Pick at least 1 role.' : 'Escolha pelo menos 1 cargo.', 'error')
      return
    }
    setBulkBusy(true)
    try {
      const res = await api.bulkUpdateAdminRoles({
        targetUids: selectedUids,
        roles: bulkRoles,
        mode: bulkMode,
      })
      if (res.ok && res.data.users) {
        setUsers(res.data.users)
        syncDraftsFromUsers(res.data.users)
        await refreshState()
        const count = res.data.updatedCount ?? selectedUids.length
        notify(
          isEn ? `Updated roles for ${count} user(s)!` : `Cargos aplicados em ${count} usuário(s) de uma vez!`,
          'ok',
        )
      } else {
        notify(res.data?.error || (isEn ? 'Bulk role update failed.' : 'Falha ao aplicar cargos em lote.'), 'error')
      }
    } finally {
      setBulkBusy(false)
    }
  }

  const handleResetHwid = async (u: AuthUserInfo) => {
    setBusyUid(u.uid)
    try {
      const res = await api.updateAdminUser({ targetUid: u.uid, revokeHwid: true })
      if (res.ok && res.data.users) {
        setUsers(res.data.users)
        syncDraftsFromUsers(res.data.users)
        notify(
          isEn
            ? `HWID cleared for ${u.username}. Next login requires email verification.`
            : `HWID de ${u.username} resetado: próximo login exigirá código de 6 dígitos no e-mail.`,
          'info',
        )
      } else {
        notify(res.data?.error || 'Erro ao resetar HWID.', 'error')
      }
    } finally {
      setBusyUid(null)
    }
  }

  const handleSaveMail = async () => {
    setSavingMail(true)
    try {
      const effectiveMode =
        mailCfg?.configured || smtpUser.trim() || resendKey.trim() || mailMode === 'mailbox'
          ? mailMode
          : 'unconfigured'
      const res = await api.updateAdminMailSettings({
        mode: effectiveMode,
        welcomeOnly: welcomeOnlyMail,
        fromEmail: fromEmail.trim(),
        smtpHost: smtpHost.trim(),
        smtpPort: Number(smtpPort) || 465,
        smtpSecure: Number(smtpPort) === 465,
        smtpStartTls: Number(smtpPort) === 587,
        smtpUser: smtpUser.trim(),
        ...(smtpPass ? { smtpPass } : {}),
        ...(resendKey ? { resendApiKey: resendKey } : {}),
        template: {
          subject: tplSubject,
          greetingTitle: tplTitle,
          messageText: tplMessage,
          welcomeText: tplWelcomeText,
        },
      })
      if (res.ok && res.data.mail) {
        setMailCfg(res.data.mail)
        setSmtpPass('')
        setResendKey('')
        notify(isEn ? 'Email configuration saved!' : 'Configuração e mensagem de e-mail salvas!', 'ok')
      } else {
        notify(res.data?.error || 'Erro ao salvar configuração de e-mail.', 'error')
      }
    } finally {
      setSavingMail(false)
    }
  }

  const handleSendTestMail = async () => {
    const target = testEmailTo.trim() || state?.currentUser?.email || ''
    if (!target) {
      notify(isEn ? 'Enter destination email.' : 'Informe o e-mail de destino para teste.', 'error')
      return
    }
    const res = await api.sendAdminTestEmail(target)
    if (res.ok) {
      notify(isEn ? `Test email sent to ${target}!` : `E-mail de teste enviado para ${target}!`, 'ok')
    } else {
      notify(res.data?.error || 'Falha ao enviar e-mail de teste.', 'error')
    }
  }

  if (!canAccessDev) {
    return (
      <div className="echo-card rounded-2xl border-red-500/40 p-6 text-center space-y-2">
        <ShieldAlert size={24} className="mx-auto text-red-400" />
        <h1 className="text-base font-bold text-white">
          {isEn ? 'DEV Panel Restricted' : 'Painel DEV Restrito'}
        </h1>
        <p className="text-xs text-neutral-400">
          {isEn
            ? 'Only the Owner (UID #0) or accounts with the DEV role can access this category.'
            : 'Apenas o Dono (UID #0) ou contas com cargo DEV conseguem visualizar e usar esta categoria.'}
        </p>
      </div>
    )
  }

  return (
    <div className="space-y-5">
      {/* Cabeçalho DEV Admin */}
      <section className="echo-card rounded-2xl border-violet-500/40 p-5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <Code2 size={18} className="text-violet-400" />
              <h1 className="text-lg font-bold text-white">
                {isEn ? 'DEV Panel · Users, Roles, UIDs & Invites' : 'Painel DEV · Usuários, Cargos, UIDs & Invites'}
              </h1>
              <span className="inline-flex items-center gap-1 rounded-full border border-violet-400/50 bg-violet-500/20 px-2.5 py-0.5 text-[10px] font-bold text-violet-200">
                <Sparkles size={10} />
                <span>{state?.buildChannel || 'DEV'}</span>
              </span>
              {state?.currentUser && (
                <span className="inline-flex items-center gap-1 rounded-full border border-amber-400/50 bg-amber-500/15 px-2.5 py-0.5 font-mono-geist text-[10px] font-bold text-amber-200">
                  <Crown size={10} />
                  <span>UID #{state.currentUser.uid} · {state.currentUser.username}</span>
                </span>
              )}
            </div>
            <p className="mt-1 text-xs text-neutral-400">
              {isEn
                ? 'Exclusive to Owner (UID #0) and DEV role: rename users, assign roles, change UIDs, generate 48-char invites and manage email.'
                : 'Visível apenas para Dono (UID #0) e cargo DEV: troque nomes, coloque cargos nas pessoas, mude UIDs, gere invites e configure e-mails.'}
            </p>
          </div>

          <button
            type="button"
            onClick={() => void loadOverview()}
            className="inline-flex items-center gap-1.5 rounded-xl border border-violet-400/45 bg-violet-500/20 px-3.5 py-2 text-xs font-semibold text-violet-100 hover:bg-violet-500/30"
          >
            <RefreshCw size={13} className={loading ? 'animate-spin' : ''} />
            <span>{isEn ? 'Refresh' : 'Atualizar Lista'}</span>
          </button>
        </div>

        <div className="mt-4 grid grid-cols-3 gap-2.5 text-xs">
          <div className="rounded-xl border border-white/10 bg-black/50 p-3">
            <div className="text-[10px] text-neutral-400">{isEn ? 'Registered Users' : 'Usuários Registrados'}</div>
            <div className="mt-0.5 font-mono-geist text-base font-bold text-white">{users.length}</div>
          </div>
          <div className="rounded-xl border border-white/10 bg-black/50 p-3">
            <div className="text-[10px] text-neutral-400">{isEn ? 'Next Auto UID' : 'Próximo UID Automático'}</div>
            <div className="mt-0.5 font-mono-geist text-base font-bold text-emerald-300">#{nextUid}</div>
          </div>
          <div className="rounded-xl border border-white/10 bg-black/50 p-3">
            <div className="text-[10px] text-neutral-400">{isEn ? 'Active Invites' : 'Invites Disponíveis'}</div>
            <div className="mt-0.5 font-mono-geist text-base font-bold text-violet-300">
              {invites.filter((i) => !i.revoked && i.usedCount < i.maxUses).length}
            </div>
          </div>
        </div>
      </section>

      {error && (
        <div className="flex items-start gap-2 rounded-2xl border border-red-500/40 bg-red-500/10 p-4 text-xs text-red-200">
          <ShieldAlert size={16} className="shrink-0 mt-0.5 text-red-400" />
          <span>{error}</span>
        </div>
      )}

      {/* SEÇÃO 1: GERENCIAR USUÁRIOS (TROCAR NOME E TROCAR UID) */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <Users size={16} className="text-violet-400" />
            <h2 className="text-sm font-semibold text-white">
              {isEn ? 'Users · Edit Name, Role & UID' : 'Usuários · Trocar Nome, Cargo e UID'}
            </h2>
          </div>

          <div className="flex flex-wrap items-center gap-3">
            <label className="flex items-center gap-2 text-xs text-neutral-300 cursor-pointer">
              <input
                type="checkbox"
                checked={swapIfTaken}
                onChange={(e) => setSwapIfTaken(e.target.checked)}
                className="h-3.5 w-3.5 accent-violet-500"
              />
              <span>{isEn ? 'Swap if UID taken' : 'Trocar posição se UID já ocupado'}</span>
            </label>

            <div className="relative">
              <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-neutral-500" />
              <input
                type="text"
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                placeholder={isEn ? 'Search UID, name...' : 'Buscar UID, nome...'}
                className="h-8 rounded-xl border border-white/10 bg-black/70 pl-8 pr-3 text-xs text-white placeholder:text-neutral-600 outline-none focus:border-violet-400/60"
              />
            </div>
          </div>
        </div>

        {/* Barra em Lote: Colocar Vários Cargos de 1 Vez */}
        {users.some((u) => u.uid !== 0 && !u.isOwner) && (
          <div className="rounded-xl border border-violet-500/30 bg-violet-500/[0.07] p-3 space-y-2.5">
            <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
              <div className="flex items-center gap-2">
                <button
                  type="button"
                  onClick={toggleSelectAllVisible}
                  className="rounded-lg border border-white/15 bg-black/60 px-2.5 py-1 text-[11px] font-semibold text-neutral-200 hover:bg-white/10"
                >
                  {selectableFilteredUids.length > 0 &&
                  selectableFilteredUids.every((uid) => selectedUids.includes(uid))
                    ? isEn ? 'Unselect All' : 'Desmarcar Todos'
                    : isEn ? `Select All (${selectableFilteredUids.length})` : `Selecionar Todos (${selectableFilteredUids.length})`}
                </button>
                <span className="font-semibold text-violet-200">
                  {selectedUids.length}{' '}
                  {isEn ? 'selected' : selectedUids.length === 1 ? 'selecionado' : 'selecionados'}
                </span>
              </div>

              <div className="flex flex-wrap items-center gap-1.5 text-[11px]">
                {(
                  [
                    ['add', isEn ? 'Add roles' : 'Adicionar'],
                    ['set', isEn ? 'Replace roles' : 'Substituir'],
                    ['remove', isEn ? 'Remove roles' : 'Remover'],
                  ] as const
                ).map(([mVal, mLabel]) => (
                  <button
                    key={mVal}
                    type="button"
                    onClick={() => setBulkMode(mVal)}
                    className={`rounded-lg border px-2 py-1 font-medium ${
                      bulkMode === mVal
                        ? 'border-violet-400/60 bg-violet-500/25 text-white'
                        : 'border-white/10 bg-black/50 text-neutral-400 hover:text-white'
                    }`}
                  >
                    {mLabel}
                  </button>
                ))}
              </div>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex flex-wrap items-center gap-1.5">
                {ROLE_OPTIONS.map((opt) => {
                  const disabledOpt = opt.value === 'dev' && !actorIsRootOwner
                  const active = bulkRoles.includes(opt.value)
                  return (
                    <button
                      key={opt.value}
                      type="button"
                      disabled={disabledOpt}
                      onClick={() => setBulkRoles((prev) => normalizeRolesSelection(prev, opt.value))}
                      className={`inline-flex items-center gap-1 rounded-lg border px-2.5 py-1 text-[11px] font-semibold transition-colors disabled:opacity-40 ${
                        active
                          ? 'border-emerald-400/60 bg-emerald-500/25 text-emerald-100'
                          : 'border-white/10 bg-black/60 text-neutral-400 hover:text-white'
                      }`}
                    >
                      {active && <Check size={11} />}
                      <span>{opt.label}</span>
                    </button>
                  )
                })}
              </div>

              <button
                type="button"
                disabled={bulkBusy || selectedUids.length === 0}
                onClick={() => void handleBulkApplyRoles()}
                className="inline-flex h-8 items-center gap-1.5 rounded-lg bg-violet-500 px-3 text-xs font-bold text-white hover:bg-violet-400 disabled:opacity-45"
              >
                <Users size={13} />
                <span>
                  {bulkBusy
                    ? '...'
                    : isEn
                      ? `Apply to ${selectedUids.length} selected`
                      : `Aplicar cargos nos ${selectedUids.length} selecionados`}
                </span>
              </button>
            </div>
          </div>
        )}

        <div className="space-y-2.5">
          {filteredUsers.map((u) => {
            const userRoles = getUserRolesList(u)
            const draft = drafts[u.uid] || { username: u.username, uid: String(u.uid), roles: userRoles }
            const isSaving = busyUid === u.uid
            const isOwner = u.uid === 0 || u.isOwner
            const isChecked = selectedUids.includes(u.uid)
            const roleSelectDisabled = isOwner || (!actorIsRootOwner && userRoles.includes('dev'))
            return (
              <div
                key={u.uid}
                className={`rounded-xl border p-3.5 space-y-2.5 ${
                  isOwner
                    ? 'border-amber-400/35 bg-amber-500/[0.06]'
                    : isChecked
                      ? 'border-violet-400/55 bg-violet-500/[0.08]'
                      : 'border-white/10 bg-black/50'
                }`}
              >
                <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
                  <div className="flex flex-wrap items-center gap-2">
                    {!isOwner && (
                      <input
                        type="checkbox"
                        checked={isChecked}
                        onChange={() => toggleSelectUser(u.uid)}
                        className="h-3.5 w-3.5 cursor-pointer accent-violet-500"
                        title={isEn ? 'Select for bulk role update' : 'Selecionar para aplicar cargos em lote'}
                      />
                    )}
                    <span
                      className={`rounded-lg px-2 py-0.5 font-mono-geist text-[11px] font-bold ${
                        isOwner
                          ? 'border border-amber-400/50 bg-amber-500/20 text-amber-200'
                          : 'border border-violet-400/40 bg-violet-500/15 text-violet-200'
                      }`}
                    >
                      UID #{u.uid}
                    </span>
                    <span className="font-semibold text-white">{u.username}</span>
                    <span className="text-[11px] text-neutral-400">{u.email}</span>
                    {userRoles.map((rItem) => {
                      const b = roleBadgeStyle(rItem, isOwner)
                      return (
                        <span key={rItem} className={`rounded px-1.5 py-0.5 text-[9px] font-bold ${b.cls}`}>
                          {b.label}
                        </span>
                      )
                    })}
                    {u.isVerified && (
                      <span className="rounded bg-emerald-500/15 px-1.5 py-0.5 text-[9px] font-semibold text-emerald-300">
                        Verificado
                      </span>
                    )}
                  </div>
                  <div className="font-mono-geist text-[10px] text-neutral-500">
                    {u.hasTrustedHwid ? `HWID: ${u.trustedHwidPreview}` : 'HWID: pendente de e-mail'}
                  </div>
                </div>

                <div className="grid grid-cols-1 gap-2 sm:grid-cols-12 items-end">
                  <div className="sm:col-span-3">
                    <label className="mb-1 block text-[10px] text-neutral-400">
                      {isEn ? 'Username' : 'Nome do usuário'}
                    </label>
                    <input
                      type="text"
                      disabled={isOwner && !actorIsRootOwner}
                      value={draft.username}
                      onChange={(e) =>
                        setDrafts((prev) => ({
                          ...prev,
                          [u.uid]: { ...draft, username: e.target.value },
                        }))
                      }
                      className="h-8 w-full rounded-lg border border-white/10 bg-black/80 px-2.5 text-xs text-white outline-none focus:border-violet-400/60 disabled:opacity-50"
                    />
                  </div>

                  <div className="sm:col-span-4">
                    <label className="mb-1 block text-[10px] text-neutral-400">
                      {isEn ? 'Roles (select 1 or multiple)' : 'Cargos (selecione 1 ou vários)'}
                    </label>
                    {isOwner ? (
                      <div className="flex h-8 items-center rounded-lg border border-amber-400/30 bg-black/60 px-2.5 text-xs font-semibold text-amber-300">
                        Dono (UID 0)
                      </div>
                    ) : (
                      <div className="flex flex-wrap items-center gap-1">
                        {ROLE_OPTIONS.map((opt) => {
                          const active = draft.roles.includes(opt.value)
                          const disabledOpt =
                            roleSelectDisabled || (opt.value === 'dev' && !actorIsRootOwner)
                          return (
                            <button
                              key={opt.value}
                              type="button"
                              disabled={disabledOpt}
                              onClick={() =>
                                setDrafts((prev) => ({
                                  ...prev,
                                  [u.uid]: {
                                    ...draft,
                                    roles: normalizeRolesSelection(draft.roles, opt.value),
                                  },
                                }))
                              }
                              className={`rounded-md border px-2 py-1 text-[10px] font-semibold transition-colors disabled:opacity-40 ${
                                active
                                  ? 'border-violet-400/65 bg-violet-500/25 text-white'
                                  : 'border-white/10 bg-black/75 text-neutral-400 hover:text-white'
                              }`}
                            >
                              {opt.label}
                            </button>
                          )
                        })}
                      </div>
                    )}
                  </div>

                  <div className="sm:col-span-1">
                    <label className="mb-1 block text-[10px] text-neutral-400">UID</label>
                    <input
                      type="number"
                      min={0}
                      disabled={isOwner}
                      value={draft.uid}
                      onChange={(e) =>
                        setDrafts((prev) => ({
                          ...prev,
                          [u.uid]: { ...draft, uid: e.target.value },
                        }))
                      }
                      className="h-8 w-full rounded-lg border border-white/10 bg-black/80 px-2 font-mono-geist text-xs text-violet-200 outline-none focus:border-violet-400/60 disabled:opacity-50"
                    />
                  </div>

                  <div className="sm:col-span-4 flex flex-wrap items-center gap-2">
                    <button
                      type="button"
                      disabled={isSaving || (isOwner && !actorIsRootOwner)}
                      onClick={() => void handleSaveUser(u.uid)}
                      className="inline-flex h-8 flex-1 items-center justify-center gap-1.5 rounded-lg bg-white px-3 text-xs font-semibold text-black hover:bg-neutral-200 disabled:opacity-50"
                    >
                      <Save size={12} />
                      <span>{isSaving ? '...' : isEn ? 'Save' : 'Salvar'}</span>
                    </button>
                    {!isOwner && (
                      <button
                        type="button"
                        disabled={isSaving}
                        onClick={() => void handleResetHwid(u)}
                        className="inline-flex h-8 items-center justify-center rounded-lg border border-amber-400/40 bg-amber-500/15 px-2.5 text-[11px] font-semibold text-amber-200 hover:bg-amber-500/25 disabled:opacity-50"
                      >
                        Resetar HWID
                      </button>
                    )}
                  </div>
                </div>
              </div>
            )
          })}
          {!loading && filteredUsers.length === 0 && (
            <div className="rounded-xl border border-dashed border-white/10 p-6 text-center text-xs text-neutral-500">
              {isEn ? 'No users found.' : 'Nenhum usuário encontrado.'}
            </div>
          )}
        </div>
      </section>

      {/* SEÇÃO 2: CRIAR E GERENCIAR INVITES */}
      <section className="echo-card rounded-2xl p-5 space-y-4">
        <div className="flex items-center gap-2">
          <KeyRound size={16} className="text-emerald-400" />
          <h2 className="text-sm font-semibold text-white">
            {isEn ? 'Invites Generator (48-char random hex)' : 'Gerador de Invites (48 caracteres hex)'}
          </h2>
        </div>

        <form onSubmit={handleCreateInvite} className="grid grid-cols-1 gap-2.5 sm:grid-cols-12 items-end">
          <div className="sm:col-span-6">
            <label className="mb-1 block text-xs text-neutral-400">
              {isEn ? 'Group / Note (optional)' : 'Nome/Nota do invite (opcional)'}
            </label>
            <input
              type="text"
              value={invLabel}
              onChange={(e) => setInvLabel(e.target.value)}
              placeholder={isEn ? 'e.g. Friends group #1' : 'Ex: Grupo amigos / VIP'}
              className="h-9 w-full rounded-xl border border-white/10 bg-black/75 px-3 text-xs text-white outline-none focus:border-emerald-400/50"
            />
          </div>
          <div className="sm:col-span-2">
            <label className="mb-1 block text-xs text-neutral-400">
              {isEn ? 'Max Uses' : 'Máx. usos'}
            </label>
            <input
              type="number"
              min={1}
              max={1000}
              value={invMaxUses}
              onChange={(e) => setInvMaxUses(Math.max(1, Number(e.target.value) || 1))}
              className="h-9 w-full rounded-xl border border-white/10 bg-black/75 px-3 font-mono-geist text-xs text-white outline-none focus:border-emerald-400/50"
            />
          </div>
          <div className="sm:col-span-4">
            <button
              type="submit"
              disabled={creatingInvite}
              className="flex h-9 w-full items-center justify-center gap-1.5 rounded-xl bg-emerald-400 px-4 text-xs font-semibold text-black hover:bg-emerald-300 disabled:opacity-50"
            >
              <Plus size={14} />
              <span>{creatingInvite ? '...' : isEn ? 'Create & Copy Invite' : 'Criar e Copiar Invite'}</span>
            </button>
          </div>
        </form>

        <div className="space-y-2">
          {invites.map((inv) => {
            const exhausted = inv.usedCount >= inv.maxUses
            const isCopied = copiedCode === inv.code
            return (
              <div
                key={inv.code}
                className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-white/10 bg-black/55 px-3 py-2.5 text-xs"
              >
                <div className="min-w-0 flex-1 space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <code className="font-mono-geist text-[11px] text-emerald-300 break-all">
                      {inv.code}
                    </code>
                    {inv.label && (
                      <span className="rounded bg-white/10 px-1.5 py-0.5 text-[10px] text-neutral-200">
                        {inv.label}
                      </span>
                    )}
                    <span
                      className={`rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                        inv.revoked
                          ? 'bg-red-500/15 text-red-300 border border-red-500/30'
                          : exhausted
                            ? 'bg-neutral-500/15 text-neutral-400 border border-white/10'
                            : 'bg-emerald-500/15 text-emerald-300 border border-emerald-500/30'
                      }`}
                    >
                      {inv.revoked ? 'Revogado' : `${inv.usedCount}/${inv.maxUses} usos`}
                    </span>
                    {inv.usedByUids?.length > 0 && (
                      <span className="font-mono-geist text-[10px] text-neutral-400">
                        UIDs: {inv.usedByUids.map((id) => `#${id}`).join(', ')}
                      </span>
                    )}
                  </div>
                </div>

                <div className="flex items-center gap-1.5 shrink-0">
                  <button
                    type="button"
                    onClick={() => void copyText(inv.code)}
                    className="inline-flex items-center gap-1 rounded-lg border border-white/15 bg-white/5 px-2.5 py-1.5 text-[11px] text-white hover:bg-white/10"
                  >
                    {isCopied ? <Check size={12} className="text-emerald-400" /> : <Copy size={12} />}
                    <span>{isCopied ? 'Copiado' : 'Copiar'}</span>
                  </button>
                  {!inv.revoked && (
                    <button
                      type="button"
                      onClick={() => void handleRevokeInvite(inv.code)}
                      className="inline-flex items-center gap-1 rounded-lg border border-red-500/35 bg-red-500/15 px-2.5 py-1.5 text-[11px] text-red-300 hover:bg-red-500/25"
                    >
                      <Ban size={12} />
                      <span>Revogar</span>
                    </button>
                  )}
                </div>
              </div>
            )
          })}
          {!loading && invites.length === 0 && (
            <div className="rounded-xl border border-dashed border-white/10 p-5 text-center text-xs text-neutral-500">
              {isEn ? 'No invites created yet.' : 'Nenhum invite criado ainda. Crie o primeiro acima.'}
            </div>
          )}
        </div>
      </section>

      {/* SEÇÃO 3: MENSAGEM DE BOAS-VINDAS & E-MAIL OPCIONAL */}
      <section className="echo-card rounded-2xl p-5 space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <Mail size={16} className="text-emerald-400" />
            <div>
              <h2 className="text-sm font-semibold text-white">
                {isEn ? 'Welcome Message & Optional Email' : 'Mensagem de Boas-vindas & E-mail (Opcional)'}
              </h2>
              <p className="text-[11px] text-neutral-400">
                {mailCfg?.configured && !welcomeOnlyMail
                  ? `Modo com código 6 dígitos ativo: ${mailCfg.mode.toUpperCase()} (${mailCfg.fromEmail || mailCfg.smtpUser})`
                  : isEn
                    ? 'Direct registration active (no 6-digit code needed).'
                    : 'Cadastro direto ativo (sem necessidade de código de 6 dígitos).'}
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={() => setShowMailPanel((v) => !v)}
            className="rounded-xl border border-white/15 bg-white/5 px-3 py-1.5 text-xs font-medium text-neutral-200 hover:bg-white/10"
          >
            {showMailPanel
              ? isEn ? 'Hide SMTP' : 'Ocultar SMTP'
              : isEn ? 'SMTP / Resend (Optional)' : 'SMTP / Resend (Opcional)'}
          </button>
        </div>

        <div className="space-y-3 pt-2 border-t border-white/10 text-xs">
          <label className="block space-y-1">
            <span className="text-neutral-400">
              {isEn ? 'Welcome message shown after registration' : 'Mensagem de boas-vindas ao registrar'}
            </span>
            <textarea
              rows={2}
              value={tplWelcomeText}
              onChange={(e) => setTplWelcomeText(e.target.value)}
              placeholder="Boas-vindas ao EchoStatus! Caso queira saber alguma coisa, pergunte para o dono no Discord: crashvh."
              className="w-full rounded-xl border border-white/10 bg-black/80 p-2.5 text-white outline-none"
            />
          </label>

          <div className="flex flex-wrap items-center justify-between gap-2">
            <label className="flex items-center gap-2 text-xs text-neutral-300 cursor-pointer">
              <input
                type="checkbox"
                checked={welcomeOnlyMail}
                onChange={(e) => setWelcomeOnlyMail(e.target.checked)}
                className="h-3.5 w-3.5 accent-emerald-500"
              />
              <span>
                {isEn
                  ? 'Welcome only (enter directly without 6-digit email code)'
                  : 'Entrar direto sem exigir código de 6 dígitos'}
              </span>
            </label>

            <button
              type="button"
              disabled={savingMail}
              onClick={() => void handleSaveMail()}
              className="inline-flex h-8 items-center gap-1.5 rounded-xl bg-white px-4 text-xs font-semibold text-black hover:bg-neutral-200 disabled:opacity-50"
            >
              <Save size={12} />
              <span>{savingMail ? 'Salvando...' : 'Salvar Mensagem'}</span>
            </button>
          </div>
        </div>

        {showMailPanel && (
          <div className="space-y-3 pt-3 border-t border-white/10">
            <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-3 text-xs">
              <label className="space-y-1">
                <span className="text-neutral-400">Provedor de E-mail</span>
                <select
                  value={mailMode}
                  onChange={(e) => setMailMode(e.target.value)}
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-2.5 text-white outline-none"
                >
                  <option value="smtp">SMTP (Gmail / Outlook / Host)</option>
                  <option value="resend">Resend HTTP API</option>
                  <option value="mailbox">Mailbox Teste Local</option>
                </select>
              </label>

              <label className="space-y-1 sm:col-span-2">
                <span className="text-neutral-400">Remetente (From)</span>
                <input
                  type="text"
                  value={fromEmail}
                  onChange={(e) => setFromEmail(e.target.value)}
                  placeholder="EchoStatus <seuemail@gmail.com>"
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-3 text-white outline-none"
                />
              </label>
            </div>

            {mailMode === 'smtp' && (
              <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-4 text-xs">
                <label className="space-y-1 sm:col-span-2">
                  <span className="text-neutral-400">SMTP Host</span>
                  <input
                    type="text"
                    value={smtpHost}
                    onChange={(e) => setSmtpHost(e.target.value)}
                    className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-3 text-white outline-none"
                  />
                </label>
                <label className="space-y-1">
                  <span className="text-neutral-400">Porta (465 SSL / 587 TLS)</span>
                  <input
                    type="number"
                    value={smtpPort}
                    onChange={(e) => setSmtpPort(Number(e.target.value) || 465)}
                    className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-3 text-white outline-none"
                  />
                </label>
                <label className="space-y-1">
                  <span className="text-neutral-400">Usuário SMTP</span>
                  <input
                    type="text"
                    value={smtpUser}
                    onChange={(e) => setSmtpUser(e.target.value)}
                    placeholder="seuemail@gmail.com"
                    className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-3 text-white outline-none"
                  />
                </label>
                <label className="space-y-1 sm:col-span-4">
                  <span className="text-neutral-400">
                    Senha de App SMTP {mailCfg?.hasSmtpPass ? '(já configurada — digite para trocar)' : ''}
                  </span>
                  <input
                    type="password"
                    value={smtpPass}
                    onChange={(e) => setSmtpPass(e.target.value)}
                    placeholder="Senha de App de 16 dígitos (Gmail)"
                    className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-3 text-white outline-none"
                  />
                </label>
              </div>
            )}

            {mailMode === 'resend' && (
              <label className="block space-y-1 text-xs">
                <span className="text-neutral-400">
                  Resend API Key {mailCfg?.hasResendKey ? '(já configurada — digite para trocar)' : ''}
                </span>
                <input
                  type="password"
                  value={resendKey}
                  onChange={(e) => setResendKey(e.target.value)}
                  placeholder="re_..."
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-3 text-white outline-none"
                />
              </label>
            )}

            <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 text-xs">
              <label className="space-y-1">
                <span className="text-neutral-400">Assunto do e-mail (use {'{{CODE}}'})</span>
                <input
                  type="text"
                  value={tplSubject}
                  onChange={(e) => setTplSubject(e.target.value)}
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-3 text-white outline-none"
                />
              </label>
              <label className="space-y-1">
                <span className="text-neutral-400">Título do e-mail</span>
                <input
                  type="text"
                  value={tplTitle}
                  onChange={(e) => setTplTitle(e.target.value)}
                  className="h-9 w-full rounded-xl border border-white/10 bg-black/80 px-3 text-white outline-none"
                />
              </label>
              <label className="space-y-1 sm:col-span-2">
                <span className="text-neutral-400">Texto extra para código de 6 dígitos</span>
                <textarea
                  rows={2}
                  value={tplMessage}
                  onChange={(e) => setTplMessage(e.target.value)}
                  className="w-full rounded-xl border border-white/10 bg-black/80 p-2.5 text-white outline-none"
                />
              </label>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
              <div className="flex items-center gap-2">
                <input
                  type="email"
                  value={testEmailTo}
                  onChange={(e) => setTestEmailTo(e.target.value)}
                  placeholder="E-mail destino para testar..."
                  className="h-8 rounded-xl border border-white/10 bg-black/80 px-3 text-xs text-white outline-none"
                />
                <button
                  type="button"
                  onClick={() => void handleSendTestMail()}
                  className="inline-flex h-8 items-center gap-1.5 rounded-xl border border-emerald-400/45 bg-emerald-500/15 px-3 text-xs font-semibold text-emerald-200 hover:bg-emerald-500/25"
                >
                  <Send size={12} />
                  <span>Testar E-mail</span>
                </button>
              </div>

              <button
                type="button"
                disabled={savingMail}
                onClick={() => void handleSaveMail()}
                className="inline-flex h-8 items-center gap-1.5 rounded-xl bg-white px-4 text-xs font-semibold text-black hover:bg-neutral-200 disabled:opacity-50"
              >
                <Save size={12} />
                <span>{savingMail ? 'Salvando...' : 'Salvar SMTP / E-mail'}</span>
              </button>
            </div>
          </div>
        )}
      </section>
    </div>
  )
}
