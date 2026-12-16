import {
  APPLICATION_STATUSES,
  INTERVIEW_STATUSES,
  type ApplicationStatus,
  type InterviewStatus,
  type MyJobsSort,
  type MyJobsView,
} from '../types/myJobs'

/**
 * My Jobs list state. It lives in the page URL using the API's own keys and is
 * forwarded to GET /api/v1/my-jobs, so filters, sorting and paging survive
 * reloads and Back. The selected job uses the separate `job` key.
 */
export interface MyJobsQuery {
  view: MyJobsView
  q: string
  applicationStatus: ApplicationStatus | ''
  interviewStatus: InterviewStatus | ''
  sort: MyJobsSort
  page: number
  pageSize: number
}

export const MY_JOBS_VIEWS: readonly MyJobsView[] = ['all', 'saved', 'applications', 'interviews', 'ignored']
export const MY_JOBS_SORTS: readonly MyJobsSort[] = ['updated', 'saved', 'ignored', 'applied', 'statusChanged', 'interview']
export const MY_JOBS_PAGE_SIZE = 20
export const MY_JOBS_PAGE_SIZES = [20, 50] as const
export const KEYWORD_MAX_LENGTH = 200
export const SELECTED_KEY = 'job'

/** The sort that suits each view best; used when the URL does not name one. */
export const VIEW_DEFAULT_SORT: Record<MyJobsView, MyJobsSort> = {
  all: 'updated',
  saved: 'saved',
  ignored: 'ignored',
  applications: 'statusChanged',
  interviews: 'interview',
}

/** Sorts offered in each view (only those that order the rows shown). */
export const VIEW_SORTS: Record<MyJobsView, MyJobsSort[]> = {
  all: ['updated', 'saved', 'applied', 'statusChanged', 'interview'],
  saved: ['saved', 'updated', 'applied'],
  ignored: ['ignored', 'updated'],
  applications: ['statusChanged', 'applied', 'updated', 'interview'],
  interviews: ['interview', 'statusChanged', 'updated'],
}

const oneOf = <T extends string>(values: readonly T[], raw: string | null): T | null =>
  raw !== null && (values as readonly string[]).includes(raw) ? (raw as T) : null

function positive(raw: string | null, fallback: number, max = 2147483647): number {
  if (!raw || !/^\d{1,10}$/.test(raw)) return fallback
  const value = Number(raw)
  return value >= 1 && value <= max ? value : fallback
}

/** Unknown or invalid values fall back to defaults, so a hand-edited URL never sends a bad request. */
export function parseMyJobsQuery(params: URLSearchParams): MyJobsQuery {
  const view = oneOf(MY_JOBS_VIEWS, params.get('view')) ?? 'all'
  return {
    view,
    q: (params.get('q') ?? '').slice(0, KEYWORD_MAX_LENGTH),
    applicationStatus: oneOf(APPLICATION_STATUSES, params.get('applicationStatus')) ?? '',
    interviewStatus: oneOf(INTERVIEW_STATUSES, params.get('interviewStatus')) ?? '',
    sort: oneOf(MY_JOBS_SORTS, params.get('sort')) ?? VIEW_DEFAULT_SORT[view],
    page: positive(params.get('page'), 1),
    pageSize: positive(params.get('pageSize'), MY_JOBS_PAGE_SIZE, 100),
  }
}

/** Page URL parameters: defaults omitted, fixed order. */
export function toMyJobsParams(query: MyJobsQuery): URLSearchParams {
  const params = new URLSearchParams()
  if (query.view !== 'all') params.set('view', query.view)
  const q = query.q.trim()
  if (q) params.set('q', q)
  if (query.applicationStatus) params.set('applicationStatus', query.applicationStatus)
  if (query.interviewStatus) params.set('interviewStatus', query.interviewStatus)
  if (query.sort !== VIEW_DEFAULT_SORT[query.view]) params.set('sort', query.sort)
  if (query.page !== 1) params.set('page', String(query.page))
  if (query.pageSize !== MY_JOBS_PAGE_SIZE) params.set('pageSize', String(query.pageSize))
  return params
}

/** API query string. Same keys; the sort is always explicit unless it is the API default. */
export function toMyJobsApiSearch(query: MyJobsQuery): string {
  const params = toMyJobsParams(query)
  params.delete('sort')
  if (query.sort !== 'updated') params.set('sort', query.sort)
  return params.toString()
}

/** Switching view keeps the keyword, clears view-specific filters and returns to page 1. */
export function withView(query: MyJobsQuery, view: MyJobsView, patch: Partial<MyJobsQuery> = {}): MyJobsQuery {
  return {
    ...query,
    view,
    applicationStatus: '',
    interviewStatus: '',
    sort: VIEW_DEFAULT_SORT[view],
    page: 1,
    ...patch,
  }
}

/** Any filter or sort change returns to page 1. */
export function withFilters(query: MyJobsQuery, patch: Partial<MyJobsQuery>): MyJobsQuery {
  return { ...query, ...patch, page: 1 }
}

export function hasFilters(query: MyJobsQuery): boolean {
  return Boolean(query.q.trim() || query.applicationStatus || query.interviewStatus)
}
