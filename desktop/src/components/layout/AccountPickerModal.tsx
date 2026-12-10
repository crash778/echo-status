import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Check, Plus, UserCheck, Users, X } from 'lucide-react'
import { api } from '@/lib/api'
import { useEcho } from '@/context/EchoContext'
import { UserAvatar } from '@/components/ui/UserAvatar'

export function AccountPickerModal() {
  const navigate = useNavigate()
  const { state, showAccountPicker, setShowAccountPicker, t, refreshState, notify } = useEcho()
  const [busyName, setBusyName] = useState<string | null>(null)

  if (!showAccountPicker || !state || state.accounts.length < 2) {
    return null
  }

  const pick = async (name: string) => {
    setBusyName(name)
    try {
      const res = await api.selectAccount(name)
      if (res.ok && res.data.ok) {
        notify(t.toasts.accountConnected(name), 'ok')
        setShowAccountPicker(false)
        await refreshState()
      } else {
        notify(res.data?.error || t.toasts.accountSelectError, 'error')
      }
    } finally {
      setBusyName(null)
    }
  }

  return (
    <div className="fixed inset-0 z-[9990] flex items-center justify-center p-4">
      <div
        className="absolute inset-0 bg-black/75 backdrop-blur-sm animate-in fade-in-0 duration-200"
        onClick={() => setShowAccountPicker(false)}
      />
      <div className="relative z-10 w-full max-w-md rounded-2xl border border-white/10 bg-neutral-950 p-6 shadow-2xl shadow-black/90 animate-in fade-in-0 zoom-in-95 duration-200">
        <div className="mb-4 flex items-center justify-between">
          <div className="flex items-center gap-2.5">
            <div className="flex h-9 w-9 items-center justify-center rounded-xl border border-white/10 bg-white/5">
              <Users size={18} className="texto-neon" />
            </div>
            <div>
              <h2 className="text-sm font-semibold text-white">{t.picker.title}</h2>
              <p className="text-xs text-neutral-400">{t.picker.subtitle}</p>
            </div>
          </div>
          <button
            type="button"
            onClick={() => setShowAccountPicker(false)}
            className="rounded-lg p-1.5 text-neutral-500 transition-colors hover:bg-white/10 hover:text-white"
          >
            <X size={16} />
          </button>
        </div>

        <div className="max-h-64 space-y-2 overflow-y-auto pr-1">
          {state.accounts.map((acc) => {
            const isActive =
              !!state.activeAccount &&
              state.activeAccount.toLowerCase() === acc.name.toLowerCase()
            const loading = busyName === acc.name
            return (
              <button
                key={acc.name}
                type="button"
                disabled={busyName !== null}
                onClick={() => void pick(acc.name)}
                className={`flex w-full items-center justify-between rounded-xl border px-3.5 py-3 text-left transition-all ${
                  isActive
                    ? 'border-emerald-500/40 bg-emerald-500/10'
                    : 'border-white/10 bg-white/[0.03] hover:border-white/25 hover:bg-white/[0.07]'
                }`}
              >
                <div className="flex items-center gap-3 min-w-0">
                  <UserAvatar
                    name={acc.globalName || acc.name}
                    avatarUrl={acc.avatarUrl}
                    size="md"
                    rounded="full"
                  />
                  <div className="min-w-0">
                    <div className="truncate text-sm font-medium text-white">
                      {acc.globalName || acc.name}
                    </div>
                    <div className="truncate text-xs text-neutral-400">
                      {acc.username ? `@${acc.username}` : t.picker.savedProfileFallback}
                    </div>
                  </div>
                </div>
                {loading ? (
                  <span className="h-4 w-4 animate-spin rounded-full border-2 border-white/30 border-t-white" />
                ) : isActive ? (
                  <Check size={16} className="text-emerald-400" />
                ) : (
                  <UserCheck size={16} className="text-neutral-500" />
                )}
              </button>
            )
          })}
        </div>

        <div className="mt-4 flex items-center justify-between border-t border-white/10 pt-3">
          <button
            type="button"
            onClick={() => {
              setShowAccountPicker(false)
              navigate('/contas')
            }}
            className="flex items-center gap-1.5 text-xs font-medium text-neutral-400 transition-colors hover:text-white"
          >
            <Plus size={14} />
            <span>{t.picker.manageAccounts}</span>
          </button>
          <button
            type="button"
            onClick={() => setShowAccountPicker(false)}
            className="rounded-lg border border-white/10 px-3 py-1.5 text-xs text-neutral-300 transition-colors hover:bg-white/10"
          >
            {t.picker.close}
          </button>
        </div>
      </div>
    </div>
  )
}
