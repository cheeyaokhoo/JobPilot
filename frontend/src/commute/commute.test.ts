import { describe, expect, it } from 'vitest'
import { ApiError } from '../services/api'
import { classifyStartError } from './errors'
import { formatDepartureTime, formatDistance, formatDuration, formatMalaysiaDateTime, reasonMessages, usableEstimate } from './format'
import { decodePolyline, encodePolyline, haversine, MalformedPolylineError, partialPath, preparePath } from './preview/geometry'
import { SYNTHETIC_ENCODED_ROUTE, SYNTHETIC_ROUTE_POINTS } from './preview/syntheticRoute'
import { estimate } from '../test/commuteFixtures'

describe('commute formatting', () => {
  it('formats durations rounded up to whole minutes, never zero', () => {
    expect(formatDuration(1680)).toBe('28 min')
    expect(formatDuration(1681)).toBe('29 min')
    expect(formatDuration(1)).toBe('1 min')
    expect(formatDuration(3900)).toBe('1 hr 5 min')
    expect(formatDuration(7200)).toBe('2 hr')
  })

  it('formats distances in km with one decimal, or metres under 1 km', () => {
    expect(formatDistance(14200)).toBe('14.2 km')
    expect(formatDistance(850)).toBe('850 m')
    expect(formatDistance(123456)).toBe('123 km')
  })

  it('shows the saved departure time in 12-hour form', () => {
    expect(formatDepartureTime('08:00')).toBe('8:00 AM')
    expect(formatDepartureTime('07:30')).toBe('7:30 AM')
    expect(formatDepartureTime('12:15')).toBe('12:15 PM')
    expect(formatDepartureTime('00:05')).toBe('12:05 AM')
  })

  it('shows UTC departure timestamps in Malaysia time', () => {
    // 00:00 UTC is 08:00 in Kuala Lumpur.
    expect(formatMalaysiaDateTime('2026-12-17T00:00:00Z')).toMatch(/17 Dec 2026.*8:00\s?(am|AM)/)
  })

  it('treats missing or non-positive measurements as no estimate', () => {
    expect(usableEstimate(estimate())).toBe(true)
    expect(usableEstimate(estimate({ seconds: 0 }))).toBe(false)
    expect(usableEstimate(estimate({ meters: 0 }))).toBe(false)
    expect(usableEstimate(null)).toBe(false)
  })

  it('translates reason codes, keeps several, drops duplicates and never shows unknown raw codes', () => {
    expect(reasonMessages(['MultipleCandidates', 'GeographicMismatch', 'MultipleCandidates', 'SomethingInternal'])).toEqual([
      'More than one location matched, so none could be chosen.',
      'The location found was in a different area from the one given.',
    ])
    expect(reasonMessages(null)).toEqual([])
    expect(reasonMessages(['toString', '__proto__'])).toEqual([])
  })
})

describe('commute start errors', () => {
  const conflict = (title: string) => new ApiError(409, { title, status: 409 })
  it('maps the backend 409 titles and other statuses', () => {
    expect(classifyStartError(conflict('OriginRequired'))).toBe('origin-required')
    expect(classifyStartError(conflict('No eligible jobs'))).toBe('no-eligible')
    expect(classifyStartError(conflict('Busy or settings changed'))).toBe('busy')
    expect(classifyStartError(new ApiError(0, null))).toBe('network')
    expect(classifyStartError(new ApiError(401, null))).toBe('session')
    expect(classifyStartError(new ApiError(503, null))).toBe('unavailable')
    expect(classifyStartError(new Error('x'))).toBe('unknown')
  })
})

describe('route geometry', () => {
  it('decodes the reference polyline from the encoding algorithm documentation', () => {
    const points = decodePolyline('_p~iF~ps|U_ulLnnqC_mqNvxq`@')
    expect(points).toEqual([
      { lat: 38.5, lng: -120.2 },
      { lat: 40.7, lng: -120.95 },
      { lat: 43.252, lng: -126.453 },
    ])
  })

  it('round-trips the synthetic fixture route', () => {
    expect(decodePolyline(SYNTHETIC_ENCODED_ROUTE)).toEqual(SYNTHETIC_ROUTE_POINTS)
    expect(encodePolyline(decodePolyline(SYNTHETIC_ENCODED_ROUTE))).toBe(SYNTHETIC_ENCODED_ROUTE)
  })

  it('rejects malformed, truncated, empty or single-point geometry', () => {
    expect(() => decodePolyline('')).toThrow(MalformedPolylineError)
    expect(() => decodePolyline('_p~iF~ps|U_ulL')).toThrow(MalformedPolylineError)
    expect(() => decodePolyline('  ')).toThrow(MalformedPolylineError)
    expect(() => preparePath(decodePolyline(encodePolyline([{ lat: 3, lng: 101 }])))).toThrow(MalformedPolylineError)
    expect(() => preparePath([{ lat: 3, lng: 101 }, { lat: 3, lng: 101 }])).toThrow(MalformedPolylineError)
  })

  it('progresses by distance along the real segments, from the start to the workplace', () => {
    // Two segments: a short one then one three times as long.
    const path = preparePath([
      { lat: 0, lng: 0 },
      { lat: 0, lng: 0.01 },
      { lat: 0, lng: 0.04 },
    ])
    expect(partialPath(path, 0).head).toEqual({ lat: 0, lng: 0 })
    const quarter = partialPath(path, 0.25)
    // A quarter of the distance is the end of the short first segment.
    expect(quarter.head.lng).toBeCloseTo(0.01, 6)
    expect(quarter.visible[0]).toEqual({ lat: 0, lng: 0 })
    const half = partialPath(path, 0.5)
    expect(half.head.lng).toBeCloseTo(0.02, 6)
    expect(half.visible.map((p) => p.lng)).toEqual([0, 0.01, half.head.lng])
    const done = partialPath(path, 1)
    expect(done.visible).toEqual(path.points)
    expect(done.head).toEqual({ lat: 0, lng: 0.04 })
  })

  it('never adds a straight line between origin and destination', () => {
    const path = preparePath([...SYNTHETIC_ROUTE_POINTS])
    for (const fraction of [0.1, 0.33, 0.5, 0.8]) {
      const { visible } = partialPath(path, fraction)
      // Every drawn point except the moving front is an original vertex, in travel order.
      visible.slice(0, -1).forEach((point, index) => expect(point).toEqual(SYNTHETIC_ROUTE_POINTS[index]))
    }
    expect(path.length).toBeGreaterThan(haversine(SYNTHETIC_ROUTE_POINTS[0], SYNTHETIC_ROUTE_POINTS[SYNTHETIC_ROUTE_POINTS.length - 1]))
  })
})
