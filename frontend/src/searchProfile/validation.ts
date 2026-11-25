import {
  FIELD_OF_STUDY_MAX_LENGTH,
  LOCATION_PART_MAX_LENGTH,
  MAX_EXPERIENCE_YEARS,
  MAX_SALARY,
  type SearchProfileForm,
} from './model'

/**
 * Form error keys. Scalar fields use their form field name; a location row uses
 * `location:<key>`; collection-level errors use the collection name.
 */
export type FormErrors = Record<string, string>

const SALARY_PATTERN = /^\d+(\.\d{1,2})?$/
const EXPERIENCE_PATTERN = /^\d+(\.\d)?$/

function validateSalary(value: string): string | null {
  const trimmed = value.trim()
  if (trimmed === '') return null
  if (!SALARY_PATTERN.test(trimmed)) return 'Enter a positive amount with up to 2 decimal places.'
  if (Number(trimmed) > MAX_SALARY) return 'Enter a smaller amount.'
  return null
}

/** Client-side checks mirroring the backend validator. The backend remains authoritative. */
export function validateForm(form: SearchProfileForm): FormErrors {
  const errors: FormErrors = {}

  const minError = validateSalary(form.minimumSalary)
  const maxError = validateSalary(form.maximumSalary)
  if (minError) errors.minimumSalary = minError
  if (maxError) errors.maximumSalary = maxError
  if (!minError && !maxError && form.minimumSalary.trim() !== '' && form.maximumSalary.trim() !== '') {
    if (Number(form.minimumSalary) > Number(form.maximumSalary)) {
      errors.maximumSalary = 'Maximum salary must be at least the minimum salary.'
    }
  }

  const years = form.yearsOfExperience.trim()
  if (years !== '' && (!EXPERIENCE_PATTERN.test(years) || Number(years) > MAX_EXPERIENCE_YEARS)) {
    errors.yearsOfExperience = `Enter a number from 0 to ${MAX_EXPERIENCE_YEARS}, with up to 1 decimal place.`
  }

  if (form.fieldOfStudy.trim().length > FIELD_OF_STUDY_MAX_LENGTH) {
    errors.fieldOfStudy = `Field of study cannot exceed ${FIELD_OF_STUDY_MAX_LENGTH} characters.`
  }

  const seen = new Set<string>()
  for (const location of form.locations) {
    const state = location.state.trim()
    const city = location.city.trim()
    const errorKey = `location:${location.key}`
    if (state === '' && city === '') {
      errors[errorKey] = 'Enter a state or a city.'
    } else if (state.length > LOCATION_PART_MAX_LENGTH || city.length > LOCATION_PART_MAX_LENGTH) {
      errors[errorKey] = `State and city cannot exceed ${LOCATION_PART_MAX_LENGTH} characters.`
    } else {
      const identity = `${location.countryCode}|${state}|${city}`.toLowerCase()
      if (seen.has(identity)) errors[errorKey] = 'This location is already in your list.'
      seen.add(identity)
    }
  }

  return errors
}

// Backend Validation Problem Details keys -> form error keys.
const SERVER_KEY_MAP: Record<string, string> = {
  'jobPreferences.minimumSalary': 'minimumSalary',
  'jobPreferences.maximumSalary': 'maximumSalary',
  'jobPreferences.salaryPeriod': 'salaryPeriod',
  'jobPreferences.employmentTypes': 'employmentTypes',
  'jobPreferences.workArrangements': 'workArrangements',
  'professionalBackground.highestEducation': 'highestEducation',
  'professionalBackground.fieldOfStudy': 'fieldOfStudy',
  'professionalBackground.yearsOfExperience': 'yearsOfExperience',
  'professionalBackground.skills': 'skills',
  keywords: 'keywords',
  locations: 'locations',
}

/** Splits server validation errors into field errors and messages without a matching field. */
export function mapServerErrors(serverErrors: Record<string, string[]>): { fields: FormErrors; general: string[] } {
  const fields: FormErrors = {}
  const general: string[] = []
  for (const [serverKey, messages] of Object.entries(serverErrors)) {
    const formKey = SERVER_KEY_MAP[serverKey]
    if (formKey && messages.length > 0) fields[formKey] = messages.join(' ')
    else general.push(...messages)
  }
  return { fields, general }
}

/** Element id that should receive focus for an error key. */
export function focusTargetFor(errorKey: string): string {
  if (errorKey.startsWith('location:')) return `sp-location-${errorKey.slice('location:'.length)}-state`
  if (errorKey === 'keywords') return 'sp-includeKeywords'
  if (errorKey === 'locations') return 'sp-add-location'
  return `sp-${errorKey}`
}

/** The first error key in on-page order. */
export function firstErrorKey(errors: FormErrors, locationKeys: string[]): string | undefined {
  const order = [
    'minimumSalary',
    'maximumSalary',
    'salaryPeriod',
    'employmentTypes',
    'workArrangements',
    'keywords',
    'locations',
    ...locationKeys.map((key) => `location:${key}`),
    'highestEducation',
    'fieldOfStudy',
    'yearsOfExperience',
    'skills',
  ]
  return order.find((key) => errors[key])
}
