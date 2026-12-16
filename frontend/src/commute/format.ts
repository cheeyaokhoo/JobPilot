import type {
  CommuteEstimate,
  CommuteOutcomeState,
  CommuteProgress,
  CommuteReason,
  CommuteRunStatus,
  ValidationResult,
  WorkplacePrecision,
} from '../types/commute'
import { ACTIVE_COMMUTE_STATUSES } from '../types/commute'

export const DEFAULT_DEPARTURE = '08:00'
export const MALAYSIA_TIME_ZONE = 'Asia/Kuala_Lumpur'

export function isActiveRun(run: CommuteProgress | null | undefined): boolean {
  return !!run && ACTIVE_COMMUTE_STATUSES.includes(run.status)
}

/** "08:00" -> "8:00 AM". Returns the input unchanged when it is not HH:mm. */
export function formatDepartureTime(value: string): string {
  const match = /^(\d{2}):(\d{2})$/.exec(value)
  if (!match) return value
  const hours = Number(match[1])
  const suffix = hours < 12 ? 'AM' : 'PM'
  const twelve = hours % 12 === 0 ? 12 : hours % 12
  return `${twelve}:${match[2]} ${suffix}`
}

/** Seconds -> "28 min" or "1 hr 5 min". Rounded up to the next minute, never zero. */
export function formatDuration(seconds: number): string {
  const minutes = Math.max(1, Math.ceil(seconds / 60))
  if (minutes < 60) return `${minutes} min`
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  return rest === 0 ? `${hours} hr` : `${hours} hr ${rest} min`
}

/** Meters -> "14.2 km" (or "850 m" under 1 km). */
export function formatDistance(meters: number): string {
  if (meters < 1000) return `${Math.max(1, Math.round(meters))} m`
  const km = meters / 1000
  return `${km < 100 ? km.toFixed(1) : Math.round(km).toLocaleString('en-MY')} km`
}

/** A UTC timestamp shown in Malaysia time, e.g. "Mon, 21 Dec 2026, 8:00 AM". */
export function formatMalaysiaDateTime(utc: string): string {
  const date = new Date(utc)
  if (Number.isNaN(date.getTime())) return utc
  return new Intl.DateTimeFormat('en-MY', {
    timeZone: MALAYSIA_TIME_ZONE,
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
    hour12: true,
  }).format(date)
}

/** Measurements are shown only when they are present and positive; zero is never a substitute. */
export function usableEstimate(estimate: CommuteEstimate | null | undefined): estimate is CommuteEstimate {
  return !!estimate && estimate.seconds > 0 && estimate.meters > 0
}

/** One-line explanation of a commute state that has no estimate. */
export const stateMessage: Record<CommuteOutcomeState, string> = {
  NotCalculated: 'No commute estimate yet.',
  Pending: 'A commute calculation for this job is in progress.',
  Available: 'Commute estimate available.',
  Remote: 'Remote position — no commute required.',
  AreaOnly: 'The workplace location is too broad to estimate a route.',
  Unconfirmed: 'The actual workplace could not be confirmed.',
  OriginRequired: 'Set your starting location to calculate a commute.',
  BudgetExceeded: 'The commute calculation limit has been reached.',
  Unavailable: 'A commute estimate is currently unavailable.',
  Stale: 'Estimates are not kept after they are shown. Recalculate to see a current estimate.',
}

/** Short label for compact places such as recommendation cards. */
export const stateShortLabel: Record<CommuteOutcomeState, string> = {
  NotCalculated: 'Not calculated',
  Pending: 'Calculating…',
  Available: 'Estimate available',
  Remote: 'Remote — no commute',
  AreaOnly: 'Workplace too broad',
  Unconfirmed: 'Workplace unconfirmed',
  OriginRequired: 'Starting location needed',
  BudgetExceeded: 'Limit reached',
  Unavailable: 'Unavailable',
  Stale: 'Recalculate to view',
}

/** Plain-English text for the application reason codes. Unknown codes are not shown. */
export const reasonMessage: Record<CommuteReason, string> = {
  NoCandidates: 'No matching location was found.',
  MultipleCandidates: 'More than one location matched, so none could be chosen.',
  IdentityMismatch: 'The location found did not match the building or place name.',
  GeographicMismatch: 'The location found was in a different area from the one given.',
  InsufficientPrecision: 'The location found was not precise enough to plan a route.',
  AddressComponentMismatch: 'Parts of the address, such as the street number or road, did not match.',
  InsufficientWorkplaceEvidence: 'The job listing does not give a specific enough workplace.',
  UnsupportedLocationType: 'The location found is not a supported type of address or place.',
  ProviderUnavailable: 'The location service was unavailable.',
  BudgetExceeded: 'The calculation limit has been reached.',
}

/** Distinct, known reason messages in the server's order. Raw codes are never displayed. */
export function reasonMessages(reasons: readonly string[] | null | undefined): string[] {
  if (!reasons) return []
  const seen = new Set<string>()
  const messages: string[] = []
  for (const code of reasons) {
    if (seen.has(code) || !Object.hasOwn(reasonMessage, code)) continue
    seen.add(code)
    messages.push(reasonMessage[code as CommuteReason])
  }
  return messages
}

export const precisionLabel: Record<WorkplacePrecision, string> = {
  Exact: 'Confirmed workplace',
  Probable: 'Probable workplace',
  AreaOnly: 'Area only',
  Remote: 'Remote',
  Unknown: 'Not confirmed',
}

export const precisionDescription: Record<WorkplacePrecision, string> = {
  Exact: 'The workplace comes from this job listing.',
  Probable: 'A verified office of this company. The exact workplace for this job is uncertain.',
  AreaOnly: 'Only a broad area is known.',
  Remote: 'The position is remote.',
  Unknown: 'The workplace could not be confirmed.',
}

export function isKnownPrecision(value: string): value is WorkplacePrecision {
  return Object.hasOwn(precisionLabel, value)
}

export const runStatusLabel: Record<CommuteRunStatus, string> = {
  Queued: 'Queued',
  Running: 'Calculating',
  Succeeded: 'Finished',
  Partial: 'Partly finished',
  Failed: 'Failed',
  Cancelled: 'Cancelled',
  Interrupted: 'Interrupted',
}

export const validationMessage: Record<ValidationResult, string> = {
  Valid: 'Starting location validated.',
  Unconfirmed: 'The starting location could not be confirmed.',
  BudgetExceeded: 'The location validation limit has been reached. Please try again later.',
  Unavailable: 'Location validation is currently unavailable.',
}
