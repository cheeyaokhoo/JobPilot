import type {
  ApplicationCategory,
  Availability,
  JobFilterOptions,
  JobSalary,
  JobSort,
  SalaryPeriod,
  SalaryQuality,
} from '../types/jobs'
import { DEFAULT_CURRENCY, DEFAULT_PERIOD, type FilterLabels, type JobQuery } from './query'

export const EMPTY_VALUE = '—'

/** Falls back to a readable form of an unexpected enum value instead of hiding it. */
function humanize(value: string): string {
  const words = value.replace(/([a-z0-9])([A-Z])/g, '$1 $2').toLowerCase()
  return words.charAt(0).toUpperCase() + words.slice(1)
}

const label = (map: Record<string, string>) => (value: string | null | undefined, fallback = EMPTY_VALUE) =>
  value == null ? fallback : (map[value] ?? humanize(value))

export const employmentTypeLabel = label({
  FullTime: 'Full-time',
  PartTime: 'Part-time',
  Contract: 'Contract',
  Internship: 'Internship',
  Temporary: 'Temporary',
  Freelance: 'Freelance',
  Unknown: 'Not specified',
})

export const workArrangementLabel = label({
  OnSite: 'On-site',
  Hybrid: 'Hybrid',
  Remote: 'Remote',
  Unknown: 'Not specified',
})

export const availabilityLabel = label({
  Active: 'Active',
  Candidate: 'Unverified',
  Stale: 'Stale',
  Unknown: 'Unknown',
  Expired: 'Expired',
  Closed: 'Closed',
})

/** One-line explanation of each availability state, from the API contract. */
export const availabilityDescription: Record<Availability, string> = {
  Active: 'Recently verified on the source.',
  Candidate: 'A fresh lead that has not been verified yet.',
  Stale: 'The latest evidence is getting old.',
  Unknown: 'Not enough evidence to tell whether it is open.',
  Expired: 'Past its deadline or explicitly expired.',
  Closed: 'Explicitly closed by the source.',
}

export const availabilityTone: Record<Availability, string> = {
  Active: 'border-emerald-200 bg-emerald-50 text-emerald-700',
  Candidate: 'border-sky-200 bg-sky-50 text-sky-700',
  Stale: 'border-amber-200 bg-amber-50 text-amber-800',
  Unknown: 'border-slate-200 bg-slate-50 text-slate-600',
  Expired: 'border-slate-200 bg-slate-100 text-slate-600',
  Closed: 'border-slate-200 bg-slate-100 text-slate-600',
}

export const salaryQualityLabel = label({
  Reliable: 'Reliable',
  Suspicious: 'Suspicious',
  Conflicting: 'Conflicting',
  Unknown: 'Unclear',
  NotDisclosed: 'Not disclosed',
})

export const salaryQualityDescription: Record<SalaryQuality, string> = {
  Reliable: 'Amount, currency and period are consistent.',
  Suspicious: 'The amount looks unusual for its period. Check the original wording.',
  Conflicting: 'Sources disagree about the salary.',
  Unknown: 'The salary could not be read reliably.',
  NotDisclosed: 'The employer did not publish a salary.',
}

export const salaryReasonLabel = label({
  StructuredTextConflict: 'Structured value and text disagree',
  MixedCurrency: 'Mixed currencies',
  ConflictingPeriod: 'Conflicting pay periods',
  CrossSourceConflict: 'Sources disagree',
  AmbiguousSalary: 'Ambiguous salary',
  MissingCurrency: 'Currency not stated',
  UnsupportedCurrency: 'Unsupported currency',
  MissingPeriod: 'Pay period not stated',
  InvalidRange: 'Invalid range',
  InvalidAmount: 'Invalid amount',
  MultipleNumbers: 'Several amounts mentioned',
  PossibleSupplement: 'May include allowances',
  LegacyEvidenceIncomplete: 'Older record, details incomplete',
  SuspiciousMonthlyAmount: 'Unusual monthly amount',
})

export const sortLabel = label({
  latest: 'Latest published',
  recentlyDiscovered: 'Recently discovered',
  recentlyVerified: 'Recently verified',
  salaryHighToLow: 'Salary: high to low',
  salaryLowToHigh: 'Salary: low to high',
  relevance: 'Best match',
} satisfies Record<JobSort, string>)

const periodSuffix: Record<SalaryPeriod, string> = { Monthly: '/ month', Annual: '/ year', Hourly: '/ hour' }

export const salaryPeriodLabel = label({ Monthly: 'Monthly', Annual: 'Annual', Hourly: 'Hourly' })

export const applicationCategoryLabel = (category: ApplicationCategory) =>
  label({
    RecognizedJobPlatform: 'Job platform',
    RecognizedAts: 'Applicant tracking system',
    EmployerCareer: 'Employer careers page',
  })(category)

