import { useId, useState } from 'react'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import Modal from '../../components/Modal'
import { useRequest } from '../../jobs/useRequest'
import * as api from '../../services/myJobs'
import { APPLICATION_STATUSES, type ApplicationInfo, type ApplicationStatus, type HistoryEntry } from '../../types/myJobs'
import { formatLocalDateTime } from '../datetime'
import { applicationStatusLabel } from '../format'
import { unversionedKey, usePersonalJobs, versionedKey } from '../PersonalJobsContext'
import { usePersonalMutation } from '../useMutation'
import { ApplicationStatusBadge } from './StatusBadges'

const loadHistory = (key: string) => api.getApplicationHistory(unversionedKey(key))

interface ApplicationSectionProps {
  jobId: string
  application: ApplicationInfo
}

/**
 * Current application status with a manual status change (any status may
 * follow any other; the backend imposes no state machine and neither does the
 * UI) and the status history returned by the backend.
 */
export default function ApplicationSection({ jobId, application }: ApplicationSectionProps) {
  const selectId = useId()
  const [draft, setDraft] = useState<ApplicationStatus>(application.status)
  const [confirming, setConfirming] = useState(false)
  const { run, pending, feedback } = usePersonalMutation()

  // Follow the server-confirmed status when it changes. This is adjusted during render,
  // not in an effect, so a delayed effect can never overwrite a status the user just chose.
  const [confirmedStatus, setConfirmedStatus] = useState(application.status)
  if (confirmedStatus !== application.status) {
    setConfirmedStatus(application.status)
    setDraft(application.status)
  }

  async function change(status: ApplicationStatus) {
    setConfirming(false)
    await run(
      'status',
      () => api.changeApplicationStatus(jobId, status),
      status === 'NotApplied'
        ? 'Marked as not applied. The application record, its history and interviews are kept.'
        : `Status changed to ${applicationStatusLabel[status]}.`,
    )
  }

  function submit() {
    if (draft === application.status) return
    if (draft === 'NotApplied') setConfirming(true)
    else void change(draft)
  }

  return (
    <section aria-labelledby={`${selectId}-heading`} className="rounded-xl border border-slate-200 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 id={`${selectId}-heading`} className="text-sm font-semibold text-slate-900">
          Application
        </h3>
        <ApplicationStatusBadge status={application.status} />
      </div>
      <dl className="mt-3 grid grid-cols-1 gap-x-6 gap-y-2 text-sm sm:grid-cols-2">
        <div>
          <dt className="text-xs text-slate-500">First marked as applied</dt>
          <dd className="font-medium text-slate-800">{formatLocalDateTime(application.appliedAt)}</dd>
        </div>
        <div>
          <dt className="text-xs text-slate-500">Status last changed</dt>
          <dd className="font-medium text-slate-800">{formatLocalDateTime(application.statusChangedAt)}</dd>
        </div>
      </dl>
      {application.status === 'NotApplied' && (
        <p className="mt-3 text-xs leading-5 text-slate-600">
          This application was corrected to “Not applied”. Its history and interviews are kept. Choose a status to reactivate it.
        </p>
      )}

      <form
        className="mt-4 flex flex-wrap items-end gap-2"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        <div className="min-w-0 flex-1 sm:flex-none">
          <label htmlFor={selectId} className="block text-xs font-medium text-slate-700">
            Change status
          </label>
          <select
            id={selectId}
            value={draft}
            onChange={(event) => setDraft(event.target.value as ApplicationStatus)}
            disabled={pending !== null}
            className="mt-1 block w-full rounded-lg border border-slate-300 bg-white py-1.5 pr-8 pl-3 text-sm text-slate-800 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200 sm:w-56"
          >
            {APPLICATION_STATUSES.map((status) => (
              <option key={status} value={status}>
                {applicationStatusLabel[status]}
              </option>
            ))}
          </select>
        </div>
        <Button type="submit" disabled={pending !== null || draft === application.status}>
          {pending ? 'Updating…' : 'Update status'}
        </Button>
      </form>
      <p className="mt-2 text-xs text-slate-500">Interviews and listing changes never change this status automatically.</p>
      {feedback && (
        <div className="mt-3">
          <Alert tone={feedback.tone}>
            {feedback.message}
            {feedback.details.length > 0 && <span className="block">{feedback.details.join(' ')}</span>}
          </Alert>
        </div>
      )}

      <StatusHistory jobId={jobId} />

      {confirming && (
        <Modal
          title="Mark as not applied?"
          onClose={() => setConfirming(false)}
          description="Use this to correct an application you did not actually submit."
          footer={
            <div className="flex justify-end gap-2">
              <Button onClick={() => setConfirming(false)}>Cancel</Button>
              <Button variant="primary" onClick={() => void change('NotApplied')}>
                Mark as not applied
              </Button>
            </div>
          }
        >
          <p className="text-sm leading-6 text-slate-700">
            The application record stays, together with its status history, the original applied date and every interview. It no
            longer counts as a submitted application. You can set another status later.
          </p>
        </Modal>
      )}
    </section>
  )
}

function StatusHistory({ jobId }: { jobId: string }) {
  const { version } = usePersonalJobs()
  const { state, retry } = useRequest<HistoryEntry[]>(versionedKey(jobId, version), loadHistory)
  const entries = state.status === 'success' ? state.data : state.status !== 'idle' ? state.previous : null

  return (
    <div className="mt-5 border-t border-slate-100 pt-4">
      <h4 className="text-xs font-semibold tracking-wide text-slate-500 uppercase">Status history</h4>
      {state.status === 'error' && !entries ? (
        <div className="mt-2 space-y-2">
          <Alert tone="error">Status history could not be loaded.</Alert>
          <Button size="sm" onClick={retry}>
            Try again
          </Button>
        </div>
      ) : !entries ? (
        <p role="status" className="mt-2 text-sm text-slate-500">
          Loading history…
        </p>
      ) : entries.length === 0 ? (
        <p className="mt-2 text-sm text-slate-500">No status changes recorded.</p>
      ) : (
        <ol className="mt-3 space-y-3 border-l border-slate-200 pl-4" aria-label="Status history, oldest first">
          {entries.map((entry, index) => (
            <li key={entry.id} className="relative">
              <span aria-hidden="true" className="absolute top-1.5 -left-[21px] h-2.5 w-2.5 rounded-full border-2 border-white bg-indigo-500" />
              <p className="text-sm text-slate-800">
                {index === 0 && entry.previousStatus === 'NotApplied' && entry.newStatus === 'Applied' ? (
                  <>
                    <span className="font-medium">Marked as applied</span>
                  </>
                ) : (
                  <>
                    <span className="text-slate-500">{applicationStatusLabel[entry.previousStatus]}</span>
                    <span aria-hidden="true"> → </span>
                    <span className="sr-only"> to </span>
                    <span className="font-medium">{applicationStatusLabel[entry.newStatus]}</span>
                  </>
                )}
              </p>
              <p className="text-xs text-slate-500">
                <time dateTime={entry.changedAt}>{formatLocalDateTime(entry.changedAt)}</time>
              </p>
            </li>
          ))}
        </ol>
      )}
    </div>
  )
}
