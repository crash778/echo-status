import { Crown, Lock, LogOut, RefreshCw, ShieldAlert } from 'lucide-react'
import { useEcho } from '@/context/EchoContext'

export function DevAccessGateScreen() {
  const { state, lang, refreshState, lockSession, logoutAccount } = useEcho()
  const isEn = lang === 'en'

  return (
    <div className="flex h-screen w-screen items-center justify-center bg-black px-4 text-white">
      <div className="w-full max-w-md rounded-2xl border border-violet-500/40 bg-[#08090e] p-6 shadow-2xl space-y-5">
        <div className="flex items-start gap-3">
          <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl border border-violet-400/50 bg-violet-500/20">
            <Crown size={22} className="text-violet-300" />
          </div>
          <div>
            <div className="flex items-center gap-2">
              <h1 className="text-lg font-bold text-white">
                {isEn ? 'EchoStatus Dev · UID #0 Only' : 'EchoStatus Dev · Acesso Exclusivo Dono'}
              </h1>
              <span className="rounded-md border border-violet-400/50 bg-violet-500/20 px-1.5 py-0.5 text-[9px] font-bold text-violet-200">
                DEV BUILD
              </span>
            </div>
            <p className="mt-1 text-xs leading-relaxed text-neutral-400">
              {isEn
                ? 'This DEV build is restricted to the Owner (UID #0) to manage UIDs, usernames and invites. Use the Normal build EchoStatus.exe with your regular account.'
                : 'A build DEV é exclusiva da conta Dono (UID #0) ou membros DEV autorizados para gerenciar nomes, UIDs e invites. Para uso normal, entre com o EchoStatus.exe padrão.'}
            </p>
          </div>
        </div>

        <div className="rounded-xl border border-amber-500/35 bg-amber-500/10 p-3.5 text-xs text-amber-200 flex items-start gap-2.5">
          <ShieldAlert size={16} className="shrink-0 mt-0.5 text-amber-300" />
          <div className="space-y-1">
            <div className="font-semibold">
              {isEn ? 'Current Account:' : 'Conta Logada Atual:'}
            </div>
            <div className="font-mono-geist text-[11px] text-amber-100/90">
              {state?.currentUser
                ? `UID #${state.currentUser.uid} · ${state.currentUser.username} (${state.currentUser.maskedEmail})`
                : isEn ? 'Regular non-DEV account' : 'Conta comum sem permissão DEV'}
            </div>
          </div>
        </div>

        <div className="flex flex-wrap items-center justify-end gap-2 pt-1">
          <button
            type="button"
            onClick={() => void refreshState()}
            className="inline-flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3 py-2 text-xs text-neutral-200 hover:bg-white/10"
          >
            <RefreshCw size={12} />
            <span>{isEn ? 'Refresh' : 'Atualizar'}</span>
          </button>
          <button
            type="button"
            onClick={() => void lockSession()}
            className="inline-flex items-center gap-1.5 rounded-xl border border-white/15 bg-white/5 px-3 py-2 text-xs text-neutral-200 hover:bg-white/10"
          >
            <Lock size={12} />
            <span>{isEn ? 'Lock' : 'Bloquear'}</span>
          </button>
          <button
            type="button"
            onClick={() => void logoutAccount()}
            className="inline-flex items-center gap-1.5 rounded-xl border border-violet-400/50 bg-violet-500/20 px-4 py-2 text-xs font-semibold text-violet-100 hover:bg-violet-500/30"
          >
            <LogOut size={13} />
            <span>{isEn ? 'Switch Account' : 'Trocar Conta (Logar UID #0)'}</span>
          </button>
        </div>
      </div>
    </div>
  )
}
