import type { Bounds, LatLng } from '../geometry'

/**
 * Imperative handle a map renderer gives the route animation. One map instance is
 * created per open preview; animation frames only update the drawn path.
 */
export interface RouteMapHandle {
  /** Fit the viewport to the whole route. */
  fit(bounds: Bounds): void
  /** Show the starting location and workplace markers. */
  showMarkers(start: LatLng, end: LatLng): void
  /** Draw the travelled part of the route, with the moving highlight at `head` (null hides it). */
  draw(visible: readonly LatLng[], head: LatLng | null): void
}

export interface RouteMapProps {
  onReady: (handle: RouteMapHandle) => void
  onError: () => void
  /** Accessible description of what the map shows. */
  label: string
}
