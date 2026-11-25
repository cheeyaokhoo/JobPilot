import type { ReactNode } from 'react'
import type { SearchProfileForm } from '../model'
import type { FormErrors } from '../validation'

export interface SectionProps {
  form: SearchProfileForm
  update: (patch: Partial<SearchProfileForm>) => void
  errors: FormErrors
}

interface SectionCardProps {
  id: string
  step: number
  title: string
  description: string
  children: ReactNode
}

export default function SectionCard({ id, step, title, description, children }: SectionCardProps) {
  const headingId = `${id}-heading`
  return (
    <section
      aria-labelledby={headingId}
      className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm sm:p-6"
    >
      <div className="flex items-start gap-3">
        <span
          aria-hidden="true"
          className="mt-0.5 flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-indigo-50 text-xs font-semibold text-indigo-700"
        >
          {step}
        </span>
        <div className="min-w-0">
          <h2 id={headingId} className="text-lg font-semibold tracking-tight">
            {title}
          </h2>
          <p className="mt-1 text-sm leading-6 text-slate-600">{description}</p>
        </div>
      </div>
      <div className="mt-5 space-y-5">{children}</div>
    </section>
  )
}
