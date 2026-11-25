import ChipInput from '../../components/ChipInput'
import { KEYWORD_MAX_LENGTH } from '../model'
import SectionCard, { type SectionProps } from './SectionCard'

const conflictWith = (list: string[], listName: string) => (value: string) =>
  list.some((existing) => existing.toLowerCase() === value.toLowerCase())
    ? `"${value}" is already an ${listName} keyword.`
    : null

export default function KeywordsSection({ form, update, errors }: SectionProps) {
  return (
    <SectionCard
      id="sp-keywords"
      step={2}
      title="Keywords"
      description="Exclude keywords take priority: a job containing any of them is rejected, even if it matches an include keyword."
    >
      {errors.keywords && (
        <p className="text-sm text-red-700" id="sp-keywords-error">
          {errors.keywords}
        </p>
      )}
      <ChipInput
        id="sp-includeKeywords"
        label="Include keywords"
        placeholder="e.g. Backend Developer"
        hint={
          form.includeKeywords.length === 0
            ? 'No restriction: jobs are not filtered by include keywords.'
            : 'A job matching any of these keywords qualifies.'
        }
        values={form.includeKeywords}
        onChange={(includeKeywords) => update({ includeKeywords })}
        maxLength={KEYWORD_MAX_LENGTH}
        tone="include"
        checkConflict={conflictWith(form.excludeKeywords, 'exclude')}
      />
      <ChipInput
        id="sp-excludeKeywords"
        label="Exclude keywords"
        placeholder="e.g. Commission-based"
        hint="A job containing any of these keywords is rejected."
        values={form.excludeKeywords}
        onChange={(excludeKeywords) => update({ excludeKeywords })}
        maxLength={KEYWORD_MAX_LENGTH}
        tone="exclude"
        checkConflict={conflictWith(form.includeKeywords, 'include')}
      />
    </SectionCard>
  )
}
