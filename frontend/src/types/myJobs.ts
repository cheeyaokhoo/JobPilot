// Shapes mirror docs/api/phase-4-personal-job-management-contract.md and the
// Development OpenAPI document. JSON keys are camelCase; enum values are the
// backend's PascalCase names. Dates are UTC ISO 8601 strings. Do not add fields
// the backend contract does not define.
import type { JobSummary, JobPagination } from './jobs'

export type ApplicationStatus =
  | 'NotApplied'
  | 'Applied'
  | 'Screening'
  | 'Interviewing'
  | 'Offered'
  | 'Accepted'
  | 'Rejected'
  | 'Withdrawn'
  | 'Declined'

export const APPLICATION_STATUSES: readonly ApplicationStatus[] = [
  'NotApplied',
  'Applied',
  'Screening',
  'Interviewing',
  'Offered',
  'Accepted',
  'Rejected',
  'Withdrawn',
  'Declined',
]

export type InterviewType = 'Phone' | 'Video' | 'OnSite' | 'Other' | 'Unknown'
export const INTERVIEW_TYPES: readonly InterviewType[] = ['Video', 'Phone', 'OnSite', 'Other', 'Unknown']

export type InterviewStatus = 'Scheduled' | 'Completed' | 'Cancelled'
export const INTERVIEW_STATUSES: readonly InterviewStatus[] = ['Scheduled', 'Completed', 'Cancelled']

/**
 * `personal` on every Explorer JobItem. Without a relationship it is
 * {isSaved:false, isIgnored:false, applicationStatus:'NotApplied', hasApplication:false}.
 * hasApplication separates a corrected NotApplied record from "never applied".
 */
export interface PersonalState {
  isSaved: boolean
  isIgnored: boolean
  applicationStatus: ApplicationStatus
  hasApplication: boolean
}

export interface ApplicationInfo {
  id: string
  status: ApplicationStatus
  /** Original time the user first marked the job as applied; kept through corrections. */
  appliedAt: string
  statusChangedAt: string
}

export interface HistoryEntry {
  id: string
  previousStatus: ApplicationStatus
  newStatus: ApplicationStatus
  changedAt: string
}

export interface Interview {
  id: string
  scheduledAt: string
  interviewType: InterviewType
  locationOrMeetingLink: string | null
  notes: string | null
  status: InterviewStatus
  createdAt: string
  updatedAt: string
}

/** Body of POST /interviews and PUT /interviews/{id} (full replacement). */
export interface InterviewInput {
  /** ISO 8601 with seconds and an explicit Z or ±HH:mm offset. */
  scheduledAt: string
  interviewType: InterviewType
  locationOrMeetingLink: string | null
  notes: string | null
  status: InterviewStatus
}

export interface PersonalRow {
  job: JobSummary
  savedAt: string | null
  ignoredAt: string | null
  updatedAt: string
  application: ApplicationInfo | null
  /** Every round of the application, even when the list is filtered by interview status. */
  interviews: Interview[]
}

// GET /api/v1/my-jobs/{jobId}
export interface PersonalDetail extends PersonalRow {
  personalNotes: string | null
}

// GET /api/v1/my-jobs
export interface PersonalPage {
  items: PersonalRow[]
  pagination: JobPagination
}

// GET /api/v1/my-jobs/summary
export interface PersonalSummary {
  saved: number
  submitted: number
  interviewing: number
  offered: number
  upcomingInterviews: number
  ignored: number
}

export type MyJobsView = 'all' | 'saved' | 'ignored' | 'applications' | 'interviews'
export type MyJobsSort = 'updated' | 'saved' | 'ignored' | 'applied' | 'statusChanged' | 'interview'
