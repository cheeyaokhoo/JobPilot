import { useCompanyReturnScroll } from '../company/navigation'
import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react'
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import Alert from '../components/Alert'
import AppHeader from '../components/AppHeader'
import Button from '../components/Button'
import CommuteRunPanel from '../commute/components/CommuteRunPanel'
import { CommuteScope } from '../commute/CommuteScope'
import Pagination from '../jobs/components/Pagination'
import { sourceNameLookup } from '../jobs/format'
import { useIsDesktop } from '../jobs/useIsDesktop'
import { useRequest } from '../jobs/useRequest'
import RecommendationCard from '../matching/components/RecommendationCard'
import RecommendationPanel from '../matching/components/RecommendationPanel'
import RunPanel from '../matching/components/RunPanel'
import { describeRecommendationsError } from '../matching/errors'
import { gradeLabel, isActive, modeLabel, runOutcomeNote } from '../matching/format'
import {
  MIN_SCORE_OPTIONS,
  PAGE_SIZES,
  SELECTED_KEY,
  clearFilters,
  hasFilters,
  parseRecommendationQuery,
  toRecommendationParams,
  withFilters,
  type RecommendationQuery,
} from '../matching/query'
import { useMatchingRun, type RunView } from '../matching/useMatchingRun'
import { usePersonalJobs } from '../myJobs/PersonalJobsContext'
import type { MutationFeedback } from '../myJobs/useMutation'
import { getJobFilterOptions } from '../services/jobs'
import { listRecommendations } from '../services/matching'
import type { JobFilterOptions } from '../types/jobs'
import { ANALYSIS_MODES, MATCH_GRADES, type AnalysisMode, type MatchGrade, type RecommendationPage } from '../types/matching'

// Key: "<personal version>|<run completions>|<query string>". The query string is URL-encoded, so it has no raw "|".
const loadRecommendations = (key: string) => listRecommendations(key.split('|').slice(2).join('|'))

function scrollWindowTo(top: number) {
  if (typeof window.scrollTo === 'function') window.scrollTo({ top })
}

/**
 * Personal recommendations: the latest matching run with its progress, and the
 * server-ranked current results with match details. Filters, page and the
 * selected job live in the URL. Nothing here is stored in the browser.
 */
