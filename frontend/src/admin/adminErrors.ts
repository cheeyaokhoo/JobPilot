import { ApiError } from '../services/api'

/** User-facing message for failures common to all Admin invitation requests. */
export function describeAdminError(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    if (error.isNetworkError) return 'Unable to reach JobPilot. Check your connection and try again.'
    if (error.status === 401) return 'Your session has ended. Please sign in again.'
    if (error.status === 403) return "You don't have permission to manage invitations."
    if (error.isAntiforgeryFailure) return 'Your security token could not be verified. Refresh the page and try again.'
  }
  return fallback
}
