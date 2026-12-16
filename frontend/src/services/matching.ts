import type { MatchingRun, Recommendation, RecommendationPage } from '../types/matching'
import { ApiError, apiRequest } from './api'

const RUNS = '/api/v1/matching/runs'
const RECOMMENDATIONS = '/api/v1/recommendations'
const GUID = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i

function idSegment(id: string): string {
  // Reject anything that is not a GUID before the browser resolves the URL.
  if (!GUID.test(id)) throw new ApiError(400, null)
  return encodeURIComponent(id)
}

/** POST /matching/runs (no body, CSRF). 202 Run; 409 ProfileRequired / AlreadyActive; 429 Cooldown / QueueFull. */
export function startMatchingRun(): Promise<MatchingRun> {
  return apiRequest<MatchingRun>(RUNS, { method: 'POST' })
}

/** GET /matching/runs/latest. 404 when the user has never requested a run. */
export function getLatestRun(): Promise<MatchingRun> {
  return apiRequest<MatchingRun>(`${RUNS}/latest`)
}

/** GET /matching/runs/{id}. */
export async function getRun(id: string): Promise<MatchingRun> {
  return apiRequest<MatchingRun>(`${RUNS}/${idSegment(id)}`)
}

/** POST /matching/runs/{id}/cancel (CSRF). 202 means cancellation was requested, not that the run stopped. 409 Finished. */
export async function cancelMatchingRun(id: string): Promise<MatchingRun> {
  return apiRequest<MatchingRun>(`${RUNS}/${idSegment(id)}/cancel`, { method: 'POST' })
}

/** GET /recommendations. `search` is built by matching/query.ts, without the leading "?". */
export function listRecommendations(search: string): Promise<RecommendationPage> {
  return apiRequest<RecommendationPage>(search ? `${RECOMMENDATIONS}?${search}` : RECOMMENDATIONS)
}

/** GET /recommendations/{jobId}. 404 when the job is not (or no longer) recommended. */
export async function getRecommendation(jobId: string): Promise<Recommendation> {
  return apiRequest<Recommendation>(`${RECOMMENDATIONS}/${idSegment(jobId)}`)
}
