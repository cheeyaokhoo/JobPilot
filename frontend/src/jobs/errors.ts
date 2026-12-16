import { ApiError } from '../services/api'

export interface JobsErrorView {
  message: string
  /** Field-keyed messages from a 400 Validation Problem Details response. */
  fields: Record<string, string[]>
  /** True when retrying the same request is pointless (400/403/404). */
  permanent: boolean
}

/** User-facing description of a failed Job Explorer request. */
export function describeJobsError(error: unknown, subject: 'jobs' | 'job' | 'options'): JobsErrorView {
  const fallback =
    subject === 'job'
      ? 'This job could not be loaded. Please try again.'
      : subject === 'options'
        ? 'Filter options could not be loaded.'
        : 'Jobs could not be loaded. Please try again.'

  if (!(error instanceof ApiError)) return { message: fallback, fields: {}, permanent: false }
  if (error.isNetworkError)
    return { message: 'Unable to reach JobPilot. Check your connection and try again.', fields: {}, permanent: false }
  if (error.status === 401) return { message: 'Your session has ended. Please sign in again.', fields: {}, permanent: true }
  if (error.status === 403)
    return { message: 'Your account does not have access to job listings.', fields: {}, permanent: true }
  if (error.status === 404 && subject === 'job')
    return {
      message: 'This job is no longer in JobPilot. It may have been removed, or the link is wrong.',
      fields: {},
      permanent: true,
    }
  if (error.status === 400) {
    const fields = error.problem?.errors ?? {}
    const message =
      subject === 'job'
        ? 'This job link is not valid.'
        : 'Some search filters are not supported. Adjust or reset the filters and try again.'
    return { message, fields, permanent: true }
  }
  if (error.status >= 500)
    return { message: `${fallback.replace(' Please try again.', '')} The server had a problem; please try again.`, fields: {}, permanent: false }
  return { message: fallback, fields: {}, permanent: false }
}
