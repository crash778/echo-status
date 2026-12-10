import { useEffect, useState } from 'react'

interface UserAvatarProps {
  name: string
  avatarUrl?: string
  size?: 'xs' | 'sm' | 'md' | 'lg' | 'xl'
  rounded?: 'full' | 'xl'
  onlineDot?: boolean
  dotActive?: boolean
  dotBorderClass?: string
  className?: string
}

const SIZE_CLS: Record<NonNullable<UserAvatarProps['size']>, string> = {
  xs: 'h-6 w-6 text-[10px]',
  sm: 'h-8 w-8 text-xs',
  md: 'h-10 w-10 text-xs',
  lg: 'h-12 w-12 text-sm',
  xl: 'h-20 w-20 text-xl',
}

export function UserAvatar({
  name,
  avatarUrl,
  size = 'md',
  rounded = 'full',
  onlineDot = false,
  dotActive = false,
  dotBorderClass = 'border-[#050505]',
  className = '',
}: UserAvatarProps) {
  const [imgFailed, setImgFailed] = useState(false)

  useEffect(() => {
    setImgFailed(false)
  }, [avatarUrl])

  const initials = (name || 'ES').trim().slice(0, 2).toUpperCase() || 'ES'
  const showImage = Boolean(avatarUrl && !imgFailed)
  const radiusCls = rounded === 'full' ? 'rounded-full' : 'rounded-xl'

  return (
    <div
      className={`relative flex shrink-0 items-center justify-center bg-white/10 font-bold uppercase text-white select-none ${SIZE_CLS[size]} ${radiusCls} ${className}`}
    >
      {showImage ? (
        <img
          src={avatarUrl}
          alt={name}
          onError={() => setImgFailed(true)}
          className={`h-full w-full object-cover ${radiusCls}`}
        />
      ) : (
        <span>{initials}</span>
      )}

      {onlineDot && (
        <span
          className={`absolute -bottom-0.5 -right-0.5 rounded-full border-2 ${dotBorderClass} ${
            size === 'xl' ? 'h-5 w-5 border-4' : 'h-2.5 w-2.5'
          } ${dotActive ? 'bg-emerald-400' : 'bg-amber-400'}`}
        />
      )}
    </div>
  )
}
