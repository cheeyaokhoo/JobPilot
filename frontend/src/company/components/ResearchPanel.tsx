import Button from '../../components/Button'
import type { CompanyView, ResearchRun } from '../../types/companies'
import { failureText, formatWhen, inCooldown, isRunning, reportIsCurrent } from '../format'
import type { ResearchNotice } from '../useCompanyResearch'

interface ResearchPanelProps {
  view: CompanyView
  run: ResearchRun | null
  action: 'idle' | 'starting' | 'cancelling'
  pollPaused: boolean
  notice: ResearchNotice | null
  onStart: () => void
  onCancel: () => void
  onCheckAgain: () => void
}

const noticeClasses: Record<ResearchNotice['tone'], string> = {
  info: 'border-sky-200 bg-sky-50 text-sky-900',
  success: 'border-emerald-200 bg-emerald-50 text-emerald-900',
  warning: 'border-amber-200 bg-amber-50 text-amber-900',
  error: 'border-red-200 bg-red-50 text-red-800',
}

/**
 * Research status and controls. The report's availability (from CompanyView.status)
 * and the latest run's execution state are shown separately: a report can stay
 * visible while a refresh runs or after one fails.
 */
export default function ResearchPanel({ view, run, action, pollPaused, notice, onStart, onCancel, onCheckAgain }: ResearchPanelProps) {
  const running = isRunning(run)
  const hasReport = view.report !== null
  const current = reportIsCurrent(view)
  const cooldown = inCooldown(view)
  const retryAt = formatWhen(view.retryAt)
  // A current report needs no research; the server would only return the existing run.
  const offerStart = !running && !current
  const startBlocked = cooldown ? 'cooldown' : !view.enabled ? 'disabled' : null
  const lastFailed = run?.state === 'Failed'

  return (
    <section aria-labelledby="research-heading" className="rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 id="research-heading" className="text-sm font-semibold text-slate-900">
            Research
          </h2>
          <p className="mt-0.5 text-sm text-slate-600">{statusText(view)}</p>
        </div>
        <div className="flex flex-wrap gap-2">
          {offerStart && (
            <Button variant={hasReport ? 'secondary' : 'primary'} onClick={onStart} disabled={action !== 'idle' || startBlocked !== null}>
              {action === 'starting' ? 'Starting…' : hasReport ? 'Refresh research' : 'Research company'}
            </Button>
          )}
          {running && run?.canCancel && (
            <Button onClick={onCancel} disabled={action !== 'idle'}>
              {action === 'cancelling' ? 'Cancelling…' : 'Cancel research'}
            </Button>
          )}
        </div>
      </div>

      <div className="mt-3 space-y-2 text-sm empty:hidden">
        {running && (
          <div role="status" className="rounded-lg border border-indigo-100 bg-indigo-50/60 p-3 text-indigo-950">
            <div className="flex items-center gap-2">
              <span aria-hidden="true" className="h-3 w-3 shrink-0 animate-spin rounded-full border-2 border-indigo-300 border-t-indigo-700 motion-reduce:animate-none" />
              <p className="font-medium">{hasReport ? 'Refreshing the research…' : 'Researching this company…'}</p>
            </div>
            <p className="mt-1 text-xs text-indigo-900/80">
              Started {formatWhen(run?.startedAt) ?? 'recently'}. Attempted so far: {count(run?.searches ?? 0, 'search', 'searches')} ·{' '}
              {count(run?.fetches ?? 0, 'page retrieval', 'page retrievals')} · {count(run?.analyses ?? 0, 'analysis', 'analyses')}.
              {hasReport ? ' The previous report stays visible until the new one is ready.' : ''}
            </p>
            <p className="mt-1 text-xs text-indigo-900/80">
              Research is shared by everyone who views this company. Leaving this page does not stop it.
              {!run?.canCancel ? ' Only the person who started it can cancel it.' : ''}
            </p>
          </div>
        )}
        {pollPaused && (
          <div className="flex flex-wrap items-center gap-2 rounded-lg border border-amber-200 bg-amber-50 p-3 text-amber-900">
            <p>The research status could not be updated. It may still be running.</p>
            <Button size="sm" onClick={onCheckAgain}>
              Check again
            </Button>
          </div>
        )}
        {!running && lastFailed && (
          <p className="rounded-lg border border-red-200 bg-red-50 p-3 text-red-800">
            {hasReport ? 'The latest refresh' : 'The latest research'} on {formatWhen(run?.finishedAt ?? run?.startedAt) ?? 'a recent date'} failed because{' '}
            {failureText(run?.failure ?? null)}.{hasReport ? ' The report below is from the last successful research.' : ''}
          </p>
        )}
        {!running && run?.state === 'Cancelled' && (
          <p className="text-slate-600">The latest research was cancelled before it finished.{hasReport ? ' The report below is unchanged.' : ''}</p>
        )}
        {offerStart && cooldown && (
          <p className="text-slate-600">Research can be tried again {retryAt ? `after ${retryAt}` : 'later'}. Failed research is not retried automatically.</p>
        )}
        {offerStart && !view.enabled && (
          <p className="text-slate-600">
            {view.unavailableReason === 'ServiceDisabled' ? 'Company research is currently turned off.'
              : view.unavailableReason === 'IdentityUnconfirmed' ? 'Research needs a confirmed employer identity.'
              : view.unavailableReason === 'NoPermittedSources' ? 'No sources have been cleared for research on this company.'
              : 'Company research is currently unavailable for this company.'}{hasReport ? ' The existing report and related jobs remain available.' : ' Related jobs remain available.'}
          </p>
        )}
        {offerStart && startBlocked === null && (
          <p className="text-xs text-slate-500">
            Research runs only when you ask for it and the result is shared with all JobPilot users. A report stays current for seven days.
          </p>
        )}
        {notice && (
          <p role={notice.tone === 'error' ? 'alert' : 'status'} className={`rounded-lg border p-3 ${noticeClasses[notice.tone]}`}>
            {notice.message}
          </p>
        )}
      </div>
    </section>
  )
}

function count(value: number, one: string, many: string): string {
  const n = Number.isFinite(value) && value > 0 ? Math.floor(value) : 0
  return `${n} ${n === 1 ? one : many}`
}

function statusText(view: CompanyView): string {
  const published = formatWhen(view.publishedAt)
  const expires = formatWhen(view.expiresAt)
  switch (view.status) {
    case 'Available':
      return `Report from ${published ?? 'a recent research run'}. Current until ${expires ?? 'it expires'}.`
    case 'LimitedInformation':
      return `Researched ${published ?? 'recently'}. Permitted public sources had too little information for a detailed report. This says nothing about the employer. Current until ${expires ?? 'it expires'}.`
    case 'Stale':
      return `This report is out of date: it was researched ${published ?? 'earlier'} and expired ${expires ?? 'after seven days'}.`
    case 'Researching':
      return 'No report yet. Research is in progress.'
    case 'Failed':
      return 'No report yet. The latest research attempt failed.'
    case 'NotResearched':
      return 'No research report has been generated for this company yet.'
    default:
      return 'The research status is not known.'
  }
}
