import { useCompanyReturnScroll } from '../company/navigation'
import { useEffect, useMemo, useRef, useState } from 'react'
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import Alert from '../components/Alert'
import AppHeader from '../components/AppHeader'
import { CommuteScope } from '../commute/CommuteScope'
import Button from '../components/Button'
import ActiveFilters from '../jobs/components/ActiveFilters'
import FilterDrawer from '../jobs/components/FilterDrawer'
import JobCard from '../jobs/components/JobCard'
import JobDetailPanel from '../jobs/components/JobDetailPanel'
import Pagination from '../jobs/components/Pagination'
import QuickFilters from '../jobs/components/QuickFilters'
import SearchBar from '../jobs/components/SearchBar'
import { describeJobsError } from '../jobs/errors'
import { filterLabels, salaryPeriodLabel, sortLabel, sourceNameLookup } from '../jobs/format'
import {
  PAGE_SIZE_OPTIONS,
  SELECTED_JOB_KEY,
  activeFilters,
  parseQuery,
  resetCriteria,
  toSearchParams,
  withCriteria,
  type JobQuery,
} from '../jobs/query'
import { useRequest } from '../jobs/useRequest'
import { unversionedKey, usePersonalJobs, versionedKey } from '../myJobs/PersonalJobsContext'
import type { MutationFeedback } from '../myJobs/useMutation'
import { browseJobs, getJobFilterOptions } from '../services/jobs'
import type { JobFilterOptions, JobPage, JobSort } from '../types/jobs'

const DESKTOP_QUERY = '(min-width: 1024px)'
const loadJobs = (key: string) => browseJobs(unversionedKey(key))

/** True on the two-panel (lg) layout. Falls back to the single-column layout when matchMedia is unavailable. */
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

function scrollWindowTo(top: number) {
  if (typeof window.scrollTo === 'function') window.scrollTo({ top })
}

/**
 * Shared Global Job browsing. Search, filters, page and the selected job all
 * live in the URL, so selecting a job, opening its details on a phone, and
 * coming back keep the same results. Independent of the user's Search Profile.
 */
