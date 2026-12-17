import { useEffect, useRef } from 'react'
import { Link } from 'react-router-dom'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import CommuteInformation from '../../commute/components/CommuteInformation'
import { CompanyLink } from '../../company/navigation'
import { AvailabilityBadge, Tag } from '../../jobs/components/Badges'
import { ApplySection } from '../../jobs/components/JobDetailPanel'
import { availabilityDescription, employmentTypeLabel, salarySummary, workArrangementLabel } from '../../jobs/format'
import { useRequest } from '../../jobs/useRequest'
import { Analysis, Breakdown, MatchSummary } from '../../matching/components/RecommendationPanel'
import PersonalActions from '../../myJobs/components/PersonalActions'
import { ApplicationStatusBadge, IgnoredBadge, SavedBadge } from '../../myJobs/components/StatusBadges'
import { unversionedKey, usePersonalJobs, versionedKey } from '../../myJobs/PersonalJobsContext'
import type { MutationFeedback } from '../../myJobs/useMutation'
import { getJob } from '../../services/jobs'
import type { DigestEntry } from '../../types/digest'
import type { JobDetail } from '../../types/jobs'
import { formatDigestDate, formatMalaysiaTime, isClosedListing, selectionDescription, selectionLabel, toMatchView } from '../format'

const loadJob = (key: string) => getJob(unversionedKey(key))

interface DigestJobPanelProps {
  entry: DigestEntry
  digestId: string
  digestDate: string
  publishedAt: string
  sourceName: (code: string) => string
  onBack: () => void
  onFeedback: (feedback: MutationFeedback) => void
}

/**
 * One Digest job. The listing, application link and tracking are read now from
 * GET /jobs/{id}; the score, reasons and evidence are the snapshot published with the
 * Digest and never change. Nothing here starts matching, research or commutes.
 */
