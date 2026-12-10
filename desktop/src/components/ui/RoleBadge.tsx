import { Code2, Crown, Shield, ShieldAlert } from 'lucide-react'
import type { ChatRole } from '@/types/echo'

export function RoleBadge({ role }: { role?: ChatRole | string }) {
  const r = (role || '').toLowerCase()
  if (r === 'dono') {
    return (
      <span className="inline-flex items-center gap-1 rounded-md border border-blue-400/60 bg-blue-500/20 px-1.5 py-0.5 text-[9px] font-bold tracking-wide text-blue-300">
        <Crown size={9} />
        <span>DONO</span>
      </span>
    )
  }
  if (r === 'staff') {
    return (
      <span className="inline-flex items-center gap-1 rounded-md border border-yellow-400/60 bg-yellow-500/20 px-1.5 py-0.5 text-[9px] font-bold tracking-wide text-yellow-300">
        <Shield size={9} />
        <span>STAFF</span>
      </span>
    )
  }
  if (r === 'adm') {
    return (
      <span className="inline-flex items-center gap-1 rounded-md border border-red-500/60 bg-red-500/20 px-1.5 py-0.5 text-[9px] font-bold tracking-wide text-red-300">
        <ShieldAlert size={9} />
        <span>ADM</span>
      </span>
    )
  }
  return null
}

export function DevBadge({ isDev }: { isDev?: boolean }) {
  if (!isDev) return null
  return (
    <span className="inline-flex items-center gap-1 rounded-md border border-violet-400/55 bg-violet-500/20 px-1.5 py-0.5 text-[9px] font-bold tracking-wide text-violet-200">
      <Code2 size={9} />
      <span>DEV</span>
    </span>
  )
}
