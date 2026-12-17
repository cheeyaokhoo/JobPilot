import type { DigestAssessment, DigestEntry, DigestStatus } from '../types/digest'
import type { MatchView } from '../types/matching'

// Plain-English labels and pure helpers for the Daily Digest. Nothing here computes
// scores, counts from a visible subset, or estimates times the backend did not give.

/** "Thursday, 17 December 2026" for a Malaysia-local yyyy-mm-dd date. */
export function formatDigestDate(date: string, style: 'long' | 'short' = 'long'): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date)
  if (!match) return date
  const value = new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])))
  return new Intl.DateTimeFormat('en-MY', {
    timeZone: 'UTC',
    ...(style === 'long' ? { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' } : { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' }),
  }).format(value)
}

/** UTC timestamp (SQLite values may lack a zone suffix) as Malaysia time, e.g. "8:00 am". */
export function formatMalaysiaTime(value: string | null | undefined, withDate = false): string | null {
  if (!value) return null
  const text = /(?:Z|[+-]\d{2}:?\d{2})$/i.test(value) ? value : `${value}Z`
  const date = new Date(text)
  if (Number.isNaN(date.getTime())) return null
  return new Intl.DateTimeFormat('en-MY', {
    timeZone: 'Asia/Kuala_Lumpur',
    hour: 'numeric',
    minute: '2-digit',
    ...(withDate ? { day: 'numeric', month: 'short', year: 'numeric' } : {}),
  }).format(date)
}

export const selectionLabel: Record<string, string> = {
  NewlyDiscovered: 'Newly discovered',
  AdditionalPick: 'Additional pick',
}

export const selectionDescription: Record<string, string> = {
  NewlyDiscovered: 'First found since your previous Daily Digest.',
  AdditionalPick: 'Found earlier, not recommended to you in the last 30 days, and still a good match.',
}

export const matchingModeLabel: Record<string, string> = {
  None: 'No jobs to match',
  RuleOnly: 'Rule-based matching',
  Hybrid: 'AI-assisted matching',
  Mixed: 'Rule-based and AI-assisted matching',
}

/** The snapshot flattened for the shared match sections. Values are shown exactly as stored. */
export function toMatchView(snapshot: DigestAssessment): MatchView {
  const evidence = snapshot.evidence ?? ({} as Partial<DigestAssessment['evidence']>)
  const list = (value: unknown) => (Array.isArray(value) ? value.filter((item): item is string => typeof item === 'string') : [])
  return {
    matchScore: snapshot.matchScore ?? null,
    rankingScore: snapshot.rankingScore ?? null,
    evidenceCoverage: typeof snapshot.evidenceCoverage === 'number' ? snapshot.evidenceCoverage : 0,
    matchGrade: snapshot.matchGrade ?? null,
    analysisMode: snapshot.analysisMode,
    breakdown: Array.isArray(snapshot.breakdown) ? snapshot.breakdown : [],
    matchedSkills: list(evidence.matchedSkills),
    relatedSkills: list(evidence.relatedSkills),
    missingSkills: list(evidence.missingSkills),
    unknownRequirements: list(evidence.unknownRequirements),
    strengths: list(evidence.strengths),
    concerns: list(evidence.concerns),
    summary: typeof evidence.summary === 'string' ? evidence.summary : '',
  }
}

export type DigestView = 'review' | 'all'

/** To Review: entries the server marks as not reviewed. All Jobs: every original entry. Rank order kept. */
export function visibleEntries(items: readonly DigestEntry[], view: DigestView): DigestEntry[] {
  const ordered = [...items].sort((a, b) => a.rank - b.rank)
  return view === 'all' ? ordered : ordered.filter((item) => !item.reviewed)
}

/**
 * True only when the server says the listing has closed or expired. Unknown, stale and
 * unverified listings are not called closed: the server decides whether a link is offered.
 */
export function isClosedListing(availability: string): boolean {
  return availability === 'Closed' || availability === 'Expired'
}

/**
 * Only Preparing is observed with bounded GET polling. Every other status changes only
 * with a user action, the fixed 08:00 schedule or a new day, which a reload shows.
 */
export const POLL_INTERVAL_MS: Partial<Record<DigestStatus, number>> = {
  Preparing: 10_000,
}
