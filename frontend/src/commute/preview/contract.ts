import type { CommuteEstimate, RoutePreviewOutcomeState } from '../../types/commute'
import type { RoutePreviewError } from '../errors'

/**
 * Route geometry and measurements for one job's morning drive. Results live only in
 * the open preview and are discarded when it closes. Nothing here is stored.
 */
export type RoutePreviewResult =
  /** A route to draw. `estimate` is the preview's own estimate; null for synthetic fixtures. */
  | { kind: 'route'; encodedPolyline: string; estimate: CommuteEstimate | null; precision: string | null }
  /** A valid estimate arrived but its route geometry is missing or invalid. */
  | { kind: 'no-geometry'; estimate: CommuteEstimate; precision: string }
  /** The preview finished with a non-route outcome for this job. */
  | { kind: 'outcome'; state: RoutePreviewOutcomeState; reasons: string[] }
  /** The run ended without items (Cancelled, Interrupted or Failed). */
  | { kind: 'run'; status: string }
  /** The 200 body did not match the contract (wrong job, missing items, bad estimate). */
  | { kind: 'invalid-response' }

/** A failed preview request, already classified. Never carries provider payloads. */
export class RoutePreviewRequestError extends Error {
  constructor(readonly code: RoutePreviewError) {
    super('The route preview request failed.')
    this.name = 'RoutePreviewRequestError'
  }
}

export interface RoutePreviewProvider {
  /** Whether "View commute route" may be offered at all. */
  readonly available: boolean
  /**
   * 'google' geometry may only be drawn on a Google map. 'synthetic' geometry is
   * fixture data and is only drawn on the clearly labelled synthetic renderer.
   */
  readonly kind: 'google' | 'synthetic'
  /**
   * Called once per explicit "View commute route" press, never from an effect, so
   * React Strict Mode cannot repeat it. Replaying the animation never calls it again.
   * Rejects with RoutePreviewRequestError, or an AbortError after `signal` aborts.
   */
  load(jobId: string, signal: AbortSignal): Promise<RoutePreviewResult>
}
