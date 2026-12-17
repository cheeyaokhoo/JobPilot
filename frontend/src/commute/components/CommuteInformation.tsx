import { lazy, Suspense, useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import type { Availability } from '../../types/jobs'
import type { CommuteEstimate, CommuteJobState } from '../../types/commute'
import { jobCommuteView, useCommuteScope } from '../CommuteScope'
import { startErrorMessage } from '../errors'
import {
  formatDistance,
  formatDuration,
  formatMalaysiaDateTime,
  isActiveRun,
  isKnownPrecision,
  precisionDescription,
  precisionLabel,
  usableEstimate,
} from '../format'
import { useRoutePreviewProvider, type RoutePreviewResult } from '../preview/provider'
import CommuteProgress, { TEMPORARY_INSTRUCTION } from './CommuteProgress'
import CommuteStatusMessage from './CommuteStatusMessage'

// Loaded only when "View commute route" is pressed.
const CommuteRoutePreview = lazy(() => import('../preview/CommuteRoutePreview'))

interface CommuteInformationProps {
  jobId: string
  jobTitle: string
  companyName: string
  availability: Availability
  /** Operational state from the job or recommendation response; undefined when not known. */
  serverState: CommuteJobState | undefined
  /** Daily Digest context: the calculation is requested for this job of that edition. */
  digestId?: string
}

/**
 * Commute details for one job, shared by Recommendations, Job Explorer and My Jobs.
 * Calculation is a paid, single-job operation that only starts from the button.
 * Measurements appear only from this page's own POST result and are never saved.
 */
export default function CommuteInformation({ jobId, jobTitle, companyName, availability, serverState, digestId }: CommuteInformationProps) {
  const scope = useCommuteScope()
  const provider = useRoutePreviewProvider()
  const [preview, setPreview] = useState<PreviewSession | null>(null)
  const session = useRef<PreviewSession | null>(null)
  const previewTrigger = useRef<HTMLButtonElement>(null)
  const restoreFocus = useRef(false)

  // The trigger is disabled before the lazy dialog can capture its opener.
  useEffect(() => {
    if (preview || !restoreFocus.current) return
    restoreFocus.current = false
    previewTrigger.current?.focus()
  }, [preview])

  /** Ends the open preview: stops waiting for it and drops its route and measurements. */
  const closePreview = useCallback(() => {
    const current = session.current
    session.current = null
    if (current) {
      current.controller.abort()
      current.release()
    }
    setPreview(null)
  }, [])

  // Leaving the page (including sign-out and switching accounts) closes the preview.
  useEffect(() => () => {
    const current = session.current
    session.current = null
    current?.controller.abort()
    current?.release()
  }, [])

  const view = scope ? jobCommuteView(scope, jobId, serverState) : null
  const pageEstimate = view?.state === 'Available' && usableEstimate(view.outcome?.estimate) ? view.outcome!.estimate! : null
  // Settings changed, results were invalidated or a recalculation replaced the estimate: the preview is obsolete.
  useEffect(() => {
    if (preview && (!pageEstimate || pageEstimate !== preview.estimate)) closePreview()
  }, [preview, pageEstimate, closePreview])

  if (!scope || !view) return null

  const op = scope.operation
  const mine = 'jobId' in op && op.mode === 'Single' && op.jobId === jobId
  const outcome = view.outcome
  const estimate = pageEstimate
  const previewOffered = provider.available && !scope.previewDisabled
  const eligible = availability === 'Active' || availability === 'Candidate'
  const otherRunning = (scope.busy && !mine) || (op.phase === 'recovered' && isActiveRun(op.run))
  const calculating = mine && (op.phase === 'preparing' || op.phase === 'waiting')
  const headingId = `commute-heading-${jobId}`
  const canCalculate = view.state !== 'Remote' && view.state !== 'OriginRequired'
  const recalc = estimate !== null || outcome !== null || view.state === 'Stale'

  /** One paid preview request per press. Started here, never in an effect, so Strict Mode cannot repeat it. */
  function openPreview() {
    if (!estimate || !scope || session.current || !previewOffered) return
    const release = scope.claimPreview()
    if (!release) return
    const controller = new AbortController()
    const request = provider.load(jobId, controller.signal)
    const current: PreviewSession = { controller, release, request, estimate }
    session.current = current
    // The page's single operation is free again once the preview has an answer.
    request.then(release, release)
    setPreview(current)
  }

  return (
    <section aria-labelledby={headingId} className="rounded-xl border border-slate-200 p-4" data-testid="commute-information">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <h3 id={headingId} className="text-sm font-semibold text-slate-900">
          Commute
        </h3>
        <p className="text-xs text-slate-500">Morning commute · Driving · Starting location → Workplace</p>
      </div>

      <div className="mt-3 space-y-3">
        {calculating ? (
          <div className="space-y-2">
            <p className="text-sm font-medium text-slate-800">Calculating the commute…</p>
            {op.phase === 'waiting' && <CommuteProgress run={op.run} cancel={op.cancel} onCancel={scope.cancel} showCounts={false} />}
            <p className="text-xs text-slate-500">{TEMPORARY_INSTRUCTION}</p>
          </div>
        ) : estimate ? (
          <div className="space-y-3">
            <dl className="grid grid-cols-2 gap-3 rounded-lg bg-slate-50 p-3">
              <div>
                <dt className="text-xs text-slate-500">Estimated travel time</dt>
                <dd className="text-xl font-semibold text-slate-900 tabular-nums">{formatDuration(estimate.seconds)}</dd>
              </div>
              <div>
                <dt className="text-xs text-slate-500">Driving distance</dt>
                <dd className="text-xl font-semibold text-slate-900 tabular-nums">{formatDistance(estimate.meters)}</dd>
              </div>
            </dl>
            <dl className="space-y-2 text-sm">
              <Item term="Departure">{formatMalaysiaDateTime(estimate.departureUtc)} (Malaysia time)</Item>
              <Item term="Traffic">Traffic-aware estimate. Traffic is a prediction and actual journeys vary.</Item>
              <Item term="Workplace">
                {outcome && isKnownPrecision(outcome.precision) ? (
                  <>
                    <span className="font-medium text-slate-800">{precisionLabel[outcome.precision]}</span>
                    <span className="block text-xs text-slate-600">{precisionDescription[outcome.precision]}</span>
                  </>
                ) : (
                  'Not stated'
                )}
              </Item>
            </dl>
            <p className="text-xs text-slate-500">
              Estimate from <span translate="no" className="font-medium text-slate-600">{estimate.attribution}</span>, calculated{' '}
              {formatMalaysiaDateTime(estimate.calculatedUtc)}. Temporary: shown only on this page and not saved.
            </p>
          </div>
        ) : (
          <CommuteStatusMessage state={view.state} reasons={outcome?.reasons} />
        )}

        {view.state === 'Pending' && !calculating && (
          <p className="text-xs text-slate-500">Estimates are delivered only to the page that started the calculation.</p>
        )}

        {mine && op.phase === 'failed' && (
          <Alert tone="error">
            {startErrorMessage[op.error]}
          </Alert>
        )}
        {mine && op.phase === 'disconnected' && (
          <div className="space-y-2 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">
            <p>
              The connection was lost before the estimate arrived. The calculation may still finish on the server and count towards
              your limit, but its estimate cannot be shown here. Nothing is resent automatically.
            </p>
            <CommuteProgress run={op.run} cancel={op.cancel} onCancel={scope.cancel} showCounts={false} />
          </div>
        )}
        {op.phase === 'invalidated' && (
          <p className="text-xs text-slate-600">Your commute settings changed, so earlier estimates were cleared.</p>
        )}

        {canCalculate && !calculating && (
          <div className="flex flex-wrap items-center gap-2">
            {eligible ? (
              <Button
                size="sm"
                variant={estimate ? 'secondary' : 'primary'}
                onClick={() => scope.calculate(digestId ? { mode: 'Digest', digestId, jobId } : { mode: 'Single', jobId })}
                disabled={scope.busy || otherRunning || view.state === 'Pending'}
              >
                {recalc ? 'Recalculate commute' : 'Calculate commute'}
              </Button>
            ) : (
              <p className="text-xs text-slate-500">Commutes can only be calculated for open or unverified listings.</p>
            )}
            {estimate && (
              <Button
                size="sm"
                ref={previewTrigger}
                onClick={openPreview}
                disabled={!previewOffered || preview !== null || scope.busy || otherRunning}
                aria-describedby={previewOffered ? undefined : `route-unavailable-${jobId}`}
              >
                View commute route
              </Button>
            )}
            {estimate && !previewOffered && (
              <span id={`route-unavailable-${jobId}`} className="text-xs text-slate-500">
                {scope.previewDisabled ? 'Route maps are turned off on the server.' : 'Route maps are not available yet.'}
              </span>
            )}
            {eligible && otherRunning && <span className="text-xs text-slate-500">Another commute calculation is running.</span>}
          </div>
        )}
      </div>

      {preview && estimate === preview.estimate && (
        <Suspense fallback={<p role="status" className="mt-3 text-sm text-slate-500">Opening the route preview…</p>}>
          <CommuteRoutePreview
            jobId={jobId}
            jobTitle={jobTitle}
            companyName={companyName}
            estimate={estimate}
            precision={outcome?.precision ?? 'Unknown'}
            kind={provider.kind}
            request={preview.request}
            onDisabled={scope.markPreviewDisabled}
            onClose={() => {
              restoreFocus.current = true
              closePreview()
            }}
          />
        </Suspense>
      )}
    </section>
  )
}

interface PreviewSession {
  controller: AbortController
  release: () => void
  request: Promise<RoutePreviewResult>
  /** The page estimate the preview was opened for. */
  estimate: CommuteEstimate
}

function Item({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div className="grid grid-cols-[6rem_minmax(0,1fr)] gap-2">
      <dt className="text-xs font-medium text-slate-500">{term}</dt>
      <dd className="text-slate-700">{children}</dd>
    </div>
  )
}
