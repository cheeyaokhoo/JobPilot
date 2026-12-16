import type { AnalysisMode, DimensionName, DimensionState, MatchGrade, MatchingRun, RunStatus } from '../types/matching'

/** Whole numbers only: one decimal place would suggest more precision than the estimate has. */
export function formatScore(value: number | null): string {
  return value === null ? '—' : String(Math.round(value))
}

export function formatCoverage(coverage: number): string {
  return `${Math.round(coverage * 100)}%`
}

export const gradeLabel: Record<MatchGrade, string> = {
  Excellent: 'Excellent match',
  Strong: 'Strong match',
  Good: 'Good match',
  Partial: 'Partial match',
  Low: 'Low match',
}

export const gradeRange: Record<MatchGrade, string> = {
  Excellent: '90 and above',
  Strong: '80–89',
  Good: '65–79',
  Partial: '50–64',
  Low: 'below 50',
}

/** Grade tones always sit next to the grade text, never on their own. */
export const gradeTone: Record<MatchGrade, string> = {
  Excellent: 'border-emerald-300 bg-emerald-50 text-emerald-800',
  Strong: 'border-emerald-200 bg-emerald-50 text-emerald-700',
  Good: 'border-sky-200 bg-sky-50 text-sky-800',
  Partial: 'border-amber-200 bg-amber-50 text-amber-800',
  Low: 'border-slate-200 bg-slate-50 text-slate-700',
}

export const modeLabel: Record<AnalysisMode, string> = {
  Hybrid: 'AI-assisted',
  RuleOnly: 'Rule-based',
}

export const modeDescription: Record<AnalysisMode, string> = {
  Hybrid:
    'Rules plus a validated AI reading of the role and skills. The AI only suggests role and skill scores; JobPilot checks its output and calculates the final score.',
  RuleOnly:
    'Scored from the deterministic evidence available: your Search Profile compared with the listing. AI analysis was not used for this job.',
}

export const dimensionLabel: Record<DimensionName, string> = {
  Role: 'Role match',
  Skill: 'Skill match',
  Salary: 'Salary match',
  Location: 'Location match',
  Work: 'Work arrangement',
  Employment: 'Employment type',
  Experience: 'Experience match',
}

export const dimensionStateLabel: Record<DimensionState, string> = {
  Known: 'Scored',
  Unknown: 'Insufficient evidence',
  NotApplicable: 'No preference in your profile',
}

export const runStatusLabel: Record<RunStatus, string> = {
  Queued: 'Queued',
  Running: 'Matching in progress',
  Succeeded: 'Completed',
  PartialFailure: 'Completed with limits',
  Failed: 'Failed',
  Interrupted: 'Interrupted',
  Cancelled: 'Cancelled',
}

/** Plain explanation of a run's coarse error code. Never shows provider details. */
export function runOutcomeNote(run: MatchingRun): string | null {
  const code = run.errorSummary ?? ''
  switch (run.status) {
    case 'PartialFailure':
      if (code === 'BudgetExhausted')
        return 'The daily AI analysis allowance was reached, so some jobs were scored with rules only.'
      if (code === 'Unavailable') return 'AI analysis was not available, so jobs were scored with rules only.'
      if (code === 'InvalidItems' || code === 'InvalidResponse')
        return 'Some AI analyses did not pass validation, so those jobs were scored with rules only.'
      if (code === 'Network' || code === 'Timeout' || code.startsWith('HTTP'))
        return 'The AI service could not be reached, so jobs were scored with rules only.'
      return 'AI analysis was limited for this run, so some jobs were scored with rules only.'
    case 'Failed':
      return 'The run stopped before it could publish results. This can happen when your Search Profile changes during matching. Earlier results, if any, are unchanged.'
    case 'Interrupted':
      return 'The server stopped before the run finished. No new results were published; earlier results, if any, are unchanged.'
    case 'Cancelled':
      return 'The run was cancelled before it finished. No new results were published; earlier results, if any, are unchanged.'
    default:
      return null
  }
}

export function isActive(run: MatchingRun | null): boolean {
  return run !== null && (run.status === 'Queued' || run.status === 'Running')
}
