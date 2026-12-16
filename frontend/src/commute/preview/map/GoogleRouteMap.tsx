import { useEffect, useRef } from 'react'
import type { LatLng } from '../geometry'
import { loadGoogleMaps, type GoogleMapInstance, type GoogleMarker, type GooglePolyline } from './googleMapsLoader'
import type { RouteMapHandle, RouteMapProps } from './types'

/**
 * Google Maps renderer for real Google route geometry. One map per open preview;
 * animation frames only call setPath / setPosition. Google's own logo, attribution
 * and terms links are left untouched: nothing is overlaid on the map's bottom edge.
 * Not used until the backend route-preview contract and a browser key exist.
 */
export default function GoogleRouteMap({ onReady, onError, label }: RouteMapProps) {
  const element = useRef<HTMLDivElement>(null)
  const latest = useRef({ onReady, onError })
  latest.current = { onReady, onError }

  useEffect(() => {
    let disposed = false
    let map: GoogleMapInstance | null = null
    const overlays: Array<GooglePolyline | GoogleMarker> = []
    let clearListeners: ((instance: unknown) => void) | null = null

    loadGoogleMaps().then(
      (maps) => {
        if (disposed || !element.current) return
        clearListeners = maps.event.clearInstanceListeners
        map = new maps.Map(element.current, {
          center: { lat: 3.139, lng: 101.687 },
          zoom: 11,
          clickableIcons: false,
          mapTypeControl: false,
          streetViewControl: false,
          fullscreenControl: false,
          gestureHandling: 'cooperative',
        })
        const literal = (point: LatLng) => ({ lat: point.lat, lng: point.lng })
        const route = new maps.Polyline({ map, path: [], strokeColor: '#2563eb', strokeOpacity: 0.95, strokeWeight: 5, clickable: false })
        const circle = (fill: string, scale: number) => ({ path: maps.SymbolPath.CIRCLE, fillColor: fill, fillOpacity: 1, strokeColor: '#ffffff', strokeWeight: 2, scale })
        const start = new maps.Marker({ map, visible: false, clickable: false, title: 'Starting location', icon: circle('#0f172a', 8), label: { text: 'A', color: '#ffffff' } })
        const end = new maps.Marker({ map, visible: false, clickable: false, title: 'Workplace', icon: circle('#4f46e5', 8), label: { text: 'B', color: '#ffffff' } })
        const head = new maps.Marker({ map, visible: false, clickable: false, icon: circle('#93c5fd', 6) })
        overlays.push(route, start, end, head)
        const handle: RouteMapHandle = {
          fit(bounds) {
            map?.fitBounds(new maps.LatLngBounds({ lat: bounds.south, lng: bounds.west }, { lat: bounds.north, lng: bounds.east }), 48)
          },
          showMarkers(a, b) {
            start.setPosition(literal(a))
            end.setPosition(literal(b))
            start.setVisible(true)
            end.setVisible(true)
          },
          draw(visible, front) {
            route.setPath(visible.map(literal))
            if (front) head.setPosition(literal(front))
            head.setVisible(front !== null)
          },
        }
        latest.current.onReady(handle)
      },
      () => {
        if (!disposed) latest.current.onError()
      },
    )

    return () => {
      disposed = true
      for (const overlay of overlays) {
        clearListeners?.(overlay)
        overlay.setMap(null)
      }
      if (map) clearListeners?.(map)
      map = null
    }
  }, [])

  return <div ref={element} role="region" aria-label={label} className="h-full w-full overflow-hidden rounded-xl border border-slate-200 bg-slate-100" />
}