export default function JobExplorerPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const navigate = useNavigate()
  const location = useLocation()
  const isDesktop = useIsDesktop()

  const query = useMemo(() => parseQuery(searchParams), [searchParams])
  const apiSearch = useMemo(() => toSearchParams(query).toString(), [query])
  const selectedId = searchParams.get(SELECTED_JOB_KEY)

  const optionsRequest = useRequest<JobFilterOptions>('options', getJobFilterOptions)
  const options = optionsRequest.state.status === 'success' ? optionsRequest.state.data : null
  const { version } = usePersonalJobs()
  // Results carry the user's personal state; refetch them after every personal change
  // so counts and pagination always come from the server (ignored jobs drop out there).
  const jobsRequest = useRequest<JobPage>(versionedKey(apiSearch, version), loadJobs)
  const [announcement, setAnnouncement] = useState<MutationFeedback | null>(null)
  const changedAt = useRef<number | null>(null)

  const sourceName = useMemo(() => sourceNameLookup(options), [options])
  const filters = useMemo(() => activeFilters(query, filterLabels(sourceName)), [query, sourceName])
  const [drawerOpen, setDrawerOpen] = useState(false)
  const resultsRef = useRef<HTMLElement>(null)

  // Small screens show details instead of the list. Remember where the list was
  // scrolled, and whether the details were opened from it, to return there.
  const origin = useRef<{ key: string; top: number; detailKey?: string } | null>(null)

  useEffect(() => {
    if (isDesktop) return
    const entry = origin.current
    if (selectedId) {
      if (entry && !entry.detailKey) entry.detailKey = location.key
      scrollWindowTo(0)
    } else if (entry?.key === location.key) {
      // Forward can revisit this detail, so keep the originating scroll position.
      const frame = requestAnimationFrame(() => scrollWindowTo(entry.top))
      return () => cancelAnimationFrame(frame)
    }
  }, [selectedId, isDesktop, location.key])

  function searchFor(next: JobQuery, jobId: string | null = selectedId): string {
    const params = toSearchParams(next)
    if (jobId) params.set(SELECTED_JOB_KEY, jobId)
    const search = params.toString()
    return search ? `?${search}` : ''
  }

  function applyQuery(next: JobQuery) {
    setSearchParams(new URLSearchParams(searchFor(next)))
  }

  function goToPage(page: number) {
    applyQuery({ ...query, page })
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

  const page = jobsRequest.state.status === 'success' ? jobsRequest.state.data : null
  // Back from a company page returns to where the list was scrolled.
  useCompanyReturnScroll(page !== null)

  // A personal change (e.g. ignoring the last job on the last page) can leave the
  // current page past the end. Move to the new last page instead of an empty page.
  useEffect(() => {
    if (!page || changedAt.current === null || changedAt.current !== version) return
    changedAt.current = null
    const { totalItems, totalPages } = page.pagination
    if (totalItems > 0 && query.page > totalPages) {
      setSearchParams(new URLSearchParams(searchFor({ ...query, page: totalPages })), { replace: true })
    }
    // Only react to the response that follows a personal change.
  }, [page])

  // A card's message belongs to the results it was shown with; drop it when the
  // search or the open job changes so it never describes a different list.
  useEffect(() => setAnnouncement(null), [apiSearch, selectedId])
  const currentEntry = useRef(location.key)
  useEffect(() => { currentEntry.current = location.key }, [location.key])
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
  const shown =
    page ?? (jobsRequest.state.status === 'loading' ? jobsRequest.state.previous : null)
  const updating = jobsRequest.state.status === 'loading'

  return (
    <CommuteScope>
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />

      <main className="mx-auto max-w-7xl px-4 pt-6 pb-12 sm:px-6">
        <div className={selectedId ? 'hidden lg:block' : undefined}>
          <div className="flex flex-wrap items-end justify-between gap-2">
            <div>
              <h1 className="text-2xl font-semibold tracking-tight">Job Explorer</h1>
              <p className="mt-1 text-sm text-slate-600">
                Browse every job JobPilot has collected. This list is shared and is not filtered by your search profile.
              </p>
            </div>
          </div>

          <div className="mt-5 rounded-2xl border border-slate-200 bg-white p-4 shadow-sm">
            <SearchBar
              q={query.q}
              location={query.location}
              onSearch={(values) => applyQuery(withCriteria(query, values))}
            />
            <div className="mt-3 flex flex-wrap items-center gap-2">
              <QuickFilters query={query} options={options} onChange={applyQuery} />
              <label className="inline-flex cursor-pointer items-center gap-2 rounded-full border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 shadow-sm has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-indigo-600">
                <input
                  type="checkbox"
                  checked={query.includeIgnored}
                  onChange={(event) => applyQuery(withCriteria(query, { includeIgnored: event.target.checked }))}
                  className="h-4 w-4 rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                />
                Show ignored jobs
              </label>
              <button
                type="button"
                onClick={() => setDrawerOpen(true)}
                disabled={!options}
                className="inline-flex items-center gap-1.5 rounded-full border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 shadow-sm transition-colors hover:bg-slate-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 disabled:cursor-not-allowed disabled:opacity-50"
              >
                <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4">
                  <path d="M3 5.75A.75.75 0 0 1 3.75 5h12.5a.75.75 0 0 1 0 1.5H3.75A.75.75 0 0 1 3 5.75Zm3 4.25a.75.75 0 0 1 .75-.75h6.5a.75.75 0 0 1 0 1.5h-6.5A.75.75 0 0 1 6 10Zm2.25 3.5a.75.75 0 0 0 0 1.5h3.5a.75.75 0 0 0 0-1.5h-3.5Z" />
                </svg>
                All filters
              </button>
            </div>
            {filters.length > 0 && (
              <div className="mt-3 border-t border-slate-100 pt-3">
                <ActiveFilters
                  filters={filters}
                  query={query}
                  onChange={applyQuery}
                  onClearAll={() => applyQuery(resetCriteria(query))}
                />
              </div>
            )}
          </div>

          {optionsRequest.state.status === 'error' && (
            <div className="mt-4 flex flex-wrap items-center gap-3">
              <div className="flex-1">
                <Alert tone="error">{describeJobsError(optionsRequest.state.error, 'options').message}</Alert>
              </div>
              <Button onClick={optionsRequest.retry}>Retry</Button>
            </div>
          )}
        </div>

        <div
          className={`grid items-start gap-6 lg:mt-6 lg:grid-cols-[minmax(0,26rem)_minmax(0,1fr)] xl:grid-cols-[minmax(0,30rem)_minmax(0,1fr)] ${selectedId ? '' : 'mt-6'}`}
        >
          <section
            ref={resultsRef}
            aria-labelledby="job-results-heading"
            aria-busy={updating}
            className={`scroll-mt-4 ${selectedId ? 'hidden lg:block' : ''}`}
          >
            <ResultsHeader
              page={shown}
              query={query}
              sorts={options?.sorts ?? [query.sort]}
              updating={updating}
              onSort={(sort) => applyQuery({ ...query, sort, page: 1 })}
              onPageSize={(pageSize) => applyQuery({ ...query, pageSize, page: 1 })}
            />

            {announcement && (
              <div className="pointer-events-none fixed inset-x-4 bottom-4 z-40 mx-auto max-w-md rounded-lg shadow-lg wrap-anywhere" aria-atomic="true">
                <Alert tone={announcement.tone}>
                  {announcement.message}
                  {announcement.details.length > 0 && <span className="block">{announcement.details.join(' ')}</span>}
                </Alert>
              </div>
            )}

            <div className="mt-3">
              {jobsRequest.state.status === 'error' ? (
                <ResultsError
                  error={jobsRequest.state.error}
                  onRetry={jobsRequest.retry}
                  onReset={() => applyQuery(resetCriteria(query))}
                />
              ) : shown ? (
                shown.items.length > 0 ? (
                  <ul className={`space-y-3 transition-opacity ${updating ? 'opacity-60' : ''}`}>
                    {shown.items.map((job) => (
                      <JobCard
                        key={job.id}
                        job={job}
                        to={{ search: searchFor(query, job.id) }}
                        selected={job.id === selectedId}
                        replace={isDesktop}
                        sourceName={sourceName}
                        onFeedback={announce}
                        onSelect={() => {
                          if (!isDesktop) {
                            origin.current = { key: location.key, top: window.scrollY }
                          }
                        }}
                      />
                    ))}
                  </ul>
                ) : (
                  <EmptyResults
                    page={shown}
                    hasFilters={filters.length > 0}
                    onClear={() => applyQuery(resetCriteria(query))}
                    onLastPage={() => goToPage(shown.pagination.totalPages)}
                  />
                )
              ) : (
                <ResultsSkeleton />
              )}
            </div>

            {shown && shown.items.length > 0 && (
              <div className="mt-5">
                <Pagination pagination={shown.pagination} onPage={goToPage} disabled={updating} />
              </div>
            )}
          </section>

          <aside
            aria-label="Job details"
            className={`rounded-2xl border border-slate-200 bg-white p-5 shadow-sm sm:p-6 lg:sticky lg:top-4 lg:max-h-[calc(100dvh-2rem)] lg:overflow-y-auto ${
              selectedId ? '' : 'hidden lg:block'
            }`}
          >
            {selectedId ? (
              <JobDetailPanel key={selectedId} jobId={selectedId} sourceName={sourceName} onBack={closeDetails} />
            ) : (
              <div className="flex min-h-64 flex-col items-center justify-center text-center">
                <svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.5" className="h-10 w-10 text-slate-300">
                  <path strokeLinecap="round" strokeLinejoin="round" d="M20.25 14.15v4.25c0 1.1-.9 2-2 2H5.75c-1.1 0-2-.9-2-2v-4.25m16.5 0a2.18 2.18 0 0 0 .75-1.66V8.7c0-1.1-.9-2-2-2h-3.26M3.75 14.15a2.18 2.18 0 0 1-.75-1.66V8.7c0-1.1.9-2 2-2h3.26m7.48 0V5.25c0-1.1-.9-2-2-2h-3.48c-1.1 0-2 .9-2 2V6.7m7.48 0H8.26" />
                </svg>
                <p className="mt-3 text-sm font-medium text-slate-700">Select a job to see its details</p>
                <p className="mt-1 text-sm text-slate-500">Your search and filters stay as they are.</p>
              </div>
            )}
          </aside>
        </div>
      </main>

      {drawerOpen && options && (
        <FilterDrawer
          query={query}
          options={options}
          onClose={() => setDrawerOpen(false)}
          onApply={(next) => {
            setDrawerOpen(false)
            applyQuery(next)
          }}
        />
      )}
    </div>
    </CommuteScope>
  )
}

