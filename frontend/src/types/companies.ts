// Shapes mirror docs/api/phase-7-company-intelligence-contract.md and the backend
// records in backend/JobPilot.Application/Companies/Research.cs (CompanyView, RunView,
// Report, Claim, Evidence). Enums are PascalCase strings. Do not add fields the
// backend does not define. Report text is untrusted data: render it as text only.

export type CompanyStatus = 'NotResearched' | 'Researching' | 'Available' | 'LimitedInformation' | 'Stale' | 'Failed'
export type ResearchRunState = 'Running' | 'Completed' | 'Failed' | 'Cancelled'
export type ResearchFailure = 'Interrupted' | 'Timeout' | 'ProviderFailure' | 'InvalidResponse'
export type ClaimKind = 'VerifiedFact' | 'ReportedClaim' | 'EmployeeOpinion' | 'CandidateOpinion' | 'AIInterpretation'
export type ClaimTopic =
  | 'Overview'
  | 'EmployeeExperience'
  | 'PositiveFeedback'
  | 'Concerns'
  | 'Management'
  | 'Benefits'
  | 'WorkLife'
  | 'Development'
  | 'Security'
  | 'Interview'
  | 'Technology'
  | 'News'
  | 'Workplace'
export type SourceCategory = 'Official' | 'Filing' | 'News' | 'Employee' | 'Candidate'
export type SourceMethod = 'Search' | 'Fetch'

/** GET .../research/runs/{runId}. Counts are reserved attempts, never a percentage. No user identifiers. */
export interface ResearchRun {
  id: string
  state: ResearchRunState | (string & {})
  startedAt: string
  finishedAt: string | null
  failure: ResearchFailure | (string & {}) | null
  /** True only for the initiating user while the run is Running. */
  canCancel: boolean
  searches: number
  fetches: number
  analyses: number
}

export interface ReportClaim {
  topic: ClaimTopic | (string & {})
  kind: ClaimKind | (string & {})
  text: string
  /** Joins to `Evidence.id` within the same publication. */
  evidenceId: string
  /** Exact excerpt of the source that supports the claim. */
  quote: string
}

export interface CompanyReport {
  version: number
  company: string
  claims: ReportClaim[]
  limitations: string[]
}

export interface Evidence {
  id: string
  url: string
  title: string
  category: SourceCategory | (string & {})
  method: SourceMethod | (string & {})
  /** UTC; SQLite values may lack a time-zone suffix. */
  observedAt: string
  /** Optional publication date, as given by the source. */
  date: string | null
  /** Permitted supporting excerpt. */
  text: string
}

/** GET /api/v1/companies/{companyId}. */
export interface CompanyView {
  identityStatus?: 'Associated' | 'Unresolved'
  unavailableReason?: 'ServiceDisabled' | 'IdentityUnconfirmed' | 'NoPermittedSources' | null
  id: string
  name: string
  status: CompanyStatus | (string & {})
  publishedAt: string | null
  expiresAt: string | null
  /** End of the three-day cooldown after a failed run; null when research may start. */
  retryAt: string | null
  report: CompanyReport | null
  sources: Evidence[]
  latestRun: ResearchRun | null
  /** Whether new research can run at all (switch, credential, eligible identity, approved sources). */
  enabled: boolean
}
