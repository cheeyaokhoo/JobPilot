import type {
  EmploymentType,
  HighestEducation,
  SalaryPeriod,
  SearchProfile,
  SearchProfileRequest,
  WorkArrangement,
} from '../types/api'

// Phase 2E.2 product decisions: the UI always uses MYR and Malaysian locations.
export const FIXED_CURRENCY = 'MYR'
export const DEFAULT_COUNTRY_CODE = 'MY'

// Limits mirror the backend validator and database precision.
export const KEYWORD_MAX_LENGTH = 100
export const SKILL_MAX_LENGTH = 80
export const FIELD_OF_STUDY_MAX_LENGTH = 120
export const LOCATION_PART_MAX_LENGTH = 120
export const MAX_SALARY = 9_999_999_999.99 // decimal(12,2)
export const MAX_EXPERIENCE_YEARS = 60

export interface LocationDraft {
  /** Client-only key for list rendering and error targeting. Never sent. */
  key: string
  countryCode: string
  state: string
  city: string
}

/** Editable form state. Numeric fields stay as strings so partial input survives typing. */
export interface SearchProfileForm {
  isEnabled: boolean
  minimumSalary: string
  maximumSalary: string
  salaryPeriod: SalaryPeriod
  employmentTypes: EmploymentType[]
  workArrangements: WorkArrangement[]
  includeKeywords: string[]
  excludeKeywords: string[]
  locations: LocationDraft[]
  highestEducation: HighestEducation | ''
  fieldOfStudy: string
  yearsOfExperience: string
  skills: string[]
}

let locationKeySeed = 0
export function newLocationKey(): string {
  locationKeySeed += 1
  return `loc-${locationKeySeed}`
}

export function emptyLocation(): LocationDraft {
  return { key: newLocationKey(), countryCode: DEFAULT_COUNTRY_CODE, state: '', city: '' }
}

/** Defaults for a user without a profile, matching backend defaults (enabled, MYR, Monthly). */
export function defaultForm(): SearchProfileForm {
  return {
    isEnabled: true,
    minimumSalary: '',
    maximumSalary: '',
    salaryPeriod: 'Monthly',
    employmentTypes: [],
    workArrangements: [],
    includeKeywords: [],
    excludeKeywords: [],
    locations: [],
    highestEducation: '',
    fieldOfStudy: '',
    yearsOfExperience: '',
    skills: [],
  }
}

const numberToDraft = (value: number | null) => (value === null || value === undefined ? '' : String(value))

/** Maps the flat GET/PUT response to the editable form. */
export function responseToForm(profile: SearchProfile): SearchProfileForm {
  return {
    isEnabled: profile.isEnabled,
    minimumSalary: numberToDraft(profile.minimumSalary),
    maximumSalary: numberToDraft(profile.maximumSalary),
    salaryPeriod: profile.salaryPeriod,
    employmentTypes: [...profile.employmentTypes],
    workArrangements: [...profile.workArrangements],
    includeKeywords: profile.keywords.filter((k) => k.type === 'Include').map((k) => k.keyword),
    excludeKeywords: profile.keywords.filter((k) => k.type === 'Exclude').map((k) => k.keyword),
    locations: profile.locations.map((location) => ({
      key: newLocationKey(),
      countryCode: location.countryCode,
      state: location.state ?? '',
      city: location.city ?? '',
    })),
    highestEducation: profile.highestEducation ?? '',
    fieldOfStudy: profile.fieldOfStudy ?? '',
    yearsOfExperience: numberToDraft(profile.yearsOfExperience),
    skills: [...profile.skills],
  }
}

const draftToNumber = (value: string) => (value.trim() === '' ? null : Number(value.trim()))
const draftToText = (value: string) => (value.trim() === '' ? null : value.trim())

/** Maps a validated form to the complete nested PUT body. No ownership identifiers are included. */
export function formToRequest(form: SearchProfileForm): SearchProfileRequest {
  return {
    isEnabled: form.isEnabled,
    jobPreferences: {
      minimumSalary: draftToNumber(form.minimumSalary),
      maximumSalary: draftToNumber(form.maximumSalary),
      salaryCurrency: FIXED_CURRENCY,
      salaryPeriod: form.salaryPeriod,
      employmentTypes: [...form.employmentTypes],
      workArrangements: [...form.workArrangements],
    },
    keywords: [
      ...form.includeKeywords.map((keyword) => ({ keyword, type: 'Include' as const })),
      ...form.excludeKeywords.map((keyword) => ({ keyword, type: 'Exclude' as const })),
    ],
    locations: form.locations.map((location) => ({
      // Existing non-MY locations (only possible via the API) are preserved, not rewritten.
      countryCode: location.countryCode,
      state: draftToText(location.state),
      city: draftToText(location.city),
    })),
    professionalBackground: {
      highestEducation: form.highestEducation === '' ? null : form.highestEducation,
      fieldOfStudy: draftToText(form.fieldOfStudy),
      yearsOfExperience: draftToNumber(form.yearsOfExperience),
      skills: [...form.skills],
    },
  }
}

/** True when two forms hold the same values (ignores client-only location keys). */
export function sameForm(a: SearchProfileForm, b: SearchProfileForm): boolean {
  const comparable = (form: SearchProfileForm) =>
    JSON.stringify({ ...form, locations: form.locations.map(({ key: _key, ...rest }) => rest) })
  return comparable(a) === comparable(b)
}
