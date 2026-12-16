// Conversion between <input type="datetime-local"> values (wall-clock time in
// the browser's time zone, no offset) and the API's timezone-aware ISO strings.
// A local value is never treated as UTC.

const LOCAL_PATTERN = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2}))?$/

const pad = (value: number, length = 2) => String(Math.abs(value)).padStart(length, '0')

/**
 * "2027-01-12T10:00" (local) → "2027-01-12T10:00:00+08:00" using the offset the
 * browser applies on that date, so daylight-saving changes are respected.
 * Returns null for an empty, malformed or non-existent local time.
 */
export function localInputToOffsetIso(value: string): string | null {
  const match = LOCAL_PATTERN.exec(value)
  if (!match) return null
  const [year, month, day, hour, minute, second = '0'] = match.slice(1).map((part) => part ?? '0')
  const date = new Date(Number(year), Number(month) - 1, Number(day), Number(hour), Number(minute), Number(second))
  if (Number.isNaN(date.getTime())) return null
  // Reject times the local calendar skips (e.g. a DST gap) instead of silently shifting them.
  if (date.getFullYear() !== Number(year) || date.getMonth() !== Number(month) - 1 || date.getDate() !== Number(day)) return null
  if (date.getHours() !== Number(hour) || date.getMinutes() !== Number(minute) || date.getSeconds() !== Number(second)) return null
  const offsetMinutes = -date.getTimezoneOffset()
  const sign = offsetMinutes >= 0 ? '+' : '-'
  const offset = `${sign}${pad(Math.trunc(offsetMinutes / 60))}:${pad(offsetMinutes % 60)}`
  return (
    `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}` +
    `T${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}${offset}`
  )
}

/** API instant ("…Z") → datetime-local value in the browser's time zone. */
export function isoToLocalInput(value: string): string {
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return ''
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`
}

const localDateTime = new Intl.DateTimeFormat(undefined, {
  weekday: 'short',
  day: 'numeric',
  month: 'short',
  year: 'numeric',
  hour: 'numeric',
  minute: '2-digit',
})

/** Formats an API instant in the user's own time zone, e.g. "Tue, 12 Jan 2027, 10:00 am". */
export function formatLocalDateTime(value: string | null | undefined): string {
  if (!value) return '—'
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '—' : localDateTime.format(date)
}

/** Name of the browser's time zone, shown next to date inputs. */
export function localTimeZoneName(): string {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || 'your local time'
  } catch {
    return 'your local time'
  }
}
