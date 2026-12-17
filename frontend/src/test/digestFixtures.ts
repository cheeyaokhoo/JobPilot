import type { DigestAssessment, DigestDetail, DigestEntry, DigestPage, DigestSummary, DigestToday } from '../types/digest'
import { commuteDefaults } from './commuteFixtures'
import { json, never, type Handler } from './fetchMock'
import { jobPage, jobSummary } from './personalFixtures'

export const DIGEST = '/api/v1/daily-digest'
export const D_TODAY = `GET ${DIGEST}/today`
export const D_SETTINGS_PUT = `PUT ${DIGEST}/settings`
export const D_HISTORY_1 = `GET ${DIGEST}/history?page=1&pageSize=10`
export const D_HISTORY_2 = `GET ${DIGEST}/history?page=2&pageSize=10`
export const DIGEST_TODAY = 'd1d1d1d1-d1d1-4d1d-8d1d-d1d1d1d1d1d1'
export const DIGEST_OLD = 'd0d0d0d0-d0d0-4d0d-8d0d-d0d0d0d0d0d0'
export const D_GET_OLD = `GET ${DIGEST}/${DIGEST_OLD}`
export const FILTER_OPTIONS = 'GET /api/v1/jobs/filter-options'
export const JOB_C = 'cccccccc-cccc-4ccc-8ccc-cccccccccccc'

/** Requests the Daily Digest page makes on load, left pending: for routing tests. */
export const digestLanding: Record<string, Handler> = {
  [D_TODAY]: never,
  [D_HISTORY_1]: never,
  [FILTER_OPTIONS]: never,
  'GET /api/v1/search-profile': never,
  ...commuteDefaults,
}

export function assessment(overrides: Partial<DigestAssessment> = {}): DigestAssessment {
  return {
    matchScore: 82,
    rankingScore: 78.5,
    evidenceCoverage: 0.85,
    matchGrade: 'Strong',
    analysisMode: 'RuleOnly',
    breakdown: [
      { name: 'Role', weight: 30, rule: 90, ai: null, score: 90, state: 'Known' },
      { name: 'Salary', weight: 10, rule: null, ai: null, score: null, state: 'Unknown' },
    ],
    evidence: {
      roleMatch: 90,
      skillMatch: 70,
      experienceMatch: null,
      matchedSkills: ['C#'],
      relatedSkills: ['Azure'],
      missingSkills: ['Kubernetes'],
      unknownRequirements: ['Travel'],
      strengths: ['Strong role fit'],
      concerns: ['Salary not stated'],
      summary: 'Snapshot summary text',
    },
    ...overrides,
  }
}

export function entry(rank: number, overrides: Partial<DigestEntry> & { jobId?: string; title?: string } = {}): DigestEntry {
  const { jobId, title, ...rest } = overrides
  return {
    rank,
    selectionReason: 'NewlyDiscovered',
    snapshot: assessment(),
    job: jobSummary({ id: jobId ?? `0000000${rank}-0000-4000-8000-000000000000`, title: title ?? `Digest Job ${rank}` }),
    reviewed: false,
    ...rest,
  }
}

export function digestSummary(overrides: Partial<DigestSummary> = {}): DigestSummary {
  return {
    id: DIGEST_TODAY,
    digestDate: '2026-12-17',
    discoveryCutoffAt: '2026-12-17T00:00:00Z',
    generatedAt: '2026-12-16T23:40:00Z',
    publishedAt: '2026-12-17T00:00:00Z',
    jobCount: 3,
    newJobCount: 2,
    additionalCount: 1,
    matchingMode: 'RuleOnly',
    ...overrides,
  }
}

export function digestDetail(items: DigestEntry[], overrides: Partial<DigestDetail> = {}, summary: Partial<DigestSummary> = {}): DigestDetail {
  const reviewed = items.filter((item) => item.reviewed).length
  return {
    digest: digestSummary({ jobCount: items.length, ...summary }),
    items,
    reviewed,
    remaining: items.length - reviewed,
    ...overrides,
  }
}

export function today(status: string, report: DigestDetail | null = null, settings = { enabled: true, schedulerEnabled: true }): DigestToday {
  return { date: '2026-12-17', status, settings, report }
}

export function historyPage(items: DigestSummary[], overrides: Partial<DigestPage['pagination']> = {}): DigestPage {
  return { items, pagination: { ...jobPage([], {}).pagination, pageSize: 10, totalItems: items.length, totalPages: items.length > 0 ? 1 : 0, ...overrides } }
}

export const emptyHistory = () => json(200, historyPage([]))
