import { Link } from 'react-router-dom'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import { useCommuteScope, type CommuteOperation } from '../CommuteScope'
import { startErrorMessage } from '../errors'
import { formatDepartureTime, isActiveRun, runStatusLabel } from '../format'
import CommuteProgress, { TEMPORARY_INSTRUCTION } from './CommuteProgress'

/** Batch limit applied by the server: it selects up to 20 current recommendations in ranking order. */
export const BATCH_LIMIT = 20

type BatchInput = { mode: 'Recommendations' } | { mode: 'Digest'; digestId: string }

interface CommuteRunPanelProps {
  /** Defaults to the Recommendations batch. The Daily Digest passes its edition. */
  request?: BatchInput
  /** What the batch covers, shown under the button. */
  description?: string
  /** Where estimates appear after a batch. */
  resultsHint?: string
}

const RECOMMENDATIONS: BatchInput = { mode: 'Recommendations' }

/**
 * Batch commute calculation. Independent of matching: neither starts the other.
 * The server chooses the jobs; only the mode (and Digest ID) is sent.
 */
export default function CommuteRunPanel({ request = RECOMMENDATIONS, description, resultsHint }: CommuteRunPanelProps = {}) {
  const scope = useCommuteScope()
  if (!scope) return null
  const { settings, operation: op } = scope
  const ready = settings.status === 'ready' ? settings.settings : null
  const recoveredActive = op.phase === 'recovered' && isActiveRun(op.run)
  const batchMode = request.mode
  const batchRunning = 'mode' in op && op.mode === batchMode && (op.phase === 'preparing' || op.phase === 'waiting')
  const singleRunning = scope.busy && !batchRunning
  const blocked = settings.status === 'none' || (ready !== null && !ready.isEnabled)

  return (
    <section aria-labelledby="commute-run-heading" className="rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 id="commute-run-heading" className="text-sm font-semibold text-slate-900">
            Commute estimates
          </h2>
          <p className="mt-1 text-sm text-slate-700" data-testid="commute-summary">
            {settings.status === 'unknown' && <span className="text-slate-500">Checking your commute settings…</span>}
            {settings.status === 'error' && <span className="text-slate-500">Your commute settings could not be checked.</span>}
            {settings.status === 'none' && (
              <>
                Set your starting location to calculate commutes.{' '}
                <Link to="/commute-settings" className="font-medium text-indigo-700 hover:text-indigo-900">
                  Commute settings
                </Link>
              </>
            )}
            {ready && !ready.isEnabled && (
              <>
                Commute analysis is turned off.{' '}
                <Link to="/commute-settings" className="font-medium text-indigo-700 hover:text-indigo-900">
                  Commute settings
                </Link>
              </>
            )}
            {ready?.isEnabled && <>Morning commute · Driving · {formatDepartureTime(ready.departureTime)}</>}
          </p>
        </div>
        {!batchRunning && !recoveredActive && (
          <Button onClick={() => scope.calculate(request)} disabled={scope.busy || blocked}>
            Calculate commutes
          </Button>
        )}
      </div>

      {!batchRunning && !recoveredActive && (
        <p className="mt-2 text-xs leading-5 text-slate-500">
          {description ??
            `Calculates the morning driving time for your top ${BATCH_LIMIT} current recommendations, in ranking order. Filters do not change which jobs are included.`}{' '}
          Each calculation counts towards your daily limit and runs only when you ask.
          {singleRunning && ' A single-job calculation is running.'}
        </p>
      )}

      <div className="mt-3 space-y-3 empty:hidden">
        {batchRunning && (
          <>
            {op.phase === 'waiting' ? (
              <CommuteProgress run={op.run} cancel={op.cancel} onCancel={scope.cancel} />
            ) : (
              <p role="status" className="text-sm text-slate-700">
                Preparing the commute calculation…
              </p>
            )}
            {op.phase === 'waiting' && op.pollPaused && (
              <div className="flex flex-wrap items-center gap-3">
                <p className="flex-1 text-sm text-red-700">Progress could not be refreshed. The calculation continues on the server.</p>
                <Button size="sm" onClick={scope.resumePolling}>
                  Check again
                </Button>
              </div>
            )}
            <p className="rounded-lg border border-sky-200 bg-sky-50 px-3 py-2 text-sm text-sky-900">{TEMPORARY_INSTRUCTION}</p>
          </>
        )}
        <Outcome op={op} mode={batchMode} resultsHint={resultsHint} onCancel={scope.cancel} onDismiss={scope.dismiss} />
      </div>
    </section>
  )
}