export default function DigestJobPanel({ entry, digestId, digestDate, publishedAt, sourceName, onBack, onFeedback }: DigestJobPanelProps) {
  const { version } = usePersonalJobs()
  const detail = useRequest<JobDetail>(versionedKey(entry.job.id, version), loadJob)
  const current: JobDetail | null =
    detail.state.status === 'success' ? detail.state.data : detail.state.status === 'loading' || detail.state.status === 'error' ? detail.state.previous : null
  // The Digest item is also current; the job detail adds the description and link.
  const job = current?.job ?? entry.job
  const { personal } = job
  const open = !isClosedListing(job.availability)
  const match = toMatchView(entry.snapshot)
  const headingRef = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    headingRef.current?.focus({ preventScroll: true })
  }, [entry.job.id])

  return (
    <article aria-labelledby="digest-detail-title" aria-busy={detail.state.status === 'loading'} className="min-w-0 space-y-6">
      <button
        type="button"
        onClick={onBack}
        className="inline-flex items-center gap-1 text-sm font-medium text-indigo-700 hover:text-indigo-900 lg:hidden"
      >
        <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4">
          <path
            fillRule="evenodd"
            d="M12.79 5.23a.75.75 0 0 1-.02 1.06L8.83 10l3.94 3.71a.75.75 0 1 1-1.04 1.08l-4.5-4.25a.75.75 0 0 1 0-1.08l4.5-4.25a.75.75 0 0 1 1.06.02Z"
            clipRule="evenodd"
          />
        </svg>
        Back to Digest list
      </button>

      <header className="space-y-3">
        <p className="text-xs font-medium text-slate-500">
          #{entry.rank} in this Digest · {selectionLabel[entry.selectionReason] ?? 'Selected'}
        </p>
        <div className="flex flex-wrap items-center gap-2">
          <AvailabilityBadge availability={job.availability} withHint />
          <span className="text-xs text-slate-500">{availabilityDescription[job.availability]}</span>
        </div>
        <h2
          id="digest-detail-title"
          ref={headingRef}
          tabIndex={-1}
          className="text-xl font-semibold leading-tight tracking-tight break-words text-slate-900 outline-none sm:text-2xl"
        >
          {job.title}
        </h2>
        <div className="text-sm text-slate-700">
          <CompanyLink companyId={job.companyId} companyName={job.companyName} reportAt={job.companyReportAt} />
          <p className="text-slate-500">{job.location ?? 'Location not stated'}</p>
          <p className="mt-1 text-slate-700">{salarySummary(job.salary)}</p>
        </div>
        <div className="flex flex-wrap gap-1.5">
          <Tag>{employmentTypeLabel(job.employmentType, 'Job type not specified')}</Tag>
          <Tag>{job.workArrangement === 'Unknown' ? 'Arrangement not specified' : workArrangementLabel(job.workArrangement)}</Tag>
        </div>
      </header>

      <section aria-labelledby="digest-apply-heading" className="space-y-2">
        <h3 id="digest-apply-heading" className="sr-only">
          Application
        </h3>
        {!open ? (
          <p className="rounded-xl border border-dashed border-slate-300 px-4 py-3 text-sm text-slate-600" data-testid="digest-closed">
            This listing has closed or expired, so no application link is offered. It stays in this Digest at its original rank.
          </p>
        ) : current ? (
          <ApplySection application={current.application} sourceName={sourceName} />
        ) : detail.state.status === 'error' ? (
          <div className="space-y-2">
            <Alert tone="error">The current listing and application link could not be loaded.</Alert>
            <Button size="sm" onClick={detail.retry}>
              Try again
            </Button>
          </div>
        ) : (
          <div role="status" aria-label="Loading application link" className="h-14 animate-pulse rounded-xl bg-slate-100" />
        )}
        {open && current?.application && (
          <p className="text-xs text-slate-500">Opening the link does not mark the job as applied. Use “Mark as applied” after you apply.</p>
        )}
      </section>

      <section aria-labelledby="digest-personal-heading" className="rounded-xl border border-slate-200 p-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 id="digest-personal-heading" className="text-sm font-semibold text-slate-900">
            Your tracking
          </h3>
          <div className="flex flex-wrap gap-1.5">
            {personal.hasApplication && <ApplicationStatusBadge status={personal.applicationStatus} />}
            {personal.isSaved && <SavedBadge />}
            {personal.isIgnored && <IgnoredBadge />}
          </div>
        </div>
        <div className="mt-3">
          <PersonalActions jobId={job.id} jobTitle={job.title} personal={personal} variant="full" onFeedback={onFeedback} />
        </div>
        <p className="mt-3 text-xs leading-5 text-slate-500">
          Ignoring a job or marking it as applied counts it as reviewed. Saving keeps it to review. The job always stays in this
          Digest.{' '}
          <Link
            to={{ pathname: '/my-jobs', search: `?job=${encodeURIComponent(job.id)}` }}
            className="font-medium text-indigo-700 hover:text-indigo-900"
          >
            Notes and full record in My Jobs
          </Link>
        </p>
      </section>

      <CommuteInformation
        jobId={job.id}
        jobTitle={job.title}
        companyName={job.companyName}
        availability={job.availability}
        serverState={current?.commute}
        digestId={digestId}
      />

      <section aria-labelledby="digest-snapshot-heading" className="space-y-5 rounded-xl border border-slate-200 bg-slate-50/60 p-4" data-testid="digest-snapshot">
        <div>
          <h3 id="digest-snapshot-heading" className="text-sm font-semibold text-slate-900">
            Match details when this Digest was published
          </h3>
          <p className="mt-1 text-xs leading-5 text-slate-500">
            Saved with the Digest of {formatDigestDate(digestDate)}
            {formatMalaysiaTime(publishedAt) ? `, published ${formatMalaysiaTime(publishedAt)} Malaysia time` : ''}. These scores and
            reasons do not change if your Search Profile or the listing changes later.{' '}
            {selectionDescription[entry.selectionReason] ?? ''}
          </p>
        </div>
        <MatchSummary rec={match} />
        <Breakdown dimensions={match.breakdown} mode={match.analysisMode} />
        <Analysis rec={match} />
      </section>

      {current?.description && (
        <details className="rounded-xl border border-slate-200 p-4">
          <summary className="cursor-pointer text-sm font-semibold text-slate-900">Current job description</summary>
          {/* Untrusted source text: rendered as text only, with its line breaks kept. */}
          <div className="mt-2 text-sm leading-7 whitespace-pre-line break-words text-slate-700">{current.description}</div>
        </details>
      )}
    </article>
  )
}