export default function RecommendationsPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const navigate = useNavigate()
  const location = useLocation()
  const isDesktop = useIsDesktop()
  const { version } = usePersonalJobs()
  const matching = useMatchingRun()

  const query = useMemo(() => parseRecommendationQuery(searchParams), [searchParams])
  const apiSearch = useMemo(() => toRecommendationParams(query).toString(), [query])
  const selectedId = searchParams.get(SELECTED_KEY)
  const filtered = hasFilters(query)

  const list = useRequest<RecommendationPage>(`${version}|${matching.completions}|${apiSearch}`, loadRecommendations)
  const options = useRequest<JobFilterOptions>('options', getJobFilterOptions)
  const sourceName = useMemo(() => sourceNameLookup(options.state.status === 'success' ? options.state.data : null), [options.state])

  const page = list.state.status === 'success' ? list.state.data : null
  // Back from a company page returns to where the list was scrolled.
  useCompanyReturnScroll(page !== null)
  const shown = page ?? (list.state.status === 'loading' ? list.state.previous : null)
  const updating = list.state.status === 'loading'
  const resultsRef = useRef<HTMLElement>(null)
  const origin = useRef<{ key: string; top: number; detailKey?: string } | null>(null)
  const [announcement, setAnnouncement] = useState<MutationFeedback | null>(null)
  const changedAt = useRef<number | null>(null)

  useEffect(() => {
    if (isDesktop) return
    const entry = origin.current
    if (selectedId) {
      if (entry && !entry.detailKey) entry.detailKey = location.key
      scrollWindowTo(0)
    } else if (entry?.key === location.key) {
      const frame = requestAnimationFrame(() => scrollWindowTo(entry.top))
      return () => cancelAnimationFrame(frame)
    }
  }, [selectedId, isDesktop, location.key])

  function searchFor(next: RecommendationQuery, jobId: string | null = selectedId): string {
    const params = toRecommendationParams(next)
    if (jobId) params.set(SELECTED_KEY, jobId)
    const search = params.toString()
    return search ? `?${search}` : ''
  }

  function applyQuery(next: RecommendationQuery) {
    setSearchParams(new URLSearchParams(searchFor(next)))
  }

  function goToPage(target: number) {
    applyQuery({ ...query, page: target })
    resultsRef.current?.scrollIntoView?.({ block: 'start' })
  }

  function closeDetails() {
    if (!isDesktop && origin.current?.detailKey === location.key) {
      navigate(-1)
      return
    }
    origin.current = null
    navigate({ search: searchFor(query, null) })
  }

  // Ignoring or applying can remove the last item on the last page: move to the new last page.
  useEffect(() => {
    if (!page || changedAt.current === null || changedAt.current !== version) return
    changedAt.current = null
    const { totalItems, totalPages } = page.pagination
    if (totalItems > 0 && query.page > totalPages) {
      setSearchParams(new URLSearchParams(searchFor({ ...query, page: totalPages })), { replace: true })
    }
    // Only react to the response that follows a personal change.
  }, [page])

  useEffect(() => setAnnouncement(null), [apiSearch, selectedId])
  const currentEntry = useRef(location.key)
  useEffect(() => {
    currentEntry.current = location.key
  }, [location.key])
  useEffect(() => {
    if (!announcement) return
    const timer = window.setTimeout(() => setAnnouncement(null), announcement.tone === 'success' ? 4500 : 15000)
    return () => window.clearTimeout(timer)
  }, [announcement])

  function announce(feedback: MutationFeedback) {
    if (location.key !== currentEntry.current) return
    if (feedback.tone === 'success') changedAt.current = version + 1
    setAnnouncement(feedback)
  }

  return (
    <CommuteScope loadSettings recover>
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />

      <main className="mx-auto max-w-7xl px-4 pt-6 pb-12 sm:px-6">
        <div className={selectedId ? 'hidden lg:block' : undefined}>
          <h1 className="text-2xl font-semibold tracking-tight">Recommendations</h1>
          <p className="mt-1 max-w-3xl text-sm text-slate-600">
            Jobs ranked against your{' '}
            <Link to="/search-profile" className="font-medium text-indigo-700 hover:text-indigo-900">
              Search Profile
            </Link>
            . Matching runs only when you ask for it. Only open or unverified jobs with an application link that you have not
            ignored or applied to are included. Only you can see these results.
          </p>

          <div className="mt-5">
            <RunPanel
              view={matching.view}
              pending={matching.pending}
              notice={matching.notice}
              cancelRequested={matching.cancelRequested}
              pollPaused={matching.pollPaused}
              onStart={() => void matching.start()}
              onCancel={() => void matching.cancel()}
              onResumePolling={matching.resumePolling}
              onReload={() => void matching.reload()}
            />
          </div>
          <div className="mt-3">
            <CommuteRunPanel />
          </div>

          <Filters query={query} onChange={applyQuery} />
        </div>

        <div
          className={`grid grid-cols-[minmax(0,1fr)] items-start gap-6 lg:mt-6 lg:grid-cols-[minmax(0,26rem)_minmax(0,1fr)] xl:grid-cols-[minmax(0,30rem)_minmax(0,1fr)] ${selectedId ? '' : 'mt-6'}`}
        >
          <section
            ref={resultsRef}
            aria-labelledby="rec-results-heading"
            aria-busy={updating}
            className={`scroll-mt-4 ${selectedId ? 'hidden lg:block' : ''}`}
          >
            <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
              <div>
                <h2 id="rec-results-heading" className="text-sm font-semibold text-slate-900">
                  {shown
                    ? `${shown.pagination.totalItems} ${shown.pagination.totalItems === 1 ? 'recommendation' : 'recommendations'}${filtered ? ' match these filters' : ''}`
                    : 'Recommendations'}
                </h2>
                <p className="text-xs text-slate-500" aria-live="polite">
                  {updating ? 'Updating…' : 'Best ranked first. Ranking uses the match score adjusted for evidence coverage.'}
                </p>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <label htmlFor="rec-page-size" className="sr-only">
                  Recommendations per page
                </label>
                <select
                  id="rec-page-size"
                  value={query.pageSize}
                  onChange={(event) => applyQuery({ ...query, pageSize: Number(event.target.value), page: 1 })}
                  className="rounded-lg border border-slate-300 bg-white py-1.5 pr-8 pl-3 text-sm text-slate-800 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
                >
                  {[...new Set<number>([...PAGE_SIZES, query.pageSize])].map((size) => (
                    <option key={size} value={size}>
                      {size} per page
                    </option>
                  ))}
                </select>
              </div>
            </div>

            {announcement && (
              <div className="pointer-events-none fixed inset-x-4 bottom-4 z-40 mx-auto max-w-md rounded-lg shadow-lg wrap-anywhere" aria-atomic="true">
                <Alert tone={announcement.tone}>
                  {announcement.message}
                  {announcement.details.length > 0 && <span className="block">{announcement.details.join(' ')}</span>}
                </Alert>
              </div>
            )}

            <div className="mt-3">
              {list.state.status === 'error' ? (
                <ListError error={list.state.error} onRetry={list.retry} onReset={() => applyQuery(clearFilters(query))} />
              ) : shown ? (
                shown.items.length > 0 ? (
                  <>
                    {matching.run && isActive(matching.run) && (
                      <p className="mb-3 text-xs text-slate-500">Matching is running. These current results stay available until the new ones are ready.</p>
                    )}
                    {matching.run && !isActive(matching.run) && runOutcomeNote(matching.run) && matching.run.status !== 'PartialFailure' && (
                      <p className="mb-3 text-xs text-slate-500">These are your current results from an earlier completed run.</p>
                    )}
                    <ul className={`space-y-3 transition-opacity ${updating ? 'opacity-60' : ''}`}>
                      {shown.items.map((item, index) => (
                        <RecommendationCard
                          key={item.job.id}
                          recommendation={item}
                          rank={(shown.pagination.page - 1) * shown.pagination.pageSize + index + 1}
                          to={{ search: searchFor(query, item.job.id) }}
                          selected={item.job.id === selectedId}
                          replace={isDesktop}
                          onFeedback={announce}
                          onSelect={() => {
                            if (!isDesktop) origin.current = { key: location.key, top: window.scrollY }
                          }}
                        />
                      ))}
                    </ul>
                  </>
                ) : (
                  <EmptyState
                    page={shown}
                    filtered={filtered}
                    run={matching.view}
                    onClear={() => applyQuery(clearFilters(query))}
                    onLastPage={() => goToPage(shown.pagination.totalPages)}
                  />
                )
              ) : (
                <ul role="status" aria-label="Loading recommendations" className="space-y-3">
                  {[0, 1, 2].map((index) => (
                    <li key={index} className="h-36 animate-pulse rounded-xl border border-slate-200 bg-white" />
                  ))}
                </ul>
              )}
            </div>

            {shown && shown.items.length > 0 && (
              <div className="mt-5">
                <Pagination pagination={shown.pagination} onPage={goToPage} disabled={updating} />
              </div>
            )}
          </section>

          <aside
            aria-label="Match details"
            className={`rounded-2xl border border-slate-200 bg-white p-5 shadow-sm sm:p-6 lg:sticky lg:top-4 lg:max-h-[calc(100dvh-2rem)] lg:overflow-y-auto ${
              selectedId ? '' : 'hidden lg:block'
            }`}
          >
            {selectedId ? (
              <RecommendationPanel
                key={selectedId}
                jobId={selectedId}
                revision={matching.completions}
                sourceName={sourceName}
                onBack={closeDetails}
                onFeedback={announce}
              />
            ) : (
              <div className="flex min-h-64 flex-col items-center justify-center text-center">
                <p className="text-sm font-medium text-slate-700">Select a recommendation to see why it matches</p>
                <p className="mt-1 max-w-xs text-sm text-slate-500">You will see the score breakdown, the skills evidence and the apply link.</p>
              </div>
            )}
          </aside>
        </div>
      </main>
    </div>
    </CommuteScope>
  )
}

