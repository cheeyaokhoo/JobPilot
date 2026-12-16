// Loads the Google Maps JavaScript API on demand, only when a route preview with
// real Google geometry is opened. It needs a dedicated, browser-restricted key in
// VITE_GOOGLE_MAPS_BROWSER_KEY. This is never the backend GoogleMaps:ApiKey and is
// never fetched from the API. Without a key nothing is requested.
//
import { browserMapsKey } from '../config'

// Only the small part of the API used by GoogleRouteMap is typed here, to avoid a
// new dependency.

export interface GoogleLatLngLiteral {
  lat: number
  lng: number
}

export interface GoogleMapsApi {
  Map: new (element: HTMLElement, options: Record<string, unknown>) => GoogleMapInstance
  Polyline: new (options: Record<string, unknown>) => GooglePolyline
  Marker: new (options: Record<string, unknown>) => GoogleMarker
  LatLngBounds: new (sw: GoogleLatLngLiteral, ne: GoogleLatLngLiteral) => unknown
  SymbolPath: { CIRCLE: unknown }
  event: { clearInstanceListeners: (instance: unknown) => void }
}

export interface GoogleMapInstance {
  fitBounds(bounds: unknown, padding?: number): void
}

export interface GooglePolyline {
  setPath(path: GoogleLatLngLiteral[]): void
  setMap(map: GoogleMapInstance | null): void
}

export interface GoogleMarker {
  setPosition(position: GoogleLatLngLiteral): void
  setVisible(visible: boolean): void
  setMap(map: GoogleMapInstance | null): void
}

declare global {
  interface Window {
    google?: { maps?: GoogleMapsApi }
    __jobpilotMapsReady?: () => void
  }
}

export class MapsUnavailableError extends Error {
  constructor(message = 'The map is not available.') {
    super(message)
    this.name = 'MapsUnavailableError'
  }
}

export { browserMapsKey }

let loading: Promise<GoogleMapsApi> | null = null

/** One shared script load per page session. A failed load can be tried again later. */
export function loadGoogleMaps(key = browserMapsKey()): Promise<GoogleMapsApi> {
  if (window.google?.maps) return Promise.resolve(window.google.maps)
  if (!key) return Promise.reject(new MapsUnavailableError('No browser map key is configured.'))
  if (loading) return loading
  loading = new Promise<GoogleMapsApi>((resolve, reject) => {
    const script = document.createElement('script')
    const params = new URLSearchParams({ key, v: 'weekly', loading: 'async', callback: '__jobpilotMapsReady' })
    window.__jobpilotMapsReady = () => {
      delete window.__jobpilotMapsReady
      if (window.google?.maps) resolve(window.google.maps)
      else reject(new MapsUnavailableError())
    }
    script.src = `https://maps.googleapis.com/maps/api/js?${params.toString()}`
    script.async = true
    script.onerror = () => {
      script.remove()
      loading = null
      reject(new MapsUnavailableError())
    }
    document.head.appendChild(script)
  })
  return loading
}
