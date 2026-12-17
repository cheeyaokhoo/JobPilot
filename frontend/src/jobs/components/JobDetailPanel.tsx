import { CompanyLink } from '../../company/navigation'
import { useEffect, useRef, type ReactNode, type RefObject } from 'react'
import CommuteInformation from '../../commute/components/CommuteInformation'
import { Link } from 'react-router-dom'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import PersonalActions from '../../myJobs/components/PersonalActions'
import { ApplicationStatusBadge, IgnoredBadge, SavedBadge } from '../../myJobs/components/StatusBadges'
import { unversionedKey, usePersonalJobs, versionedKey } from '../../myJobs/PersonalJobsContext'
import { getJob } from '../../services/jobs'
import type { JobDetail } from '../../types/jobs'
import { describeJobsError } from '../errors'
import {
  applicationCategoryLabel,
  availabilityDescription,
  employmentTypeLabel,
  formatDate,
  formatDateTime,
  formatSalaryRange,
  salaryQualityDescription,
  salaryReasonLabel,
  workArrangementLabel,
} from '../format'
import { useRequest } from '../useRequest'
import { AvailabilityBadge, SalaryQualityBadge, Tag } from './Badges'

interface JobDetailPanelProps {
  jobId: string
  sourceName: (code: string) => string
  /** Shown on small screens, where details replace the result list. */
  onBack: () => void
}

const loadJob = (key: string) => getJob(unversionedKey(key))

export default function JobDetailPanel({ jobId, sourceName, onBack }: JobDetailPanelProps) {
  const { version } = usePersonalJobs()
  // The key includes the personal-data version: after a save, ignore or apply the
  // details are refetched so the personal state shown is the server-confirmed one.
  const { state, retry } = useRequest<JobDetail>(versionedKey(jobId, version), loadJob)
  const headingRef = useRef<HTMLHeadingElement>(null)
  // While such a refresh loads, keep the current details on screen.
  const loaded =
    state.status === 'success' ? state.data : state.status === 'loading' && state.previous?.job.id === jobId ? state.previous : null
  const focusedFor = useRef<string | null>(null)

  // Move focus to the new job's title so keyboard and screen-reader users land on it,
  // once per job: refreshes after a personal change must not steal focus from the control used.
  useEffect(() => {
    if (loaded && loaded.job.id === jobId && focusedFor.current !== jobId) {
      focusedFor.current = jobId
      headingRef.current?.focus({ preventScroll: true })
    }
  }, [loaded, jobId])

  return (
    <article aria-labelledby="job-detail-title" aria-busy={state.status === 'loading'} className="min-w-0">
      <button
        type="button"
        onClick={onBack}
        className="mb-4 inline-flex items-center gap-1 text-sm font-medium text-indigo-700 hover:text-indigo-900 lg:hidden"
      >
        <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4">
          <path
            fillRule="evenodd"
            d="M12.79 5.23a.75.75 0 0 1-.02 1.06L8.83 10l3.94 3.71a.75.75 0 1 1-1.04 1.08l-4.5-4.25a.75.75 0 0 1 0-1.08l4.5-4.25a.75.75 0 0 1 1.06.02Z"
            clipRule="evenodd"
          />
        </svg>
        Back to results
      </button>

      {state.status === 'loading' && !loaded && <DetailSkeleton />}

      {state.status === 'error' && <DetailError error={state.error} onRetry={retry} />}

      {loaded && <DetailContent detail={loaded} sourceName={sourceName} headingRef={headingRef} />}
    </article>
  )
}

function DetailError({ error, onRetry }: { error: unknown; onRetry: () => void }) {
  const view = describeJobsError(error, 'job')
  return (
    <div className="space-y-3">
      <h2 id="job-detail-title" className="sr-only">
        Job details
      </h2>
      <Alert tone="error">{view.message}</Alert>
      {!view.permanent && <Button onClick={onRetry}>Try again</Button>}
    </div>
  )
}

