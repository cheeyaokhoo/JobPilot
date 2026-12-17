// Shapes mirror docs/api/phase-5-personal-matching-contract.md and the backend
// records RunInfo (MatchingBudget.cs), Recommendation / RecommendationPage
// (MatchingStore.cs) and Dimension (MatchingPolicy.cs). Enums are PascalCase
// strings. Do not add fields that the backend does not define.
import type { CommuteJobState } from './commute'
import type { JobPagination, JobSummary } from './jobs'

export type RunStatus = 'Queued' | 'Running' | 'Succeeded' | 'PartialFailure' | 'Failed' | 'Interrupted' | 'Cancelled'

export const ACTIVE_RUN_STATUSES: readonly RunStatus[] = ['Queued', 'Running']

// GET /matching/runs/latest, GET /matching/runs/{id}, 202 from POST /matching/runs and /cancel
export interface MatchingRun {
  id: string
  status: RunStatus
  requestedAt: string
  startedAt: string | null
  completedAt: string | null
  candidateCount: number
  analysedCount: number
  recommendedCount: number
  cacheHitCount: number
  aiAnalysisAttemptCount: number
  aiRequestCount: number
  retries: number
  failedRequests: number
  inputTokens: number | null
  outputTokens: number | null
  /** Coarse code only, e.g. BudgetExhausted, Unavailable, InvalidItems, Restart. */
  errorSummary: string | null
}

export type MatchGrade = 'Excellent' | 'Strong' | 'Good' | 'Partial' | 'Low'
export const MATCH_GRADES: readonly MatchGrade[] = ['Excellent', 'Strong', 'Good', 'Partial', 'Low']

export type AnalysisMode = 'RuleOnly' | 'Hybrid'
export const ANALYSIS_MODES: readonly AnalysisMode[] = ['Hybrid', 'RuleOnly']

export type DimensionName = 'Role' | 'Skill' | 'Salary' | 'Location' | 'Work' | 'Employment' | 'Experience'
export type DimensionState = 'Known' | 'Unknown' | 'NotApplicable'

export interface ScoreDimension {
  name: DimensionName
  /** Configured weight out of 100. */
  weight: number
  rule: number | null
  ai: number | null
  /** Combined dimension score (0–100); null when unknown or not applicable. */
  score: number | null
  state: DimensionState
}

// One item of GET /recommendations, and GET /recommendations/{jobId}
export interface Recommendation {
  job: JobSummary
  matchScore: number
  rankingScore: number
  /** Share of the scoring weight with evidence, 0–1. */
  evidenceCoverage: number
  matchGrade: MatchGrade
  analysisMode: AnalysisMode
  breakdown: ScoreDimension[]
  matchedSkills: string[]
  relatedSkills: string[]
  missingSkills: string[]
  unknownRequirements: string[]
  strengths: string[]
  concerns: string[]
  summary: string
  evaluatedAt: string
  expiresAt: string
  /** Only "Current" is returned; out-of-date results are withheld by the server. */
  freshness: string
  /** Owner-specific commute state (Phase 6B). Never an estimate. */
  commute?: CommuteJobState
}

/**
 * What the match sections display: a current Recommendation, or a Daily Digest
 * snapshot flattened (its score and grade may be null). Never computed in the browser.
 */
export interface MatchView {
  matchScore: number | null
  rankingScore: number | null
  evidenceCoverage: number
  matchGrade: MatchGrade | null
  analysisMode: AnalysisMode
  breakdown: ScoreDimension[]
  matchedSkills: string[]
  relatedSkills: string[]
  missingSkills: string[]
  unknownRequirements: string[]
  strengths: string[]
  concerns: string[]
  summary: string
}

export interface RecommendationPage {
  items: Recommendation[]
  pagination: JobPagination
}
