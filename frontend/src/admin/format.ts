import type { InvitationStatus } from '../types/api'

export const EMPTY_VALUE = '—'

const dateTimeFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

/** Formats an ISO 8601 instant in the user's local timezone. */
export function formatDateTime(value: string | null | undefined): string {
  if (!value) return EMPTY_VALUE
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? EMPTY_VALUE : dateTimeFormat.format(date)
}

export const STATUS_LABELS: Record<InvitationStatus, string> = {
  unused: 'Unused',
  redeemed: 'Redeemed',
  expired: 'Expired',
  revoked: 'Revoked',
}

export function statusLabel(status: string): string {
  return STATUS_LABELS[status as InvitationStatus] ?? status.charAt(0).toUpperCase() + status.slice(1)
}
