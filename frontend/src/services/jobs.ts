import type { JobDetail, JobFilterOptions, JobPage } from '../types/jobs'
import { ApiError, apiRequest } from './api'

const JOBS_PATH = '/api/v1/jobs'

/**
 * GET /api/v1/jobs. `search` is an already-encoded query string built with
 * URLSearchParams (see jobs/query.ts), without the leading "?".
 */
export function browseJobs(search: string): Promise<JobPage> {
  return apiRequest<JobPage>(search ? `${JOBS_PATH}?${search}` : JOBS_PATH)
}

/** GET /api/v1/jobs/{id}. Throws ApiError 404 (JOB_NOT_FOUND) or 400 for a malformed id. */
export async function getJob(id: string): Promise<JobDetail> {
  // Reject reserved paths and dot segments before the browser resolves the URL.
  if (!/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(id)) {
    throw new ApiError(400, null)
  }
  return apiRequest<JobDetail>(`${JOBS_PATH}/${encodeURIComponent(id)}`)
}

/** GET /api/v1/jobs/filter-options. Accepts no query keys. */
export function getJobFilterOptions(): Promise<JobFilterOptions> {
  return apiRequest<JobFilterOptions>(`${JOBS_PATH}/filter-options`)
}
