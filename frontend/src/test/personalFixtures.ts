import type { JobDetail, JobPage, JobSummary } from '../types/jobs'
import type { HistoryEntry, Interview, PersonalDetail, PersonalPage, PersonalRow, PersonalState, PersonalSummary } from '../types/myJobs'

export const JOB_A = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'
export const JOB_B = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb'
export const ROUND_1 = 'c1c1c1c1-c1c1-4c1c-8c1c-c1c1c1c1c1c1'
export const ROUND_2 = 'c2c2c2c2-c2c2-4c2c-8c2c-c2c2c2c2c2c2'

export const NEUTRAL: PersonalState = { isSaved: false, isIgnored: false, applicationStatus: 'NotApplied', hasApplication: false }

export function jobSummary(overrides: Partial<JobSummary> = {}): JobSummary {
  return {
    id: JOB_A,
    title: 'Backend Engineer',
    companyName: 'Acme Sdn Bhd',
    location: 'Kuala Lumpur',
    employmentType: 'FullTime',
    workArrangement: 'Hybrid',
    salary: {
      minimum: 6000,
      maximum: 8000,
      currency: 'MYR',
      period: 'Monthly',
      quality: 'Reliable',
      originalText: 'RM 6000 - 8000',
      reasons: [],
    },
    availability: 'Active',
    publishedAt: '2026-12-12T00:00:00Z',
    firstDiscoveredAt: '2026-12-13T00:00:00Z',
    lastVerifiedAt: '2026-12-14T00:00:00Z',
    sources: ['hiredly'],
    hasEligibleApplicationUrl: true,
    personal: { ...NEUTRAL },
    ...overrides,
  }
}

export function jobPage(items: JobSummary[], overrides: Partial<JobPage['pagination']> = {}): JobPage {
  return {
    items,
    pagination: {
      page: 1,
      pageSize: 20,
      totalItems: items.length,
      totalPages: items.length > 0 ? 1 : 0,
      hasNextPage: false,
      hasPreviousPage: false,
      ...overrides,
    },
  }
}

export function jobDetail(job: JobSummary = jobSummary(), overrides: Partial<JobDetail> = {}): JobDetail {
  return {
    job,
    description: 'Build services.',
    listings: [{ source: 'hiredly', availability: job.availability, expiresAt: null }],
    application: {
      url: 'https://my.hiredly.com/jobs/backend?ref=x',
      source: 'hiredly',
      category: 'RecognizedJobPlatform',
      availability: 'Active',
      verified: true,
    },
    ...overrides,
  }
}

export function interview(overrides: Partial<Interview> = {}): Interview {
  return {
    id: ROUND_1,
    scheduledAt: '2027-01-12T02:00:00Z',
    interviewType: 'Video',
    locationOrMeetingLink: 'https://meet.example.test/abc',
    notes: 'Round 1\nBring portfolio',
    status: 'Scheduled',
    createdAt: '2026-12-15T00:00:00Z',
    updatedAt: '2026-12-15T00:00:00Z',
    ...overrides,
  }
}

export function personalRow(overrides: Partial<PersonalRow> = {}): PersonalRow {
  return {
    job: jobSummary({ personal: { ...NEUTRAL, isSaved: true } }),
    savedAt: '2026-12-15T01:00:00Z',
    ignoredAt: null,
    updatedAt: '2026-12-15T01:00:00Z',
    application: null,
    interviews: [],
    ...overrides,
  }
}

export function appliedRow(status: PersonalState['applicationStatus'] = 'Interviewing', overrides: Partial<PersonalRow> = {}): PersonalRow {
  return personalRow({
    job: jobSummary({ personal: { isSaved: false, isIgnored: false, applicationStatus: status, hasApplication: true } }),
    savedAt: null,
    application: {
      id: 'dddddddd-dddd-4ddd-8ddd-dddddddddddd',
      status,
      appliedAt: '2026-12-10T02:00:00Z',
      statusChangedAt: '2026-12-14T02:00:00Z',
    },
    ...overrides,
  })
}

export function personalDetail(row: PersonalRow = personalRow(), personalNotes: string | null = null): PersonalDetail {
  return { ...row, personalNotes }
}

export function personalPage(items: PersonalRow[], overrides: Partial<PersonalPage['pagination']> = {}): PersonalPage {
  return {
    items,
    pagination: {
      page: 1,
      pageSize: 20,
      totalItems: items.length,
      totalPages: items.length > 0 ? 1 : 0,
      hasNextPage: false,
      hasPreviousPage: false,
      ...overrides,
    },
  }
}

export function summary(overrides: Partial<PersonalSummary> = {}): PersonalSummary {
  return { saved: 0, submitted: 0, interviewing: 0, offered: 0, upcomingInterviews: 0, ignored: 0, ...overrides }
}

export const HISTORY: HistoryEntry[] = [
  { id: 'e1e1e1e1-e1e1-4e1e-8e1e-e1e1e1e1e1e1', previousStatus: 'NotApplied', newStatus: 'Applied', changedAt: '2026-12-10T02:00:00Z' },
  { id: 'e2e2e2e2-e2e2-4e2e-8e2e-e2e2e2e2e2e2', previousStatus: 'Applied', newStatus: 'Screening', changedAt: '2026-12-12T02:00:00Z' },
  { id: 'e3e3e3e3-e3e3-4e3e-8e3e-e3e3e3e3e3e3', previousStatus: 'Screening', newStatus: 'Interviewing', changedAt: '2026-12-14T02:00:00Z' },
]

/** A response the test resolves later, to check that late answers are ignored. */
export function deferred() {
  let resolve!: (response: Response) => void
  const promise = new Promise<Response>((done) => {
    resolve = done
  })
  return { promise, resolve }
}
