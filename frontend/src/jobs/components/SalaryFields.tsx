import type { SalaryPeriod } from '../../types/jobs'
import { salaryPeriodLabel } from '../format'
import type { QueryErrors } from '../query'

export interface SalaryDraft {
  minSalary: string
  maxSalary: string
  salaryCurrency: string
  salaryPeriod: SalaryPeriod
  includeUndisclosedSalary: boolean
}

interface SalaryFieldsProps {
  idPrefix: string
  draft: SalaryDraft
  currencies: string[]
  periods: SalaryPeriod[]
  errors: QueryErrors
  onChange: (patch: Partial<SalaryDraft>) => void
}

const fieldClass = (invalid: boolean) =>
  `mt-1 block w-full rounded-lg border bg-white px-3 py-2 text-sm text-slate-900 shadow-sm outline-none focus:ring-2 ${
    invalid ? 'border-red-400 focus:ring-red-200' : 'border-slate-300 focus:border-indigo-500 focus:ring-indigo-200'
  }`

/**
 * Salary range inputs. The range overlaps with each job's published range and
 * only compares Reliable salaries in the same currency and period; nothing is converted.
 */
export default function SalaryFields({ idPrefix, draft, currencies, periods, errors, onChange }: SalaryFieldsProps) {
  const id = (name: string) => `${idPrefix}-${name}`
  return (
    <div className="space-y-3">
      <div className="grid grid-cols-2 gap-3">
        <div>
          <label htmlFor={id('currency')} className="block text-xs font-medium text-slate-700">
            Currency
          </label>
          <select
            id={id('currency')}
            value={draft.salaryCurrency}
            onChange={(event) => onChange({ salaryCurrency: event.target.value })}
            className={fieldClass(false)}
          >
            {currencies.map((currency) => (
              <option key={currency} value={currency}>
                {currency}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor={id('period')} className="block text-xs font-medium text-slate-700">
            Pay period
          </label>
          <select
            id={id('period')}
            value={draft.salaryPeriod}
            onChange={(event) => onChange({ salaryPeriod: event.target.value as SalaryPeriod })}
            className={fieldClass(false)}
          >
            {periods.map((period) => (
              <option key={period} value={period}>
                {salaryPeriodLabel(period)}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor={id('min')} className="block text-xs font-medium text-slate-700">
            Minimum
          </label>
          <input
            id={id('min')}
            inputMode="decimal"
            value={draft.minSalary}
            placeholder="Any"
            onChange={(event) => onChange({ minSalary: event.target.value })}
            aria-invalid={errors.minSalary ? true : undefined}
            aria-describedby={errors.minSalary ? id('min-error') : undefined}
            className={fieldClass(Boolean(errors.minSalary))}
          />
        </div>
        <div>
          <label htmlFor={id('max')} className="block text-xs font-medium text-slate-700">
            Maximum
          </label>
          <input
            id={id('max')}
            inputMode="decimal"
            value={draft.maxSalary}
            placeholder="Any"
            onChange={(event) => onChange({ maxSalary: event.target.value })}
            aria-invalid={errors.maxSalary ? true : undefined}
            aria-describedby={errors.maxSalary ? id('max-error') : undefined}
            className={fieldClass(Boolean(errors.maxSalary))}
          />
        </div>
      </div>
      {errors.minSalary && (
        <p id={id('min-error')} className="text-sm text-red-700">
          Minimum: {errors.minSalary}
        </p>
      )}
      {errors.maxSalary && (
        <p id={id('max-error')} className="text-sm text-red-700">
          Maximum: {errors.maxSalary}
        </p>
      )}
      <label className="flex items-start gap-2.5 text-sm text-slate-700">
        <input
          type="checkbox"
          className="mt-0.5 h-4 w-4 rounded border-slate-300 accent-indigo-600"
          checked={draft.includeUndisclosedSalary}
          onChange={(event) => onChange({ includeUndisclosedSalary: event.target.checked })}
        />
        <span>
          Include jobs with undisclosed salary
          <span className="block text-xs text-slate-500">Applies when a minimum or maximum is set.</span>
        </span>
      </label>
      <p className="text-xs leading-5 text-slate-500">
        Matches jobs whose reliable salary range overlaps yours, in the same currency and pay period. Amounts are not
        converted.
      </p>
    </div>
  )
}
