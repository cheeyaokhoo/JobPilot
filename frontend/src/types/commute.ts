// Shapes mirror docs/api/phase-6-commute-intelligence-contract.md and the backend
// records in backend/JobPilot.Application/Commute/Contracts.cs (Settings,
// SettingsInput, RunInput, Progress, Estimate, Outcome, Completion) and
// CommuteEndpoints.JobState. Enums are PascalCase strings. Do not add fields the
// backend does not define.

export type OriginKind = 'Address' | 'Landmark'
export type TransportMode = 'Driving'

/** PUT /commute/settings body. Full replacement, also when disabling. */
export interface CommuteSettingsInput {
  address: string
  kind: OriginKind
  /** HH:mm, Malaysia time (Asia/Kuala_Lumpur). */
  departureTime: string
  transportMode: TransportMode
  isEnabled: boolean
}

/** GET / PUT /commute/settings. The address is the owner's private origin: show it on the settings page only. */
export interface CommuteSettings extends CommuteSettingsInput {
  /** Opaque UUID; changes on every PUT. */
  version: string
}

/** POST /commute/runs body: exactly one of these. Never job arrays or user IDs. */
export type CommuteRunInput =
  | { mode: 'Single'; jobId: string }
  | { mode: 'Recommendations' }
  /**
   * Phase 8B: the server selects eligible jobs of the owner's published edition in rank
   * order (at most 20), or only `jobId` when it is given and belongs to that edition.
   */
  | { mode: 'Digest'; digestId: string; jobId?: string }

export type CommuteRunStatus = 'Queued' | 'Running' | 'Succeeded' | 'Partial' | 'Failed' | 'Cancelled' | 'Interrupted'
export const ACTIVE_COMMUTE_STATUSES: readonly CommuteRunStatus[] = ['Queued', 'Running']

/** GET /commute/runs/latest and /runs/{id}. Operational only: never carries measurements. */
export interface CommuteProgress {
  id: string
  status: CommuteRunStatus
  total: number
  /** Jobs examined for workplace evidence. Can reach total while routing is still running. */
  processed: number
  requestedAt: string
  completedAt: string | null
}

/** Present only for Available outcomes of the initiating POST. Response-only: never store it. */
export interface CommuteEstimate {
  seconds: number
  meters: number
  departureUtc: string
  calculatedUtc: string
  traffic: 'TrafficAware'
  attribution: 'Google Maps'
  freshness: 'ResponseOnly'
}

/** States returned by GET /commute/jobs/{id} and the `commute` field of job details and recommendations. */
export type CommuteJobState =
  | 'NotCalculated'
  | 'Pending'
  | 'Remote'
  | 'AreaOnly'
  | 'Unconfirmed'
  | 'OriginRequired'
  | 'BudgetExceeded'
  | 'Unavailable'
  | 'Stale'

/** Outcome states: the GET states plus Available, which exists only on the initiating POST. */
export type CommuteOutcomeState = CommuteJobState | 'Available'

export type WorkplacePrecision = 'Exact' | 'Probable' | 'AreaOnly' | 'Remote' | 'Unknown'

export type CommuteReason =
  | 'NoCandidates'
  | 'MultipleCandidates'
  | 'IdentityMismatch'
  | 'GeographicMismatch'
  | 'InsufficientPrecision'
  | 'AddressComponentMismatch'
  | 'InsufficientWorkplaceEvidence'
  | 'UnsupportedLocationType'
  | 'ProviderUnavailable'
  | 'BudgetExceeded'

export interface CommuteOutcome {
  jobId: string
  state: CommuteOutcomeState
  precision: WorkplacePrecision | (string & {})
  estimate: CommuteEstimate | null
  /** Optional application codes; absent or null means no additional detail. */
  reasons?: string[] | null
}

export type ValidationResult = 'Valid' | 'Unconfirmed' | 'BudgetExceeded' | 'Unavailable'

/** 200 body of POST /commute/runs and POST /commute/settings/validate. The only delivery channel for estimates. */
export interface CommuteCompletion {
  run: CommuteProgress
  items: CommuteOutcome[]
  validation: ValidationResult | null
  /** Origin validation codes (validation requests only). */
  reasons?: string[] | null
}

/**
 * Outcome states of POST /commute/jobs/{id}/route-preview. InvalidGeometry may carry a
 * valid estimate without a route; InvalidOrigin means the saved starting location was
 * rejected. Both exist only on the preview response.
 */
export type RoutePreviewOutcomeState = CommuteOutcomeState | 'InvalidGeometry' | 'InvalidOrigin'

export interface RoutePreviewOutcome extends Omit<CommuteOutcome, 'state'> {
  state: RoutePreviewOutcomeState
  /** Google encoded polyline, precision 5, starting location first. Only for Available with Exact or Probable precision. */
  encodedPolyline?: string | null
}

/** 200 body of POST /commute/jobs/{id}/route-preview: the Completion envelope with the single matching item. */
export interface RoutePreviewCompletion extends Omit<CommuteCompletion, 'items'> {
  items: RoutePreviewOutcome[]
}

/** GET /commute/jobs/{id}. */
export interface CommuteJobStateResponse {
  jobId: string
  state: CommuteJobState
}
