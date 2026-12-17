import { useCompanyReturnScroll } from '../company/navigation'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Link, useBlocker, useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import Alert from '../components/Alert'
import AppHeader from '../components/AppHeader'
import { CommuteScope } from '../commute/CommuteScope'
import Button from '../components/Button'
import Pagination from '../jobs/components/Pagination'
import { useRequest } from '../jobs/useRequest'
import MyJobRow from '../myJobs/components/MyJobRow'
import PersonalJobPanel from '../myJobs/components/PersonalJobPanel'
import SummaryCards from '../myJobs/components/SummaryCards'
import { describePersonalError, errorDetails } from '../myJobs/errors'
import { applicationStatusLabel, interviewStatusLabel, sortLabel, viewLabel } from '../myJobs/format'
import { unversionedKey, usePersonalJobs, versionedKey } from '../myJobs/PersonalJobsContext'
import {
  KEYWORD_MAX_LENGTH,
  MY_JOBS_PAGE_SIZES,
  MY_JOBS_VIEWS,
  SELECTED_KEY,
  VIEW_SORTS,
  hasFilters,
  parseMyJobsQuery,
  toMyJobsApiSearch,
  toMyJobsParams,
  withFilters,
  withView,
  type MyJobsQuery,
} from '../myJobs/query'
import { ApiError } from '../services/api'
import { getMyJobsSummary, listMyJobs } from '../services/myJobs'
import {
  APPLICATION_STATUSES,
  INTERVIEW_STATUSES,
  type ApplicationStatus,
  type InterviewStatus,
  type MyJobsSort,
  type MyJobsView,
  type PersonalPage,
  type PersonalSummary,
} from '../types/myJobs'

const DESKTOP_QUERY = '(min-width: 1024px)'
const loadList = (key: string) => listMyJobs(unversionedKey(key))
const loadSummary = () => getMyJobsSummary()
const DISCARD_PROMPT = 'You have unsaved notes. Discard them?'

function useIsDesktop(): boolean {
  const media = typeof window !== 'undefined' && typeof window.matchMedia === 'function' ? window.matchMedia(DESKTOP_QUERY) : null
  const [matches, setMatches] = useState(() => media?.matches ?? false)
  useEffect(() => {
    if (!media) return
    const update = () => setMatches(media.matches)
    update()
    media.addEventListener('change', update)
    return () => media.removeEventListener('change', update)
    // The media query string is constant.
  }, [])
  return matches
}

const EMPTY_TEXT: Record<MyJobsView, [string, string]> = {
  all: ['Nothing tracked yet', 'Save jobs, add notes or mark jobs as applied in Job Explorer, and they appear here.'],
  saved: ['No saved jobs', 'Use Save on any job in Job Explorer to keep it here.'],
  applications: ['No applications yet', 'After you apply for a job, use Mark as applied in Job Explorer to track it here.'],
  interviews: ['No interviews recorded', 'Open an application and use Add interview to record each round.'],
  ignored: ['No ignored jobs', 'Jobs you ignore are hidden from Job Explorer and listed here so you can restore them.'],
}

/**
 * The signed-in user's personal job workspace: statistics, the saved,
 * application, interview and ignored lists, and one job's full record. List
 * state lives in the URL; every change refetches the server-confirmed state.
 */
