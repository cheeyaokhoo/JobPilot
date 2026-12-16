import { useState, type ReactNode } from 'react'
import Modal from '../../components/Modal'
import type { Availability, JobFilterOptions } from '../../types/jobs'
import {
  availabilityDescription,
  availabilityLabel,
  employmentTypeLabel,
  salaryQualityLabel,
  workArrangementLabel,
} from '../format'
import {
  DEFAULT_AVAILABILITY,
  TEXT_MAX_LENGTH,
  resetCriteria,
  toggleValue,
  validateCriteria,
  withCriteria,
  type JobQuery,
  type QueryErrors,
} from '../query'
import { CheckboxList } from './FilterMenu'
import SalaryFields from './SalaryFields'

interface FilterDrawerProps {
  query: JobQuery
  options: JobFilterOptions
  onApply: (next: JobQuery) => void
  onClose: () => void
}

const inputClass = (invalid: boolean) =>
  `mt-1 block w-full rounded-lg border bg-white px-3 py-2 text-sm text-slate-900 shadow-sm outline-none placeholder:text-slate-400 focus:ring-2 ${
    invalid ? 'border-red-400 focus:ring-red-200' : 'border-slate-300 focus:border-indigo-500 focus:ring-indigo-200'
  }`

/**
 * Every supported filter in one side panel. Changes are kept in a draft and
 * applied together, so editing does not send a request per change.
 */
