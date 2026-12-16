import { lazy, Suspense, useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import Button from '../../components/Button'
import Modal from '../../components/Modal'
import type { CommuteEstimate, WorkplacePrecision } from '../../types/commute'
import { previewErrorMessage, type RoutePreviewError } from '../errors'
import {
  formatDistance,
  formatDuration,
  formatMalaysiaDateTime,
  isKnownPrecision,
  precisionDescription,
  precisionLabel,
  reasonMessages,
  runStatusLabel,
} from '../format'
import { RoutePreviewRequestError, type RoutePreviewProvider, type RoutePreviewResult } from './contract'
import { boundsOf, decodePolyline, easeOut, partialPath, preparePath, type RoutePath } from './geometry'
import type { RouteMapHandle } from './map/types'

const SyntheticRouteMap = lazy(() => import('./map/SyntheticRouteMap'))
const GoogleRouteMap = lazy(() => import('./map/GoogleRouteMap'))

/** Progressive drawing time, a design guideline rather than a rule. */
export const ROUTE_DRAW_MS = 2000
/** Pause after the markers appear before the line starts drawing. */
export const MARKER_LEAD_MS = 250

export function prefersReducedMotion(): boolean {
  return typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches
}

interface CommuteRoutePreviewProps {
  jobId: string
  jobTitle: string
  companyName: string
  /** The estimate already shown on the page; replaced by the preview's own estimate when it arrives. */
  estimate: CommuteEstimate
  precision: string
  /** Which renderer may draw the geometry. */
  kind: RoutePreviewProvider['kind']
  /** The single request started by "View commute route". Never started here. */
  request: Promise<RoutePreviewResult>
  /** The server answered PreviewDisabled. */
  onDisabled?: () => void
  onClose: () => void
}

type Geometry =
  | { status: 'loading' }
  | { status: 'ready'; path: RoutePath }
  | { status: 'malformed' }
  | { status: 'failed'; message: string; reasons?: string[] }
type DrawPhase = 'waiting' | 'drawing' | 'complete'

/**
 * Opened only by "View commute route". Geometry is requested once per opening and
 * kept in this component's state only; closing discards it. Replay re-runs the
 * animation on the same map and geometry and makes no request.
 */
export default function CommuteRoutePreview({ jobTitle, companyName, estimate: pageEstimate, precision: pagePrecision, kind, request, onDisabled, onClose }: CommuteRoutePreviewProps) {
  const [geometry, setGeometry] = useState<Geometry>({ status: 'loading' })
  // The preview's own measurements, from its initiating POST only.
  const [delivered, setDelivered] = useState<{ estimate: CommuteEstimate; precision: string } | null>(null)
  const latestDisabled = useRef(onDisabled)
  latestDisabled.current = onDisabled
  const [mapFailed, setMapFailed] = useState(false)
  const [handle, setHandle] = useState<RouteMapHandle | null>(null)
  const [phase, setPhase] = useState<DrawPhase>('waiting')
  const [replays, setReplays] = useState(0)
  const synthetic = kind === 'synthetic'

  // Subscribing twice (Strict Mode) is harmless: the request itself was started once, by the click.
  useEffect(() => {
    let active = true
    request.then(
      (result) => {
        if (active) apply(result)
      },
      (error: unknown) => {
        if (!active || (error instanceof DOMException && error.name === 'AbortError')) return
        const code: RoutePreviewError = error instanceof RoutePreviewRequestError ? error.code : 'unknown'
        if (code === 'disabled') latestDisabled.current?.()
        setGeometry({ status: 'failed', message: previewErrorMessage[code] })
      },
    )
    function apply(result: RoutePreviewResult) {
      switch (result.kind) {
        case 'route':
          if (result.estimate) setDelivered({ estimate: result.estimate, precision: result.precision ?? 'Unknown' })
          try {
            setGeometry({ status: 'ready', path: preparePath(decodePolyline(result.encodedPolyline)) })
          } catch {
            setGeometry({ status: 'malformed' })
          }
          return
        case 'no-geometry':
          setDelivered({ estimate: result.estimate, precision: result.precision })
          setGeometry({ status: 'malformed' })
          return
        case 'outcome':
          setGeometry({ status: 'failed', message: outcomeMessage(result.state), reasons: result.reasons })
          return
        case 'run':
          setGeometry({ status: 'failed', message: runMessage(result.status) })
          return
        default:
          setGeometry({ status: 'failed', message: previewErrorMessage.unknown })
      }
    }
    return () => {
      active = false
    }
  }, [request])

  const estimate = delivered?.estimate ?? pageEstimate
  const precision = delivered?.precision ?? pagePrecision

  const path = geometry.status === 'ready' ? geometry.path : null

  // Fit, show markers, then draw from the starting location along the real geometry.
  useEffect(() => {
    if (!handle || !path) return
    let frame = 0
    let timer: number | undefined
    handle.fit(boundsOf(path.points))
    handle.showMarkers(path.points[0], path.points[path.points.length - 1])
    if (prefersReducedMotion()) {
      handle.draw(path.points, null)
      setPhase('complete')
      return
    }
    handle.draw([path.points[0]], null)
    setPhase('drawing')
    timer = window.setTimeout(() => {
      const started = performance.now()
      const step = (now: number) => {
        const t = (now - started) / ROUTE_DRAW_MS
        if (t >= 1) {
          handle.draw(path.points, null)
          setPhase('complete')
          return
        }
        const { visible, head } = partialPath(path, easeOut(t))
        handle.draw(visible, head)
        frame = requestAnimationFrame(step)
      }
      frame = requestAnimationFrame(step)
    }, MARKER_LEAD_MS)
    return () => {
      window.clearTimeout(timer)
      cancelAnimationFrame(frame)
    }
  }, [handle, path, replays])

  const onReady = useCallback((value: RouteMapHandle) => setHandle(value), [])
  const onMapError = useCallback(() => setMapFailed(true), [])
  const Renderer = synthetic ? SyntheticRouteMap : GoogleRouteMap
  const known: WorkplacePrecision | null = isKnownPrecision(precision) ? precision : null
  const mapLabel = `${synthetic ? 'Synthetic demonstration route' : 'Map of the morning driving route'} from your starting location (A) to the workplace (B)`

  return (
    <Modal
      title="Commute route preview"
      placement="large"
      onClose={onClose}
      description={
        <>
          <span className="font-medium text-slate-800">{jobTitle}</span> · {companyName}
        </>
      }
      footer={
        <div className="flex flex-wrap justify-end gap-2">
          <Button onClick={() => setReplays((value) => value + 1)} disabled={!handle || !path || phase === 'drawing'}>
            Replay animation
          </Button>
          <Button variant="primary" onClick={onClose}>
            Close
          </Button>
        </div>
      }
    >
      {synthetic && (
        <p role="note" className="mb-4 rounded-lg border border-amber-300 bg-amber-50 px-3 py-2 text-sm text-amber-900">
          <span className="font-semibold">Synthetic demonstration.</span> The route and values are sample data, not a real commute
          estimate or Google Maps result.
        </p>
      )}
      <div className="grid min-h-0 gap-5 lg:h-full lg:grid-cols-[minmax(0,7fr)_minmax(16rem,3fr)]">
        <div className="relative h-[42dvh] min-h-64 lg:h-full lg:min-h-[24rem]" aria-busy={geometry.status === 'loading'}>
          {geometry.status === 'loading' && <MapMessage role="status">Loading the route…</MapMessage>}
          {geometry.status === 'failed' && (
            <MapMessage role="alert">
              {geometry.message}
              {geometry.reasons && reasonMessages(geometry.reasons).length > 0 && (
                <ul className="mt-2 list-disc pl-5 text-left text-xs">
                  {reasonMessages(geometry.reasons).map((text) => (
                    <li key={text}>{text}</li>
                  ))}
                </ul>
              )}
            </MapMessage>
          )}
          {geometry.status === 'malformed' && (
            <MapMessage role="alert">The route shape could not be shown. The commute details are still shown.</MapMessage>
          )}
          {path && mapFailed && <MapMessage role="alert">The map could not be loaded. The commute details are still shown.</MapMessage>}
          {path && !mapFailed && (
            <Suspense fallback={<MapMessage role="status">Loading the map…</MapMessage>}>
              <Renderer onReady={onReady} onError={onMapError} label={mapLabel} />
            </Suspense>
          )}
        </div>

        <section aria-labelledby="route-info-heading" className="min-w-0 space-y-4">
          <h3 id="route-info-heading" className="text-sm font-semibold text-slate-900">
            Morning commute · Driving
          </h3>
          <dl
            className={`grid grid-cols-2 gap-3 rounded-xl border p-4 transition-colors duration-500 ${
              phase === 'complete' ? 'border-indigo-200 bg-indigo-50/60' : 'border-slate-200 bg-white'
            }`}
          >
            <div>
              <dt className="text-xs text-slate-500">Estimated travel time</dt>
              <dd className="text-2xl font-semibold text-slate-900 tabular-nums">{formatDuration(estimate.seconds)}</dd>
            </div>
            <div>
              <dt className="text-xs text-slate-500">Driving distance</dt>
              <dd className="text-2xl font-semibold text-slate-900 tabular-nums">{formatDistance(estimate.meters)}</dd>
            </div>
          </dl>
          <dl className="space-y-3 text-sm">
            <Row term="Route">
              <span className="inline-flex items-center gap-1.5">
                <Dot className="bg-slate-900" label="A" /> Starting location
              </span>
              <span className="mx-1 text-slate-400" aria-hidden="true">
                →
              </span>
              <span className="inline-flex items-center gap-1.5">
                <Dot className="bg-indigo-600" label="B" /> Workplace
              </span>
            </Row>
            <Row term="Departure">{formatMalaysiaDateTime(estimate.departureUtc)} (Malaysia time)</Row>
            <Row term="Traffic">Traffic-aware estimate. Traffic is a prediction and actual journeys vary.</Row>
            <Row term="Workplace">
              {known ? (
                <>
                  <span className="font-medium text-slate-800">{precisionLabel[known]}</span>
                  <span className="block text-slate-600">{precisionDescription[known]}</span>
                </>
              ) : (
                'Not stated'
              )}
            </Row>
          </dl>
          <p className="text-xs text-slate-500">
            {synthetic ? (
              'Sample values for demonstration.'
            ) : (
              <>
                Estimate{path ? ' and route' : ''} from <span translate="no">{estimate.attribution}</span>.
              </>
            )}{' '}
            Shown only while this preview is open; nothing is saved.
          </p>
        </section>
      </div>
    </Modal>
  )
}

function outcomeMessage(state: string): string {
  switch (state) {
    case 'InvalidGeometry':
      return 'The route shape could not be shown. The commute details are still shown.'
    case 'InvalidOrigin':
      return 'Your starting location could not be confirmed for a route. Check it in Commute settings.'
    case 'Unconfirmed':
      return 'The actual workplace could not be confirmed, so no route can be shown.'
    case 'AreaOnly':
      return 'The workplace location is too broad to show a route.'
    case 'Remote':
      return 'Remote position — there is no commute route.'
    case 'BudgetExceeded':
      return 'The daily route-preview limit has been reached. The commute details are still shown.'
    case 'Stale':
      return 'This route preview is out of date because the job or your settings changed. Close it and recalculate.'
    default:
      return 'Route maps are currently unavailable. The commute details are still shown.'
  }
}

function runMessage(status: string): string {
  if (status === 'Cancelled') return 'The route preview was cancelled. No route was produced.'
  if (status === 'Interrupted') return 'The route preview was interrupted on the server. Nothing is resent automatically.'
  const label = (runStatusLabel as Record<string, string>)[status]
  return `The route preview did not finish${label ? ` (${label.toLowerCase()})` : ''}. The commute details are still shown.`
}

function MapMessage({ role, children }: { role: 'status' | 'alert'; children: ReactNode }) {
  return (
    <div role={role} className="flex h-full flex-col items-center justify-center rounded-xl border border-dashed border-slate-300 bg-slate-50 p-6 text-center text-sm text-slate-600">
      {children}
    </div>
  )
}

function Row({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-xs font-medium text-slate-500">{term}</dt>
      <dd className="mt-0.5 text-slate-700">{children}</dd>
    </div>
  )
}

function Dot({ className, label }: { className: string; label: string }) {
  return (
    <span aria-hidden="true" className={`inline-flex h-5 w-5 items-center justify-center rounded-full text-[10px] font-semibold text-white ${className}`}>
      {label}
    </span>
  )
}
