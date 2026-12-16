import { Link, type To } from 'react-router-dom'
import PersonalActions from '../../myJobs/components/PersonalActions'
import { ApplicationStatusBadge, IgnoredBadge, SavedBadge } from '../../myJobs/components/StatusBadges'
import type { MutationFeedback } from '../../myJobs/useMutation'
import type { JobSummary } from '../../types/jobs'
import { employmentTypeLabel, formatRelative, salarySummary, workArrangementLabel } from '../format'
import { AvailabilityBadge, Tag } from './Badges'

interface JobCardProps {
  job: JobSummary
  to: To
  selected: boolean
  /** Replace the history entry instead of adding one (desktop, where details sit beside the list). */
  replace?: boolean
  sourceName: (code: string) => string
  onSelect: () => void
  /** Outcome of a save / ignore from this card, announced by the page (the card may disappear). */
  onFeedback?: (feedback: MutationFeedback) => void
}

/**
 * One search result. The main area is a link that opens the job's details;
 * the personal actions sit below it, outside the link, so they are separate
 * keyboard stops and never open the job by accident.
 */
export default function JobCard({ job, to, selected, replace = false, sourceName, onSelect, onFeedback }: JobCardProps) {
  const reliableSalary = job.salary.quality === 'Reliable'
  const dateLabel = job.publishedAt ? `Published ${formatRelative(job.publishedAt)}` : `Found ${formatRelative(job.firstDiscoveredAt)}`
  const { personal } = job

  return (
    <li
      className={`rounded-xl border bg-white shadow-sm transition ${
        selected ? 'border-indigo-400 ring-1 ring-indigo-400' : 'border-slate-200 hover:border-slate-300 hover:shadow'
      } ${personal.isIgnored ? 'bg-slate-50' : ''}`}
    >
      <Link
        to={to}
        replace={replace}
        onClick={onSelect}
        aria-current={selected ? 'true' : undefined}
        className="group block rounded-t-xl p-4 pb-3 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
      >
        <div className="flex items-start justify-between gap-3">
          <div className="min-w-0">
            <h3
              className={`text-[15px] font-semibold leading-snug ${selected ? 'text-indigo-700' : 'text-slate-900 group-hover:text-indigo-700'}`}
            >
              {job.title}
            </h3>
            <p className="mt-0.5 truncate text-sm text-slate-700">{job.companyName}</p>
          </div>
          <AvailabilityBadge availability={job.availability} />
        </div>

        <p className="mt-1 text-sm text-slate-500">{job.location ?? 'Location not stated'}</p>

        <p className={`mt-2 text-sm font-medium ${reliableSalary ? 'text-slate-900' : 'text-slate-500'}`}>
          {salarySummary(job.salary)}
          {!reliableSalary && job.salary.quality !== 'NotDisclosed' && (
            <span className="ml-1.5 text-xs font-normal text-amber-700">· needs checking</span>
          )}
        </p>

        <div className="mt-3 flex flex-wrap items-center gap-1.5">
          {job.employmentType && <Tag>{employmentTypeLabel(job.employmentType)}</Tag>}
          {job.workArrangement !== 'Unknown' && <Tag>{workArrangementLabel(job.workArrangement)}</Tag>}
          {job.hasEligibleApplicationUrl && <Tag>Apply link</Tag>}
        </div>

        {personal.hasApplication && (
          <div className="mt-2 flex flex-wrap items-center gap-1.5">
            <ApplicationStatusBadge status={personal.applicationStatus} />
          </div>
        )}

        <div className="mt-3 flex flex-wrap items-center justify-between gap-x-3 gap-y-1 text-xs text-slate-500">
          <span>{dateLabel}</span>
          <span className="truncate">{job.sources.map(sourceName).join(' · ')}</span>
        </div>
      </Link>
      <div className="flex items-center justify-between gap-1 border-t border-slate-100 px-4 py-2.5">
        <PersonalActions jobId={job.id} jobTitle={job.title} personal={personal} variant="compact" onFeedback={onFeedback} />
        {personal.isSaved && <SavedBadge />}
        {personal.isIgnored && <IgnoredBadge />}
      </div>
    </li>
  )
}