function DetailContent({
  detail,
  sourceName,
  headingRef,
}: {
  detail: JobDetail
  sourceName: (code: string) => string
  headingRef: RefObject<HTMLHeadingElement | null>
}) {
  const { job, description, listings, application } = detail
  const salaryRange = formatSalaryRange(job.salary)

  return (
    <div className="space-y-6">
      <header className="space-y-3">
        <div className="flex flex-wrap items-center gap-2">
          <AvailabilityBadge availability={job.availability} withHint />
          <span className="text-xs text-slate-500">{availabilityDescription[job.availability]}</span>
        </div>
        <h2
          id="job-detail-title"
          ref={headingRef}
          tabIndex={-1}
          className="text-xl font-semibold leading-tight tracking-tight text-slate-900 outline-none sm:text-2xl"
        >
          {job.title}
        </h2>
        <div className="text-sm text-slate-700">
          <CompanyLink companyId={job.companyId} companyName={job.companyName} reportAt={job.companyReportAt} />
          <p className="text-slate-500">{job.location ?? 'Location not stated'}</p>
        </div>
        <div className="flex flex-wrap gap-1.5">
          <Tag>{employmentTypeLabel(job.employmentType, 'Job type not specified')}</Tag>
          <Tag>
            {job.workArrangement === 'Unknown' ? 'Arrangement not specified' : workArrangementLabel(job.workArrangement)}
          </Tag>
        </div>
      </header>

      <ApplySection application={application} sourceName={sourceName} />

      <CommuteInformation
        jobId={job.id}
        jobTitle={job.title}
        companyName={job.companyName}
        availability={job.availability}
        serverState={detail.commute}
      />

      <PersonalSection detail={detail} />

      <section aria-labelledby="job-salary-heading" className="rounded-xl border border-slate-200 bg-slate-50/70 p-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 id="job-salary-heading" className="text-sm font-semibold text-slate-900">
            Salary
          </h3>
          <SalaryQualityBadge quality={job.salary.quality} />
        </div>
        {job.salary.quality === 'NotDisclosed' ? (
          <p className="mt-2 text-sm text-slate-600">The employer did not publish a salary.</p>
        ) : (
          <>
            <p className="mt-2 text-lg font-semibold text-slate-900">{salaryRange ?? 'Amount unclear'}</p>
            <p className="mt-1 text-xs text-slate-500">{salaryQualityDescription[job.salary.quality]}</p>
          </>
        )}
        {job.salary.originalText && (
          <p className="mt-2 text-sm text-slate-600">
            As published: <span className="text-slate-800">“{job.salary.originalText}”</span>
          </p>
        )}
        {job.salary.reasons.length > 0 && (
          <ul className="mt-3 flex flex-wrap gap-1.5" aria-label="Salary warnings">
            {job.salary.reasons.map((reason) => (
              <li
                key={reason}
                title={reason}
                className="rounded-md border border-amber-200 bg-amber-50 px-1.5 py-0.5 text-xs font-medium text-amber-800"
              >
                {salaryReasonLabel(reason)}
              </li>
            ))}
          </ul>
        )}
      </section>

      <section aria-labelledby="job-description-heading">
        <h3 id="job-description-heading" className="text-sm font-semibold text-slate-900">
          Job description
        </h3>
        {description ? (
          // Untrusted source text: rendered as text only, with its line breaks kept.
          <div className="mt-2 text-sm leading-7 whitespace-pre-line break-words text-slate-700">{description}</div>
        ) : (
          <p className="mt-2 text-sm text-slate-500">No description is available for this job.</p>
        )}
      </section>

      <section aria-labelledby="job-sources-heading">
        <h3 id="job-sources-heading" className="text-sm font-semibold text-slate-900">
          Sources
        </h3>
        <ul className="mt-2 divide-y divide-slate-100 rounded-xl border border-slate-200">
          {listings.map((listing, index) => (
            <li key={`${listing.source}-${index}`} className="flex flex-wrap items-center justify-between gap-2 px-4 py-2.5 text-sm">
              <span className="font-medium text-slate-800">{sourceName(listing.source)}</span>
              <span className="flex items-center gap-2 text-slate-500">
                {listing.expiresAt && <span className="text-xs">Closes {formatDate(listing.expiresAt)}</span>}
                <AvailabilityBadge availability={listing.availability} />
              </span>
            </li>
          ))}
          {listings.length === 0 && <li className="px-4 py-2.5 text-sm text-slate-500">No source records.</li>}
        </ul>
      </section>

      <section aria-labelledby="job-dates-heading">
        <h3 id="job-dates-heading" className="text-sm font-semibold text-slate-900">
          Timeline
        </h3>
        <dl className="mt-2 grid grid-cols-1 gap-x-6 gap-y-2 text-sm sm:grid-cols-3">
          <DateItem label="Published" value={formatDate(job.publishedAt)} />
          <DateItem label="First found by JobPilot" value={formatDateTime(job.firstDiscoveredAt)} />
          <DateItem label="Last verified" value={job.lastVerifiedAt ? formatDateTime(job.lastVerifiedAt) : 'Not verified'} />
        </dl>
      </section>
    </div>
  )
}

