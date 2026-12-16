import type { ApplicationStatus, InterviewStatus } from '../../types/myJobs'
import { applicationStatusLabel, applicationStatusTone, interviewStatusLabel, interviewStatusTone } from '../format'

const BASE = 'inline-flex items-center gap-1 rounded-full border px-2 py-0.5 text-xs font-medium whitespace-nowrap'

/** Personal application progress. Always prefixed in text so it is not confused with listing availability. */
export function ApplicationStatusBadge({ status, prefix = true }: { status: ApplicationStatus; prefix?: boolean }) {
  return (
    <span className={`${BASE} ${applicationStatusTone[status]}`}>
      {prefix && <span className="font-normal opacity-80">Application:</span>}
      {applicationStatusLabel[status]}
    </span>
  )
}

export function InterviewStatusBadge({ status }: { status: InterviewStatus }) {
  return <span className={`${BASE} ${interviewStatusTone[status]}`}>{interviewStatusLabel[status]}</span>
}

export function SavedBadge() {
  return (
    <span className={`${BASE} border-amber-200 bg-amber-50 text-amber-800`}>
      <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-3 w-3">
        <path d="M5 3a2 2 0 0 0-2 2v12l7-3.5 7 3.5V5a2 2 0 0 0-2-2H5Z" />
      </svg>
      Saved
    </span>
  )
}

export function IgnoredBadge() {
  return (
    <span className={`${BASE} border-slate-300 bg-slate-100 text-slate-700`}>
      <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-3 w-3">
        <path fillRule="evenodd" d="M10 18a8 8 0 1 0 0-16 8 8 0 0 0 0 16ZM5.7 6.76l7.54 7.54A5.5 5.5 0 0 1 5.7 6.76Zm1.06-1.06 7.54 7.54A5.5 5.5 0 0 0 6.76 5.7Z" clipRule="evenodd" />
      </svg>
      Ignored
    </span>
  )
}