export default function MyJobsPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const navigate = useNavigate()
  const location = useLocation()
  const isDesktop = useIsDesktop()
  const { version } = usePersonalJobs()

  const query = useMemo(() => parseMyJobsQuery(searchParams), [searchParams])
  const apiSearch = useMemo(() => toMyJobsApiSearch(query), [query])
  const selectedId = searchParams.get(SELECTED_KEY)

  const summaryRequest = useRequest<PersonalSummary>(versionedKey('summary', version), loadSummary)
  const listRequest = useRequest<PersonalPage>(versionedKey(apiSearch, version), loadList)
  const list = listRequest.state.status === 'success' ? listRequest.state.data : listRequest.state.status !== 'idle' ? listRequest.state.previous : null
  const updating = listRequest.state.status === 'loading'

  const dirty = useRef(false)
  const setDirty = useCallback((value: boolean) => {
    dirty.current = value
  }, [])
  // Keep edits through same-record filter changes. The auth boundary unmounts
  // this page on logout or expiry, independently of user-initiated navigation.
  useBlocker(({ nextLocation }) => {
    if (!dirty.current || nextLocation.pathname === '/login') return false
    if (nextLocation.pathname === location.pathname && new URLSearchParams(nextLocation.search).get(SELECTED_KEY) === selectedId) return false
    return !window.confirm(DISCARD_PROMPT)
  })

  const origin = useRef<{ key: string; top: number; detailKey?: string } | null>(null)
  const resultsRef = useRef<HTMLElement>(null)

  useEffect(() => {
    if (isDesktop) return
    const entry = origin.current
    if (selectedId) {
      if (entry && !entry.detailKey) entry.detailKey = location.key
      if (typeof window.scrollTo === 'function') window.scrollTo({ top: 0 })
    } else if (entry?.key === location.key) {
      const frame = requestAnimationFrame(() => window.scrollTo?.({ top: entry.top }))
      return () => cancelAnimationFrame(frame)
    }
  }, [selectedId, isDesktop, location.key])

  function searchFor(next: MyJobsQuery, jobId: string | null = selectedId): string {
    const params = toMyJobsParams(next)
    if (jobId) params.set(SELECTED_KEY, jobId)
    const search = params.toString()
    return search ? `?${search}` : ''
  }

  function applyQuery(next: MyJobsQuery, replace = false) {
    setSearchParams(new URLSearchParams(searchFor(next)), { replace })
  }

  // A change can leave the current page past the end (e.g. the last row of the
  // last page was unsaved). Move to the new last page instead of showing nothing.
  const pagination = listRequest.state.status === 'success' ? listRequest.state.data.pagination : null
  // Back from a company page returns to where the list was scrolled.
  useCompanyReturnScroll(pagination !== null)
  useEffect(() => {
    if (pagination && pagination.totalItems > 0 && query.page > pagination.totalPages) {
      applyQuery({ ...query, page: pagination.totalPages }, true)
    }
    // Only react to new server pagination.
  }, [pagination])

  function closeDetails() {
    if (!isDesktop && origin.current?.detailKey === location.key) {
      navigate(-1)
      return
    }
    origin.current = null
    navigate({ search: searchFor(query, null) })
  }

  function selectRow() {
    if (!isDesktop) origin.current = { key: location.key, top: window.scrollY }
  }

  const sorts = VIEW_SORTS[query.view].includes(query.sort) ? VIEW_SORTS[query.view] : [query.sort, ...VIEW_SORTS[query.view]]
  const showApplicationFilter = query.view !== 'ignored'
  const showInterviewFilter = query.view === 'interviews' || query.view === 'applications' || query.view === 'all'

  return (
    <CommuteScope>
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />

      <main className="mx-auto max-w-7xl px-4 pt-6 pb-12 sm:px-6">
        <div className={selectedId ? 'hidden lg:block' : undefined}>
          <h1 className="text-2xl font-semibold tracking-tight">My Jobs</h1>
          <p className="mt-1 text-sm text-slate-600">Your saved jobs, applications, interviews and notes. Only you can see them.</p>

          <div className="mt-5">
            <SummaryCards state={summaryRequest.state} onRetry={summaryRequest.retry} />
          </div>

          <nav aria-label="My jobs views" className="mt-6 -mx-1">
            <ul className="flex flex-wrap gap-1 border-b border-slate-200 px-1">
              {MY_JOBS_VIEWS.map((view) => {
                const active = query.view === view
                return (
                  <li key={view}>
                    <Link
                      to={{ search: searchFor(withView(query, view)) }}
                      aria-current={active ? 'page' : undefined}
                      className={`-mb-px inline-block rounded-t-md border-b-2 px-3 py-2 text-sm font-medium focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 ${
                        active ? 'border-indigo-600 text-indigo-700' : 'border-transparent text-slate-600 hover:text-slate-900'
                      }`}
                    >
                      {viewLabel[view]}
                    </Link>
                  </li>
                )
              })}
            </ul>
          </nav>

          <div className="mt-4 rounded-2xl border border-slate-200 bg-white p-4 shadow-sm">
            <KeywordSearch value={query.q} onSearch={(q) => applyQuery(withFilters(query, { q }))} />
            <div className="mt-3 flex flex-wrap items-end gap-3">
              {showApplicationFilter && (
                <FilterSelect
                  id="my-jobs-application-status"
                  label="Application status"
                  value={query.applicationStatus}
                  options={APPLICATION_STATUSES.map((status) => [status, applicationStatusLabel[status]])}
                  onChange={(value) => applyQuery(withFilters(query, { applicationStatus: value as ApplicationStatus | '' }))}
                />
              )}
              {showInterviewFilter && (
                <FilterSelect
                  id="my-jobs-interview-status"
                  label="Interview status"
                  value={query.interviewStatus}
                  options={INTERVIEW_STATUSES.map((status) => [status, interviewStatusLabel[status]])}
                  onChange={(value) => applyQuery(withFilters(query, { interviewStatus: value as InterviewStatus | '' }))}
                />
              )}
              {hasFilters(query) && (
                <Button size="sm" onClick={() => applyQuery(withFilters(query, { q: '', applicationStatus: '', interviewStatus: '' }))}>
                  Clear filters
                </Button>
              )}
            </div>
          </div>
        </div>

        <div className={`grid grid-cols-[minmax(0,1fr)] items-start gap-6 lg:mt-6 lg:grid-cols-[minmax(0,26rem)_minmax(0,1fr)] xl:grid-cols-[minmax(0,30rem)_minmax(0,1fr)] ${selectedId ? '' : 'mt-6'}`}>
          <section
            ref={resultsRef}
            aria-labelledby="my-jobs-results-heading"
            aria-busy={updating}
            className={`scroll-mt-4 ${selectedId ? 'hidden lg:block' : ''}`}
          >
            <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
              <div>
                <h2 id="my-jobs-results-heading" className="text-sm font-semibold text-slate-900">
                  {list ? countLabel(query.view, list.pagination.totalItems) : viewLabel[query.view]}
                </h2>
                <p className="text-xs text-slate-500" aria-live="polite">
                  {updating ? 'Updating…' : ' '}
                </p>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <label htmlFor="my-jobs-sort" className="sr-only">
                  Sort by
                </label>
                <select
                  id="my-jobs-sort"
                  value={query.sort}
                  onChange={(event) => applyQuery(withFilters(query, { sort: event.target.value as MyJobsSort }))}
                  className="rounded-lg border border-slate-300 bg-white py-1.5 pr-8 pl-3 text-sm text-slate-800 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
                >
                  {sorts.map((sort) => (
                    <option key={sort} value={sort}>
                      {sortLabel[sort]}
                    </option>
                  ))}
                </select>
                <label htmlFor="my-jobs-page-size" className="sr-only">
                  Jobs per page
                </label>
                <select
                  id="my-jobs-page-size"
                  value={query.pageSize}
                  onChange={(event) => applyQuery(withFilters(query, { pageSize: Number(event.target.value) }))}
                  className="rounded-lg border border-slate-300 bg-white py-1.5 pr-8 pl-3 text-sm text-slate-800 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
                >
                  {[...new Set<number>([...MY_JOBS_PAGE_SIZES, query.pageSize])].map((size) => (
                    <option key={size} value={size}>
                      {size} per page
                    </option>
                  ))}
                </select>
              </div>
            </div>

            <div className="mt-3">
              {listRequest.state.status === 'error' && !list ? (
                <ListError
                  error={listRequest.state.error}
                  onRetry={listRequest.retry}
                  onReset={() => applyQuery(withView(query, 'all', { q: '' }))}
                />
              ) : list ? (
                <>
                  {listRequest.state.status === 'error' && (
                    <div className="mb-3">
                      <Alert tone="error">{describePersonalError(listRequest.state.error, 'load').message}</Alert>
                    </div>
                  )}
                  {list.items.length > 0 ? (
                    <ul className={`space-y-3 transition-opacity ${updating ? 'opacity-60' : ''}`}>
                      {list.items.map((row) => (
                        <MyJobRow
                          key={row.job.id}
                          row={row}
                          to={{ search: searchFor(query, row.job.id) }}
                          selected={row.job.id === selectedId}
                          replace={isDesktop}
                          onSelect={selectRow}
                        />
                      ))}
                    </ul>
                  ) : list.pagination.totalItems > 0 ? (
                    <p role="status" className="text-sm text-slate-500">
                      Moving to the last page…
                    </p>
                  ) : (
                    <EmptyState
                      view={query.view}
                      filtered={hasFilters(query)}
                      onClear={() => applyQuery(withFilters(query, { q: '', applicationStatus: '', interviewStatus: '' }))}
                    />
                  )}
                </>
              ) : (
                <ul role="status" aria-label="Loading your jobs" className="space-y-3">
                  {[0, 1, 2].map((index) => (
                    <li key={index} className="animate-pulse rounded-xl border border-slate-200 bg-white p-4">
                      <div className="h-4 w-2/3 rounded bg-slate-200" />
                      <div className="mt-2 h-3 w-1/3 rounded bg-slate-100" />
                    </li>
                  ))}
                </ul>
              )}
            </div>

            {list && list.items.length > 0 && (
              <div className="mt-5">
                <Pagination
                  pagination={list.pagination}
                  disabled={updating}
                  onPage={(page) => {
                    applyQuery({ ...query, page })
                    resultsRef.current?.scrollIntoView?.({ block: 'start' })
                  }}
                />
              </div>
            )}
          </section>

          <aside
            aria-label="Job record"
            className={`rounded-2xl border border-slate-200 bg-white p-5 shadow-sm sm:p-6 lg:sticky lg:top-4 lg:max-h-[calc(100dvh-2rem)] lg:overflow-y-auto ${
              selectedId ? '' : 'hidden lg:block'
            }`}
          >
            {selectedId ? (
              <PersonalJobPanel key={selectedId} jobId={selectedId} onBack={closeDetails} onDirtyChange={setDirty} />
            ) : (
              <div className="flex min-h-64 flex-col items-center justify-center text-center">
                <p className="text-sm font-medium text-slate-700">Select a job to manage it</p>
                <p className="mt-1 max-w-xs text-sm text-slate-500">Change its application status, keep notes and record interviews.</p>
              </div>
            )}
          </aside>
        </div>
      </main>
    </div>
    </CommuteScope>
  )
}

