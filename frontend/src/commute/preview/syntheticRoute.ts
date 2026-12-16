// Deterministic synthetic route data for tests and the development-only
// demonstration. It is not a real road, commute or Google Maps result, and must
// only ever be drawn on the labelled synthetic renderer.
import type { CommuteEstimate } from '../../types/commute'
import { encodePolyline, type LatLng } from './geometry'
import type { RoutePreviewProvider } from './provider'

/** A winding path with uneven segment lengths, starting location first. */
export const SYNTHETIC_ROUTE_POINTS: readonly LatLng[] = [
  { lat: 3.0, lng: 101.5 },
  { lat: 3.004, lng: 101.506 },
  { lat: 3.012, lng: 101.509 },
  { lat: 3.018, lng: 101.521 },
  { lat: 3.031, lng: 101.527 },
  { lat: 3.036, lng: 101.541 },
  { lat: 3.049, lng: 101.548 },
  { lat: 3.052, lng: 101.566 },
  { lat: 3.064, lng: 101.574 },
  { lat: 3.071, lng: 101.59 },
]

export const SYNTHETIC_ENCODED_ROUTE = encodePolyline(SYNTHETIC_ROUTE_POINTS)

/** Sample values for the demonstration only. */
export const SYNTHETIC_ESTIMATE: CommuteEstimate = {
  seconds: 1680,
  meters: 14200,
  departureUtc: '2026-12-21T00:00:00Z',
  calculatedUtc: '2026-12-16T02:00:00Z',
  traffic: 'TrafficAware',
  attribution: 'Google Maps',
  freshness: 'ResponseOnly',
}

/** A provider that resolves the synthetic route without any network request. */
export function syntheticRouteProvider(encodedPolyline = SYNTHETIC_ENCODED_ROUTE): RoutePreviewProvider & { calls: string[] } {
  const calls: string[] = []
  return {
    available: true,
    kind: 'synthetic',
    calls,
    load(jobId) {
      calls.push(jobId)
      return Promise.resolve({ kind: 'route', encodedPolyline, estimate: null, precision: null })
    },
  }
}
