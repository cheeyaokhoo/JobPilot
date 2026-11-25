import ChipInput from '../../components/ChipInput'
import FormField from '../../components/FormField'
import SelectField from '../../components/SelectField'
import type { HighestEducation } from '../../types/api'
import { EDUCATION_OPTIONS } from '../labels'
import { FIELD_OF_STUDY_MAX_LENGTH, MAX_EXPERIENCE_YEARS, SKILL_MAX_LENGTH } from '../model'
import SectionCard, { type SectionProps } from './SectionCard'

export default function BackgroundSection({ form, update, errors }: SectionProps) {
  return (
    <SectionCard
      id="sp-background"
      step={4}
      title="Professional background"
      description="Your education, experience and skills."
    >
      <div className="grid gap-4 sm:grid-cols-2">
        <SelectField
          id="sp-highestEducation"
          label="Highest education"
          value={form.highestEducation}
          onChange={(event) => update({ highestEducation: event.target.value as HighestEducation | '' })}
          error={errors.highestEducation}
        >
          <option value="">Not specified</option>
          {EDUCATION_OPTIONS.map((option) => (
            <option key={option.value} value={option.value}>
              {option.label}
            </option>
          ))}
        </SelectField>
        <FormField
          id="sp-yearsOfExperience"
          label="Years of experience"
          inputMode="decimal"
          autoComplete="off"
          placeholder="e.g. 3.5"
          hint={`0 to ${MAX_EXPERIENCE_YEARS}, decimals allowed.`}
          value={form.yearsOfExperience}
          onChange={(event) => update({ yearsOfExperience: event.target.value })}
          error={errors.yearsOfExperience}
        />
      </div>
      <FormField
        id="sp-fieldOfStudy"
        label="Field of study (optional)"
        autoComplete="off"
        maxLength={FIELD_OF_STUDY_MAX_LENGTH}
        placeholder="e.g. Computer Science"
        value={form.fieldOfStudy}
        onChange={(event) => update({ fieldOfStudy: event.target.value })}
        error={errors.fieldOfStudy}
      />
      <ChipInput
        id="sp-skills"
        label="Skills"
        placeholder="e.g. SQL"
        hint="Press Enter or comma to add each skill."
        values={form.skills}
        onChange={(skills) => update({ skills })}
        maxLength={SKILL_MAX_LENGTH}
        error={errors.skills}
      />
    </SectionCard>
  )
}
