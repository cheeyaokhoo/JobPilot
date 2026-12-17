import { CompanyLink } from '../../company/navigation'
import { useEffect, useRef, type ReactNode, type RefObject } from 'react'
import { Link } from 'react-router-dom'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import CommuteInformation from '../../commute/components/CommuteInformation'
import { AvailabilityBadge, Tag } from '../../jobs/components/Badges'
import { ApplySection } from '../../jobs/components/JobDetailPanel'
import { availabilityDescription, employmentTypeLabel, formatDateTime, salarySummary, workArrangementLabel } from '../../jobs/format'
import { useRequest } from '../../jobs/useRequest'
import PersonalActions from '../../myJobs/components/PersonalActions'
import { ApplicationStatusBadge, IgnoredBadge, SavedBadge } from '../../myJobs/components/StatusBadges'
import { unversionedKey, usePersonalJobs, versionedKey } from '../../myJobs/PersonalJobsContext'
import type { MutationFeedback } from '../../myJobs/useMutation'
import { ApiError } from '../../services/api'
import { getJob } from '../../services/jobs'
import { getRecommendation } from '../../services/matching'
import type { JobDetail } from '../../types/jobs'
import type { MatchView, Recommendation, ScoreDimension } from '../../types/matching'
import { describeRecommendationsError } from '../errors'
import {
  dimensionLabel,
  dimensionStateLabel,
  formatCoverage,
  formatScore,
  gradeLabel,
  gradeRange,
  modeDescription,
  modeLabel,
} from '../format'
import { GradeBadge, ModeBadge, ScoreMeter } from './MatchBadges'

interface RecommendationPanelProps {
  jobId: string
  /** Increases when a matching run finishes, so the detail is re-read. */
  revision: number
  sourceName: (code: string) => string
  onBack: () => void
  onFeedback: (feedback: MutationFeedback) => void
}

// Key: "<personal version>|<run revision>|<job id>".
const loadRecommendation = (key: string) => getRecommendation(key.split('|')[2])
const loadJob = (key: string) => getJob(unversionedKey(key))

export default function RecommendationPanel({ jobId, revision, sourceName, onBack, onFeedback }: RecommendationPanelProps) {
  const { version } = usePersonalJobs()
  const recommendation = useRequest<Recommendation>(`${version}|${revision}|${jobId}`, loadRecommendation)
  const job = useRequest<JobDetail>(versionedKey(jobId, version), loadJob)
  const { state } = recommendation
  const loaded =
    state.status === 'success' ? state.data : state.status === 'loading' && state.previous?.job.id === jobId ? state.previous : null
  const headingRef = useRef<HTMLHeadingElement>(null)
  const focusedFor = useRef<string | null>(null)

  useEffect(() => {
    if (loaded && focusedFor.current !== jobId) {
      focusedFor.current = jobId
      headingRef.current?.focus({ preventScroll: true })
    }
  }, [loaded, jobId])

  const notRecommended = state.status === 'error' && state.error instanceof ApiError && state.error.status === 404

  return (
    <article aria-labelledby="rec-detail-title" aria-busy={state.status === 'loading'} className="min-w-0">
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
        Back to recommendations
      </button>

      {state.status === 'loading' && !loaded && (
        <div role="status" aria-label="Loading match details" className="animate-pulse space-y-4">
          <div className="h-7 w-3/4 rounded bg-slate-200" />
          <div className="h-24 rounded-xl bg-slate-100" />
          <div className="h-40 rounded-xl bg-slate-100" />
        </div>
      )}

      {notRecommended && <NotRecommended jobId={jobId} />}

      {state.status === 'error' && !notRecommended && (
        <div className="space-y-3">
          <h2 id="rec-detail-title" className="sr-only">
            Match details
          </h2>
          <Alert tone="error">{describeRecommendationsError(state.error, 'detail').message}</Alert>
          {!describeRecommendationsError(state.error, 'detail').permanent && <Button onClick={recommendation.retry}>Try again</Button>}
        </div>
      )}

      {loaded && (
        <DetailContent
          rec={loaded}
          detail={job.state.status === 'success' ? job.state.data : job.state.status === 'loading' ? job.state.previous : null}
          detailState={job.state.status}
          headingRef={headingRef}
          sourceName={sourceName}
          onFeedback={onFeedback}
        />
      )}
    </article>
  )
}

