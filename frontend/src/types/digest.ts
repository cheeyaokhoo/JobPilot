// Shapes mirror docs/api/phase-8-daily-digest-contract.md and the backend records in
// backend/JobPilot.Application/Digests/Digest.cs (DigestSettings, DigestSummary,
// DigestEntry, DigestDetail, DigestPage, DigestToday) and Assessment / Dimension /
// Analysis in Matching/MatchingPolicy.cs. Enums are PascalCase strings. Do not add
// fields the backend does not define. All text is untrusted: render as text only.
import type { JobPagination, JobSummary } from './jobs'
import type { AnalysisMode, MatchGrade, ScoreDimension } from './matching'

export type DigestStatus =
  | 'Ready'
  | 'Empty'
  | 'Disabled'
  | 'Weekend'
  | 'ProfileRequired'
  | 'SchedulerDisabled'
  | 'WaitingForSchedule'
  | 'Preparing'
  | 'Failed'
  | 'MissedWindow'

export type SelectionReason = 'NewlyDiscovered' | 'AdditionalPick'
export type DigestMatchingMode = 'None' | 'RuleOnly' | 'Hybrid' | 'Mixed'

/** GET and PUT /settings. `schedulerEnabled` is the operator switch, not the user's. */
export interface DigestSettings {
  enabled: boolean
  schedulerEnabled: boolean
}

/** Immutable matching snapshot taken when the edition was published. */
export interface DigestAnalysis {
  roleMatch: number | null
  skillMatch: number | null
  experienceMatch: number | null
  matchedSkills: string[]
  relatedSkills: string[]
  missingSkills: string[]
  unknownRequirements: string[]
  strengths: string[]
  concerns: string[]
  summary: string
}

export interface DigestAssessment {
  matchScore: number | null
  rankingScore: number | null
  /** 0–1 share of the scoring weight with evidence. */
  evidenceCoverage: number
  matchGrade: MatchGrade | null
  analysisMode: AnalysisMode
  breakdown: ScoreDimension[]
  evidence: DigestAnalysis
}

export interface DigestSummary {
  id: string
  /** Malaysia-local date, yyyy-mm-dd. */
  digestDate: string
  discoveryCutoffAt: string
  generatedAt: string
  publishedAt: string
  jobCount: number
  newJobCount: number
  additionalCount: number
  matchingMode: DigestMatchingMode | (string & {})
}

export interface DigestEntry {
  /** One-based, original publication rank. */
  rank: number
  selectionReason: SelectionReason | (string & {})
  snapshot: DigestAssessment
  /** Live Explorer job item: current availability and personal state. */
  job: JobSummary
  /** Currently ignored or submitted (server-computed). */
  reviewed: boolean
}

export interface DigestDetail {
  digest: DigestSummary
  items: DigestEntry[]
  reviewed: number
  remaining: number
}

export interface DigestPage {
  items: DigestSummary[]
  pagination: JobPagination
}

export interface DigestToday {
  nextCheckSeconds?: number | null
  /** Malaysia-local date, yyyy-mm-dd. */
  date: string
  status: DigestStatus | (string & {})
  settings: DigestSettings
  /** Only for Ready and Empty. */
  report: DigestDetail | null
}
