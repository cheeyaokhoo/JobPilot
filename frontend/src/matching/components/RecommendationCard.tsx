import { Link, type To } from 'react-router-dom'
import CommuteBadge from '../../commute/components/CommuteBadge'
import { AvailabilityBadge, Tag } from '../../jobs/components/Badges'
import { employmentTypeLabel, salarySummary, workArrangementLabel } from '../../jobs/format'
import PersonalActions from '../../myJobs/components/PersonalActions'
import { ApplicationStatusBadge, SavedBadge } from '../../myJobs/components/StatusBadges'
import type { MutationFeedback } from '../../myJobs/useMutation'
import type { Recommendation } from '../../types/matching'
import { formatCoverage, formatScore } from '../format'
import { GradeBadge, ModeBadge } from './MatchBadges'

interface RecommendationCardProps {
  recommendation: Recommendation
  rank: number
  to: To
  selected: boolean
  replace: boolean
  onSelect: () => void
  onFeedback: (feedback: MutationFeedback) => void
}

/**
 * One recommendation, in the server's ranking order. The link opens the match
 * details; Save and Ignore sit outside it, as on Job Explorer cards.
 */
export default function RecommendationCard({ recommendation, rank, to, selected, replace, onSelect, onFeedback }: RecommendationCardProps) {
  const { job } = recommendation
  const reliableSalary = job.salary.quality === 'Reliable'
  const titleId = `rec-title-${job.id}`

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
        aria-describedby={`rec-score-${job.id}`}
        className="group block rounded-t-xl p-4 pb-3 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
      >
        <div className="flex items-start gap-3">
          <div className="min-w-0 flex-1">
            <p className="text-xs font-medium text-slate-500">#{rank}</p>
            <h3
              id={titleId}
              className={`text-[15px] font-semibold leading-snug ${selected ? 'text-indigo-700' : 'text-slate-900 group-hover:text-indigo-700'}`}
            >
              {job.title}
            </h3>
            <p className="mt-0.5 truncate text-sm text-slate-700">{job.companyName}</p>
            <p className="mt-0.5 text-sm text-slate-500">{job.location ?? 'Location not stated'}</p>
          </div>
          <div id={`rec-score-${job.id}`} className="shrink-0 text-right">
            <p className="text-2xl font-semibold leading-none text-slate-900 tabular-nums">
              <span className="sr-only">Match score </span>
              {formatScore(recommendation.matchScore)}
              <span className="text-xs font-normal text-slate-500">/100</span>
            </p>
            <p className="mt-1 text-xs text-slate-500">
              Evidence {formatCoverage(recommendation.evidenceCoverage)}
            </p>
          </div>
        </div>

        <div className="mt-2 flex flex-wrap items-center gap-1.5">
          <GradeBadge grade={recommendation.matchGrade} />
          <ModeBadge mode={recommendation.analysisMode} />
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
          {job.personal.hasApplication && <ApplicationStatusBadge status={job.personal.applicationStatus} />}
        </div>
        <CommuteBadge jobId={job.id} serverState={recommendation.commute} />
      </Link>
      <div className="flex items-center justify-between gap-1 border-t border-slate-100 px-4 py-2.5">
        <PersonalActions inRecommendations jobId={job.id} jobTitle={job.title} personal={job.personal} variant="compact" onFeedback={onFeedback} />
        {job.personal.isSaved && <SavedBadge />}
      </div>
    </li>
  )
}
