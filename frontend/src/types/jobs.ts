import type { CommuteJobState } from './commute'
// Shapes mirror docs/api/phase-3-job-explorer-contract.md and the Development
// OpenAPI document (/openapi/v1.json). JSON keys are camelCase; enum values are
// PascalCase strings exactly as the backend serializes them. Do not add fields
// that the backend contract does not define.
import type { PersonalState } from './myJobs'

export type Availability = 'Unknown' | 'Candidate' | 'Active' | 'Stale' | 'Closed' | 'Expired'

export type EmploymentType = 'FullTime' | 'PartTime' | 'Contract' | 'Internship' | 'Temporary' | 'Freelance'

/** Filter value; "Unknown" selects jobs whose employment type is null. */
export type EmploymentTypeFilter = EmploymentType | 'Unknown'

export type WorkArrangement = 'Unknown' | 'OnSite' | 'Hybrid' | 'Remote'

export type SalaryPeriod = 'Monthly' | 'Annual' | 'Hourly'

export type SalaryQuality = 'NotDisclosed' | 'Unknown' | 'Suspicious' | 'Reliable' | 'Conflicting'

export type SalaryReason =
  | 'StructuredTextConflict'
  | 'MixedCurrency'
  | 'ConflictingPeriod'
  | 'CrossSourceConflict'
  | 'AmbiguousSalary'
  | 'MissingCurrency'
  | 'UnsupportedCurrency'
  | 'MissingPeriod'
  | 'InvalidRange'
  | 'InvalidAmount'
  | 'MultipleNumbers'
  | 'PossibleSupplement'
  | 'LegacyEvidenceIncomplete'
  | 'SuspiciousMonthlyAmount'

export type JobSort =
  | 'latest'
  | 'recentlyDiscovered'
  | 'recentlyVerified'
  | 'salaryHighToLow'
  | 'salaryLowToHigh'
  | 'relevance'

/** Application destination category (string kept open: the contract says "categories include"). */
export type ApplicationCategory = 'RecognizedJobPlatform' | 'RecognizedAts' | 'EmployerCareer' | (string & {})

export interface JobSalary {
  minimum: number | null
  maximum: number | null
  currency: string | null
  period: SalaryPeriod | null
  quality: SalaryQuality
  originalText: string | null
  reasons: SalaryReason[]
}

// One item of GET /api/v1/jobs, and `job` in GET /api/v1/jobs/{id}.
export interface JobSummary {
  id: string
  title: string
  companyName: string
  location: string | null
  employmentType: EmploymentType | null
  workArrangement: WorkArrangement
  salary: JobSalary
  availability: Availability
  publishedAt: string | null
  firstDiscoveredAt: string
  lastVerifiedAt: string | null
  sources: string[]
  hasEligibleApplicationUrl: boolean
  /** The signed-in user's own state for this job (Phase 4). */
  personal: PersonalState
  /** Linked company (Phase 7B), UUID or null when the job has no company page. */
  companyId?: string | null
  /** UTC publication time of the company's current shared report, or null. */
  companyReportAt?: string | null
}

export interface JobPagination {
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
  hasNextPage: boolean
  hasPreviousPage: boolean
}

// GET /api/v1/jobs -> 200
export interface JobPage {
  items: JobSummary[]
  pagination: JobPagination
}

export interface JobListing {
  source: string
  availability: Availability
  expiresAt: string | null
}

export interface JobApplication {
  url: string
  source: string
  category: ApplicationCategory
  availability: Availability
  verified: boolean
}

// GET /api/v1/jobs/{id} -> 200
export interface JobDetail {
  job: JobSummary
  description: string | null
  listings: JobListing[]
  application: JobApplication | null
  /** Owner-specific commute state (Phase 6B). Never an estimate. */
  commute?: CommuteJobState
}

export interface SourceOption {
  code: string
  name: string
}

// GET /api/v1/jobs/filter-options -> 200
export interface JobFilterOptions {
  sources: SourceOption[]
  employmentTypes: EmploymentTypeFilter[]
  workArrangements: WorkArrangement[]
  availability: Availability[]
  salaryCurrencies: string[]
  salaryPeriods: SalaryPeriod[]
  salaryQualities: SalaryQuality[]
  sorts: JobSort[]
  defaultPageSize: number
  maxPageSize: number
}
