import type { Availability, EmploymentTypeFilter, JobSort, SalaryPeriod, SalaryQuality, WorkArrangement } from '../types/jobs'

/**
 * Job Explorer search state. It lives in the page URL using the backend's own
 * query keys, so the URL is shareable, the browser Back button works, and the
 * same values are forwarded to GET /api/v1/jobs. Values equal to a backend
 * default are left out of both.
 */
export interface JobQuery {
  q: string
  location: string
  company: string
  employmentType: EmploymentTypeFilter[]
  workArrangement: WorkArrangement[]
  source: string[]
  availability: Availability[]
  publishedFrom: string
  publishedTo: string
  /** '' = any, otherwise the boolean sent to the API. */
  hasApplicationUrl: '' | 'true' | 'false'
  salaryQuality: SalaryQuality[]
  minSalary: string
  maxSalary: string
  salaryCurrency: string
  salaryPeriod: SalaryPeriod
  includeUndisclosedSalary: boolean
  /** Phase 4: include the signed-in user's ignored jobs (hidden by default by the backend). */
  includeIgnored: boolean
  sort: JobSort
  page: number
  pageSize: number
}

export const DEFAULT_AVAILABILITY: Availability[] = ['Active', 'Candidate']
export const DEFAULT_CURRENCY = 'MYR'
export const DEFAULT_PERIOD: SalaryPeriod = 'Monthly'
export const DEFAULT_SORT: JobSort = 'latest'
export const DEFAULT_PAGE_SIZE = 20
export const PAGE_SIZE_OPTIONS = [20, 50] as const

/** URL key for the selected job. Not part of the API query. */
export const SELECTED_JOB_KEY = 'job'

export const TEXT_MAX_LENGTH = 200
const AMOUNT_PATTERN = /^[0-9]{1,10}(\.[0-9]{1,2})?$/
const DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/

export function defaultQuery(): JobQuery {
  return {
    q: '',
    location: '',
    company: '',
    employmentType: [],
    workArrangement: [],
    source: [],
    availability: [...DEFAULT_AVAILABILITY],
    publishedFrom: '',
    publishedTo: '',
    hasApplicationUrl: '',
    salaryQuality: [],
    minSalary: '',
    maxSalary: '',
    salaryCurrency: DEFAULT_CURRENCY,
    salaryPeriod: DEFAULT_PERIOD,
    includeUndisclosedSalary: false,
    includeIgnored: false,
    sort: DEFAULT_SORT,
    page: 1,
    pageSize: DEFAULT_PAGE_SIZE,
  }
}

function list<T extends string>(raw: string | null): T[] {
  if (!raw) return []
  const values: T[] = []
  for (const part of raw.split(',')) {
    const value = part.trim() as T
    if (value && !values.includes(value)) values.push(value)
  }
  return values
}

function positive(raw: string | null, fallback: number): number {
  if (!raw || !/^\d{1,10}$/.test(raw)) return fallback
  const value = Number(raw)
  return value >= 1 && value <= 2147483647 ? value : fallback
}

/**
 * Reads the query from page URL parameters. Only the first value of each key is
 * used and unknown keys are ignored, so a hand-edited URL never produces a
 * duplicate or unsupported key. Enum values are passed through as written; the
 * backend validates them and the page reports a 400 if one is unsupported.
 */
export function parseQuery(params: URLSearchParams): JobQuery {
  const base = defaultQuery()
  const availability = list<Availability>(params.get('availability'))
  const hasApplicationUrl = params.get('hasApplicationUrl')
  const pageSize = positive(params.get('pageSize'), DEFAULT_PAGE_SIZE)
  return {
    q: params.get('q') ?? '',
    location: params.get('location') ?? '',
    company: params.get('company') ?? '',
    employmentType: list(params.get('employmentType')),
    workArrangement: list(params.get('workArrangement')),
    source: list(params.get('source')),
    availability: availability.length > 0 ? availability : base.availability,
    publishedFrom: params.get('publishedFrom') ?? '',
    publishedTo: params.get('publishedTo') ?? '',
    hasApplicationUrl: hasApplicationUrl === 'true' || hasApplicationUrl === 'false' ? hasApplicationUrl : '',
    salaryQuality: list(params.get('salaryQuality')),
    minSalary: params.get('minSalary') ?? '',
    maxSalary: params.get('maxSalary') ?? '',
    salaryCurrency: params.get('salaryCurrency') || DEFAULT_CURRENCY,
    salaryPeriod: (params.get('salaryPeriod') as SalaryPeriod | null) || DEFAULT_PERIOD,
    includeUndisclosedSalary: params.get('includeUndisclosedSalary') === 'true',
    includeIgnored: params.get('includeIgnored') === 'true',
    sort: (params.get('sort') as JobSort | null) || DEFAULT_SORT,
    page: positive(params.get('page'), 1),
    pageSize,
  }
}

