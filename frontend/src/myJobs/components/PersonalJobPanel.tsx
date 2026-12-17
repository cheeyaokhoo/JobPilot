import { CompanyLink } from '../../company/navigation'
import { useEffect, useRef, type RefObject } from 'react'
import { Link } from 'react-router-dom'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import MyJobCommute from '../../commute/components/MyJobCommute'
import { AvailabilityBadge, Tag } from '../../jobs/components/Badges'
import { availabilityDescription, availabilityLabel, employmentTypeLabel, workArrangementLabel } from '../../jobs/format'
import { useRequest } from '../../jobs/useRequest'
import { ApiError } from '../../services/api'
import { getMyJob } from '../../services/myJobs'
import type { PersonalDetail } from '../../types/myJobs'
import { formatLocalDateTime } from '../datetime'
import { describePersonalError } from '../errors'
import { unversionedKey, usePersonalJobs, versionedKey } from '../PersonalJobsContext'
import ApplicationSection from './ApplicationSection'
import InterviewsSection from './InterviewsSection'
import NotesEditor from './NotesEditor'
import PersonalActions from './PersonalActions'
import { IgnoredBadge, SavedBadge } from './StatusBadges'

const loadDetail = (key: string) => getMyJob(unversionedKey(key))

interface PersonalJobPanelProps {
  jobId: string
  onBack: () => void
  onDirtyChange: (dirty: boolean) => void
}

/** Everything the signed-in user keeps about one job: flags, application, history, notes and interviews. */
export default function PersonalJobPanel({ jobId, onBack, onDirtyChange }: PersonalJobPanelProps) {
  const { version } = usePersonalJobs()
  const { state, retry } = useRequest<PersonalDetail>(versionedKey(jobId, version), loadDetail)
  // Keep showing the last confirmed data while a refresh after a change loads.
  const detail = state.status === 'success' ? state.data : state.status !== 'idle' ? state.previous : null
  const headingRef = useRef<HTMLHeadingElement>(null)
  const focused = useRef(false)

  useEffect(() => {
    if (detail && !focused.current) {
      focused.current = true
      headingRef.current?.focus({ preventScroll: true })
    }
  }, [detail])

  return (
    <article aria-labelledby="my-job-title" aria-busy={state.status === 'loading'} className="min-w-0">
      <button
        type="button"
        onClick={onBack}
        className="mb-4 inline-flex items-center gap-1 rounded text-sm font-medium text-indigo-700 hover:text-indigo-900 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 lg:hidden"
      >
        <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4">
          <path fillRule="evenodd" d="M12.79 5.23a.75.75 0 0 1-.02 1.06L8.83 10l3.94 3.71a.75.75 0 1 1-1.04 1.08l-4.5-4.25a.75.75 0 0 1 0-1.08l4.5-4.25a.75.75 0 0 1 1.06.02Z" clipRule="evenodd" />
        </svg>
        Back to my jobs
      </button>

      {!detail && state.status === 'loading' && (
        <div role="status" aria-label="Loading job record" className="animate-pulse space-y-4">
          <div className="h-7 w-3/4 rounded bg-slate-200" />
          <div className="h-4 w-1/2 rounded bg-slate-200" />
          <div className="h-28 rounded-xl bg-slate-100" />
          <div className="h-28 rounded-xl bg-slate-100" />
        </div>
      )}

      {!detail && state.status === 'error' && <PanelError error={state.error} jobId={jobId} onRetry={retry} onDirtyChange={onDirtyChange} />}

      {detail && <PanelContent detail={detail} headingRef={headingRef} onDirtyChange={onDirtyChange} />}
    </article>
  )
}

const NEUTRAL = { isSaved: false, isIgnored: false, applicationStatus: 'NotApplied', hasApplication: false } as const