const amountFormat = new Intl.NumberFormat('en-MY', { maximumFractionDigits: 2 })

export function formatAmount(value: number): string {
  return amountFormat.format(value)
}

/**
 * Salary as published by the backend. Amounts are shown only when present and
 * never converted. Returns null when there is nothing numeric to show.
 */
export function formatSalaryRange(salary: JobSalary): string | null {
  const { minimum, maximum, currency, period } = salary
  if (minimum == null && maximum == null) return null
  const money = (value: number) => (currency ? `${currency} ${formatAmount(value)}` : formatAmount(value))
  const range =
    minimum != null && maximum != null && minimum !== maximum
      ? `${money(minimum)} – ${formatAmount(maximum)}`
      : minimum != null && maximum != null
        ? money(minimum)
        : minimum != null
          ? `From ${money(minimum)}`
          : `Up to ${money(maximum!)}`
  return period ? `${range} ${periodSuffix[period] ?? `/ ${period}`}` : range
}

/** Compact salary text for job cards. */
export function salarySummary(salary: JobSalary): string {
  if (salary.quality === 'NotDisclosed') return 'Salary not disclosed'
  return formatSalaryRange(salary) ?? salary.originalText ?? 'Salary unclear'
}

export function salaryFilterLabel(query: JobQuery): string {
  const min = query.minSalary.trim()
  const max = query.maxSalary.trim()
  const currency = query.salaryCurrency || DEFAULT_CURRENCY
  const period = periodSuffix[query.salaryPeriod] ?? `/ ${query.salaryPeriod}`
  if (!min && !max) {
    const scope = [currency, query.salaryPeriod !== DEFAULT_PERIOD ? salaryPeriodLabel(query.salaryPeriod).toLowerCase() : null]
    return `Salaries in ${scope.filter(Boolean).join(', ')}`
  }
  const range =
    min && max ? `${formatAmount(Number(min))} – ${formatAmount(Number(max))}` : min ? `${formatAmount(Number(min))}+` : `Up to ${formatAmount(Number(max))}`
  return `${currency} ${range} ${period}${query.includeUndisclosedSalary ? ' (incl. undisclosed)' : ''}`
}

// ---- Dates -------------------------------------------------------------------

const dateFormat = new Intl.DateTimeFormat('en-MY', { day: 'numeric', month: 'short', year: 'numeric' })
const dateTimeFormat = new Intl.DateTimeFormat('en-MY', { dateStyle: 'medium', timeStyle: 'short' })
const relativeFormat = new Intl.RelativeTimeFormat('en', { numeric: 'auto' })

function parse(value: string | null | undefined): Date | null {
  if (!value) return null
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? null : date
}

export function formatDate(value: string | null | undefined): string {
  const date = parse(value)
  return date ? dateFormat.format(date) : EMPTY_VALUE
}

export function formatDateTime(value: string | null | undefined): string {
  const date = parse(value)
  return date ? dateTimeFormat.format(date) : EMPTY_VALUE
}

/** YYYY-MM-DD filter value shown as a calendar date (no timezone shift). */
export function formatCalendarDate(value: string): string {
  const [year, month, day] = value.split('-').map(Number)
  if (!year || !month || !day) return value
  return dateFormat.format(new Date(year, month - 1, day))
}

/** "3 days ago" style text; falls back to the date for anything older than ~a month. */
export function formatRelative(value: string | null | undefined, now: Date = new Date()): string {
  const date = parse(value)
  if (!date) return EMPTY_VALUE
  const seconds = (date.getTime() - now.getTime()) / 1000
  const abs = Math.abs(seconds)
  if (abs < 3600) return relativeFormat.format(Math.round(seconds / 60), 'minute')
  if (abs < 86400) return relativeFormat.format(Math.round(seconds / 3600), 'hour')
  if (abs < 86400 * 30) return relativeFormat.format(Math.round(seconds / 86400), 'day')
  return dateFormat.format(date)
}

// ---- Sources -------------------------------------------------------------------

export function sourceNameLookup(options: JobFilterOptions | null): (code: string) => string {
  const names = new Map(options?.sources.map((source) => [source.code, source.name]))
  return (code) => names.get(code) ?? humanize(code)
}

export function filterLabels(sourceName: (code: string) => string): FilterLabels {
  return {
    employmentType: (value) => employmentTypeLabel(value),
    workArrangement: (value) => workArrangementLabel(value),
    source: sourceName,
    availability: (value) => availabilityLabel(value),
    salaryQuality: (value) => salaryQualityLabel(value),
    salaryRange: salaryFilterLabel,
    date: formatCalendarDate,
  }
}

export { DEFAULT_CURRENCY }