const NOUNS: Record<MyJobsView, [string, string]> = {
  all: ['job', 'jobs'],
  saved: ['saved job', 'saved jobs'],
  applications: ['application', 'applications'],
  interviews: ['job with interviews', 'jobs with interviews'],
  ignored: ['ignored job', 'ignored jobs'],
}

function countLabel(view: MyJobsView, total: number): string {
  return `${total.toLocaleString('en-MY')} ${NOUNS[view][total === 1 ? 0 : 1]}`
}

function KeywordSearch({ value, onSearch }: { value: string; onSearch: (value: string) => void }) {
  const [draft, setDraft] = useState(value)
  // Follow the URL keyword when it changes, during render (an effect could overwrite fresh typing).
  const [shown, setShown] = useState(value)
  if (shown !== value) {
    setShown(value)
    setDraft(value)
  }
  const tooLong = draft.trim().length > KEYWORD_MAX_LENGTH
  return (
    <form
      role="search"
      aria-label="My jobs"
      className="flex flex-col gap-2 sm:flex-row"
      onSubmit={(event) => {
        event.preventDefault()
        if (!tooLong) onSearch(draft.trim())
      }}
    >
      <label htmlFor="my-jobs-keyword" className="sr-only">
        Search title, company or description
      </label>
      <input
        id="my-jobs-keyword"
        type="search"
        value={draft}
        maxLength={KEYWORD_MAX_LENGTH}
        onChange={(event) => setDraft(event.target.value)}
        placeholder="Search title, company or description"
        className="block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm shadow-sm outline-none placeholder:text-slate-400 focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
      />
      <Button type="submit" variant="primary" className="sm:w-28">
        Search
      </Button>
    </form>
  )
}

