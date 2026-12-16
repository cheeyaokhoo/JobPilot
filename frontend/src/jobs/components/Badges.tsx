import type { ReactNode } from 'react'
import type { Availability, SalaryQuality } from '../../types/jobs'
import { availabilityDescription, availabilityLabel, availabilityTone, salaryQualityLabel } from '../format'

export function AvailabilityBadge({ availability, withHint = false }: { availability: Availability; withHint?: boolean }) {
  const tone = availabilityTone[availability] ?? availabilityTone.Unknown
  return (
    <span
      className={`inline-flex items-center gap-1.5 rounded-full border px-2 py-0.5 text-xs font-medium ${tone}`}
      title={withHint ? undefined : availabilityDescription[availability]}
    >
      <span aria-hidden="true" className="h-1.5 w-1.5 rounded-full bg-current opacity-70" />
      {availabilityLabel(availability)}
    </span>
  )
}

const qualityTone: Record<SalaryQuality, string> = {
  Reliable: 'border-emerald-200 bg-emerald-50 text-emerald-700',
  Suspicious: 'border-amber-200 bg-amber-50 text-amber-800',
  Conflicting: 'border-amber-200 bg-amber-50 text-amber-800',
  Unknown: 'border-slate-200 bg-slate-50 text-slate-600',
  NotDisclosed: 'border-slate-200 bg-slate-50 text-slate-600',
}

export function SalaryQualityBadge({ quality }: { quality: SalaryQuality }) {
  return (
    <span
      className={`inline-flex items-center rounded-full border px-2 py-0.5 text-xs font-medium ${qualityTone[quality] ?? qualityTone.Unknown}`}
    >
      {salaryQualityLabel(quality)}
    </span>
  )
}

/** Small neutral tag used for employment type, work arrangement and sources. */
export function Tag({ children }: { children: ReactNode }) {
  return (
    <span className="inline-flex items-center rounded-md bg-slate-100 px-1.5 py-0.5 text-xs font-medium text-slate-600">
      {children}
    </span>
  )
}