function sameSet(a: readonly string[], b: readonly string[]): boolean {
  return a.length === b.length && a.every((value) => b.includes(value))
}

export function isDefaultAvailability(values: readonly string[]): boolean {
  return sameSet(values, DEFAULT_AVAILABILITY)
}

/**
 * Serializes the query with URLSearchParams in a fixed key order. Blank text,
 * empty lists and backend defaults are omitted (the API rejects empty values).
 * URLSearchParams percent-encodes reserved characters, so "C#" becomes "C%23"
 * and "C++" becomes "C%2B%2B".
 */
export function toSearchParams(query: JobQuery): URLSearchParams {
  const params = new URLSearchParams()
  const text = (key: string, value: string) => {
    const trimmed = value.trim()
    if (trimmed) params.set(key, trimmed)
  }
  const csv = (key: string, values: readonly string[]) => {
    if (values.length > 0) params.set(key, values.join(','))
  }

  text('q', query.q)
  text('company', query.company)
  text('location', query.location)
  csv('employmentType', query.employmentType)
  csv('workArrangement', query.workArrangement)
  csv('source', query.source)
  if (!isDefaultAvailability(query.availability)) csv('availability', query.availability)
  text('publishedFrom', query.publishedFrom)
  text('publishedTo', query.publishedTo)
  if (query.hasApplicationUrl) params.set('hasApplicationUrl', query.hasApplicationUrl)
  csv('salaryQuality', query.salaryQuality)
  text('minSalary', query.minSalary)
  text('maxSalary', query.maxSalary)
  if (query.salaryCurrency !== DEFAULT_CURRENCY) params.set('salaryCurrency', query.salaryCurrency)
  if (query.salaryPeriod !== DEFAULT_PERIOD) params.set('salaryPeriod', query.salaryPeriod)
  if (query.includeUndisclosedSalary) params.set('includeUndisclosedSalary', 'true')
  if (query.includeIgnored) params.set('includeIgnored', 'true')
  if (query.sort !== DEFAULT_SORT) params.set('sort', query.sort)
  if (query.page !== 1) params.set('page', String(query.page))
  if (query.pageSize !== DEFAULT_PAGE_SIZE) params.set('pageSize', String(query.pageSize))
  return params
}

/** Any change to search or filter criteria returns to page 1. */
export function withCriteria(query: JobQuery, patch: Partial<JobQuery>): JobQuery {
  return { ...query, ...patch, page: 1 }
}

/** Clears every search term and filter but keeps sort order and page size. */
export function resetCriteria(query: JobQuery): JobQuery {
  return { ...defaultQuery(), sort: query.sort, pageSize: query.pageSize }
}

// ---- Client-side validation ------------------------------------------------

export type QueryErrors = Partial<Record<'minSalary' | 'maxSalary' | 'publishedFrom' | 'publishedTo' | 'q' | 'location' | 'company', string>>

/** Mirrors the documented backend rules so obviously invalid input is never sent. */
export function validateCriteria(query: Pick<JobQuery, 'minSalary' | 'maxSalary' | 'publishedFrom' | 'publishedTo' | 'q' | 'location' | 'company'>): QueryErrors {
  const errors: QueryErrors = {}
  for (const key of ['q', 'location', 'company'] as const) {
    if (query[key].trim().length > TEXT_MAX_LENGTH) errors[key] = `Use at most ${TEXT_MAX_LENGTH} characters.`
    // The API rejects control characters anywhere in the query string.
    else if (/\p{Cc}/u.test(query[key])) errors[key] = 'Remove unsupported characters.'
  }
  const min = query.minSalary.trim()
  const max = query.maxSalary.trim()
  if (min && !AMOUNT_PATTERN.test(min)) errors.minSalary = 'Enter an amount up to 9,999,999,999.99 with at most two decimals.'
  if (max && !AMOUNT_PATTERN.test(max)) errors.maxSalary = 'Enter an amount up to 9,999,999,999.99 with at most two decimals.'
  if (min && max && !errors.minSalary && !errors.maxSalary && Number(min) > Number(max))
    errors.maxSalary = 'Maximum must be at least the minimum.'
  if (query.publishedFrom && !DATE_PATTERN.test(query.publishedFrom)) errors.publishedFrom = 'Enter a valid date.'
  if (query.publishedTo && !DATE_PATTERN.test(query.publishedTo)) errors.publishedTo = 'Enter a valid date.'
  if (
    query.publishedFrom &&
    query.publishedTo &&
    !errors.publishedFrom &&
    !errors.publishedTo &&
    query.publishedFrom > query.publishedTo
  )
    errors.publishedTo = 'End date must be on or after the start date.'
  return errors
}

