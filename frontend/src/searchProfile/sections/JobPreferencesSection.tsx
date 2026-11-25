import FormField from '../../components/FormField'
import OptionPillGroup from '../../components/OptionPillGroup'
import SelectField from '../../components/SelectField'
import type { SalaryPeriod } from '../../types/api'
import { EMPLOYMENT_TYPE_OPTIONS, SALARY_PERIOD_OPTIONS, WORK_ARRANGEMENT_OPTIONS } from '../labels'
import { FIXED_CURRENCY } from '../model'
import SectionCard, { type SectionProps } from './SectionCard'

export default function JobPreferencesSection({ form, update, errors }: SectionProps) {
  return (
    <SectionCard
      id="sp-job-preferences"
      step={1}
      title="Job preferences"
      description="Salary expectations and the kinds of roles you want. Leave anything blank to keep it open."
    >
      <fieldset>
        <legend className="text-sm font-medium text-slate-800">
          Salary range <span className="font-normal text-slate-500">({FIXED_CURRENCY}, optional)</span>
        </legend>
        <div className="mt-2 grid gap-4 sm:grid-cols-3">
          <FormField
            id="sp-minimumSalary"
            label="Minimum"
            inputMode="decimal"
            autoComplete="off"
            placeholder="e.g. 4000"
            value={form.minimumSalary}
            onChange={(event) => update({ minimumSalary: event.target.value })}
            error={errors.minimumSalary}
          />
          <FormField
            id="sp-maximumSalary"
            label="Maximum"
            inputMode="decimal"
            autoComplete="off"
            placeholder="e.g. 7000"
            value={form.maximumSalary}
            onChange={(event) => update({ maximumSalary: event.target.value })}
            error={errors.maximumSalary}
          />
          <SelectField
            id="sp-salaryPeriod"
            label="Period"
            value={form.salaryPeriod}
            onChange={(event) => update({ salaryPeriod: event.target.value as SalaryPeriod })}
            error={errors.salaryPeriod}
          >
            {SALARY_PERIOD_OPTIONS.map((option) => (
              <option key={option.value} value={option.value}>
                {option.label}
              </option>
            ))}
          </SelectField>
        </div>
      </fieldset>

      <OptionPillGroup
        id="sp-employmentTypes"
        legend="Employment types"
        hint={
          form.employmentTypes.length === 0
            ? 'No restriction: all employment types are considered.'
            : 'A job matching any selected type qualifies.'
        }
        options={EMPLOYMENT_TYPE_OPTIONS}
        selected={form.employmentTypes}
        onChange={(employmentTypes) => update({ employmentTypes })}
        error={errors.employmentTypes}
      />

      <OptionPillGroup
        id="sp-workArrangements"
        legend="Work arrangements"
        hint={
          form.workArrangements.length === 0
            ? 'No restriction: all work arrangements are considered.'
            : 'A job matching any selected arrangement qualifies.'
        }
        options={WORK_ARRANGEMENT_OPTIONS}
        selected={form.workArrangements}
        onChange={(workArrangements) => update({ workArrangements })}
        error={errors.workArrangements}
      />
    </SectionCard>
  )
}
