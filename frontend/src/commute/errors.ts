import { ApiError } from '../services/api'

export type CommuteStartError =
  | 'session'
  | 'origin-required'
  | 'no-eligible'
  | 'busy'
  | 'invalid'
  | 'unavailable'
  | 'network'
  | 'unknown'

/**
 * Classifies a failed POST /commute/runs or /settings/validate. The 409 titles are
 * the ones CommuteEndpoints returns: "OriginRequired", "No eligible jobs" and
 * "Busy or settings changed".
 */
export function classifyStartError(error: unknown): CommuteStartError {
  if (!(error instanceof ApiError)) return 'unknown'
  if (error.status === 0) return 'network'
  if (error.status === 401) return 'session'
  if (error.status === 400) return 'invalid'
  if (error.status === 503) return 'unavailable'
  if (error.status === 409) {
    const title = error.problem?.title
    if (title === 'OriginRequired') return 'origin-required'
    if (title === 'No eligible jobs') return 'no-eligible'
    return 'busy'
  }
  return 'unknown'
}

export const startErrorMessage: Record<Exclude<CommuteStartError, 'session'>, string> = {
  'origin-required': 'Set and enable your starting location in Commute settings to calculate commutes.',
  'no-eligible': 'There are no eligible jobs to calculate. Only open or unverified jobs, and your current recommendations, can be calculated.',
  busy: 'Another commute calculation is already running, or your commute settings just changed. Wait for it to finish, then try again.',
  invalid: 'The commute request was not accepted. Reload the page and try again.',
  unavailable: 'Commute estimates are currently unavailable.',
  network:
    'The connection to the server was lost, so no estimates could be delivered. If the calculation had started, it may still finish on the server, but its estimates cannot be shown here.',
  unknown: 'The commute calculation could not be started.',
}

export type RoutePreviewError = CommuteStartError | 'disabled' | 'morning-required' | 'forbidden'

/**
 * Classifies a failed POST /commute/jobs/{id}/route-preview. Titles from
 * CommuteEndpoints: 503 "PreviewDisabled" or "Commute unavailable"; 409
 * "OriginRequired", "MorningRequired", "No eligible jobs", "Busy or settings changed".
 */
export function classifyPreviewError(error: unknown): RoutePreviewError {
  if (error instanceof ApiError) {
    if (error.status === 503 && error.problem?.title === 'PreviewDisabled') return 'disabled'
    if (error.status === 409 && error.problem?.title === 'MorningRequired') return 'morning-required'
    if (error.status === 403) return 'forbidden'
  }
  return classifyStartError(error)
}

export const previewErrorMessage: Record<RoutePreviewError, string> = {
  disabled: 'Route maps are turned off on the server. The commute details are still shown.',
  'morning-required': 'Route maps are only available for a morning departure before 12:00. Change the time in Commute settings.',
  forbidden: 'Your account cannot view route maps.',
  session: 'Your session has ended. Sign in again to view the route.',
  'origin-required': 'Set and enable your starting location in Commute settings to view the route.',
  'no-eligible': 'A route can only be shown for an open or unverified listing.',
  busy: 'Another commute calculation is running, or your commute settings just changed. Wait for it to finish, then try again.',
  invalid: 'The route request was not accepted. Reload the page and try again.',
  unavailable: 'Route maps are currently unavailable. The commute details are still shown.',
  network:
    'The connection to the server was lost before the route arrived. If the preview had started, it may still count towards your daily route-preview limit. Nothing is resent automatically.',
  unknown: 'The route could not be loaded. The commute details are still shown.',
}

/** Message for failures of the settings requests (GET, PUT, DELETE). */
export function settingsErrorMessage(error: unknown, action: 'load' | 'save' | 'delete'): string {
  const verb = action === 'load' ? 'loaded' : action === 'save' ? 'saved' : 'deleted'
  if (error instanceof ApiError) {
    if (error.status === 0) return `Your commute settings could not be ${verb} because the server could not be reached.`
    if (error.status === 400) return 'Check the starting location: use 4–300 characters, without web links.'
    if (error.status === 503) return 'Commute settings are currently unavailable.'
  }
  return `Your commute settings could not be ${verb}. Please try again.`
}
