import type { MouseEvent } from 'react'
import { Link, type To } from 'react-router-dom'
import { AvailabilityBadge } from '../../jobs/components/Badges'
import type { PersonalRow } from '../../types/myJobs'
import { formatLocalDateTime } from '../datetime'
import { ApplicationStatusBadge, IgnoredBadge, SavedBadge } from './StatusBadges'

interface MyJobRowProps {
  row: PersonalRow
  to: To
  selected: boolean
  replace: boolean
  onSelect: (event: MouseEvent<HTMLAnchorElement>) => void
}

/** One personal record. Listing availability and application progress are shown separately. */
export default function MyJobRow({ row, to, selected, replace, onSelect }: MyJobRowProps) {
  const { job, application } = row
  const next = row.interviews
    .filter((interview) => interview.status === 'Scheduled' && new Date(interview.scheduledAt).getTime() >= Date.now())
    .sort((a, b) => a.scheduledAt.localeCompare(b.scheduledAt))[0]

  return (
    <li>
      <Link
        to={to}
        replace={replace}
        onClick={onSelect}
        aria-current={selected ? 'true' : undefined}
        className={`group block rounded-xl border bg-white p-4 shadow-sm transition focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 ${
          selected ? 'border-indigo-400 ring-1 ring-indigo-400' : 'border-slate-200 hover:border-slate-300 hover:shadow'
        }`}
      >
        <div className="flex items-start justify-between gap-3">
          <div className="min-w-0">
            <h3 className={`text-[15px] leading-snug font-semibold ${selected ? 'text-indigo-700' : 'text-slate-900 group-hover:text-indigo-700'}`}>
              {job.title}
            </h3>
            <p className="mt-0.5 truncate text-sm text-slate-700">{job.companyName}</p>
          </div>
          <span className="flex shrink-0 items-center gap-1 text-xs text-slate-500">
            <span className="sr-only">Listing:</span>
            <AvailabilityBadge availability={job.availability} />
          </span>
        </div>
        <div className="mt-3 flex flex-wrap items-center gap-1.5">
          {application && <ApplicationStatusBadge status={application.status} />}
          {job.personal.isSaved && <SavedBadge />}
          {job.personal.isIgnored && <IgnoredBadge />}
          {row.interviews.length > 0 && (
            <span className="text-xs text-slate-600">
              {row.interviews.length} {row.interviews.length === 1 ? 'interview' : 'interviews'}
            </span>
          )}
        </div>
        <div className="mt-2 flex flex-wrap items-center justify-between gap-x-3 gap-y-1 text-xs text-slate-500">
          <span>{next ? `Next interview ${formatLocalDateTime(next.scheduledAt)}` : `Updated ${formatLocalDateTime(row.updatedAt)}`}</span>
        </div>
      </Link>
    </li>
  )
}
