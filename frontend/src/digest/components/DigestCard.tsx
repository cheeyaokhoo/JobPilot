import { Link, type To } from 'react-router-dom'
import CommuteBadge from '../../commute/components/CommuteBadge'
import { AvailabilityBadge, Tag } from '../../jobs/components/Badges'
import { employmentTypeLabel, salarySummary, workArrangementLabel } from '../../jobs/format'
import { GradeBadge, ModeBadge } from '../../matching/components/MatchBadges'
import { formatCoverage, formatScore } from '../../matching/format'
import { ApplicationStatusBadge, IgnoredBadge, SavedBadge } from '../../myJobs/components/StatusBadges'
import type { DigestEntry } from '../../types/digest'
import { selectionLabel } from '../format'

interface DigestCardProps {
  entry: DigestEntry
  to: To
  selected: boolean
  replace: boolean
  onSelect: () => void
}

/**
 * One Digest job at its original rank. Score, grade and reason are the published
 * snapshot; availability and tracking are current. Opens the detail.
 */
export default function DigestCard({ entry, to, selected, replace, onSelect }: DigestCardProps) {
  const { job, snapshot } = entry
  const reliableSalary = job.salary.quality === 'Reliable'
  const titleId = `digest-title-${job.id}`
  const { personal } = job

  return (
    <li
      className={`rounded-xl border bg-white shadow-sm transition ${
        selected ? 'border-indigo-400 ring-1 ring-indigo-400' : 'border-slate-200 hover:border-slate-300 hover:shadow'
      }`}
    >
      <Link
        to={to}
        replace={replace}
        onClick={onSelect}
        aria-current={selected ? 'true' : undefined}
        aria-labelledby={titleId}
        aria-describedby={`digest-score-${job.id}`}
        className="group block rounded-xl p-4 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
      >
        <div className="flex items-start gap-3">
          <div className="min-w-0 flex-1">
            <p className="flex flex-wrap items-center gap-x-2 text-xs font-medium text-slate-500">
              <span>#{entry.rank}</span>
              <span
                className={`rounded px-1.5 py-0.5 font-medium ${
                  entry.selectionReason === 'NewlyDiscovered' ? 'bg-emerald-50 text-emerald-700' : 'bg-slate-100 text-slate-600'
                }`}
              >
                {selectionLabel[entry.selectionReason] ?? 'Selected'}
              </span>
            </p>
            <h3
              id={titleId}
              className={`mt-1 text-[15px] font-semibold leading-snug break-words ${selected ? 'text-indigo-700' : 'text-slate-900 group-hover:text-indigo-700'}`}
            >
              {job.title}
            </h3>
            <p className="mt-0.5 truncate text-sm text-slate-700">{job.companyName}</p>
            <p className="mt-0.5 text-sm text-slate-500">{job.location ?? 'Location not stated'}</p>
          </div>
          <div id={`digest-score-${job.id}`} className="shrink-0 text-right">
            {snapshot.matchScore !== null ? (
              <p className="text-2xl font-semibold leading-none text-slate-900 tabular-nums">
                <span className="sr-only">Match score </span>
                {formatScore(snapshot.matchScore)}
                <span className="text-xs font-normal text-slate-500">/100</span>
              </p>
            ) : (
              <p className="text-xs font-medium text-slate-500">No score</p>
            )}
            <p className="mt-1 text-xs text-slate-500">Evidence {formatCoverage(snapshot.evidenceCoverage)}</p>
          </div>
        </div>

        <div className="mt-2 flex flex-wrap items-center gap-1.5">
          {snapshot.matchGrade && <GradeBadge grade={snapshot.matchGrade} />}
          <ModeBadge mode={snapshot.analysisMode} />
          <AvailabilityBadge availability={job.availability} />
        </div>

        <p className={`mt-2 text-sm font-medium ${reliableSalary ? 'text-slate-900' : 'text-slate-500'}`}>
          {salarySummary(job.salary)}
          {!reliableSalary && job.salary.quality !== 'NotDisclosed' && (
            <span className="ml-1.5 text-xs font-normal text-amber-700">· needs checking</span>
          )}
        </p>

        <div className="mt-2 flex flex-wrap items-center gap-1.5">
          {job.employmentType && <Tag>{employmentTypeLabel(job.employmentType)}</Tag>}
          {job.workArrangement !== 'Unknown' && <Tag>{workArrangementLabel(job.workArrangement)}</Tag>}
          {personal.hasApplication && <ApplicationStatusBadge status={personal.applicationStatus} />}
          {personal.isSaved && <SavedBadge />}
          {personal.isIgnored && <IgnoredBadge />}
        </div>
        {/* Only this page's own commute results; the Digest item carries no commute state. */}
        <CommuteBadge jobId={job.id} serverState={undefined} />
      </Link>
    </li>
  )
}
