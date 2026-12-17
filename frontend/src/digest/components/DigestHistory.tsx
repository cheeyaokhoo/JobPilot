import { Link, type To } from 'react-router-dom'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import Pagination from '../../jobs/components/Pagination'
import { useRequest } from '../../jobs/useRequest'
import { getDigestHistory } from '../../services/digest'
import type { DigestPage } from '../../types/digest'
import { formatDigestDate } from '../format'

export const HISTORY_PAGE_SIZE = 10

const loadHistory = (key: string) => getDigestHistory(Number(key), HISTORY_PAGE_SIZE)

interface DigestHistoryProps {
  page: number
  /** The edition being shown, highlighted in the list. */
  currentId: string | null
  linkTo: (digestId: string) => To
  onPage: (page: number) => void
}

/** Previous Digests, newest first, one server page at a time. Editions open only when chosen. */
export default function DigestHistory({ page, currentId, linkTo, onPage }: DigestHistoryProps) {
  const history = useRequest<DigestPage>(String(page), loadHistory)
  const { state } = history
  const shown = state.status === 'success' ? state.data : state.status === 'loading' ? state.previous : null

  return (
    <section aria-labelledby="digest-history-heading" aria-busy={state.status === 'loading'} className="rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-5">
      <h2 id="digest-history-heading" className="text-sm font-semibold text-slate-900">
        Previous Digests
      </h2>
      <p className="mt-1 text-xs text-slate-500">Each Digest keeps its original jobs, ranking and match details.</p>

      {state.status === 'error' && !shown && (
        <div className="mt-3 space-y-2">
          <Alert tone="error">Previous Digests could not be loaded.</Alert>
          <Button size="sm" onClick={history.retry}>
            Try again
          </Button>
        </div>
      )}

      {!shown && state.status !== 'error' && (
        <ul role="status" aria-label="Loading previous Digests" className="mt-3 space-y-2">
          {[0, 1, 2].map((index) => (
            <li key={index} className="h-12 animate-pulse rounded-lg bg-slate-100" />
          ))}
        </ul>
      )}

      {shown && shown.items.length === 0 && <p className="mt-3 text-sm text-slate-600">No Digests have been published yet.</p>}

      {shown && shown.items.length > 0 && (
        <>
          <ul className="mt-3 divide-y divide-slate-100">
            {shown.items.map((item) => {
              const current = item.id === currentId
              return (
                <li key={item.id}>
                  <Link
                    to={linkTo(item.id)}
                    aria-current={current ? 'true' : undefined}
                    className={`flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5 rounded-lg px-2 py-2.5 text-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 ${
                      current ? 'bg-indigo-50 text-indigo-800' : 'text-slate-800 hover:bg-slate-50'
                    }`}
                  >
                    <span className="font-medium">{formatDigestDate(item.digestDate, 'short')}</span>
                    <span className="text-xs text-slate-500">
                      {item.jobCount} {item.jobCount === 1 ? 'job' : 'jobs'} · {item.newJobCount} new · {item.additionalCount} additional
                    </span>
                  </Link>
                </li>
              )
            })}
          </ul>
          {state.status === 'error' && <p className="mt-2 text-xs text-red-700">This page of previous Digests could not be loaded.</p>}
          <div className="mt-3">
            <Pagination pagination={shown.pagination} onPage={onPage} disabled={state.status === 'loading'} />
          </div>
        </>
      )}
    </section>
  )
}