/** Shown after the server says this job is not (or no longer) recommended. */
function NotRecommended({ jobId }: { jobId: string }) {
  const id = encodeURIComponent(jobId)
  return (
    <div className="space-y-3">
      <h2 id="rec-detail-title" tabIndex={-1} className="text-lg font-semibold text-slate-900 outline-none">
        Not in your current recommendations
      </h2>
      <p className="text-sm leading-6 text-slate-600">
        This job is not part of your current recommendations. That happens when you ignore it or mark it as applied, when its
        listing is no longer open or has no eligible application link, when your Search Profile changes, or when the results
        expire. Your saved state, notes and application are not affected.
      </p>
      <div className="flex flex-wrap gap-2">
        <Link
          to={{ pathname: '/jobs', search: `?job=${id}` }}
          className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50"
        >
          Open in Job Explorer
        </Link>
        <Link
          to={{ pathname: '/my-jobs', search: `?job=${id}` }}
          className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50"
        >
          Open in My Jobs
        </Link>
      </div>
    </div>
  )
}

function DetailContent({
  rec,
  detail,
  detailState,
  headingRef,
  sourceName,
  onFeedback,
}: {
  rec: Recommendation
  detail: JobDetail | null
  detailState: string
  headingRef: RefObject<HTMLHeadingElement | null>
  sourceName: (code: string) => string
  onFeedback: (feedback: MutationFeedback) => void
}) {
  const { job } = rec
  const { personal } = job

  return (
    <div className="space-y-6">
      <header className="space-y-3">
        <div className="flex flex-wrap items-center gap-2">
          <AvailabilityBadge availability={job.availability} withHint />
          <span className="text-xs text-slate-500">{availabilityDescription[job.availability]}</span>
        </div>
        <h2
          id="rec-detail-title"
          ref={headingRef}
          tabIndex={-1}
          className="text-xl font-semibold leading-tight tracking-tight text-slate-900 outline-none sm:text-2xl"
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

      <MatchSummary rec={rec} />

      {detail ? (
        <ApplySection application={detail.application} sourceName={sourceName} />
      ) : detailState === 'error' ? (
        <p className="rounded-xl border border-dashed border-slate-300 px-4 py-3 text-sm text-slate-600">
          The application link could not be loaded.{' '}
          <Link to={{ pathname: '/jobs', search: `?job=${encodeURIComponent(job.id)}` }} className="font-medium text-indigo-700">
            Open the listing in Job Explorer
          </Link>
          .
        </p>
      ) : (
        <div role="status" aria-label="Loading application link" className="h-14 animate-pulse rounded-xl bg-slate-100" />
      )}

      <CommuteInformation
        jobId={job.id}
        jobTitle={job.title}
        companyName={job.companyName}
        availability={job.availability}
        serverState={rec.commute}
      />

      <section aria-labelledby="rec-personal-heading" className="rounded-xl border border-slate-200 p-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 id="rec-personal-heading" className="text-sm font-semibold text-slate-900">
            Your tracking
          </h3>
          <div className="flex flex-wrap gap-1.5">
            {personal.hasApplication && <ApplicationStatusBadge status={personal.applicationStatus} />}
            {personal.isSaved && <SavedBadge />}
            {personal.isIgnored && <IgnoredBadge />}
          </div>
        </div>
        <div className="mt-3">
          <PersonalActions inRecommendations jobId={job.id} jobTitle={job.title} personal={personal} variant="full" onFeedback={onFeedback} />
        </div>
        <p className="mt-3 text-xs leading-5 text-slate-500">
          Saving keeps the job in your recommendations. Ignoring it or marking it as applied removes it. Applying on the source site
          does not update JobPilot.{' '}
          <Link
            to={{ pathname: '/my-jobs', search: `?job=${encodeURIComponent(job.id)}` }}
            className="font-medium text-indigo-700 hover:text-indigo-900"
          >
            Notes and full record in My Jobs
          </Link>
        </p>
      </section>

      <Breakdown dimensions={rec.breakdown} mode={rec.analysisMode} />

      <Analysis rec={rec} />

      <p className="text-xs text-slate-500">
        Evaluated {formatDateTime(rec.evaluatedAt)}. Valid until {formatDateTime(rec.expiresAt)} unless your Search Profile, the
        listing or your tracking changes first.
      </p>

      {detail?.description && (
        <details className="rounded-xl border border-slate-200 p-4">
          <summary className="cursor-pointer text-sm font-semibold text-slate-900">Job description</summary>
          {/* Untrusted source text: rendered as text only, with its line breaks kept. */}
          <div className="mt-2 text-sm leading-7 whitespace-pre-line break-words text-slate-700">{detail.description}</div>
        </details>
      )}
    </div>
  )
}

