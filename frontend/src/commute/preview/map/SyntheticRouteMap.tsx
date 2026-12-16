import { useEffect, useRef } from 'react'
import type { Bounds, LatLng } from '../geometry'
import type { RouteMapHandle, RouteMapProps } from './types'

const WIDTH = 1000
const PADDING = 60

/**
 * Offline stand-in renderer for synthetic fixture routes only. It is not a map:
 * there are no roads, tiles or provider data, and it says so on screen. Google
 * route geometry must never be drawn here (it may only appear on a Google map).
 */
export default function SyntheticRouteMap({ onReady, label }: RouteMapProps) {
  const svgRef = useRef<SVGSVGElement>(null)
  const routeRef = useRef<SVGPolylineElement>(null)
  const headRef = useRef<SVGGElement>(null)
  const startRef = useRef<SVGGElement>(null)
  const endRef = useRef<SVGGElement>(null)
  const project = useRef<(point: LatLng) => [number, number]>(() => [0, 0])
  const readyRef = useRef(onReady)
  readyRef.current = onReady

  useEffect(() => {
    const toPoints = (points: readonly LatLng[]) => points.map((point) => project.current(point).map((v) => v.toFixed(1)).join(',')).join(' ')
    const handle: RouteMapHandle = {
      fit(bounds: Bounds) {
        const midLat = ((bounds.north + bounds.south) / 2) * (Math.PI / 180)
        const spanX = Math.max(1e-6, (bounds.east - bounds.west) * Math.cos(midLat))
        const spanY = Math.max(1e-6, bounds.north - bounds.south)
        const scale = (WIDTH - 2 * PADDING) / Math.max(spanX, spanY)
        const height = Math.max(400, spanY * scale + 2 * PADDING)
        const offsetX = (WIDTH - spanX * scale) / 2
        const offsetY = (height - spanY * scale) / 2
        project.current = (point) => [
          offsetX + (point.lng - bounds.west) * Math.cos(midLat) * scale,
          offsetY + (bounds.north - point.lat) * scale,
        ]
        svgRef.current?.setAttribute('viewBox', `0 0 ${WIDTH} ${height.toFixed(0)}`)
      },
      showMarkers(start, end) {
        const place = (element: SVGGElement | null, point: LatLng) => {
          if (!element) return
          const [x, y] = project.current(point)
          element.setAttribute('transform', `translate(${x.toFixed(1)} ${y.toFixed(1)})`)
          element.setAttribute('data-visible', 'true')
        }
        place(startRef.current, start)
        place(endRef.current, end)
      },
      draw(visible, head) {
        routeRef.current?.setAttribute('points', toPoints(visible))
        const element = headRef.current
        if (!element) return
        if (head) {
          const [x, y] = project.current(head)
          element.setAttribute('transform', `translate(${x.toFixed(1)} ${y.toFixed(1)})`)
          element.setAttribute('data-visible', 'true')
        } else element.setAttribute('data-visible', 'false')
      },
    }
    readyRef.current(handle)
  }, [])

  return (
    <div className="relative h-full w-full overflow-hidden rounded-xl border border-slate-200 bg-slate-50 motion-safe:animate-[route-fade_400ms_ease-out]">
      <svg
        ref={svgRef}
        role="img"
        aria-label={label}
        viewBox={`0 0 ${WIDTH} 600`}
        preserveAspectRatio="xMidYMid meet"
        className="h-full w-full"
        data-testid="synthetic-route-map"
      >
        <defs>
          <pattern id="synthetic-grid" width="40" height="40" patternUnits="userSpaceOnUse">
            <path d="M 40 0 L 0 0 0 40" fill="none" stroke="#e2e8f0" strokeWidth="1" />
          </pattern>
        </defs>
        <rect width="100%" height="100%" fill="url(#synthetic-grid)" />
        <polyline
          ref={routeRef}
          data-testid="route-line"
          points=""
          fill="none"
          stroke="#2563eb"
          strokeWidth="7"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
        <g ref={headRef} data-testid="route-head" data-visible="false" className="data-[visible=false]:hidden">
          <circle r="16" fill="#93c5fd" opacity="0.45" />
          <circle r="7" fill="#ffffff" stroke="#2563eb" strokeWidth="3" />
        </g>
        <g ref={startRef} data-testid="start-marker" data-visible="false" className="data-[visible=false]:hidden">
          <circle r="13" fill="#0f172a" />
          <text textAnchor="middle" dy="5" fontSize="14" fontWeight="600" fill="#ffffff">
            A
          </text>
        </g>
        <g ref={endRef} data-testid="end-marker" data-visible="false" className="data-[visible=false]:hidden">
          <circle r="13" fill="#4f46e5" />
          <text textAnchor="middle" dy="5" fontSize="14" fontWeight="600" fill="#ffffff">
            B
          </text>
        </g>
      </svg>
      <p className="absolute top-2 left-2 rounded-md bg-amber-100 px-2 py-1 text-xs font-semibold text-amber-900 shadow-sm">
        Synthetic demonstration · not a real map or route
      </p>
    </div>
  )
}
