import type { ApplicationStatus, InterviewStatus, InterviewType, MyJobsSort, MyJobsView } from '../types/myJobs'

export const applicationStatusLabel: Record<ApplicationStatus, string> = {
  NotApplied: 'Not applied',
  Applied: 'Applied',
  Screening: 'Screening',
  Interviewing: 'Interviewing',
  Offered: 'Offered',
  Accepted: 'Accepted',
  Rejected: 'Rejected',
  Withdrawn: 'Withdrawn',
  Declined: 'Declined',
}

/** Each status also has a distinct text label; colour is never the only signal. */
export const applicationStatusTone: Record<ApplicationStatus, string> = {
  NotApplied: 'border-slate-200 bg-slate-50 text-slate-600',
  Applied: 'border-sky-200 bg-sky-50 text-sky-800',
  Screening: 'border-indigo-200 bg-indigo-50 text-indigo-700',
  Interviewing: 'border-violet-200 bg-violet-50 text-violet-800',
  Offered: 'border-emerald-200 bg-emerald-50 text-emerald-800',
  Accepted: 'border-emerald-300 bg-emerald-100 text-emerald-900',
  Rejected: 'border-rose-200 bg-rose-50 text-rose-800',
  Withdrawn: 'border-slate-300 bg-slate-100 text-slate-700',
  Declined: 'border-amber-200 bg-amber-50 text-amber-800',
}

export const interviewTypeLabel: Record<InterviewType, string> = {
  Phone: 'Phone',
  Video: 'Video call',
  OnSite: 'On-site',
  Other: 'Other',
  Unknown: 'Not specified',
}

export const interviewStatusLabel: Record<InterviewStatus, string> = {
  Scheduled: 'Scheduled',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
}

export const interviewStatusTone: Record<InterviewStatus, string> = {
  Scheduled: 'border-sky-200 bg-sky-50 text-sky-800',
  Completed: 'border-emerald-200 bg-emerald-50 text-emerald-800',
  Cancelled: 'border-slate-300 bg-slate-100 text-slate-600',
}

export const viewLabel: Record<MyJobsView, string> = {
  all: 'All',
  saved: 'Saved',
  applications: 'Applications',
  interviews: 'Interviews',
  ignored: 'Ignored',
}

export const sortLabel: Record<MyJobsSort, string> = {
  updated: 'Recently updated',
  saved: 'Recently saved',
  ignored: 'Recently ignored',
  applied: 'Recently applied',
  statusChanged: 'Status recently changed',
  interview: 'Interview date (earliest first)',
}
