import type { CompanyView, ResearchRun } from '../types/companies'
import type { JobPage } from '../types/jobs'
import { ApiError, apiRequest } from './api'

// Routes from docs/api/phase-7-company-intelligence-contract.md. Cookie session,
// private and no-store. POSTs carry no body and use the shared CSRF handling.
// Research is paid and starts only from an explicit user action.
const GUID = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i

export function isCompanyId(value: unknown): value is string {
  return typeof value === 'string' && GUID.test(value)
}

function base(companyId: string): string {
  if (!isCompanyId(companyId)) throw new ApiError(404, null)
  return `/api/v1/companies/${encodeURIComponent(companyId)}`
}

function runPath(companyId: string, runId: string): string {
  if (!isCompanyId(runId)) throw new ApiError(404, null)
  return `${base(companyId)}/research/runs/${encodeURIComponent(runId)}`
}

/** GET: the shared report, status and latest run. Never starts research. */
export function getCompany(companyId: string): Promise<CompanyView> {
  return apiRequest<CompanyView>(base(companyId))
}

/** GET /jobs: Active and Candidate jobs of this company, latest first, ignored jobs excluded. */
export function getCompanyJobs(companyId: string, page: number, pageSize: number): Promise<JobPage> {
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
  return apiRequest<JobPage>(`${base(companyId)}/jobs?${query.toString()}`)
}

/**
 * POST /research/runs (CSRF, no body). 202 admits a new run; 200 returns the existing
 * latest run (fresh report or already running). User action only, never retried.
 */
export function startCompanyResearch(companyId: string): Promise<ResearchRun> {
  return apiRequest<ResearchRun>(`${base(companyId)}/research/runs`, { method: 'POST' })
}

/** GET a run's operational state. Poll only while Running. */
export function getCompanyResearchRun(companyId: string, runId: string): Promise<ResearchRun> {
  return apiRequest<ResearchRun>(runPath(companyId, runId))
}

/** POST cancel (CSRF, no body). Only the initiating user may cancel; returns the run. */
export function cancelCompanyResearch(companyId: string, runId: string): Promise<ResearchRun> {
  return apiRequest<ResearchRun>(`${runPath(companyId, runId)}/cancel`, { method: 'POST' })
}
