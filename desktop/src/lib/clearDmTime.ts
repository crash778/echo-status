export type ClearDmTimePreset = 'all' | '1h' | '24h' | '7d' | '30d' | 'custom'
export type ClearDmCustomMode = 'relative' | 'dates'

export interface ClearDmTimeSelection {
  preset: ClearDmTimePreset
  customMode?: ClearDmCustomMode
  customValue?: number
  customUnit?: 'hours' | 'days'
  fromDate?: string // YYYY-MM-DDTHH:mm or YYYY-MM-DD
  toDate?: string   // YYYY-MM-DDTHH:mm or YYYY-MM-DD
}

export interface ClearDmTimeWindow {
  afterUtcMs: number
  beforeUtcMs: number
  label: string
  valid: boolean
  error?: string
}

const HOUR_MS = 3600 * 1000
const DAY_MS = 24 * HOUR_MS

function parseLocalDateInput(raw: string | undefined, endOfDayIfDateOnly: boolean): number {
  const s = (raw || '').trim()
  if (!s) return 0
  if (/^\d{4}-\d{2}-\d{2}$/.test(s)) {
    const suffix = endOfDayIfDateOnly ? 'T23:59:59.999' : 'T00:00:00.000'
    const ms = new Date(s + suffix).getTime()
    return Number.isFinite(ms) ? ms : 0
  }
  const ms = new Date(s).getTime()
  return Number.isFinite(ms) ? ms : 0
}

export function computeClearDmWindow(
  sel: ClearDmTimeSelection,
  nowMs = Date.now(),
  isEn = false,
): ClearDmTimeWindow {
  switch (sel.preset) {
    case 'all':
      return {
        afterUtcMs: 0,
        beforeUtcMs: 0,
        label: isEn ? 'All history' : 'Todo o histórico',
        valid: true,
      }
    case '1h':
      return {
        afterUtcMs: Math.max(1, nowMs - HOUR_MS),
        beforeUtcMs: 0,
        label: isEn ? 'Last 1 hour' : 'Última 1 hora',
        valid: true,
      }
    case '24h':
      return {
        afterUtcMs: Math.max(1, nowMs - DAY_MS),
        beforeUtcMs: 0,
        label: isEn ? 'Last 24 hours' : 'Últimas 24 horas',
        valid: true,
      }
    case '7d':
      return {
        afterUtcMs: Math.max(1, nowMs - 7 * DAY_MS),
        beforeUtcMs: 0,
        label: isEn ? 'Last 7 days' : 'Últimos 7 dias',
        valid: true,
      }
    case '30d':
      return {
        afterUtcMs: Math.max(1, nowMs - 30 * DAY_MS),
        beforeUtcMs: 0,
        label: isEn ? 'Last 30 days' : 'Últimos 30 dias',
        valid: true,
      }
    case 'custom': {
      const mode = sel.customMode || 'relative'
      if (mode === 'relative') {
        const val = Math.floor(Number(sel.customValue || 0))
        if (!Number.isFinite(val) || val <= 0 || val > 36500) {
          return {
            afterUtcMs: 0,
            beforeUtcMs: 0,
            label: isEn ? 'Invalid custom duration' : 'Período inválido',
            valid: false,
            error: isEn ? 'Enter a positive duration.' : 'Informe um número positivo de horas ou dias.',
          }
        }
        const unit = sel.customUnit === 'hours' ? 'hours' : 'days'
        const span = val * (unit === 'hours' ? HOUR_MS : DAY_MS)
        const unitLabel =
          unit === 'hours'
            ? isEn
              ? val === 1 ? 'hour' : 'hours'
              : val === 1 ? 'hora' : 'horas'
            : isEn
              ? val === 1 ? 'day' : 'days'
              : val === 1 ? 'dia' : 'dias'
        return {
          afterUtcMs: Math.max(1, nowMs - span),
          beforeUtcMs: 0,
          label: isEn ? `Last ${val} ${unitLabel}` : `Últimos(as) ${val} ${unitLabel}`,
          valid: true,
        }
      }

      const afterUtcMs = parseLocalDateInput(sel.fromDate, false)
      const beforeUtcMs = parseLocalDateInput(sel.toDate, true)
      if (!afterUtcMs && !beforeUtcMs) {
        return {
          afterUtcMs: 0,
          beforeUtcMs: 0,
          label: isEn ? 'Select start or end date' : 'Selecione data inicial ou final',
          valid: false,
          error: isEn ? 'Pick at least one date boundary.' : 'Escolha ao menos uma data inicial ou final.',
        }
      }
      if (afterUtcMs > 0 && beforeUtcMs > 0 && beforeUtcMs < afterUtcMs) {
        return {
          afterUtcMs,
          beforeUtcMs,
          label: isEn ? 'Invalid date range' : 'Intervalo inválido',
          valid: false,
          error: isEn ? 'End date must be after start date.' : 'A data final precisa ser maior que a inicial.',
        }
      }
      const fromLbl = (sel.fromDate || '').trim() || '...'
      const toLbl = (sel.toDate || '').trim() || (isEn ? 'now' : 'agora')
      return {
        afterUtcMs,
        beforeUtcMs,
        label: `${fromLbl} → ${toLbl}`,
        valid: true,
      }
    }
  }
}
