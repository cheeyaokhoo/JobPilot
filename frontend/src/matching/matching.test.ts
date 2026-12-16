import { describe, expect, it } from 'vitest'
import { ApiError } from '../services/api'
import { cancelMatchingRun, getRecommendation, getRun, listRecommendations, startMatchingRun } from '../services/matching'
import { csrf, json, mockFetch } from '../test/fetchMock'
import { RUN_1, run } from '../test/matchingFixtures'
import { classifyRunError } from './errors'
import { formatCoverage, formatScore, runOutcomeNote } from './format'
import { clearFilters, hasFilters, parseRecommendationQuery, toRecommendationParams, withFilters } from './query'

const parse = (search: string) => parseRecommendationQuery(new URLSearchParams(search))

describe('recommendation URL state', () => {
  it('reads supported values once and drops everything else', () => {
    expect(parse('q=%20C%23%20&grade=Strong&minScore=72.5&mode=RuleOnly&page=3&pageSize=50')).toEqual({
      q: 'C#',
      grade: 'Strong',
      minScore: 72.5,
      mode: 'RuleOnly',
      page: 3,
      pageSize: 50,
    })
    expect(parse('grade=strong&minScore=-1&mode=AI&page=0&pageSize=101')).toEqual({
      q: '',
      grade: null,
      minScore: null,
      mode: null,
      page: 1,
      pageSize: 20,
    })
    expect(parse('minScore=1e2').minScore).toBeNull()
    expect(parse(`q=${'x'.repeat(250)}`).q).toHaveLength(200)
  })

  it('serializes in a fixed order, encodes the keyword and omits defaults', () => {
    const query = { ...parse(''), q: 'C++ & .NET', mode: 'Hybrid' as const, minScore: 0, grade: 'Good' as const }
    expect(toRecommendationParams(query).toString()).toBe('q=C%2B%2B+%26+.NET&grade=Good&minScore=0&mode=Hybrid')
    expect(toRecommendationParams(parse('page=1&pageSize=20')).toString()).toBe('')
  })

  it('returns to page 1 when filters change and keeps the page size when clearing', () => {
    const query = parse('grade=Low&page=4&pageSize=50')
    expect(withFilters(query, { mode: 'Hybrid' })).toMatchObject({ page: 1, pageSize: 50, grade: 'Low', mode: 'Hybrid' })
    expect(clearFilters(query)).toEqual({ ...parse(''), pageSize: 50 })
    expect(hasFilters(clearFilters(query))).toBe(false)
  })
})

describe('matching API client', () => {
  it('builds the documented requests with credentials and CSRF on POST only', async () => {
    const api = mockFetch({
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/matching/runs': () => json(202, run()),
      [`POST /api/v1/matching/runs/${RUN_1}/cancel`]: () => json(202, run()),
      [`GET /api/v1/matching/runs/${RUN_1}`]: () => json(200, run()),
      'GET /api/v1/recommendations?grade=Good': () => json(200, { items: [], pagination: {} }),
      [`GET /api/v1/recommendations/${RUN_1}`]: () => json(200, {}),
    })
    await startMatchingRun()
    await cancelMatchingRun(RUN_1)
    await getRun(RUN_1)
    await listRecommendations('grade=Good')
    await getRecommendation(RUN_1)
    for (const call of api.calls) expect(call.credentials).toBe('include')
    const posts = api.calls.filter((call) => call.method === 'POST')
    expect(posts.map((call) => [call.headers['X-XSRF-TOKEN'], call.body])).toEqual([
      ['t', undefined],
      ['t', undefined],
    ])
    expect(api.calls.filter((call) => call.method === 'GET' && call.path !== '/api/v1/security/csrf-token').every((call) => !call.headers['X-XSRF-TOKEN'])).toBe(true)
  })

  it('rejects identifiers that are not GUIDs before sending anything', async () => {
    const api = mockFetch({})
    for (const id of ['latest', '../jobs', '', 'x'.repeat(36)]) {
      await expect(getRecommendation(id)).rejects.toBeInstanceOf(ApiError)
      await expect(getRun(id)).rejects.toMatchObject({ status: 400 })
    }
    expect(api.calls).toHaveLength(0)
  })
})

describe('matching outcomes and formatting', () => {
  const err = (status: number, title: string) => new ApiError(status, { title })

  it('classifies run admission problems by status and title', () => {
    expect(classifyRunError(err(409, 'ProfileRequired'))).toBe('profile-required')
    expect(classifyRunError(err(409, 'AlreadyActive'))).toBe('already-active')
    expect(classifyRunError(err(409, 'Finished'))).toBe('finished')
    expect(classifyRunError(err(429, 'Cooldown'))).toBe('cooldown')
    expect(classifyRunError(err(429, 'QueueFull'))).toBe('queue-full')
    expect(classifyRunError(err(401, 'x'))).toBe('session')
    expect(classifyRunError(err(503, 'x'))).toBe('server')
    expect(classifyRunError(new ApiError(0, null))).toBe('unknown-outcome')
    expect(classifyRunError(err(400, 'Invalid anti-forgery token'))).toBe('security')
  })

  it('rounds scores to whole numbers and shows unknown as a dash, never zero', () => {
    expect(formatScore(84.93)).toBe('85')
    expect(formatScore(0)).toBe('0')
    expect(formatScore(null)).toBe('—')
    expect(formatCoverage(0.55)).toBe('55%')
  })

  it('has no outcome note for a clean or active run', () => {
    expect(runOutcomeNote(run())).toBeNull()
    expect(runOutcomeNote(run({ status: 'Running' }))).toBeNull()
    expect(runOutcomeNote(run({ status: 'PartialFailure', errorSummary: 'HTTP 503' }))).toMatch(/could not be reached/)
  })
})