function Outcome({
  op,
  mode,
  resultsHint,
  onCancel,
  onDismiss,
}: {
  op: CommuteOperation
  mode: BatchInput['mode']
  resultsHint?: string
  onCancel: () => void
  onDismiss: () => void
}) {
  if (op.phase === 'finished' && op.mode === mode) {
    const { run, summary } = op
    const parts = [
      `${summary.available} ${summary.available === 1 ? 'estimate' : 'estimates'}`,
      summary.noCommute > 0 ? `${summary.noCommute} with no route needed (remote or broad area)` : null,
      summary.failed > 0 ? `${summary.failed} without an estimate` : null,
    ].filter(Boolean)
    const tone = run.status === 'Succeeded' ? 'success' : run.status === 'Partial' || run.status === 'Cancelled' ? 'info' : 'error'
    return (
      <div className="space-y-2">
        <Alert tone={tone}>
          <span className="font-medium">
            {run.status === 'Cancelled' ? 'Calculation cancelled.' : `Calculation ${runStatusLabel[run.status].toLowerCase()}.`}
          </span>{' '}
          {summary.total > 0 ? `${parts.join(', ')} for ${summary.total} ${summary.total === 1 ? 'job' : 'jobs'}.` : 'No estimates were delivered.'}
          {run.status === 'Partial' && ' Some jobs could not be estimated; open a job to see why.'}
        </Alert>
        {summary.total > 0 && (
          <p className="text-xs text-slate-500">
            {resultsHint ?? 'Estimates are shown on the recommendation cards and job details.'} They are temporary and disappear when you
            leave or reload this page.
          </p>
        )}
        <Button size="sm" onClick={onDismiss}>
          Dismiss
        </Button>
      </div>
    )
  }
  if (op.phase === 'failed' && op.mode === mode) {
    return (
      <Alert tone="error">
        {startErrorMessage[op.error]}
        {op.error === 'origin-required' && (
          <>
            {' '}
            <Link to="/commute-settings" className="font-medium underline">
              Open commute settings
            </Link>
          </>
        )}
      </Alert>
    )
  }
  if (op.phase === 'disconnected' && op.mode === mode) {
    const active = op.run === null || isActiveRun(op.run)
    return (
      <div className="space-y-2 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">
        <p>
          The connection was lost before the results arrived. The calculation may still finish on the server and count towards your
          limit, but its estimates cannot be shown here. Nothing is resent automatically.
        </p>
        <CommuteProgress run={op.run} cancel={op.cancel} onCancel={onCancel} />
        {!active && <p>Calculate commutes again to see estimates.</p>}
      </div>
    )
  }
  if (op.phase === 'recovered') {
    const active = isActiveRun(op.run)
    return (
      <div className="space-y-2 rounded-lg border border-slate-200 bg-slate-50 p-3 text-sm text-slate-700">
        <p>
          {active
            ? 'A commute calculation started earlier, for example before this page was reloaded, is still running. Its estimates are delivered only to the page that started it, so they cannot be shown here.'
            : 'The earlier commute calculation has finished. Its estimates were not delivered to this page. Calculate commutes again to see them.'}
        </p>
        <CommuteProgress run={op.run} cancel={op.cancel} onCancel={onCancel} />
      </div>
    )
  }
  if (op.phase === 'invalidated') {
    return <Alert tone="info">Your commute settings changed, so earlier estimates were cleared.</Alert>
  }
  return null
}