function PanelError({
  error,
  jobId,
  onRetry,
  onDirtyChange,
}: {
  error: unknown
  jobId: string
  onRetry: () => void
  onDirtyChange: (dirty: boolean) => void
}) {
  const missing = error instanceof ApiError && error.status === 404
  return (
    <div className="space-y-3">
      <h2 id="my-job-title" className="text-lg font-semibold text-slate-900">
        {missing ? 'Nothing saved for this job' : 'Job record unavailable'}
      </h2>
      {missing ? (
        <p className="text-sm leading-6 text-slate-600">
          You have no saved, ignored, noted or applied record for this job.{' '}
          <Link to={{ pathname: '/jobs', search: `?job=${encodeURIComponent(jobId)}` }} className="font-medium text-indigo-700 hover:text-indigo-900">
            Open it in Job Explorer
          </Link>{' '}
          to see the listing.
        </p>
      ) : (
        <>
          <Alert tone="error">{describePersonalError(error, 'load').message.replace('Your jobs could', 'This job record could')}</Alert>
          {!(error instanceof ApiError && error.status === 400) && <Button onClick={onRetry}>Try again</Button>}
        </>
      )}
      {missing && (
        // Saving, ignoring, notes and Mark as applied each create the record; the panel then reloads it.
        <>
          <PersonalActions jobId={jobId} jobTitle="this job" personal={NEUTRAL} variant="full" />
          <NotesEditor jobId={jobId} notes={null} onDirtyChange={onDirtyChange} />
        </>
      )}
    </div>
  )
}

function PanelContent({
  detail,
  headingRef,
  onDirtyChange,
}: {
  detail: PersonalDetail
  headingRef: RefObject<HTMLHeadingElement | null>
  onDirtyChange: (dirty: boolean) => void
}) {
  const { job, application } = detail
  const listingEnded = job.availability === 'Expired' || job.availability === 'Closed' || job.availability === 'Stale'

  return (
    <div className="space-y-5">
      <header className="space-y-3">
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-xs text-slate-500">Listing:</span>
          <AvailabilityBadge availability={job.availability} />
          {job.personal.isSaved && <SavedBadge />}
          {job.personal.isIgnored && <IgnoredBadge />}
        </div>
        <h2
          id="my-job-title"
          ref={headingRef}
          tabIndex={-1}
          className="text-xl leading-tight font-semibold tracking-tight text-slate-900 outline-none sm:text-2xl"
        >
          {job.title}
        </h2>
        <div className="text-sm text-slate-700">
          <CompanyLink companyId={job.companyId} companyName={job.companyName} reportAt={job.companyReportAt} />
          <p className="text-slate-500">{job.location ?? 'Location not stated'}</p>
        </div>
        <div className="flex flex-wrap gap-1.5">
          {job.employmentType && <Tag>{employmentTypeLabel(job.employmentType)}</Tag>}
          {job.workArrangement !== 'Unknown' && <Tag>{workArrangementLabel(job.workArrangement)}</Tag>}
        </div>
        <p className="text-sm">
          <Link
            to={{ pathname: '/jobs', search: `?job=${encodeURIComponent(job.id)}` }}
            className="font-medium text-indigo-700 hover:text-indigo-900"
          >
            View full listing{job.hasEligibleApplicationUrl ? ' and apply link' : ''} in Job Explorer
          </Link>
        </p>
        {listingEnded && (
          <p className="rounded-lg border border-slate-200 bg-slate-50 px-3 py-2 text-xs leading-5 text-slate-600">
            The listing is {availabilityLabel(job.availability).toLowerCase()}: {availabilityDescription[job.availability]} Your own
            records for it are kept and can still be changed.
          </p>
        )}
        <p className="text-xs text-slate-500">Last updated {formatLocalDateTime(detail.updatedAt)}</p>
      </header>

      <PersonalActions jobId={job.id} jobTitle={job.title} personal={job.personal} variant="full" />

      <MyJobCommute jobId={job.id} jobTitle={job.title} companyName={job.companyName} availability={job.availability} />

      {application ? (
        <ApplicationSection jobId={job.id} application={application} />
      ) : (
        <p className="rounded-xl border border-dashed border-slate-300 px-4 py-3 text-sm text-slate-600">
          Not applied. Use <span className="font-medium">Mark as applied</span> after you apply; opening the apply link never records
          an application.
        </p>
      )}

      <NotesEditor key={job.id} jobId={job.id} notes={detail.personalNotes} onDirtyChange={onDirtyChange} />

      {application ? (
        <InterviewsSection jobId={job.id} />
      ) : (
        <p className="text-sm text-slate-500">Interviews can be recorded once the job is marked as applied.</p>
      )}
    </div>
  )
}