function Filters({ query, onChange }: { query: RecommendationQuery; onChange: (next: RecommendationQuery) => void }) {
  const [keyword, setKeyword] = useState(query.q)
  // Follow the URL keyword when it changes, during render (an effect could overwrite fresh typing).
  const [shownQ, setShownQ] = useState(query.q)
  if (shownQ !== query.q) {
    setShownQ(query.q)
    setKeyword(query.q)
  }
  const minChoices = [...new Set<number>([...MIN_SCORE_OPTIONS, ...(query.minScore !== null ? [query.minScore] : [])])].sort((a, b) => a - b)

  function submit(event: FormEvent) {
    event.preventDefault()
    onChange(withFilters(query, { q: keyword.trim() }))
  }

  const select =
    'w-full rounded-lg border border-slate-300 bg-white py-1.5 pr-8 pl-3 text-sm text-slate-800 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200'

  return (
    <div className="mt-5 rounded-2xl border border-slate-200 bg-white p-4 shadow-sm">
      <form role="search" aria-label="Recommendations" onSubmit={submit} className="flex flex-col gap-2 sm:flex-row">
        <label htmlFor="rec-keyword" className="sr-only">
          Search recommendations
        </label>
        <input
          id="rec-keyword"
          type="search"
          value={keyword}
          maxLength={200}
          onChange={(event) => setKeyword(event.target.value)}
          placeholder="Search title, company or description"
          className="min-w-0 flex-1 rounded-lg border border-slate-300 px-3 py-2 text-sm shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
        />
        <Button type="submit" variant="primary">
          Search
        </Button>
      </form>
      <div className="mt-3 grid grid-cols-1 gap-3 sm:grid-cols-3">
        <div>
          <label htmlFor="rec-grade" className="block text-xs font-medium text-slate-600">
            Match grade
          </label>
          <select
            id="rec-grade"
            value={query.grade ?? ''}
            onChange={(event) => onChange(withFilters(query, { grade: (event.target.value || null) as MatchGrade | null }))}
            className={select}
          >
            <option value="">Any grade</option>
            {MATCH_GRADES.map((grade) => (
              <option key={grade} value={grade}>
                {gradeLabel[grade]}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="rec-min-score" className="block text-xs font-medium text-slate-600">
            Minimum match score
          </label>
          <select
            id="rec-min-score"
            value={query.minScore ?? ''}
            onChange={(event) => onChange(withFilters(query, { minScore: event.target.value === '' ? null : Number(event.target.value) }))}
            className={select}
          >
            <option value="">Any score</option>
            {minChoices.map((value) => (
              <option key={value} value={value}>
                {value} or higher
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="rec-mode" className="block text-xs font-medium text-slate-600">
            Analysis
          </label>
          <select
            id="rec-mode"
            value={query.mode ?? ''}
            onChange={(event) => onChange(withFilters(query, { mode: (event.target.value || null) as AnalysisMode | null }))}
            className={select}
          >
            <option value="">AI-assisted and rule-based</option>
            {ANALYSIS_MODES.map((mode) => (
              <option key={mode} value={mode}>
                {modeLabel[mode]} only
              </option>
            ))}
          </select>
        </div>
      </div>
      {hasFilters(query) && (
        <div className="mt-3">
          <Button size="sm" onClick={() => onChange(clearFilters(query))}>
            Clear filters
          </Button>
        </div>
      )}
    </div>
  )
}

function ListError({ error, onRetry, onReset }: { error: unknown; onRetry: () => void; onReset: () => void }) {
  const view = describeRecommendationsError(error, 'list')
  return (
    <div className="space-y-3">
      <Alert tone="error">{view.message}</Alert>
      {view.permanent ? <Button onClick={onReset}>Reset filters</Button> : <Button onClick={onRetry}>Try again</Button>}
    </div>
  )
}

/** Distinguishes why there is nothing to show, using the run status and the server's totals. */
function EmptyState({
  page,
  filtered,
  run,
  onClear,
  onLastPage,
}: {
  page: RecommendationPage
  filtered: boolean
  run: RunView
  onClear: () => void
  onLastPage: () => void
}) {
  const latest = run.status === 'ready' ? run.run : null
  let title: string
  let body: string
  let action: 'clear' | 'last' | 'profile' | null = null

  if (page.pagination.totalItems > 0) {
    title = 'This page is past the last page'
    body = `There ${page.pagination.totalPages === 1 ? 'is 1 page' : `are ${page.pagination.totalPages} pages`} of recommendations.`
    action = 'last'
  } else if (filtered) {
    title = 'No recommendations match these filters'
    body = 'Try a lower minimum score, another grade or analysis type, or a shorter keyword.'
    action = 'clear'
  } else if (run.status === 'loading') {
    title = 'Checking your matches'
    body = ' '
  } else if (run.status === 'none') {
    title = 'No matches yet'
    body = 'Generate matches to compare your Search Profile with the current jobs. It usually takes a short while.'
    action = 'profile'
  } else if (latest && isActive(latest)) {
    title = 'Matching is in progress'
    body = 'Your recommendations will appear here when the run finishes.'
  } else if (latest && (latest.status === 'Succeeded' || latest.status === 'PartialFailure') && latest.recommendedCount === 0) {
    title = 'Matching finished without recommendations'
    body =
      'No current job had enough evidence to compare with your Search Profile. Jobs need to be open or unverified, have an application link and not be ignored or applied to. Adding roles, skills and preferences to your profile gives more to compare.'
    action = 'profile'
  } else if (latest && (latest.status === 'Succeeded' || latest.status === 'PartialFailure')) {
    title = 'Your earlier results are no longer current'
    body =
      'Your Search Profile, the listings or your tracking changed after the last run, or the results expired. Refresh matches to see current recommendations.'
  } else if (latest) {
    title = 'No recommendations available'
    body = runOutcomeNote(latest) ?? 'Request matching to see recommendations.'
  } else {
    title = 'No recommendations available'
    body = 'The matching status could not be checked.'
  }

  return (
    <div className="rounded-2xl border border-dashed border-slate-300 bg-white px-6 py-10 text-center">
      <p className="text-sm font-semibold text-slate-800">{title}</p>
      <p className="mx-auto mt-1 max-w-md text-sm text-slate-500">{body}</p>
      <div className="mt-4 flex justify-center gap-2">
        {action === 'last' && <Button onClick={onLastPage}>Go to page {page.pagination.totalPages}</Button>}
        {action === 'clear' && <Button onClick={onClear}>Clear filters</Button>}
        {action === 'profile' && (
          <Link
            to="/search-profile"
            className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50"
          >
            Review Search Profile
          </Link>
        )}
      </div>
    </div>
  )
}
