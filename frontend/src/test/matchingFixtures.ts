import type { JobSummary } from '../types/jobs'
import type { MatchingRun, Recommendation, RecommendationPage, ScoreDimension } from '../types/matching'
import { jobSummary } from './personalFixtures'

export const RUN_1 = 'd1d1d1d1-d1d1-4d1d-8d1d-d1d1d1d1d1d1'
export const RUN_2 = 'd2d2d2d2-d2d2-4d2d-8d2d-d2d2d2d2d2d2'

export function run(overrides: Partial<MatchingRun> = {}): MatchingRun {
  return {
    id: RUN_1,
    status: 'Succeeded',
    requestedAt: '2026-12-15T02:00:00Z',
    startedAt: '2026-12-15T02:00:01Z',
    completedAt: '2026-12-15T02:00:09Z',
    candidateCount: 30,
    analysedCount: 30,
    recommendedCount: 2,
    cacheHitCount: 0,
    aiAnalysisAttemptCount: 0,
    aiRequestCount: 0,
    retries: 0,
    failedRequests: 0,
    inputTokens: null,
    outputTokens: null,
    errorSummary: null,
    ...overrides,
  }
}

export const queued = (overrides: Partial<MatchingRun> = {}) =>
  run({ status: 'Queued', startedAt: null, completedAt: null, candidateCount: 0, analysedCount: 0, recommendedCount: 0, ...overrides })
export const running = (overrides: Partial<MatchingRun> = {}) =>
  run({ status: 'Running', completedAt: null, candidateCount: 30, analysedCount: 12, recommendedCount: 0, ...overrides })

const dim = (name: ScoreDimension['name'], weight: number, rule: number | null, ai: number | null, state: ScoreDimension['state']): ScoreDimension => ({
  name,
  weight,
  rule,
  ai,
  score: state === 'Known' ? (rule !== null && ai !== null ? 0.4 * rule + 0.6 * ai : (rule ?? ai)) : null,
  state,
})

/** Mirrors the verified synthetic Hybrid example (role 82 / skill 88 from AI, experience unknown). */
export function hybrid(job: Partial<JobSummary> = {}, overrides: Partial<Recommendation> = {}): Recommendation {
  return {
    job: jobSummary({ title: 'Junior .NET Backend Developer', ...job }),
    matchScore: 84.93,
    rankingScore: 65.82,
    evidenceCoverage: 0.55,
    matchGrade: 'Strong',
    analysisMode: 'Hybrid',
    breakdown: [
      dim('Role', 25, 100, 82, 'Known'),
      dim('Skill', 30, 71.43, 88, 'Known'),
      dim('Salary', 15, null, null, 'NotApplicable'),
      dim('Location', 10, null, null, 'NotApplicable'),
      dim('Work', 10, null, null, 'NotApplicable'),
      dim('Employment', 5, null, null, 'NotApplicable'),
      dim('Experience', 5, null, null, 'Unknown'),
    ],
    matchedSkills: ['ASP.NET Core', 'C#', 'REST API development', 'SQL Server'],
    relatedSkills: [],
    missingSkills: ['Docker', 'Azure DevOps'],
    unknownRequirements: [],
    strengths: ['C# and ASP.NET Core API development'],
    concerns: ['No profile evidence for Docker and Azure DevOps, both preferred'],
    summary: 'The role aligns with both target roles. Two preferred tools are not evidenced.',
    evaluatedAt: '2026-12-15T02:00:09Z',
    expiresAt: '2026-12-22T02:00:09Z',
    freshness: 'Current',
    ...overrides,
  }
}

export function ruleOnly(job: Partial<JobSummary> = {}, overrides: Partial<Recommendation> = {}): Recommendation {
  return {
    ...hybrid(job),
    matchScore: 72.73,
    rankingScore: 56.36,
    matchGrade: 'Good',
    analysisMode: 'RuleOnly',
    breakdown: [
      dim('Role', 25, 100, null, 'Known'),
      dim('Skill', 30, 50, null, 'Known'),
      dim('Salary', 15, null, null, 'Unknown'),
      dim('Location', 10, null, null, 'NotApplicable'),
      dim('Work', 10, null, null, 'NotApplicable'),
      dim('Employment', 5, null, null, 'NotApplicable'),
      dim('Experience', 5, null, null, 'Unknown'),
    ],
    matchedSkills: ['C#'],
    relatedSkills: ['.NET'],
    missingSkills: ['Docker'],
    unknownRequirements: [],
    strengths: ['Explicit skill overlap'],
    concerns: ['Some requirements are not evidenced by this profile'],
    summary: 'Rule-based comparison',
    ...overrides,
  }
}

export function recPage(items: Recommendation[], overrides: Partial<RecommendationPage['pagination']> = {}): RecommendationPage {
  return {
    items,
    pagination: {
      page: 1,
      pageSize: 20,
      totalItems: items.length,
      totalPages: items.length > 0 ? 1 : 0,
      hasNextPage: false,
      hasPreviousPage: false,
      ...overrides,
    },
  }
}
