import type {
  ApplicationStatus,
  HistoryEntry,
  Interview,
  InterviewInput,
  PersonalDetail,
  PersonalPage,
  PersonalSummary,
} from '../types/myJobs'
import { ApiError, apiRequest } from './api'

// Every route is scoped by the backend to the signed-in user. No owner or user
// identifier is ever sent. Mutations go through apiRequest, which adds the
// in-memory CSRF token (X-XSRF-TOKEN) to every non-GET request, bodyless or not.

const BASE = '/api/v1/my-jobs'
const UUID = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i

/** Rejects anything that is not a UUID before it becomes part of a path. */
function idSegment(id: string): string {
  if (!UUID.test(id)) throw new ApiError(400, null)
  return encodeURIComponent(id)
}

const jobPath = (jobId: string) => `${BASE}/${idSegment(jobId)}`

/** GET /api/v1/my-jobs. `search` is an encoded query string without "?". */
export function listMyJobs(search: string): Promise<PersonalPage> {
  return apiRequest<PersonalPage>(search ? `${BASE}?${search}` : BASE)
}

export function getMyJobsSummary(): Promise<PersonalSummary> {
  return apiRequest<PersonalSummary>(`${BASE}/summary`)
}

/** 404 when the user has no personal record for the job (or it is not theirs). */
export function getMyJob(jobId: string): Promise<PersonalDetail> {
  return apiRequest<PersonalDetail>(jobPath(jobId))
}

export const saveJob = (jobId: string) => apiRequest(`${jobPath(jobId)}/saved`, { method: 'PUT' })
export const unsaveJob = (jobId: string) => apiRequest(`${jobPath(jobId)}/saved`, { method: 'DELETE' })
/** 409 APPLICATION_EXISTS when the job has an application record. */
export const ignoreJob = (jobId: string) => apiRequest(`${jobPath(jobId)}/ignored`, { method: 'PUT' })
export const restoreJob = (jobId: string) => apiRequest(`${jobPath(jobId)}/ignored`, { method: 'DELETE' })

/** Replaces the notes; null clears them. */
export const replaceNotes = (jobId: string, personalNotes: string | null) =>
  apiRequest(`${jobPath(jobId)}/notes`, { method: 'PUT', body: { personalNotes } })

/** Creates the application once (NotApplied → Applied). Repeating it never resets progress. */
export const markApplied = (jobId: string) => apiRequest(`${jobPath(jobId)}/application`, { method: 'PUT' })

export const changeApplicationStatus = (jobId: string, status: ApplicationStatus) =>
  apiRequest(`${jobPath(jobId)}/application/status`, { method: 'PATCH', body: { status } })

export function getApplicationHistory(jobId: string): Promise<HistoryEntry[]> {
  return apiRequest<HistoryEntry[]>(`${jobPath(jobId)}/application/history`)
}

export function listInterviews(jobId: string): Promise<Interview[]> {
  return apiRequest<Interview[]>(`${jobPath(jobId)}/interviews`)
}

export function createInterview(jobId: string, input: InterviewInput): Promise<Interview> {
  return apiRequest<Interview>(`${jobPath(jobId)}/interviews`, { method: 'POST', body: input })
}

export function updateInterview(jobId: string, interviewId: string, input: InterviewInput): Promise<void> {
  return apiRequest(`${jobPath(jobId)}/interviews/${idSegment(interviewId)}`, { method: 'PUT', body: input })
}