function FilterSelect({
  id,
  label,
  value,
  options,
  onChange,
}: {
  id: string
  label: string
  value: string
  options: [string, string][]
  onChange: (value: string) => void
}) {
  return (
    <div>
      <label htmlFor={id} className="block text-xs font-medium text-slate-700">
        {label}
      </label>
      <select
        id={id}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        className="mt-1 block rounded-lg border border-slate-300 bg-white py-1.5 pr-8 pl-3 text-sm text-slate-800 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
      >
        <option value="">Any</option>
        {options.map(([option, text]) => (
          <option key={option} value={option}>
            {text}
          </option>
        ))}
      </select>
    </div>
  )
}

function ListError({ error, onRetry, onReset }: { error: unknown; onRetry: () => void; onReset: () => void }) {
  const view = describePersonalError(error, 'load')
  const details = errorDetails(view)
  const invalid = error instanceof ApiError && error.status === 400
  return (
    <div className="space-y-3">
      <Alert tone="error">
        {view.message}
        {details.length > 0 && <span className="block">{details.join(' ')}</span>}
      </Alert>
      {invalid ? <Button onClick={onReset}>Reset filters</Button> : <Button onClick={onRetry}>Try again</Button>}
    </div>
  )
}

function EmptyState({ view, filtered, onClear }: { view: MyJobsView; filtered: boolean; onClear: () => void }) {
  const [title, text] = filtered ? ['Nothing matches these filters', 'Try a shorter keyword or another status.'] : EMPTY_TEXT[view]
  return (
    <div className="rounded-2xl border border-dashed border-slate-300 bg-white px-6 py-10 text-center">
      <p className="text-sm font-semibold text-slate-800">{title}</p>
      <p className="mx-auto mt-1 max-w-sm text-sm text-slate-500">{text}</p>
      <div className="mt-4 flex justify-center">
        {filtered ? (
          <Button onClick={onClear}>Clear filters</Button>
        ) : (
          <Link
            to="/jobs"
            className="inline-flex rounded-lg bg-indigo-600 px-3.5 py-2 text-sm font-semibold text-white shadow-sm hover:bg-indigo-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
          >
            Browse jobs
          </Link>
        )}
      </div>
    </div>
  )
}