function ResultsHeader({
  page,
  query,
  sorts,
  updating,
  onSort,
  onPageSize,
}: {
  page: JobPage | null
  query: JobQuery
  sorts: JobSort[]
  updating: boolean
  onSort: (sort: JobSort) => void
  onPageSize: (size: number) => void
}) {
  const total = page?.pagination.totalItems ?? 0
  const first = page && page.items.length > 0 ? (page.pagination.page - 1) * page.pagination.pageSize + 1 : 0
  const last = page ? first + page.items.length - 1 : 0
  const salarySort = query.sort === 'salaryHighToLow' || query.sort === 'salaryLowToHigh'

  return (
    <div>
      <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
        <div>
          <h2 id="job-results-heading" className="text-sm font-semibold text-slate-900">
            {page ? `${total.toLocaleString('en-MY')} ${total === 1 ? 'job' : 'jobs'}` : 'Jobs'}
          </h2>
          <p className="text-xs text-slate-500" aria-live="polite">
            {updating ? 'Updating results…' : page && page.items.length > 0 ? `Showing ${first}–${last}` : ' '}
          </p>
        </div>
        <div className="flex items-center gap-2">
          <label htmlFor="job-sort" className="sr-only">
            Sort by
          </label>
          <select
            id="job-sort"
            value={query.sort}
            onChange={(event) => onSort(event.target.value as JobSort)}
            className="rounded-lg border border-slate-300 bg-white py-1.5 pr-8 pl-3 text-sm text-slate-800 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
          >
            {sorts.map((sort) => (
              <option key={sort} value={sort}>
                {sortLabel(sort)}
              </option>
            ))}
          </select>
          <label htmlFor="job-page-size" className="sr-only">
            Jobs per page
          </label>
          <select
            id="job-page-size"
            value={query.pageSize}
            onChange={(event) => onPageSize(Number(event.target.value))}
            className="rounded-lg border border-slate-300 bg-white py-1.5 pr-8 pl-3 text-sm text-slate-800 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
          >
            {[...new Set<number>([...PAGE_SIZE_OPTIONS, query.pageSize])].map((size) => (
              <option key={size} value={size}>
                {size} per page
              </option>
            ))}
          </select>
        </div>
      </div>
      {salarySort && (
        <p className="mt-2 text-xs text-slate-500">
          Ranked by reliable {query.salaryCurrency} {salaryPeriodLabel(query.salaryPeriod).toLowerCase()} salaries; other jobs
          follow.
        </p>
      )}
      {query.sort === 'relevance' && !query.q.trim() && (
        <p className="mt-2 text-xs text-slate-500">Enter a keyword to rank by best match; otherwise the latest jobs come first.</p>
      )}
    </div>
  )
}

