import { Link } from 'react-router-dom'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import { formatDateTime, formatRelative } from '../../jobs/format'
import type { MatchingRun } from '../../types/matching'
import { runErrorMessage } from '../errors'
import { isActive, runOutcomeNote, runStatusLabel } from '../format'
import type { RunNotice, RunView } from '../useMatchingRun'

interface RunPanelProps {
  view: RunView
  pending: 'start' | 'cancel' | null
  notice: RunNotice | null
  cancelRequested: boolean
  pollPaused: boolean
  onStart: () => void
  onCancel: () => void
  onResumePolling: () => void
  onReload: () => void
}

const statusTone: Record<MatchingRun['status'], string> = {
  Queued: 'border-sky-200 bg-sky-50 text-sky-800',
  Running: 'border-sky-200 bg-sky-50 text-sky-800',
  Succeeded: 'border-emerald-200 bg-emerald-50 text-emerald-800',
  PartialFailure: 'border-amber-200 bg-amber-50 text-amber-800',
  Failed: 'border-red-200 bg-red-50 text-red-800',
  Interrupted: 'border-amber-200 bg-amber-50 text-amber-800',
  Cancelled: 'border-slate-200 bg-slate-50 text-slate-700',
}

/** Latest matching run: status, persisted progress counts and the Generate / Refresh / Cancel actions. */
export default function RunPanel(props: RunPanelProps) {
  const { view, pending, notice, cancelRequested, pollPaused, onStart, onCancel, onResumePolling, onReload } = props
  const run = view.status === 'ready' ? view.run : null
  const active = isActive(run)

  return (
    <section aria-labelledby="matching-status-heading" className="rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 id="matching-status-heading" className="text-sm font-semibold text-slate-900">
            Matching status
          </h2>
          <div aria-live="polite" aria-atomic="true" className="mt-1.5 text-sm">
            {view.status === 'loading' && <span className="text-slate-500">Checking your latest matching run…</span>}
            {view.status === 'none' && <span className="text-slate-700">You have not requested matching yet.</span>}
            {view.status === 'error' && <span className="text-red-700">The matching status could not be loaded.</span>}
            {run && (
              <span className="inline-flex flex-wrap items-center gap-2">
                <span className={`inline-flex items-center rounded-full border px-2 py-0.5 text-xs font-semibold ${statusTone[run.status]}`}>
                  {cancelRequested ? 'Cancellation requested' : runStatusLabel[run.status]}
                </span>
                <span className="text-xs text-slate-500">
                  {run.completedAt ? `Finished ${formatDateTime(run.completedAt)}` : `Requested ${formatRelative(run.requestedAt)}`}
                </span>
              </span>
            )}
          </div>
        </div>
        <div className="flex flex-wrap gap-2">
          {view.status === 'error' && <Button onClick={onReload}>Try again</Button>}
          {(view.status === 'none' || (run && !active)) && (
            <Button variant="primary" onClick={onStart} disabled={pending !== null}>
              {pending === 'start' ? 'Requesting…' : view.status === 'none' ? 'Generate matches' : 'Refresh matches'}
            </Button>
          )}
          {active && (
            <Button onClick={onCancel} disabled={pending !== null || cancelRequested}>
              {pending === 'cancel' ? 'Requesting cancellation…' : cancelRequested ? 'Cancellation requested' : 'Cancel matching'}
            </Button>
          )}
        </div>
      </div>

      {run && (
        <dl className="mt-4 grid grid-cols-2 gap-3 text-sm sm:grid-cols-4">
          <Count label="Eligible jobs" value={run.status === 'Queued' ? null : run.candidateCount} />
          <Count label="Jobs scored" value={run.status === 'Queued' ? null : run.analysedCount} />
          <Count label="AI analyses reused" value={run.status === 'Queued' ? null : run.cacheHitCount} />
          <Count label="Recommended" value={active ? null : run.recommendedCount} pendingText={active ? 'When finished' : undefined} />
        </dl>
      )}

      {active && (
        <p className="mt-3 text-xs leading-5 text-slate-500">
          {run?.status === 'Queued' ? 'Waiting for a free matching worker.' : 'Counts update as work completes.'} Progress is checked
          every few seconds while this page is open. Leaving the page does not stop matching.
          {cancelRequested && ' Cancellation has been requested; the run is shown as cancelled once it has actually stopped.'}
        </p>
      )}

      {run && !active && runOutcomeNote(run) && (
        <p className="mt-3 rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900">{runOutcomeNote(run)}</p>
      )}

      {pollPaused && (
        <div className="mt-3 flex flex-wrap items-center gap-3">
          <p className="flex-1 text-sm text-red-700">Progress could not be refreshed. Matching continues on the server.</p>
          <Button size="sm" onClick={onResumePolling}>
            Check again
          </Button>
        </div>
      )}

      {notice && notice.outcome !== 'started' && notice.outcome !== 'cancel-requested' && (
        <div className="mt-3">
          <Alert tone={notice.tone}>
            {runErrorMessage(notice.outcome, notice.lastRequestedAt, formatRelative)}
            {notice.outcome === 'profile-required' && (
              <>
                {' '}
                <Link to="/search-profile" className="font-medium underline">
                  Open Search Profile
                </Link>
              </>
            )}
          </Alert>
        </div>
      )}
      {notice?.outcome === 'started' && (
        <p role="status" className="mt-3 text-sm text-emerald-800">
          Matching requested. You can keep browsing; your current recommendations stay available until the new results are ready.
        </p>
      )}
    </section>
  )
}

function Count({ label, value, pendingText }: { label: string; value: number | null; pendingText?: string }) {
  return (
    <div className="rounded-lg bg-slate-50 px-3 py-2">
      <dt className="text-xs text-slate-500">{label}</dt>
      <dd className="text-base font-semibold text-slate-900">
        {value === null ? <span className="text-sm font-normal text-slate-500">{pendingText ?? '—'}</span> : value.toLocaleString('en-MY')}
      </dd>
    </div>
  )
}
