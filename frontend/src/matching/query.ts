import { ANALYSIS_MODES, MATCH_GRADES, type AnalysisMode, type MatchGrade } from '../types/matching'

export const SELECTED_KEY = 'job'
export const PAGE_SIZES = [20, 50] as const
export const DEFAULT_PAGE_SIZE = 20
/** Minimum-score choices offered in the filter; any 0–100 value in the URL is still honoured. */
export const MIN_SCORE_OPTIONS = [50, 65, 80, 90] as const
const MAX_QUERY = 200

export interface RecommendationQuery {
  q: string
  grade: MatchGrade | null
  minScore: number | null
  mode: AnalysisMode | null
  page: number
  pageSize: number
}

export const DEFAULT_QUERY: RecommendationQuery = { q: '', grade: null, minScore: null, mode: null, page: 1, pageSize: DEFAULT_PAGE_SIZE }

function positiveInt(value: string | null): number | null {
  if (value === null || !/^\d{1,6}$/.test(value)) return null
  const n = Number(value)
  return n >= 1 ? n : null
}

/**
 * Reads the page URL. Each key is read once and unsupported values fall back to
 * the default, so the API never receives empty, duplicate or invalid values.
 */
export function parseRecommendationQuery(params: URLSearchParams): RecommendationQuery {
  const q = (params.get('q') ?? '').trim().slice(0, MAX_QUERY)
  const grade = params.get('grade')
  const mode = params.get('mode')
  const minRaw = params.get('minScore')
  const min = minRaw !== null && /^\d{1,3}(\.\d{1,2})?$/.test(minRaw) ? Number(minRaw) : null
  const pageSize = positiveInt(params.get('pageSize'))
  return {
    q,
    grade: MATCH_GRADES.includes(grade as MatchGrade) ? (grade as MatchGrade) : null,
    minScore: min !== null && min >= 0 && min <= 100 ? min : null,
    mode: ANALYSIS_MODES.includes(mode as AnalysisMode) ? (mode as AnalysisMode) : null,
    page: positiveInt(params.get('page')) ?? 1,
    pageSize: pageSize !== null && pageSize <= 100 ? pageSize : DEFAULT_PAGE_SIZE,
  }
}

/** Query string for both the page URL and GET /recommendations: fixed key order, defaults omitted. */
export function toRecommendationParams(query: RecommendationQuery): URLSearchParams {
  const params = new URLSearchParams()
  if (query.q.trim()) params.set('q', query.q.trim())
  if (query.grade) params.set('grade', query.grade)
  if (query.minScore !== null) params.set('minScore', String(query.minScore))
  if (query.mode) params.set('mode', query.mode)
  if (query.page > 1) params.set('page', String(query.page))
  if (query.pageSize !== DEFAULT_PAGE_SIZE) params.set('pageSize', String(query.pageSize))
  return params
}

/** Any filter change returns to page 1 and keeps the page size. */
export function withFilters(query: RecommendationQuery, change: Partial<Omit<RecommendationQuery, 'page' | 'pageSize'>>): RecommendationQuery {
  return { ...query, ...change, page: 1 }
}

export function clearFilters(query: RecommendationQuery): RecommendationQuery {
  return { ...DEFAULT_QUERY, pageSize: query.pageSize }
}

export function hasFilters(query: RecommendationQuery): boolean {
  return query.q.trim() !== '' || query.grade !== null || query.minScore !== null || query.mode !== null
}