// ---- Active filter chips -----------------------------------------------------

export interface ActiveFilter {
  key: string
  label: string
  /** Query with only this filter (or value) removed, page reset to 1. */
  remove: (query: JobQuery) => JobQuery
}

export interface FilterLabels {
  employmentType: (value: string) => string
  workArrangement: (value: string) => string
  source: (code: string) => string
  availability: (value: string) => string
  salaryQuality: (value: string) => string
  salaryRange: (query: JobQuery) => string
  date: (value: string) => string
}

export function activeFilters(query: JobQuery, labels: FilterLabels): ActiveFilter[] {
  const filters: ActiveFilter[] = []
  const without = <K extends keyof JobQuery>(key: K, value: JobQuery[K]) => (current: JobQuery) =>
    withCriteria(current, { [key]: value } as Partial<JobQuery>)
  const values = <K extends 'employmentType' | 'workArrangement' | 'source' | 'salaryQuality'>(
    key: K,
    describe: (value: string) => string,
    prefix = '',
  ) => {
    for (const value of query[key] as string[]) {
      filters.push({
        key: `${key}:${value}`,
        label: `${prefix}${describe(value)}`,
        remove: (current) =>
          withCriteria(current, { [key]: (current[key] as string[]).filter((item) => item !== value) } as Partial<JobQuery>),
      })
    }
  }

  if (query.q.trim()) filters.push({ key: 'q', label: `“${query.q.trim()}”`, remove: without('q', '') })
  if (query.location.trim())
    filters.push({ key: 'location', label: `Location: ${query.location.trim()}`, remove: without('location', '') })
  if (query.company.trim())
    filters.push({ key: 'company', label: `Company: ${query.company.trim()}`, remove: without('company', '') })
  const hasAmounts = Boolean(query.minSalary.trim() || query.maxSalary.trim())
  const customScope = query.salaryCurrency !== DEFAULT_CURRENCY || query.salaryPeriod !== DEFAULT_PERIOD
  if (hasAmounts || customScope)
    filters.push({
      key: 'salary',
      label: labels.salaryRange(query),
      remove: (current) =>
        withCriteria(current, {
          minSalary: '',
          maxSalary: '',
          salaryCurrency: DEFAULT_CURRENCY,
          salaryPeriod: DEFAULT_PERIOD,
          includeUndisclosedSalary: false,
        }),
    })
  values('employmentType', labels.employmentType)
  values('workArrangement', labels.workArrangement)
  values('source', labels.source)
  if (!isDefaultAvailability(query.availability)) {
    for (const value of query.availability) {
      filters.push({
        key: `availability:${value}`,
        label: `Status: ${labels.availability(value)}`,
        remove: (current) => {
          const next = current.availability.filter((item) => item !== value)
          return withCriteria(current, { availability: next.length > 0 ? next : [...DEFAULT_AVAILABILITY] })
        },
      })
    }
  }
  if (query.publishedFrom)
    filters.push({ key: 'publishedFrom', label: `Published from ${labels.date(query.publishedFrom)}`, remove: without('publishedFrom', '') })
  if (query.publishedTo)
    filters.push({ key: 'publishedTo', label: `Published until ${labels.date(query.publishedTo)}`, remove: without('publishedTo', '') })
  if (query.hasApplicationUrl)
    filters.push({
      key: 'hasApplicationUrl',
      label: query.hasApplicationUrl === 'true' ? 'Has apply link' : 'No apply link',
      remove: without('hasApplicationUrl', ''),
    })
  values('salaryQuality', labels.salaryQuality, 'Salary: ')
  if (query.includeIgnored)
    filters.push({ key: 'includeIgnored', label: 'Including ignored jobs', remove: without('includeIgnored', false) })
  if (query.includeUndisclosedSalary && !(query.minSalary.trim() || query.maxSalary.trim()))
    filters.push({
      key: 'includeUndisclosedSalary',
      label: 'Include undisclosed salary',
      remove: without('includeUndisclosedSalary', false),
    })
  return filters
}

/** Toggles one value in a list, keeping the order given by `order` when supplied. */
export function toggleValue<T extends string>(values: readonly T[], value: T, checked: boolean, order?: readonly T[]): T[] {
  const next = new Set(values)
  if (checked) next.add(value)
  else next.delete(value)
  return order ? order.filter((item) => next.has(item)).concat([...next].filter((item) => !order.includes(item))) : [...next]
}
