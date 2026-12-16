import { useId, useState } from 'react'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import { useRequest } from '../../jobs/useRequest'
import * as api from '../../services/myJobs'
import type { Interview, InterviewInput, InterviewStatus } from '../../types/myJobs'
import { formatLocalDateTime } from '../datetime'
import { interviewTypeLabel } from '../format'
import { unversionedKey, usePersonalJobs, versionedKey } from '../PersonalJobsContext'
import { usePersonalMutation } from '../useMutation'
import InterviewDialog, { interviewInputFrom } from './InterviewDialog'
import { InterviewStatusBadge } from './StatusBadges'

const loadInterviews = (key: string) => api.listInterviews(unversionedKey(key))

/** Every round of one application, oldest scheduled first. Rounds are never deleted. */
export default function InterviewsSection({ jobId }: { jobId: string }) {
  const id = useId()
  const { version } = usePersonalJobs()
  const { state, retry } = useRequest<Interview[]>(versionedKey(jobId, version), loadInterviews)
  const interviews = state.status === 'success' ? state.data : state.status !== 'idle' ? state.previous : null
  const [editing, setEditing] = useState<Interview | 'new' | null>(null)
  const dialogMutation = usePersonalMutation()
  const quickMutation = usePersonalMutation()

  async function submit(input: InterviewInput) {
    quickMutation.clearFeedback()
    const result =
      editing === 'new'
        ? await dialogMutation.run('create', () => api.createInterview(jobId, input), 'Interview added.')
        : editing
          ? await dialogMutation.run('update', () => api.updateInterview(jobId, editing.id, input), 'Interview updated.')
          : null
    if (result?.ok) setEditing(null)
  }

  function setStatus(interview: Interview, status: InterviewStatus) {
    dialogMutation.clearFeedback()
    void quickMutation.run(
      `${interview.id}:${status}`,
      () => api.updateInterview(jobId, interview.id, interviewInputFrom(interview, { status })),
      status === 'Completed' ? 'Interview marked as completed.' : status === 'Cancelled' ? 'Interview marked as cancelled.' : 'Interview scheduled again.',
    )
  }

  const busy = quickMutation.pending !== null || dialogMutation.pending !== null
  const feedback = quickMutation.feedback ?? (editing ? null : dialogMutation.feedback)

  return (
    <section aria-labelledby={`${id}-heading`} className="rounded-xl border border-slate-200 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 id={`${id}-heading`} className="text-sm font-semibold text-slate-900">
          Interviews
        </h3>
        <Button
          size="sm"
          variant="primary"
          disabled={busy}
          onClick={() => {
            dialogMutation.clearFeedback()
            setEditing('new')
          }}
        >
          Add interview
        </Button>
      </div>

      {state.status === 'error' && !interviews ? (
        <div className="mt-3 space-y-2">
          <Alert tone="error">Interviews could not be loaded.</Alert>
          <Button size="sm" onClick={retry}>
            Try again
          </Button>
        </div>
      ) : !interviews ? (
        <p role="status" className="mt-3 text-sm text-slate-500">
          Loading interviews…
        </p>
      ) : interviews.length === 0 ? (
        <p className="mt-3 text-sm text-slate-500">No interviews recorded yet. Add each round, including past ones.</p>
      ) : (
        <ol className="mt-3 space-y-3" aria-label="Interview rounds">
          {interviews.map((interview, index) => (
            <li key={interview.id} className="rounded-lg border border-slate-200 bg-slate-50/60 p-3">
              <div className="flex flex-wrap items-start justify-between gap-2">
                <div className="min-w-0">
                  <p className="text-xs font-medium text-slate-500">Round {index + 1}</p>
                  <p className="text-sm font-semibold text-slate-900">
                    <time dateTime={interview.scheduledAt}>{formatLocalDateTime(interview.scheduledAt)}</time>
                  </p>
                  <p className="text-sm text-slate-600">{interviewTypeLabel[interview.interviewType]}</p>
                </div>
                <InterviewStatusBadge status={interview.status} />
              </div>
              {interview.locationOrMeetingLink && (
                // Shown as text only: never turned into a link or fetched.
                <p className="mt-2 text-sm break-words whitespace-pre-wrap text-slate-700">
                  <span className="text-xs text-slate-500">Location or meeting: </span>
                  {interview.locationOrMeetingLink}
                </p>
              )}
              {interview.notes && (
                <p className="mt-2 text-sm leading-6 break-words whitespace-pre-wrap text-slate-700">{interview.notes}</p>
              )}
              <div className="mt-3 flex flex-wrap gap-2" role="group" aria-label={`Actions for round ${index + 1}`}>
                <Button size="sm" disabled={busy} onClick={() => setEditing(interview)}>
                  Edit or reschedule
                </Button>
                {interview.status !== 'Completed' && (
                  <Button size="sm" disabled={busy} onClick={() => setStatus(interview, 'Completed')}>
                    {quickMutation.pending === `${interview.id}:Completed` ? 'Saving…' : 'Mark completed'}
                  </Button>
                )}
                {interview.status !== 'Cancelled' && (
                  <Button size="sm" disabled={busy} onClick={() => setStatus(interview, 'Cancelled')}>
                    {quickMutation.pending === `${interview.id}:Cancelled` ? 'Saving…' : 'Mark cancelled'}
                  </Button>
                )}
              </div>
            </li>
          ))}
        </ol>
      )}

      {feedback && (
        <div className="mt-3">
          <Alert tone={feedback.tone}>{feedback.message}</Alert>
        </div>
      )}

      {editing && (
        <InterviewDialog
          interview={editing === 'new' ? null : editing}
          pending={dialogMutation.pending !== null}
          feedback={dialogMutation.feedback}
          onSubmit={(input) => void submit(input)}
          onClose={() => setEditing(null)}
        />
      )}
    </section>
  )
}
