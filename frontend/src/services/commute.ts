import type {
  CommuteCompletion,
  CommuteJobStateResponse,
  CommuteProgress,
  CommuteRunInput,
  CommuteSettings,
  CommuteSettingsInput,
  RoutePreviewCompletion,
} from '../types/commute'
import { ApiError, apiRequest } from './api'

// Routes from docs/api/phase-6-commute-intelligence-contract.md. Every response is
// private and no-store; nothing here is cached or written to browser storage.
const BASE = '/api/v1/commute'
const GUID = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i

function idSegment(id: string): string {
  if (!GUID.test(id)) throw new ApiError(400, null)
  return encodeURIComponent(id)
}

/** GET /settings. 404 when the user has no commute settings. */
export function getCommuteSettings(): Promise<CommuteSettings> {
  return apiRequest<CommuteSettings>(`${BASE}/settings`)
}

/** PUT /settings (CSRF). Full replacement; a new version cancels ongoing work. */
export function saveCommuteSettings(input: CommuteSettingsInput): Promise<CommuteSettings> {
  return apiRequest<CommuteSettings>(`${BASE}/settings`, { method: 'PUT', body: input })
}

/** DELETE /settings (CSRF). 204; removes the origin and personal results. */
export function deleteCommuteSettings(): Promise<void> {
  return apiRequest<void>(`${BASE}/settings`, { method: 'DELETE' })
}

/** POST /settings/validate (CSRF). Validates the saved, enabled origin; waits for the result. Paid: user action only. */
export function validateCommuteOrigin(signal?: AbortSignal): Promise<CommuteCompletion> {
  return apiRequest<CommuteCompletion>(`${BASE}/settings/validate`, { method: 'POST', signal })
}

/**
 * POST /runs (CSRF). Stays open until the worker finishes; the 200 body is the only
 * delivery of estimates. Paid: user action only, never repeated automatically.
 */
export function startCommuteRun(input: CommuteRunInput, signal?: AbortSignal): Promise<CommuteCompletion> {
  return apiRequest<CommuteCompletion>(`${BASE}/runs`, { method: 'POST', body: input, signal })
}

/**
 * POST /jobs/{id}/route-preview (CSRF, no body or query). One paid morning preview for
 * one job; the 200 body is the only delivery of its estimate and route. User action
 * only, never repeated automatically. Aborting only stops waiting.
 */
export async function previewCommuteRoute(jobId: string, signal?: AbortSignal): Promise<RoutePreviewCompletion> {
  return apiRequest<RoutePreviewCompletion>(`${BASE}/jobs/${idSegment(jobId)}/route-preview`, { method: 'POST', signal })
}

/** GET /runs/latest. Operational progress only. 404 when the user has no runs. */
export function getLatestCommuteRun(): Promise<CommuteProgress> {
  return apiRequest<CommuteProgress>(`${BASE}/runs/latest`)
}

/** GET /runs/{id}. Operational progress only. */
export async function getCommuteRun(id: string): Promise<CommuteProgress> {
  return apiRequest<CommuteProgress>(`${BASE}/runs/${idSegment(id)}`)
}

/** POST /runs/{id}/cancel (CSRF). 202 means cancellation was requested; 409 when already finished. */
export async function cancelCommuteRun(id: string): Promise<void> {
  return apiRequest<void>(`${BASE}/runs/${idSegment(id)}/cancel`, { method: 'POST' })
}

/** GET /jobs/{id}. The owner's current commute state; never an estimate. */
export async function getCommuteJobState(jobId: string): Promise<CommuteJobStateResponse> {
  return apiRequest<CommuteJobStateResponse>(`${BASE}/jobs/${idSegment(jobId)}`)
}
