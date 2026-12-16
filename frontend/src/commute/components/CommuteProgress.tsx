import Button from '../../components/Button'
import type { CommuteProgress as Progress } from '../../types/commute'
import type { CancelState } from '../CommuteScope'
import { isActiveRun, runStatusLabel } from '../format'

export const TEMPORARY_INSTRUCTION = 'Commute estimates are temporary. Keep this page open to view your results.'

/**
 * Operational progress from GET /commute/runs/{id}: the real status and counts,
 * never a made-up percentage. The counter covers workplace checks only, so routing
 * can still be running when it reaches the total.
 */
export default function CommuteProgress({
  run,
  cancel,
  onCancel,
  showCounts = true,
}: {
  run: Progress | null
  cancel: CancelState
  onCancel: () => void
  showCounts?: boolean
}) {
  const active = run === null || isActiveRun(run)
  const allChecked = run !== null && run.total > 0 && run.processed >= run.total && isActiveRun(run)
  return (
    <div className="space-y-2">
      <p role="status" aria-live="polite" className="text-sm text-slate-700">
        {run === null ? (
          'Starting the commute calculation…'
        ) : (
          <>
            <span className="font-medium text-slate-900">{cancel === 'requested' && active ? 'Cancellation requested' : runStatusLabel[run.status]}</span>
            {showCounts && run.total > 0 && (
              <>
                {' · '}
                {run.processed.toLocaleString('en-MY')} of {run.total.toLocaleString('en-MY')} {run.total === 1 ? 'workplace' : 'workplaces'} checked
              </>
            )}
            {allChecked && ' · Calculating routes…'}
          </>
        )}
      </p>
      {active && (
        <div className="flex flex-wrap items-center gap-2">
          <Button size="sm" onClick={onCancel} disabled={run === null || cancel === 'requesting' || cancel === 'requested'}>
            {cancel === 'requesting' ? 'Requesting cancellation…' : cancel === 'requested' ? 'Cancellation requested' : 'Cancel calculation'}
          </Button>
          {cancel === 'failed' && <span className="text-xs text-red-700">Cancellation could not be requested. Try again.</span>}
          {cancel === 'requested' && <span className="text-xs text-slate-500">The calculation stops at its next safe point.</span>}
        </div>
      )}
      {cancel === 'finished' && <p className="text-xs text-slate-500">The calculation had already finished.</p>}
    </div>
  )
}
