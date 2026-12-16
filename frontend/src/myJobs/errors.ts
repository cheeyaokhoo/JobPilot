import { ApiError } from '../services/api'

export interface PersonalErrorView {
  message: string
  fields: Record<string, string[]>
}

const FIELD_LABELS: Record<string, string> = {
  personalNotes: 'Notes',
  status: 'Status',
  scheduledAt: 'Date and time',
  interviewType: 'Interview type',
  locationOrMeetingLink: 'Location or meeting details',
  notes: 'Interview notes',
  q: 'Keyword',
  query: 'Search',
  view: 'View',
  sort: 'Sort',
  applicationStatus: 'Application status',
  interviewStatus: 'Interview status',
  page: 'Page',
  pageSize: 'Page size',
}

export const fieldLabel = (key: string) => FIELD_LABELS[key] ?? key

/** User-facing description of a failed My Jobs read or change. Never includes note text. */
export function describePersonalError(error: unknown, subject: 'load' | 'change' = 'change'): PersonalErrorView {
  const fallback = subject === 'load' ? 'Your jobs could not be loaded. Please try again.' : 'The change could not be saved. Please try again.'
  if (!(error instanceof ApiError)) return { message: fallback, fields: {} }
  if (error.isNetworkError)
    return {
      message:
        subject === 'load'
          ? 'Unable to reach JobPilot. Check your connection and try again.'
          : 'Unable to reach JobPilot, so the change may not have been saved. The latest saved state has been reloaded; check it before trying again.',
      fields: {},
    }
  if (error.status === 401) return { message: 'Your session has ended. Please sign in again.', fields: {} }
  if (error.status === 403) return { message: 'Your account does not have access to this.', fields: {} }
  if (error.status === 404)
    return {
      message: 'This job or record is no longer available to you. It may have been removed or changed elsewhere.',
      fields: {},
    }
  if (error.status === 409 && (error.problem as { code?: string } | null)?.code === 'APPLICATION_EXISTS')
    return {
      message:
        'This job has an application record, so it cannot be ignored. Change the application status instead; your history is kept.',
      fields: {},
    }
  if (error.status === 409) return { message: 'This change conflicts with the current state. Reload and try again.', fields: {} }
  if (error.isAntiforgeryFailure)
    return { message: 'The security check failed. Refresh the page and try again.', fields: {} }
  if (error.status === 400)
    return {
      message: subject === 'load' ? 'Some filters are not supported. Reset them and try again.' : 'Some values were not accepted.',
      fields: error.problem?.errors ?? {},
    }
  if (error.status >= 500)
    return { message: `${fallback.replace(' Please try again.', '')} The server had a problem; please try again.`, fields: {} }
  return { message: fallback, fields: {} }
}

export function errorDetails(view: PersonalErrorView): string[] {
  return Object.entries(view.fields).flatMap(([key, messages]) => messages.map((message) => `${fieldLabel(key)}: ${message}`))
}