function ResultsError({ error, onRetry, onReset }: { error: unknown; onRetry: () => void; onReset: () => void }) {
  const view = describeJobsError(error, 'jobs')
  const details = Object.entries(view.fields).flatMap(([key, messages]) => messages.map((message) => `${key}: ${message}`))
  return (
    <div className="space-y-3">
      <Alert tone="error">
        {view.message}
        {details.length > 0 && (
          <ul className="mt-1 list-disc pl-5">
            {details.map((detail) => (
              <li key={detail}>{detail}</li>
            ))}
          </ul>
        )}
      </Alert>
      {view.permanent ? (
        <Button onClick={onReset}>Reset filters</Button>
      ) : (
        <Button onClick={onRetry}>Try again</Button>
      )}
    </div>
  )
}

function EmptyResults({
  page,
  hasFilters,
  onClear,
  onLastPage,
}: {
  page: JobPage
  hasFilters: boolean
  onClear: () => void
  onLastPage: () => void
}) {
  const beyondLast = page.pagination.totalItems > 0
  return (
    <div className="rounded-2xl border border-dashed border-slate-300 bg-white px-6 py-10 text-center">
      <p className="text-sm font-semibold text-slate-800">{beyondLast ? 'This page is past the last page' : 'No jobs match your search'}</p>
      <p className="mx-auto mt-1 max-w-sm text-sm text-slate-500">
        {beyondLast
          ? `There are ${page.pagination.totalPages} pages of results.`
          : hasFilters
            ? 'Try fewer filters, a shorter keyword, or include more availability states.'
            : 'No active or unverified jobs are available yet.'}
      </p>
      <div className="mt-4 flex justify-center gap-2">
        {beyondLast ? (
          <Button onClick={onLastPage}>Go to page {page.pagination.totalPages}</Button>
        ) : (
          hasFilters && <Button onClick={onClear}>Clear all filters</Button>
        )}
      </div>
    </div>
  )
}

function ResultsSkeleton() {
  return (
    <ul role="status" aria-label="Loading jobs" className="space-y-3">
      {[0, 1, 2, 3].map((index) => (
        <li key={index} className="animate-pulse rounded-xl border border-slate-200 bg-white p-4">
          <div className="h-4 w-2/3 rounded bg-slate-200" />
          <div className="mt-2 h-3 w-1/3 rounded bg-slate-100" />
          <div className="mt-4 h-3 w-1/2 rounded bg-slate-100" />
        </li>
      ))}
    </ul>
  )
}