/** Score, grade and evidence coverage. Shared with the Daily Digest snapshot. */
export function MatchSummary({ rec }: { rec: MatchView }) {
  const coverage = Math.round(rec.evidenceCoverage * 100)
  return (
    <section aria-labelledby="rec-match-heading" className="rounded-xl border border-indigo-100 bg-indigo-50/40 p-4">
      <h3 id="rec-match-heading" className="sr-only">
        Match summary
      </h3>
      <div className="grid gap-4 sm:grid-cols-2">
        <div>
          <p className="text-xs font-medium text-slate-600">Match score</p>
          <p className="mt-1 text-3xl font-semibold text-slate-900 tabular-nums">
            {formatScore(rec.matchScore)}
            <span className="text-sm font-normal text-slate-500"> / 100</span>
          </p>
          <div className="mt-2 flex flex-wrap gap-1.5">
            {rec.matchGrade && <GradeBadge grade={rec.matchGrade} />}
            <ModeBadge mode={rec.analysisMode} />
          </div>
          <p className="mt-2 text-xs leading-5 text-slate-600">
            {rec.matchGrade && <>{gradeLabel[rec.matchGrade]}: score {gradeRange[rec.matchGrade]}. </>}The score estimates how well this job aligns with your
            Search Profile using the evidence available. It is not a chance of getting an interview or an offer.
          </p>
        </div>
        <div>
          <p className="text-xs font-medium text-slate-600">Evidence coverage</p>
          <p className="mt-1 text-3xl font-semibold text-slate-900 tabular-nums">{formatCoverage(rec.evidenceCoverage)}</p>
          <div className="mt-2">
            <ScoreMeter value={coverage} label="Evidence coverage" valueText={`${coverage}% of the scoring weight had evidence`} />
          </div>
          <p className="mt-2 text-xs leading-5 text-slate-600">
            How much of the scoring weight had evidence. Unknown information is left out of the score rather than counted as a
            mismatch. Coverage is not AI confidence.
          </p>
        </div>
      </div>
      <p className="mt-3 border-t border-indigo-100 pt-3 text-xs leading-5 text-slate-600">
        <span className="font-medium text-slate-700">{modeLabel[rec.analysisMode]}.</span> {modeDescription[rec.analysisMode]} The list
        is ordered by a ranking score of {formatScore(rec.rankingScore)}, which lowers the match score when evidence is limited.
      </p>
    </section>
  )
}

/** Weighted score dimensions. Shared with the Daily Digest snapshot. */
export function Breakdown({ dimensions, mode }: { dimensions: ScoreDimension[]; mode: MatchView['analysisMode'] }) {
  return (
    <section aria-labelledby="rec-breakdown-heading">
      <h3 id="rec-breakdown-heading" className="text-sm font-semibold text-slate-900">
        Score breakdown
      </h3>
      <p className="mt-1 text-xs leading-5 text-slate-500">
        Each part has a fixed weight. Parts without evidence, or with no preference in your profile, do not count towards the score.
        {mode === 'Hybrid' && ' Where both are shown, the rule and AI scores are combined by JobPilot.'}
      </p>
      <ul className="mt-3 space-y-3">
        {dimensions.map((dimension) => (
          <li key={dimension.name} className="rounded-lg border border-slate-200 px-3 py-2.5">
            <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1">
              <p className="text-sm font-medium text-slate-800">
                {dimensionLabel[dimension.name]}
                <span className="ml-2 text-xs font-normal text-slate-500">weight {dimension.weight}%</span>
              </p>
              <p className="text-sm tabular-nums text-slate-900">
                {dimension.state === 'Known' && dimension.score !== null ? (
                  <>
                    <span className="font-semibold">{formatScore(dimension.score)}</span>
                    <span className="text-xs text-slate-500"> / 100</span>
                  </>
                ) : (
                  <span className="text-xs font-medium text-slate-500">{dimensionStateLabel[dimension.state]}</span>
                )}
              </p>
            </div>
            {dimension.state === 'Known' && dimension.score !== null && (
              <div className="mt-2">
                <ScoreMeter
                  value={dimension.score}
                  label={dimensionLabel[dimension.name]}
                  valueText={`${formatScore(dimension.score)} out of 100`}
                />
              </div>
            )}
            {(dimension.rule !== null || dimension.ai !== null) && (
              <p className="mt-1.5 text-xs text-slate-500">
                {dimension.rule !== null && <>Rules {formatScore(dimension.rule)}</>}
                {dimension.rule !== null && dimension.ai !== null && ' · '}
                {dimension.ai !== null && <>AI {formatScore(dimension.ai)}</>}
              </p>
            )}
          </li>
        ))}
      </ul>
    </section>
  )
}

