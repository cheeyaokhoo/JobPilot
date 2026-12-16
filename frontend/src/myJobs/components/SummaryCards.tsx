import { Link, type To } from 'react-router-dom'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import type { RequestState } from '../../jobs/useRequest'
import type { PersonalSummary } from '../../types/myJobs'

interface Card {
  key: keyof PersonalSummary
  label: string
  hint: string
  to: To
}

const CARDS: Card[] = [
  { key: 'saved', label: 'Saved jobs', hint: 'Bookmarked to look at again', to: { search: '?view=saved' } },
  { key: 'submitted', label: 'Applications', hint: 'Every status except Not applied', to: { search: '?view=applications' } },
  { key: 'interviewing', label: 'Interviewing', hint: 'Status is Interviewing', to: { search: '?view=applications&applicationStatus=Interviewing' } },
  { key: 'offered', label: 'Offers', hint: 'Status is Offered', to: { search: '?view=applications&applicationStatus=Offered' } },
  { key: 'upcomingInterviews', label: 'Upcoming interviews', hint: 'Scheduled from now on', to: { search: '?view=interviews&interviewStatus=Scheduled' } },
  { key: 'ignored', label: 'Ignored jobs', hint: 'Hidden from Job Explorer', to: { search: '?view=ignored' } },
]

/** The six backend summary counts. They ignore list filters and come straight from the server. */
export default function SummaryCards({ state, onRetry }: { state: RequestState<PersonalSummary>; onRetry: () => void }) {
  const summary = state.status === 'success' ? state.data : state.status !== 'idle' ? state.previous : null

  if (!summary && state.status === 'error') {
    return (
      <div className="flex flex-wrap items-center gap-3">
        <div className="flex-1">
          <Alert tone="error">Your statistics could not be loaded.</Alert>
        </div>
        <Button onClick={onRetry}>Retry</Button>
      </div>
    )
  }

  return (
    <section aria-labelledby="my-jobs-stats-heading" aria-busy={state.status === 'loading'}>
      <h2 id="my-jobs-stats-heading" className="sr-only">
        Statistics
      </h2>
      <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3 xl:grid-cols-6">
        {CARDS.map((card) => (
          <li key={card.key}>
            <Link
              to={card.to}
              className="block h-full rounded-xl border border-slate-200 bg-white p-4 shadow-sm transition hover:border-slate-300 hover:shadow focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
            >
              <span className="block text-2xl font-semibold tracking-tight text-slate-900 tabular-nums">
                {summary ? summary[card.key].toLocaleString('en-MY') : <span className="inline-block h-7 w-8 animate-pulse rounded bg-slate-200 align-middle" aria-hidden="true" />}
                {!summary && <span className="sr-only">Loading</span>}
              </span>
              <span className="mt-1 block text-sm font-medium text-slate-800">{card.label}</span>
              <span className="mt-0.5 block text-xs text-slate-500">{card.hint}</span>
            </Link>
          </li>
        ))}
      </ul>
    </section>
  )
}
