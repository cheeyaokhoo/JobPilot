import type { CompanyReport, CompanyView, Evidence, ReportClaim, ResearchRun } from '../types/companies'

// Plain-English labels and pure helpers for the company page. Unknown backend values
// fall back to neutral text; nothing here upgrades a claim or scores a company.

/** Parses a UTC timestamp; SQLite values may come without a time-zone suffix. */
export function parseUtc(value: string | null | undefined): Date | null {
  if (!value) return null
  const text = /(?:Z|[+-]\d{2}:?\d{2})$/i.test(value) ? value : `${value}Z`
  const date = new Date(text)
  return Number.isNaN(date.getTime()) ? null : date
}

const dateTime = new Intl.DateTimeFormat('en-MY', {
  timeZone: 'Asia/Kuala_Lumpur',
  day: 'numeric',
  month: 'short',
  year: 'numeric',
  hour: 'numeric',
  minute: '2-digit',
})
const dateOnly = new Intl.DateTimeFormat('en-MY', { timeZone: 'Asia/Kuala_Lumpur', day: 'numeric', month: 'short', year: 'numeric' })

/** "17 Dec 2026, 9:00 am" in Malaysia time, or null when unknown. */
export function formatWhen(value: string | null | undefined): string | null {
  const date = parseUtc(value)
  return date ? dateTime.format(date) : null
}

/** A source's own publication date: shown as a date when parseable, otherwise as given. */
export function formatSourceDate(value: string | null): string | null {
  if (!value) return null
  const date = /^\d{4}-\d{2}-\d{2}/.test(value) ? parseUtc(value.length === 10 ? `${value}T00:00:00Z` : value) : null
  return date ? dateOnly.format(date) : value
}

export function initials(name: string): string {
  const words = name
    .replace(/\b(sdn|bhd|berhad|plc|ltd|limited|inc)\b\.?/gi, ' ')
    .split(/[^\p{L}\p{N}]+/u)
    .filter(Boolean)
  const letters = (words.length > 1 ? [words[0], words[1]] : words.slice(0, 1)).map((word) => word[0]!.toUpperCase()).join('')
  return letters || '?'
}

export const statusLabel: Record<string, string> = {
  NotResearched: 'Not researched',
  Researching: 'Research in progress',
  Available: 'Report available',
  LimitedInformation: 'Limited information',
  Stale: 'Report out of date',
  Failed: 'Research failed',
}

export const claimKindLabel: Record<string, string> = {
  VerifiedFact: 'Verified fact',
  ReportedClaim: 'Reported',
  EmployeeOpinion: 'Employee opinion',
  CandidateOpinion: 'Interview candidate opinion',
  AIInterpretation: 'AI interpretation',
}

export const claimKindDescription: Record<string, string> = {
  VerifiedFact: 'Stated on an approved official page of the company and quoted exactly.',
  ReportedClaim: 'Reported by a source. JobPilot has not confirmed it.',
  EmployeeOpinion: 'One employee’s view. It may not represent the company as a whole.',
  CandidateOpinion: 'One interview candidate’s view of the hiring process.',
  AIInterpretation: 'A summary written by AI from the cited source. Check the source.',
}

export function kindLabel(kind: string): string {
  return claimKindLabel[kind] ?? 'Unclassified'
}

export const sourceCategoryLabel: Record<string, string> = {
  Official: 'Official company source',
  Filing: 'Company filing',
  News: 'News',
  Employee: 'Employee feedback',
  Candidate: 'Interview candidate feedback',
}

export const sourceMethodLabel: Record<string, string> = {
  Search: 'Search result summary',
  Fetch: 'Retrieved page',
}

export const failureLabel: Record<string, string> = {
  Interrupted: 'it was interrupted before it finished',
  Timeout: 'it took too long',
  ProviderFailure: 'the research service could not be reached',
  InvalidResponse: 'the research result could not be used',
}

export function failureText(failure: string | null): string {
  return (failure && failureLabel[failure]) || 'it could not be completed'
}

