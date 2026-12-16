import { ApiError } from '../services/api'

export type RunRequestOutcome =
  | 'profile-required'
  | 'already-active'
  | 'cooldown'
  | 'queue-full'
  | 'finished'
  | 'not-found'
  | 'unknown-outcome'
  | 'session'
  | 'security'
  | 'server'
  | 'other'

/** Classifies a failed Generate / Refresh / Cancel request from the backend's problem title. */
export function classifyRunError(error: unknown): RunRequestOutcome {
  if (!(error instanceof ApiError)) return 'other'
  if (error.isNetworkError) return 'unknown-outcome'
  const title = error.problem?.title
  if (error.status === 401) return 'session'
  if (error.status === 409 && title === 'ProfileRequired') return 'profile-required'
  if (error.status === 409 && title === 'AlreadyActive') return 'already-active'
  if (error.status === 409 && title === 'Finished') return 'finished'
  if (error.status === 429 && title === 'Cooldown') return 'cooldown'
  if (error.status === 429 && title === 'QueueFull') return 'queue-full'
  if (error.status === 404) return 'not-found'
  if (error.isAntiforgeryFailure) return 'security'
  if (error.status >= 500) return 'server'
  return 'other'
}

export function runErrorMessage(outcome: RunRequestOutcome, lastRequestedAt: string | null, format: (iso: string) => string): string {
  switch (outcome) {
    case 'profile-required':
      return 'Matching needs an enabled Search Profile. Set up or enable your Search Profile, then generate matches.'
    case 'already-active':
      return 'A matching run is already in progress. Its progress is shown below.'
    case 'cooldown':
      return lastRequestedAt
        ? `Matching was last requested ${format(lastRequestedAt)}. A new run can be requested once the refresh cooldown has passed; please try again later.`
        : 'Matching was requested recently. Please try again later.'
    case 'queue-full':
      return 'Matching is busy for everyone right now. Please try again in a few minutes.'
    case 'finished':
      return 'The run had already finished, so there was nothing to cancel.'
    case 'not-found':
      return 'This matching run is no longer available to you.'
    case 'unknown-outcome':
      return 'Unable to reach JobPilot, so the request may or may not have been received. The latest matching status has been reloaded; check it before trying again.'
    case 'session':
      return 'Your session has ended. Please sign in again.'
    case 'security':
      return 'The security check failed. Refresh the page and try again.'
    case 'server':
      return 'The server had a problem. Please try again later.'
    default:
      return 'The request could not be completed. Please try again.'
  }
}

/** Message for a failed recommendations read. */
export function describeRecommendationsError(error: unknown, subject: 'list' | 'detail'): { message: string; permanent: boolean } {
  const fallback = subject === 'list' ? 'Recommendations could not be loaded.' : 'This recommendation could not be loaded.'
  if (!(error instanceof ApiError)) return { message: `${fallback} Please try again.`, permanent: false }
  if (error.isNetworkError) return { message: 'Unable to reach JobPilot. Check your connection and try again.', permanent: false }
  if (error.status === 401) return { message: 'Your session has ended. Please sign in again.', permanent: true }
  if (error.status === 400)
    return {
      message: subject === 'list' ? 'Some filters are not supported. Reset the filters and try again.' : 'This link is not valid.',
      permanent: true,
    }
  if (error.status >= 500) return { message: `${fallback} The server had a problem; please try again.`, permanent: false }
  return { message: `${fallback} Please try again.`, permanent: false }
}
