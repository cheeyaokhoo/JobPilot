import { describe, expect, it } from 'vitest'
import type { SearchProfile } from '../types/api'
import { defaultForm, emptyLocation, formToRequest, responseToForm, sameForm } from './model'
import { firstErrorKey, focusTargetFor, mapServerErrors, validateForm } from './validation'

const profile: SearchProfile = {
  id: 'p-1',
  isEnabled: false,
  minimumSalary: 4000,
  maximumSalary: 7000.5,
  salaryCurrency: 'MYR',
  salaryPeriod: 'Annual',
  highestEducation: 'Bachelor',
  fieldOfStudy: 'Computer Science',
  yearsOfExperience: 3.5,
  createdAt: '2026-11-20T10:00:00Z',
  updatedAt: '2026-11-21T10:00:00Z',
  keywords: [
    { keyword: 'C#', type: 'Include' },
    { keyword: 'Sales', type: 'Exclude' },
    { keyword: 'ASP.NET Core', type: 'Include' },
  ],
  locations: [{ countryCode: 'MY', state: 'Selangor', city: null }],
  skills: ['SQL', 'React'],
  employmentTypes: ['FullTime', 'Contract'],
  workArrangements: ['Remote'],
}

describe('search profile mapping', () => {
  it('maps the flat response to a nested, complete PUT body without ownership fields', () => {
    const request = formToRequest(responseToForm(profile))

    expect(request).toEqual({
      isEnabled: false,
      jobPreferences: {
        minimumSalary: 4000,
        maximumSalary: 7000.5,
        salaryCurrency: 'MYR',
        salaryPeriod: 'Annual',
        employmentTypes: ['FullTime', 'Contract'],
        workArrangements: ['Remote'],
      },
      keywords: [
        { keyword: 'C#', type: 'Include' },
        { keyword: 'ASP.NET Core', type: 'Include' },
        { keyword: 'Sales', type: 'Exclude' },
      ],
      locations: [{ countryCode: 'MY', state: 'Selangor', city: null }],
      professionalBackground: {
        highestEducation: 'Bachelor',
        fieldOfStudy: 'Computer Science',
        yearsOfExperience: 3.5,
        skills: ['SQL', 'React'],
      },
    })
    expect(JSON.stringify(request)).not.toMatch(/userId|"id"|createdAt|updatedAt/i)
  })

  it('sends empty optional values as null and always uses MYR', () => {
    const request = formToRequest({ ...defaultForm(), fieldOfStudy: '   ' })

    expect(request.jobPreferences).toEqual({
      minimumSalary: null,
      maximumSalary: null,
      salaryCurrency: 'MYR',
      salaryPeriod: 'Monthly',
      employmentTypes: [],
      workArrangements: [],
    })
    expect(request.professionalBackground).toEqual({
      highestEducation: null,
      fieldOfStudy: null,
      yearsOfExperience: null,
      skills: [],
    })
    expect(request.isEnabled).toBe(true)
    expect(formToRequest(responseToForm({ ...profile, salaryCurrency: 'USD' })).jobPreferences.salaryCurrency).toBe('MYR')
  })

  it('preserves an existing non-Malaysian location instead of rewriting it', () => {
    const form = responseToForm({ ...profile, locations: [{ countryCode: 'SG', state: null, city: 'Singapore' }] })
    expect(formToRequest(form).locations).toEqual([{ countryCode: 'SG', state: null, city: 'Singapore' }])
  })

  it('treats forms as equal regardless of client-only location keys', () => {
    expect(sameForm(responseToForm(profile), responseToForm(profile))).toBe(true)
    expect(sameForm(defaultForm(), { ...defaultForm(), minimumSalary: '1' })).toBe(false)
  })
})

describe('search profile validation', () => {
  it('accepts an empty default form', () => {
    expect(validateForm(defaultForm())).toEqual({})
  })

  it('rejects invalid salaries and a minimum above the maximum', () => {
    expect(validateForm({ ...defaultForm(), minimumSalary: '-1' }).minimumSalary).toBeTruthy()
    expect(validateForm({ ...defaultForm(), minimumSalary: '10.123' }).minimumSalary).toBeTruthy()
    expect(validateForm({ ...defaultForm(), maximumSalary: '99999999999' }).maximumSalary).toBeTruthy()
    expect(validateForm({ ...defaultForm(), minimumSalary: '5000', maximumSalary: '4000' }).maximumSalary).toBe(
      'Maximum salary must be at least the minimum salary.',
    )
    expect(validateForm({ ...defaultForm(), minimumSalary: '4000', maximumSalary: '4000.50' })).toEqual({})
  })

  it('limits experience to 0-60 years with one decimal place', () => {
    expect(validateForm({ ...defaultForm(), yearsOfExperience: '60' })).toEqual({})
    expect(validateForm({ ...defaultForm(), yearsOfExperience: '0.5' })).toEqual({})
    expect(validateForm({ ...defaultForm(), yearsOfExperience: '60.5' }).yearsOfExperience).toBeTruthy()
    expect(validateForm({ ...defaultForm(), yearsOfExperience: '3.25' }).yearsOfExperience).toBeTruthy()
  })

  it('requires a state or city per location and rejects duplicates', () => {
    const blank = emptyLocation()
    const first = { ...emptyLocation(), state: 'Selangor' }
    const duplicate = { ...emptyLocation(), state: ' selangor ' }
    const errors = validateForm({ ...defaultForm(), locations: [blank, first, duplicate] })

    expect(errors[`location:${blank.key}`]).toBe('Enter a state or a city.')
    expect(errors[`location:${first.key}`]).toBeUndefined()
    expect(errors[`location:${duplicate.key}`]).toBe('This location is already in your list.')
    expect(firstErrorKey(errors, [blank.key, first.key, duplicate.key])).toBe(`location:${blank.key}`)
    expect(focusTargetFor(`location:${blank.key}`)).toBe(`sp-location-${blank.key}-state`)
  })

  it('maps backend validation keys to form fields and keeps unknown keys as general messages', () => {
    const { fields, general } = mapServerErrors({
      'jobPreferences.maximumSalary': ['Maximum salary must be at least minimum salary.'],
      keywords: ['Keywords must be unique across Include and Exclude.'],
      'professionalBackground.skills': ['Skills must be unique.'],
      request: ['Something else.'],
    })
    expect(fields).toEqual({
      maximumSalary: 'Maximum salary must be at least minimum salary.',
      keywords: 'Keywords must be unique across Include and Exclude.',
      skills: 'Skills must be unique.',
    })
    expect(general).toEqual(['Something else.'])
  })
})
