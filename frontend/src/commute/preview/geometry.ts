// Route geometry for the preview: the encoded polyline algorithm (precision 5, as
// used by Google route polylines) and distance-based progress along a path.
// Pure functions, no network and no storage.

export interface LatLng {
  lat: number
  lng: number
}

export class MalformedPolylineError extends Error {
  constructor() {
    super('The route shape is malformed.')
    this.name = 'MalformedPolylineError'
  }
}

/** Decodes an encoded polyline. Throws MalformedPolylineError for invalid input. */
export function decodePolyline(encoded: string, precision = 5): LatLng[] {
  if (typeof encoded !== 'string' || encoded.length === 0) throw new MalformedPolylineError()
  const factor = 10 ** precision
  const points: LatLng[] = []
  let index = 0
  let lat = 0
  let lng = 0

  const next = (): number => {
    let result = 0
    let shift = 0
    let byte: number
    do {
      if (index >= encoded.length) throw new MalformedPolylineError()
      byte = encoded.charCodeAt(index++) - 63
      if (byte < 0 || byte > 63 || shift > 30) throw new MalformedPolylineError()
      result |= (byte & 0x1f) << shift
      shift += 5
    } while (byte >= 0x20)
    return result & 1 ? ~(result >> 1) : result >> 1
  }

  while (index < encoded.length) {
    lat += next()
    lng += next()
    const point = { lat: lat / factor, lng: lng / factor }
    if (Math.abs(point.lat) > 90 || Math.abs(point.lng) > 180) throw new MalformedPolylineError()
    points.push(point)
  }
  return points
}

/** Encodes points as a polyline. Used for deterministic test and demonstration fixtures. */
export function encodePolyline(points: readonly LatLng[], precision = 5): string {
  const factor = 10 ** precision
  let previousLat = 0
  let previousLng = 0
  let output = ''
  const write = (value: number) => {
    let v = value < 0 ? ~(value << 1) : value << 1
    while (v >= 0x20) {
      output += String.fromCharCode((0x20 | (v & 0x1f)) + 63)
      v >>= 5
    }
    output += String.fromCharCode(v + 63)
  }
  for (const point of points) {
    const lat = Math.round(point.lat * factor)
    const lng = Math.round(point.lng * factor)
    write(lat - previousLat)
    write(lng - previousLng)
    previousLat = lat
    previousLng = lng
  }
  return output
}

const EARTH_RADIUS_M = 6_371_000

/** Great-circle distance in metres. */
export function haversine(a: LatLng, b: LatLng): number {
  const rad = Math.PI / 180
  const dLat = (b.lat - a.lat) * rad
  const dLng = (b.lng - a.lng) * rad
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(a.lat * rad) * Math.cos(b.lat * rad) * Math.sin(dLng / 2) ** 2
  return 2 * EARTH_RADIUS_M * Math.asin(Math.min(1, Math.sqrt(h)))
}

export interface RoutePath {
  points: LatLng[]
  /** cumulative[i] is the distance from the start to points[i]. */
  cumulative: number[]
  length: number
}

/**
 * Prepares a decoded path for drawing. Needs at least two distinct points; the
 * order is the direction of travel (starting location first, workplace last).
 */
export function preparePath(points: readonly LatLng[]): RoutePath {
  const clean = points.filter((point) => Number.isFinite(point.lat) && Number.isFinite(point.lng))
  if (clean.length !== points.length || clean.length < 2) throw new MalformedPolylineError()
  const cumulative = [0]
  for (let i = 1; i < clean.length; i++) cumulative.push(cumulative[i - 1] + haversine(clean[i - 1], clean[i]))
  const length = cumulative[cumulative.length - 1]
  if (!(length > 0)) throw new MalformedPolylineError()
  return { points: [...clean], cumulative, length }
}

/**
 * The part of the route travelled after `fraction` (0–1) of its distance, ending at
 * the interpolated drawing front. Only real segments are used: nothing is added
 * between the start and the destination.
 */
export function partialPath(path: RoutePath, fraction: number): { visible: LatLng[]; head: LatLng } {
  const f = Math.min(1, Math.max(0, fraction))
  if (f >= 1) return { visible: path.points, head: path.points[path.points.length - 1] }
  const target = f * path.length
  let i = 1
  while (i < path.cumulative.length - 1 && path.cumulative[i] < target) i++
  const startDistance = path.cumulative[i - 1]
  const segment = path.cumulative[i] - startDistance
  const t = segment > 0 ? (target - startDistance) / segment : 0
  const a = path.points[i - 1]
  const b = path.points[i]
  const head = { lat: a.lat + (b.lat - a.lat) * t, lng: a.lng + (b.lng - a.lng) * t }
  return { visible: [...path.points.slice(0, i), head], head }
}

export interface Bounds {
  north: number
  south: number
  east: number
  west: number
}

export function boundsOf(points: readonly LatLng[]): Bounds {
  let north = -90
  let south = 90
  let east = -180
  let west = 180
  for (const point of points) {
    north = Math.max(north, point.lat)
    south = Math.min(south, point.lat)
    east = Math.max(east, point.lng)
    west = Math.min(west, point.lng)
  }
  return { north, south, east, west }
}

/** Ease-out cubic: quick start, gentle arrival. */
export function easeOut(t: number): number {
  return 1 - (1 - Math.min(1, Math.max(0, t))) ** 3
}
