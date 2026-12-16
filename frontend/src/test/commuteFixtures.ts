import type {
  CommuteCompletion,
  CommuteEstimate,
  CommuteOutcome,
  CommuteProgress,
  CommuteSettings,
} from '../types/commute'
import { json, problem, type Handler } from './fetchMock'
import { JOB_A, JOB_B } from './personalFixtures'

export const COMMUTE = '/api/v1/commute'
export const C_SETTINGS = `GET ${COMMUTE}/settings`
export const C_PUT = `PUT ${COMMUTE}/settings`
export const C_DELETE = `DELETE ${COMMUTE}/settings`
export const C_VALIDATE = `POST ${COMMUTE}/settings/validate`
export const C_START = `POST ${COMMUTE}/runs`
export const C_LATEST = `GET ${COMMUTE}/runs/latest`
export const C_RUN_A = 'c1c1c1c1-c1c1-4c1c-8c1c-c1c1c1c1c1c1'
export const C_RUN_OLD = 'c0c0c0c0-c0c0-4c0c-8c0c-c0c0c0c0c0c0'
export const C_RUN_GET = `GET ${COMMUTE}/runs/${C_RUN_A}`
export const C_CANCEL = `POST ${COMMUTE}/runs/${C_RUN_A}/cancel`
export const VERSION_1 = '11111111-1111-4111-8111-111111111111'
export const VERSION_2 = '22222222-2222-4222-8222-222222222222'
/** Synthetic origin: a fixture string, not a real person's address. */
export const ORIGIN = 'KL Sentral, Kuala Lumpur'

const notFound = () => problem(404, { title: 'Not Found' })

/** Routes every page with commute features reads on load: no settings and no runs yet. */
export const commuteDefaults: Record<string, Handler> = {
  [C_SETTINGS]: notFound,
  [C_LATEST]: notFound,
  [`GET ${COMMUTE}/jobs/${JOB_A}`]: () => json(200, { jobId: JOB_A, state: 'NotCalculated' }),
  [`GET ${COMMUTE}/jobs/${JOB_B}`]: () => json(200, { jobId: JOB_B, state: 'NotCalculated' }),
}

export function commuteSettings(overrides: Partial<CommuteSettings> = {}): CommuteSettings {
  return { address: ORIGIN, kind: 'Landmark', departureTime: '08:00', transportMode: 'Driving', isEnabled: true, version: VERSION_1, ...overrides }
}

export function progress(overrides: Partial<CommuteProgress> = {}): CommuteProgress {
  return { id: C_RUN_A, status: 'Running', total: 2, processed: 1, requestedAt: '2026-12-16T01:00:00Z', completedAt: null, ...overrides }
}

export function estimate(overrides: Partial<CommuteEstimate> = {}): CommuteEstimate {
  return {
    seconds: 1680,
    meters: 14200,
    departureUtc: '2026-12-17T00:00:00Z',
    calculatedUtc: '2026-12-16T01:00:05Z',
    traffic: 'TrafficAware',
    attribution: 'Google Maps',
    freshness: 'ResponseOnly',
    ...overrides,
  }
}

export function available(jobId: string, overrides: Partial<CommuteOutcome> = {}): CommuteOutcome {
  return { jobId, state: 'Available', precision: 'Exact', estimate: estimate(), reasons: null, ...overrides }
}

export function completion(items: CommuteOutcome[], run: Partial<CommuteProgress> = {}): CommuteCompletion {
  return {
    run: progress({ status: 'Succeeded', processed: items.length, total: items.length, completedAt: '2026-12-16T01:00:05Z', ...run }),
    items,
    validation: null,
    reasons: null,
  }
}
