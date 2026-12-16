import type { CommuteJobState } from '../../types/commute'
import { jobCommuteView, useCommuteScope } from '../CommuteScope'
import { formatDistance, formatDuration, stateShortLabel, usableEstimate } from '../format'

/** States worth a line on a card; the rest are explained in the job details. */
const SHOWN_WITHOUT_ESTIMATE = new Set(['Remote', 'AreaOnly', 'Unconfirmed', 'BudgetExceeded', 'Unavailable', 'Pending'])

/**
 * Compact commute line for a recommendation card. Neutral styling: a duration is
 * never graded as good or bad. Measurements come only from this page's POST result.
 */
export default function CommuteBadge({ jobId, serverState }: { jobId: string; serverState: CommuteJobState | undefined }) {
  const scope = useCommuteScope()
  if (!scope) return null
  const view = jobCommuteView(scope, jobId, serverState)
  const estimate = view.state === 'Available' ? view.outcome?.estimate : null

  if (usableEstimate(estimate)) {
    return (
      <p className="mt-2 flex flex-wrap items-center gap-x-1.5 text-xs text-slate-600" data-testid="commute-badge">
        <CarIcon />
        <span>
          <span className="sr-only">Morning commute: </span>
          Driving · <span className="font-medium text-slate-800 tabular-nums">{formatDuration(estimate.seconds)}</span> ·{' '}
          <span className="tabular-nums">{formatDistance(estimate.meters)}</span>
        </span>
        <span className="text-slate-400">
          · <span translate="no">{estimate.attribution}</span>
        </span>
      </p>
    )
  }
  if (view.calculating || SHOWN_WITHOUT_ESTIMATE.has(view.state)) {
    return (
      <p className="mt-2 flex items-center gap-1.5 text-xs text-slate-500" data-testid="commute-badge">
        <CarIcon />
        <span>
          <span className="sr-only">Commute: </span>
          {view.calculating ? stateShortLabel.Pending : stateShortLabel[view.state]}
        </span>
      </p>
    )
  }
  return null
}

function CarIcon() {
  return (
    <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-3.5 w-3.5 shrink-0 text-slate-400">
      <path d="M5.2 4.6A2 2 0 0 1 7.1 3.3h5.8a2 2 0 0 1 1.9 1.3l1.2 3.4H17a1 1 0 0 1 1 1v4.5a1 1 0 0 1-1 1h-.6a2 2 0 0 1-3.9 0H7.5a2 2 0 0 1-3.9 0H3a1 1 0 0 1-1-1V9a1 1 0 0 1 1-1h.8l1.4-3.4Zm1.6.6L5.9 8h8.2l-.9-2.8a.5.5 0 0 0-.5-.3H7.3a.5.5 0 0 0-.5.3Z" />
    </svg>
  )
}
