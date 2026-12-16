import Alert from '../../components/Alert'
import Button from '../../components/Button'
import * as api from '../../services/myJobs'
import type { PersonalState } from '../../types/myJobs'
import { describePersonalError, errorDetails } from '../errors'
import { usePersonalMutation, type MutationFeedback } from '../useMutation'

interface PersonalActionsProps {
  inRecommendations?: boolean
  jobId: string
  jobTitle: string
  personal: PersonalState
  /** 'compact' (result cards): save and ignore only. 'full' (details): also Mark as applied. */
  variant?: 'compact' | 'full'
  /** Receives every outcome, e.g. to announce it at page level when the card disappears. */
  onFeedback?: (feedback: MutationFeedback) => void
}

/**
 * Save / Unsave, Ignore / Restore and (full variant) Mark as applied. Buttons
 * reflect the server-confirmed state only; after a change every view refetches.
 */
export default function PersonalActions({ inRecommendations, jobId, jobTitle, personal, variant = 'full', onFeedback }: PersonalActionsProps) {
  const { run, pending, feedback } = usePersonalMutation()
  const busy = pending !== null
  // A corrected NotApplied record still counts: hasApplication, not the status, blocks ignoring.
  const ignoreBlocked = personal.hasApplication && !personal.isIgnored

  async function act(name: string, action: () => Promise<unknown>, success: string) {
    const result = await run(name, action, success)
    if (!onFeedback || (!result.ok && result.skipped)) return
    if (result.ok) onFeedback({ tone: 'success', message: success, details: [] })
    else {
      const view = describePersonalError(result.error)
      onFeedback({ tone: 'error', message: `“${jobTitle}”: ${view.message}`, details: errorDetails(view) })
    }
  }

  const save = () =>
    personal.isSaved
      ? act('unsave', () => api.unsaveJob(jobId), `Removed “${jobTitle}” from saved jobs. Notes and application details are kept.`)
      : act(
          'save',
          () => api.saveJob(jobId),
          personal.isIgnored ? `Saved “${jobTitle}”. It is no longer ignored.` : `Saved “${jobTitle}”.`,
        )

  const ignoreNotice = inRecommendations
    ? 'Job removed from your recommendations.'
    : 'Ignored jobs are hidden from Job Explorer results.'

  const ignore = () =>
    personal.isIgnored
      ? act('restore', () => api.restoreJob(jobId), `Restored “${jobTitle}”. It is no longer ignored and is not saved.`)
      : act(
          'ignore',
          () => api.ignoreJob(jobId),
          personal.isSaved
            ? `Ignored “${jobTitle}” and removed it from saved jobs. ${ignoreNotice}`
            : `Ignored “${jobTitle}”. ${ignoreNotice}`,
        )

  const markApplied = () =>
    personal.hasApplication
      ? // A corrected NotApplied record is reactivated with the status change, never re-created.
        act('apply', () => api.changeApplicationStatus(jobId, 'Applied'), `Marked “${jobTitle}” as applied again. Earlier history is kept.`)
      : act(
          'apply',
          () => api.markApplied(jobId),
          personal.isIgnored ? `Marked “${jobTitle}” as applied. It is no longer ignored.` : `Marked “${jobTitle}” as applied.`,
        )

  const showMarkApplied = variant === 'full' && personal.applicationStatus === 'NotApplied'
  const size = variant === 'compact' ? 'sm' : 'md'

  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-center gap-2" role="group" aria-label={`Your actions for ${jobTitle}`}>
        <Button size={size} onClick={save} disabled={busy} aria-pressed={personal.isSaved}>
          <BookmarkIcon filled={personal.isSaved} />
          <span className="ml-1">{pending === 'save' ? 'Saving…' : pending === 'unsave' ? 'Removing…' : personal.isSaved ? 'Saved' : 'Save'}</span>
          {personal.isSaved && <span className="sr-only">(select to unsave)</span>}
        </Button>
        <Button
          size={size}
          onClick={ignore}
          disabled={busy || ignoreBlocked}
          aria-describedby={ignoreBlocked ? `ignore-blocked-${jobId}-${variant}` : undefined}
        >
          {pending === 'ignore' ? 'Ignoring…' : pending === 'restore' ? 'Restoring…' : personal.isIgnored ? 'Restore' : 'Ignore'}
        </Button>
        {showMarkApplied && (
          <Button variant="primary" size={size} onClick={markApplied} disabled={busy}>
            {pending === 'apply' ? 'Saving…' : personal.hasApplication ? 'Mark as applied again' : 'Mark as applied'}
          </Button>
        )}
      </div>
      {ignoreBlocked && variant === 'full' && (
        <p id={`ignore-blocked-${jobId}-${variant}`} className="text-xs text-slate-500">
          Jobs with an application record cannot be ignored.
        </p>
      )}
      {ignoreBlocked && variant === 'compact' && (
        <span id={`ignore-blocked-${jobId}-${variant}`} className="sr-only">
          Jobs with an application record cannot be ignored.
        </span>
      )}
      {/* A caller with onFeedback shows the outcome itself (the control may disappear after the change). */}
      {feedback && !onFeedback && (variant === 'full' || feedback.tone === 'error') && (
        <Alert tone={feedback.tone}>
          {feedback.message}
          {feedback.details.length > 0 && (
            <ul className="mt-1 list-disc pl-5">
              {feedback.details.map((detail) => (
                <li key={detail}>{detail}</li>
              ))}
            </ul>
          )}
        </Alert>
      )}
    </div>
  )
}

function BookmarkIcon({ filled }: { filled: boolean }) {
  return (
    <svg aria-hidden="true" viewBox="0 0 20 20" className="h-4 w-4" fill={filled ? 'currentColor' : 'none'} stroke="currentColor" strokeWidth="1.5">
      <path strokeLinejoin="round" d="M5.5 3.5h9a1 1 0 0 1 1 1v12l-5.5-3-5.5 3v-12a1 1 0 0 1 1-1Z" />
    </svg>
  )
}
