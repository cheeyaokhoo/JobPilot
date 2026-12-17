import type { Location } from 'react-router-dom'

/** History state set by Daily Digest links to the Search Profile, so it can offer a way back. */
export interface DigestReturnState {
  digestReturn?: { search: string }
}

export const DIGEST_PATH = '/daily-digest'

export function digestReturnState(location: Pick<Location, 'search'>): DigestReturnState {
  return { digestReturn: { search: location.search } }
}

/** The in-app Daily Digest address to return to, or null for anything unexpected. */
export function digestReturnTarget(state: unknown): string | null {
  const value = (state as DigestReturnState | null)?.digestReturn
  if (!value || typeof value.search !== 'string') return null
  if (value.search !== '' && !value.search.startsWith('?')) return null
  return `${DIGEST_PATH}${value.search}`
}