/** The backend-selected eligible application link, if any. Also used by Recommendations. */
export function ApplySection({
  application,
  sourceName,
}: {
  application: JobDetail['application']
  sourceName: (code: string) => string
}) {
  if (!application) {
    return (
      <p className="rounded-xl border border-dashed border-slate-300 px-4 py-3 text-sm text-slate-600">
        No eligible application link is available. Search for this job on the employer’s or source’s own website.
      </p>
    )
  }
  return (
    <div className="rounded-xl border border-slate-200 p-4">
      <a
        href={application.url}
        target="_blank"
        rel="noopener noreferrer"
        className="inline-flex w-full items-center justify-center gap-2 rounded-lg bg-indigo-600 px-4 py-2.5 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-indigo-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 sm:w-auto"
      >
        Apply on {sourceName(application.source)}
        <span className="sr-only">(opens in a new tab)</span>
        <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4">
          <path d="M11 3a1 1 0 1 0 0 2h2.59l-6.3 6.29a1 1 0 1 0 1.42 1.42L15 6.41V9a1 1 0 1 0 2 0V4a1 1 0 0 0-1-1h-5Z" />
          <path d="M5 5a2 2 0 0 0-2 2v8a2 2 0 0 0 2 2h8a2 2 0 0 0 2-2v-3a1 1 0 1 0-2 0v3H5V7h3a1 1 0 0 0 0-2H5Z" />
        </svg>
      </a>
      <p className="mt-2 text-xs leading-5 text-slate-500">
        {applicationCategoryLabel(application.category)} ·{' '}
        {application.verified ? 'Verified listing' : 'Unverified listing'}.
        JobPilot cannot guarantee the link still works or who runs the destination site.
      </p>
    </div>
  )
}

/**
 * The user's own state for this job. Opening the apply link never records
 * anything; applications are created only with Mark as applied.
 */
function PersonalSection({ detail }: { detail: JobDetail }) {
  const { job } = detail
  const { personal } = job
  return (
    <section aria-labelledby="job-personal-heading" className="rounded-xl border border-slate-200 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 id="job-personal-heading" className="text-sm font-semibold text-slate-900">
          Your tracking
        </h3>
        <div className="flex flex-wrap gap-1.5">
          {personal.hasApplication && <ApplicationStatusBadge status={personal.applicationStatus} />}
          {personal.isSaved && <SavedBadge />}
          {personal.isIgnored && <IgnoredBadge />}
        </div>
      </div>
      {personal.isIgnored && (
        <p className="mt-2 text-xs leading-5 text-slate-600">
          You ignored this job, so it is hidden from results unless “Show ignored jobs” is on.
        </p>
      )}
      <div className="mt-3">
        <PersonalActions jobId={job.id} jobTitle={job.title} personal={personal} variant="full" />
      </div>
      <p className="mt-3 text-xs leading-5 text-slate-500">
        Applying on the source site does not update JobPilot. Use Mark as applied after you apply.{' '}
        <Link
          to={{ pathname: '/my-jobs', search: `?job=${encodeURIComponent(job.id)}` }}
          className="font-medium text-indigo-700 hover:text-indigo-900"
        >
          {personal.hasApplication ? 'Application, notes and interviews' : 'Notes and full record'} in My Jobs
        </Link>
      </p>
    </section>
  )
}

function DateItem({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div>
      <dt className="text-xs text-slate-500">{label}</dt>
      <dd className="font-medium text-slate-800">{value}</dd>
    </div>
  )
}

function DetailSkeleton() {
  return (
    <div role="status" aria-label="Loading job details" className="animate-pulse space-y-4">
      <div className="h-5 w-24 rounded-full bg-slate-200" />
      <div className="h-7 w-3/4 rounded bg-slate-200" />
      <div className="h-4 w-1/2 rounded bg-slate-200" />
      <div className="h-24 rounded-xl bg-slate-100" />
      <div className="space-y-2">
        <div className="h-3 rounded bg-slate-100" />
        <div className="h-3 rounded bg-slate-100" />
        <div className="h-3 w-5/6 rounded bg-slate-100" />
      </div>
    </div>
  )
}