/** Skills evidence, strengths and concerns as plain text. Shared with the Daily Digest snapshot. */
export function Analysis({ rec }: { rec: MatchView }) {
  const hybrid = rec.analysisMode === 'Hybrid'
  const heading = hybrid ? 'AI-assisted analysis' : 'Rule-based comparison'
  // The rule-based summary is often just this label; showing it again under the heading adds nothing.
  const summary = rec.summary.trim().toLowerCase() === heading.toLowerCase() ? '' : rec.summary
  const anything =
    rec.matchedSkills.length + rec.relatedSkills.length + rec.missingSkills.length + rec.unknownRequirements.length +
      rec.strengths.length + rec.concerns.length >
    0
  return (
    <section aria-labelledby="rec-analysis-heading" className="space-y-4">
      <div>
        <h3 id="rec-analysis-heading" className="text-sm font-semibold text-slate-900">
          {heading}
        </h3>
        <p className="mt-1 text-xs leading-5 text-slate-500">
          {hybrid
            ? 'Generated by AI from your profile and the listing, then checked by JobPilot. It can be wrong; check the listing yourself.'
            : 'Found by comparing the words in your Search Profile with the listing.'}{' '}
          Skills below describe what your profile shows, not what you can or cannot do.
        </p>
      </div>
      {/* Every string below is untrusted text and is rendered as plain text. */}
      {summary && <p className="text-sm leading-6 text-slate-800 whitespace-pre-line break-words">{summary}</p>}
      <TextList title="Skills evidenced by your profile" items={rec.matchedSkills} />
      <TextList title="Related skills" note="Related evidence only; not confirmed proficiency." items={rec.relatedSkills} />
      <TextList
        title="Requirements not evidenced in your profile"
        note="Your profile does not mention these. You may still have them; add them to your Search Profile if you do."
        items={rec.missingSkills}
      />
      <TextList title="Unclear requirements" items={rec.unknownRequirements} />
      <TextList title="Strengths" items={rec.strengths} bullets />
      <TextList title="Concerns" items={rec.concerns} bullets />
      {!anything && <p className="text-sm text-slate-500">No skill details were identified for this job.</p>}
    </section>
  )
}

/** Short labels render as chips; sentences (`bullets`) as a list. */
function TextList({ title, note, items, bullets = false }: { title: string; note?: string; items: string[]; bullets?: boolean }): ReactNode {
  if (items.length === 0) return null
  return (
    <div>
      <h4 className="text-xs font-semibold tracking-wide text-slate-600 uppercase">{title}</h4>
      {note && <p className="mt-0.5 text-xs text-slate-500">{note}</p>}
      {bullets ? (
        <ul className="mt-1.5 list-disc space-y-1 pl-5 text-sm leading-6 break-words text-slate-800">
          {items.map((item, index) => (
            <li key={`${item}-${index}`}>{item}</li>
          ))}
        </ul>
      ) : (
      <ul className="mt-1.5 flex flex-wrap gap-1.5">
        {items.map((item, index) => (
          <li key={`${item}-${index}`} className="rounded-md bg-slate-100 px-2 py-0.5 text-sm break-words text-slate-800">
            {item}
          </li>
        ))}
      </ul>
      )}
    </div>
  )
}
