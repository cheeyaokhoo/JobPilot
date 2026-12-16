import { useState } from 'react'
import type { JobFilterOptions } from '../../types/jobs'
import { employmentTypeLabel, salaryFilterLabel, workArrangementLabel } from '../format'
import {
  DEFAULT_CURRENCY,
  DEFAULT_PERIOD,
  toggleValue,
  validateCriteria,
  withCriteria,
  type JobQuery,
  type QueryErrors,
} from '../query'
import FilterMenu, { CheckboxList } from './FilterMenu'
import SalaryFields, { type SalaryDraft } from './SalaryFields'

interface QuickFiltersProps {
  query: JobQuery
  options: JobFilterOptions | null
  onChange: (next: JobQuery) => void
}

/** Salary, employment type, work arrangement and source filters shown above the results. */
export default function QuickFilters({ query, options, onChange }: QuickFiltersProps) {
  const disabled = options === null
  const hasSalary = Boolean(query.minSalary || query.maxSalary)

  return (
    <div className="flex flex-wrap items-center gap-2" aria-label="Quick filters" role="group">
      <FilterMenu label="Salary" summary={hasSalary ? salaryFilterLabel(query) : undefined} disabled={disabled}>
        {(close) => (
          <SalaryPanel
            query={query}
            options={options!}
            onApply={(draft) => {
              onChange(withCriteria(query, draft))
              close()
            }}
          />
        )}
      </FilterMenu>

      <FilterMenu label="Job type" count={query.employmentType.length} disabled={disabled}>
        {() => (
          <CheckboxList
            legend="Job type"
            hideLegend
            options={(options?.employmentTypes ?? []).map((value) => ({ value, label: employmentTypeLabel(value) }))}
            selected={query.employmentType}
            onToggle={(value, checked) =>
              onChange(
                withCriteria(query, {
                  employmentType: toggleValue(query.employmentType, value, checked, options?.employmentTypes),
                }),
              )
            }
          />
        )}
      </FilterMenu>

      <FilterMenu label="Work arrangement" count={query.workArrangement.length} disabled={disabled}>
        {() => (
          <CheckboxList
            legend="Work arrangement"
            hideLegend
            options={(options?.workArrangements ?? []).map((value) => ({ value, label: workArrangementLabel(value) }))}
            selected={query.workArrangement}
            onToggle={(value, checked) =>
              onChange(
                withCriteria(query, {
                  workArrangement: toggleValue(query.workArrangement, value, checked, options?.workArrangements),
                }),
              )
            }
          />
        )}
      </FilterMenu>

      <FilterMenu label="Source" count={query.source.length} disabled={disabled}>
        {() => (
          <CheckboxList
            legend="Source"
            hideLegend
            options={(options?.sources ?? []).map((source) => ({ value: source.code, label: source.name }))}
            selected={query.source}
            onToggle={(value, checked) =>
              onChange(
                withCriteria(query, {
                  source: toggleValue(query.source, value, checked, options?.sources.map((source) => source.code)),
                }),
              )
            }
          />
        )}
      </FilterMenu>
    </div>
  )
}

function SalaryPanel({
  query,
  options,
  onApply,
}: {
  query: JobQuery
  options: JobFilterOptions
  onApply: (draft: SalaryDraft) => void
}) {
  const [draft, setDraft] = useState<SalaryDraft>({
    minSalary: query.minSalary,
    maxSalary: query.maxSalary,
    salaryCurrency: query.salaryCurrency,
    salaryPeriod: query.salaryPeriod,
    includeUndisclosedSalary: query.includeUndisclosedSalary,
  })
  const [errors, setErrors] = useState<QueryErrors>({})

  function apply() {
    const next = validateCriteria({ ...query, ...draft })
    const salaryErrors = { minSalary: next.minSalary, maxSalary: next.maxSalary }
    if (salaryErrors.minSalary || salaryErrors.maxSalary) {
      setErrors(salaryErrors)
      return
    }
    onApply({ ...draft, minSalary: draft.minSalary.trim(), maxSalary: draft.maxSalary.trim() })
  }

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault()
        apply()
      }}
      noValidate
    >
      <SalaryFields
        idPrefix="quick-salary"
        draft={draft}
        currencies={options.salaryCurrencies}
        periods={options.salaryPeriods}
        errors={errors}
        onChange={(patch) => setDraft((current) => ({ ...current, ...patch }))}
      />
      <div className="mt-4 flex justify-end gap-2">
        <button
          type="button"
          className="rounded-lg px-3 py-1.5 text-sm font-medium text-slate-600 hover:bg-slate-100"
          onClick={() =>
            onApply({
              minSalary: '',
              maxSalary: '',
              salaryCurrency: DEFAULT_CURRENCY,
              salaryPeriod: DEFAULT_PERIOD,
              includeUndisclosedSalary: false,
            })
          }
        >
          Clear
        </button>
        <button
          type="submit"
          className="rounded-lg bg-indigo-600 px-3 py-1.5 text-sm font-semibold text-white shadow-sm hover:bg-indigo-700"
        >
          Apply
        </button>
      </div>
    </form>
  )
}