export const subTopicLabel: Record<string, string> = {
  EmployeeExperience: 'Work environment',
  Management: 'Management',
  WorkLife: 'Work-life balance',
  Benefits: 'Salary and benefits',
  Development: 'Career development',
  Security: 'Job security',
}

/** Report sections in reading order. Each topic belongs to exactly one section. */
export const REPORT_SECTIONS: ReadonlyArray<{ id: string; title: string; topics: readonly string[] }> = [
  { id: 'overview', title: 'Company overview', topics: ['Overview'] },
  { id: 'employee-experience', title: 'Employee experience', topics: ['EmployeeExperience', 'Management', 'WorkLife', 'Benefits', 'Development', 'Security'] },
  { id: 'positive-feedback', title: 'Positive feedback', topics: ['PositiveFeedback'] },
  { id: 'concerns', title: 'Employee concerns', topics: ['Concerns'] },
  { id: 'interview', title: 'Interview experience', topics: ['Interview'] },
  { id: 'business', title: 'Business, technology and recent news', topics: ['News', 'Technology'] },
  { id: 'workplace', title: 'Workplace information', topics: ['Workplace'] },
]

const KNOWN_TOPICS = new Set(REPORT_SECTIONS.flatMap((section) => section.topics))

export interface SectionClaims {
  id: string
  title: string
  claims: ReportClaim[]
}

/** Groups claims by section, keeping the report's own order. Unknown topics go to "Other findings". */
export function groupClaims(report: CompanyReport | null): SectionClaims[] {
  const claims = Array.isArray(report?.claims) ? report.claims.filter(isClaim) : []
  const sections: SectionClaims[] = REPORT_SECTIONS.map((section) => ({
    id: section.id,
    title: section.title,
    claims: claims.filter((claim) => section.topics.includes(claim.topic)),
  }))
  const other = claims.filter((claim) => !KNOWN_TOPICS.has(claim.topic))
  if (other.length > 0) sections.push({ id: 'other', title: 'Other findings', claims: other })
  return sections
}

function isClaim(value: unknown): value is ReportClaim {
  const claim = value as ReportClaim | null
  return !!claim && typeof claim.text === 'string' && claim.text.trim() !== '' && typeof claim.topic === 'string'
}

export const isOpinion = (claim: ReportClaim) => claim.kind === 'EmployeeOpinion' || claim.kind === 'CandidateOpinion'

/** 1-based reference numbers in the backend's source order. */
export function sourceNumbers(sources: readonly Evidence[]): Map<string, number> {
  const numbers = new Map<string, number>()
  sources.forEach((source, index) => {
    if (typeof source?.id === 'string' && !numbers.has(source.id)) numbers.set(source.id, index + 1)
  })
  return numbers
}

/**
 * Only https links without credentials are followed. Returns the normalised URL or null.
 * Anything else (javascript:, data:, http:, relative, malformed) is shown as text only.
 */
export function safeExternalUrl(value: unknown): string | null {
  if (typeof value !== 'string' || value.length > 2048) return null
  try {
    const url = new URL(value)
    if (url.protocol !== 'https:' || url.username || url.password || !url.hostname) return null
    return url.href
  } catch {
    return null
  }
}

export function hostOf(value: unknown): string | null {
  const url = safeExternalUrl(value)
  return url ? new URL(url).hostname.replace(/^www\./, '') : null
}

export function isRunning(run: ResearchRun | null | undefined): boolean {
  return run?.state === 'Running'
}

/** True when the cooldown after a failed run has not ended yet. */
export function inCooldown(view: CompanyView, now = Date.now()): boolean {
  const retry = parseUtc(view.retryAt)
  return retry !== null && retry.getTime() > now
}

/** A current (non-expired) report needs no refresh; the server would return the existing run. */
export function reportIsCurrent(view: CompanyView, now = Date.now()): boolean {
  const expires = parseUtc(view.expiresAt)
  return view.report !== null && expires !== null && expires.getTime() > now
}
