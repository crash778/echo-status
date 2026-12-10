export function formatListeningDuration(ms: number, _isEn = false): string {
  const safeSec = Math.max(0, Math.floor(ms / 1000))
  const hours = Math.floor(safeSec / 3600)
  const mins = Math.floor((safeSec % 3600) / 60)
  if (hours > 0) return `${hours}h ${String(mins).padStart(2, '0')}m`
  if (mins > 0) return `${mins} min`
  return `${safeSec}s`
}