export default function FilterDrawer({ query, options, onApply, onClose }: FilterDrawerProps) {
  const [draft, setDraft] = useState<JobQuery>(query)
  const [errors, setErrors] = useState<QueryErrors>({})
  const update = (patch: Partial<JobQuery>) => setDraft((current) => ({ ...current, ...patch }))

  function apply() {
    const next = validateCriteria(draft)
    setErrors(next)
    if (Object.keys(next).length > 0) return
    onApply(
      withCriteria(draft, {
        company: draft.company.trim(),
        minSalary: draft.minSalary.trim(),
        maxSalary: draft.maxSalary.trim(),
        availability: draft.availability.length > 0 ? draft.availability : [...DEFAULT_AVAILABILITY],
      }),
    )
  }

  const footer = (
    <div className="flex items-center justify-between gap-2">
      <button
        type="button"
        className="rounded-lg px-3 py-2 text-sm font-medium text-slate-600 hover:bg-slate-200/60"
        onClick={() => {
          setDraft(resetCriteria(draft))
          setErrors({})
        }}
      >
        Reset all
      </button>
      <div className="flex gap-2">
        <button
          type="button"
          className="rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm font-medium text-slate-700 shadow-sm hover:bg-slate-50"
          onClick={onClose}
        >
          Cancel
        </button>
        <button
          type="submit"
          form="job-filter-form"
          className="rounded-lg bg-indigo-600 px-3.5 py-2 text-sm font-semibold text-white shadow-sm hover:bg-indigo-700"
        >
          Show results
        </button>
      </div>
    </div>
  )

  return (
    <Modal title="All filters" placement="side" onClose={onClose} footer={footer}>
      <form
        id="job-filter-form"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          apply()
        }}
        className="space-y-6"
      >
        <Section title="Company">
          <label htmlFor="filter-company" className="sr-only">
            Company name contains
          </label>
          <input
            id="filter-company"
            value={draft.company}
            maxLength={TEXT_MAX_LENGTH}
            placeholder="Company name contains…"
            onChange={(event) => update({ company: event.target.value })}
            aria-invalid={errors.company ? true : undefined}
            className={inputClass(Boolean(errors.company))}
          />
          {errors.company && <p className="mt-1 text-sm text-red-700">{errors.company}</p>}
        </Section>

        <Section title="Salary">
          <SalaryFields
            idPrefix="drawer-salary"
            draft={draft}
            currencies={options.salaryCurrencies}
            periods={options.salaryPeriods}
            errors={errors}
            onChange={update}
          />
          <div className="mt-4">
            <CheckboxList
              legend="Salary information quality"
              options={options.salaryQualities.map((value) => ({ value, label: salaryQualityLabel(value) }))}
              selected={draft.salaryQuality}
              onToggle={(value, checked) =>
                update({ salaryQuality: toggleValue(draft.salaryQuality, value, checked, options.salaryQualities) })
              }
            />
          </div>
        </Section>

        <Section title="Job type and arrangement">
          <div className="grid gap-4 sm:grid-cols-2">
            <CheckboxList
              legend="Job type"
              options={options.employmentTypes.map((value) => ({ value, label: employmentTypeLabel(value) }))}
              selected={draft.employmentType}
              onToggle={(value, checked) =>
                update({ employmentType: toggleValue(draft.employmentType, value, checked, options.employmentTypes) })
              }
            />
            <CheckboxList
              legend="Work arrangement"
              options={options.workArrangements.map((value) => ({ value, label: workArrangementLabel(value) }))}
              selected={draft.workArrangement}
              onToggle={(value, checked) =>
                update({ workArrangement: toggleValue(draft.workArrangement, value, checked, options.workArrangements) })
              }
            />
          </div>
        </Section>

        <Section title="Source">
          <CheckboxList
            legend="Source platform"
            hideLegend
            options={options.sources.map((source) => ({ value: source.code, label: source.name }))}
            selected={draft.source}
            onToggle={(value, checked) =>
              update({ source: toggleValue(draft.source, value, checked, options.sources.map((source) => source.code)) })
            }
          />
        </Section>

        <Section
          title="Availability"
          hint="Active and Unverified are shown by default. Clearing every option returns to the default."
        >
          <fieldset>
            <legend className="sr-only">Availability</legend>
            <div className="space-y-1">
              {options.availability.map((value: Availability) => (
                <label key={value} className="flex cursor-pointer items-start gap-2.5 rounded-md px-1.5 py-1 hover:bg-slate-50">
                  <input
                    type="checkbox"
                    className="mt-0.5 h-4 w-4 rounded border-slate-300 accent-indigo-600"
                    checked={draft.availability.includes(value)}
                    onChange={(event) =>
                      update({ availability: toggleValue(draft.availability, value, event.target.checked, options.availability) })
                    }
                  />
                  <span className="text-sm text-slate-700">
                    {availabilityLabel(value)}
                    <span className="block text-xs text-slate-500">{availabilityDescription[value]}</span>
                  </span>
                </label>
              ))}
            </div>
          </fieldset>
        </Section>

        <Section title="Publication date" hint="Jobs without a publication date are excluded when a date is set.">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label htmlFor="filter-published-from" className="block text-xs font-medium text-slate-700">
                From
              </label>
              <input
                id="filter-published-from"
                type="date"
                value={draft.publishedFrom}
                onChange={(event) => update({ publishedFrom: event.target.value })}
                aria-invalid={errors.publishedFrom ? true : undefined}
                className={inputClass(Boolean(errors.publishedFrom))}
              />
            </div>
            <div>
              <label htmlFor="filter-published-to" className="block text-xs font-medium text-slate-700">
                To
              </label>
              <input
                id="filter-published-to"
                type="date"
                value={draft.publishedTo}
                min={draft.publishedFrom || undefined}
                onChange={(event) => update({ publishedTo: event.target.value })}
                aria-invalid={errors.publishedTo ? true : undefined}
                className={inputClass(Boolean(errors.publishedTo))}
              />
            </div>
          </div>
          {(errors.publishedFrom || errors.publishedTo) && (
            <p className="mt-1 text-sm text-red-700">{errors.publishedFrom ?? errors.publishedTo}</p>
          )}
        </Section>

        <Section title="Application link">
          <label htmlFor="filter-application" className="sr-only">
            Application link
          </label>
          <select
            id="filter-application"
            value={draft.hasApplicationUrl}
            onChange={(event) => update({ hasApplicationUrl: event.target.value as JobQuery['hasApplicationUrl'] })}
            className={inputClass(false)}
          >
            <option value="">Any</option>
            <option value="true">Has an apply link</option>
            <option value="false">No apply link</option>
          </select>
        </Section>
      </form>
    </Modal>
  )
}

function Section({ title, hint, children }: { title: string; hint?: string; children: ReactNode }) {
  return (
    <section>
      <h3 className="text-sm font-semibold text-slate-900">{title}</h3>
      {hint && <p className="mt-0.5 text-xs leading-5 text-slate-500">{hint}</p>}
      <div className="mt-2">{children}</div>
    </section>
  )
}
