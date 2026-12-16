import { ApiError } from '../../services/api'
import { cancelCommuteRun, getLatestCommuteRun, previewCommuteRoute } from '../../services/commute'
import type { RoutePreviewCompletion } from '../../types/commute'
import { classifyPreviewError } from '../errors'
import { isActiveRun, usableEstimate } from '../format'
import { RoutePreviewRequestError, type RoutePreviewProvider, type RoutePreviewResult } from './contract'

// The real route preview: POST /api/v1/commute/jobs/{id}/route-preview, as defined in
// docs/api/phase-6-commute-intelligence-contract.md#single-job-route-preview. The
// request has no body; the server derives the user, origin and departure. Its 200
// body is the only delivery of the route, which is never stored or re-fetched.

const GUID = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i
const EMPTY_RUN_STATUSES = new Set(['Cancelled', 'Interrupted', 'Failed'])
const ROUTE_PRECISIONS = new Set(['Exact', 'Probable'])
/** Wait before the second and last look for an admitted run to cancel. */
export const PREVIEW_CANCEL_LOOKUP_DELAY_MS = 1500

function abortError(): DOMException {
  return new DOMException('The route preview was closed.', 'AbortError')
}

const sameId = (a: unknown, b: string) => typeof a === 'string' && a.toLowerCase() === b.toLowerCase()

/** Checks the Completion envelope against the contract for one previewed job. */
export function readPreviewCompletion(jobId: string, body: RoutePreviewCompletion | null | undefined): RoutePreviewResult {
  if (!body || typeof body !== 'object' || !body.run || typeof body.run !== 'object' || !Array.isArray(body.items)) {
    return { kind: 'invalid-response' }
  }
  if (body.items.length === 0) {
    return EMPTY_RUN_STATUSES.has(body.run.status) ? { kind: 'run', status: body.run.status } : { kind: 'invalid-response' }
  }
  const item = body.items[0]
  if (body.items.length !== 1 || !item || typeof item !== 'object' || !sameId(item.jobId, jobId)) return { kind: 'invalid-response' }
  const reasons = Array.isArray(item.reasons) ? item.reasons.filter((code): code is string => typeof code === 'string') : []
  const estimate = usableEstimate(item.estimate) && item.estimate.attribution === 'Google Maps' ? item.estimate : null
  const precision = typeof item.precision === 'string' ? item.precision : 'Unknown'

  if (item.state === 'Available') {
    if (!estimate || !ROUTE_PRECISIONS.has(precision)) return { kind: 'invalid-response' }
    return typeof item.encodedPolyline === 'string' && item.encodedPolyline.length > 0
      ? { kind: 'route', encodedPolyline: item.encodedPolyline, estimate, precision }
      : { kind: 'no-geometry', estimate, precision }
  }
  if (item.state === 'InvalidGeometry' && estimate) return { kind: 'no-geometry', estimate, precision }
  if (typeof item.state !== 'string') return { kind: 'invalid-response' }
  // Any other state carries no route, even if a polyline were present.
  return { kind: 'outcome', state: item.state, reasons }
}

async function latestRunId(): Promise<string | null> {
  try {
    return (await getLatestCommuteRun()).id
  } catch {
    return null
  }
}

/**
 * After the preview is closed while waiting: the server keeps an admitted run going,
 * so look for the new run (not the one seen before the POST) and request its
 * cancellation. Two looks at most, no further retries. Cancelling does not refund
 * an attempt that was already counted.
 */
async function cancelAbandonedPreview(previousId: string | null, wait: (ms: number) => Promise<void>): Promise<void> {
  for (let attempt = 0; attempt < 2; attempt++) {
    if (attempt > 0) await wait(PREVIEW_CANCEL_LOOKUP_DELAY_MS)
    try {
      const run = await getLatestCommuteRun()
      if (run.id === previousId) continue
      if (isActiveRun(run)) await cancelCommuteRun(run.id)
      return
    } catch {
      return
    }
  }
}

const delay = (ms: number) => new Promise<void>((resolve) => window.setTimeout(resolve, ms))

export const apiRouteProvider: RoutePreviewProvider = {
  available: true,
  kind: 'google',
  async load(jobId, signal) {
    if (!GUID.test(jobId)) throw new RoutePreviewRequestError('invalid')
    // Seen before the POST, so an older run is never mistaken for this preview.
    const previousId = await latestRunId()
    if (signal.aborted) throw abortError()
    let body: RoutePreviewCompletion
    try {
      body = await previewCommuteRoute(jobId, signal)
    } catch (error) {
      if (signal.aborted) {
        void cancelAbandonedPreview(previousId, delay)
        throw abortError()
      }
      throw new RoutePreviewRequestError(error instanceof ApiError ? classifyPreviewError(error) : 'unknown')
    }
    if (signal.aborted) throw abortError()
    return readPreviewCompletion(jobId, body)
  },
}
