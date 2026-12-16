import { describe, expect, it } from 'vitest'
import { filterLabels, formatSalaryRange, salarySummary, sourceNameLookup } from './format'
import {
  activeFilters,
  defaultQuery,
  parseQuery,
  resetCriteria,
  toSearchParams,
  validateCriteria,
  withCriteria,
  type JobQuery,
} from './query'

const query = (patch: Partial<JobQuery> = {}): JobQuery => ({ ...defaultQuery(), ...patch })
const serialize = (patch: Partial<JobQuery>) => toSearchParams(query(patch)).toString()

describe('toSearchParams', () => {
  it('omits blank values and backend defaults', () => {
    expect(serialize({})).toBe('')
    expect(serialize({ q: '   ', availability: ['Candidate', 'Active'], sort: 'latest', page: 1, pageSize: 20 })).toBe('')
  })

  it('percent-encodes technical keywords instead of concatenating raw text', () => {
    expect(serialize({ q: 'C#' })).toBe('q=C%23')
    expect(serialize({ q: 'C++' })).toBe('q=C%2B%2B')
    expect(serialize({ q: '.NET & ASP.NET' })).toBe('q=.NET+%26+ASP.NET')
    expect(new URLSearchParams(serialize({ q: 'C++ / C#' })).get('q')).toBe('C++ / C#')
  })

  it('uses the exact API keys, CSV lists and a fixed order', () => {
    expect(
      serialize({
        q: 'developer',
        location: 'Kuala Lumpur',
        employmentType: ['FullTime', 'Contract'],
        source: ['hiredly'],
        availability: ['Active', 'Stale'],
        minSalary: '4000',
        salaryPeriod: 'Annual',
        includeUndisclosedSalary: true,
        sort: 'salaryHighToLow',
        page: 3,
        pageSize: 50,
      }),
    ).toBe(
      'q=developer&location=Kuala+Lumpur&employmentType=FullTime%2CContract&source=hiredly&availability=Active%2CStale' +
        '&minSalary=4000&salaryPeriod=Annual&includeUndisclosedSalary=true&sort=salaryHighToLow&page=3&pageSize=50',
    )
  })
})

describe('parseQuery', () => {
  it('round-trips through the URL', () => {
    const original = query({
      q: 'C#',
      company: 'Acme',
      workArrangement: ['Hybrid', 'Remote'],
      availability: ['Closed'],
      publishedFrom: '2026-12-01',
      publishedTo: '2026-12-10',
      hasApplicationUrl: 'true',
      salaryQuality: ['Reliable'],
      maxSalary: '9000.50',
      salaryCurrency: 'SGD',
      page: 2,
    })
    expect(parseQuery(toSearchParams(original))).toEqual(original)
  })

  it('falls back to defaults for missing or malformed paging and availability', () => {
    const parsed = parseQuery(new URLSearchParams('page=0&pageSize=abc&availability=,&hasApplicationUrl=yes'))
    expect(parsed.page).toBe(1)
    expect(parsed.pageSize).toBe(20)
    expect(parsed.availability).toEqual(['Active', 'Candidate'])
    expect(parsed.hasApplicationUrl).toBe('')
  })

  it('keeps one value per key and drops duplicates inside a list', () => {
    const parsed = parseQuery(new URLSearchParams('source=hiredly,hiredly, ricebowl&source=maukerja&unknown=1'))
    expect(parsed.source).toEqual(['hiredly', 'ricebowl'])
    expect(toSearchParams(parsed).toString()).toBe('source=hiredly%2Cricebowl')
  })
})

describe('criteria changes', () => {
  it('returns to page 1 when criteria change and keeps sort and page size on reset', () => {
    expect(withCriteria(query({ page: 4 }), { q: 'x' }).page).toBe(1)
    const reset = resetCriteria(query({ q: 'x', source: ['hiredly'], sort: 'recentlyVerified', pageSize: 50, page: 3 }))
    expect(reset).toEqual(query({ sort: 'recentlyVerified', pageSize: 50 }))
  })
})

describe('validateCriteria', () => {
  const base = { q: '', location: '', company: '', minSalary: '', maxSalary: '', publishedFrom: '', publishedTo: '' }

  it('accepts amounts with up to two decimals and rejects others', () => {
    expect(validateCriteria({ ...base, minSalary: '4000.50', maxSalary: '9999999999.99' })).toEqual({})
    expect(validateCriteria({ ...base, minSalary: '1.234' }).minSalary).toBeTruthy()
    expect(validateCriteria({ ...base, minSalary: '-5' }).minSalary).toBeTruthy()
    expect(validateCriteria({ ...base, maxSalary: '1e5' }).maxSalary).toBeTruthy()
  })

  it('rejects contradictory ranges', () => {
    expect(validateCriteria({ ...base, minSalary: '6000', maxSalary: '4000' }).maxSalary).toMatch(/at least the minimum/)
    expect(validateCriteria({ ...base, publishedFrom: '2026-12-10', publishedTo: '2026-12-01' }).publishedTo).toMatch(/on or after/)
  })

  it('limits text length and control characters', () => {
    expect(validateCriteria({ ...base, q: 'a'.repeat(201) }).q).toBeTruthy()
    expect(validateCriteria({ ...base, company: 'a\u0007b' }).company).toBeTruthy()
    expect(validateCriteria({ ...base, q: 'C# / C++ / .NET' })).toEqual({})
  })
})

describe('activeFilters', () => {
  const labels = filterLabels(sourceNameLookup({ sources: [{ code: 'hiredly', name: 'Hiredly' }] } as never))

  it('lists each value and removes one without touching the others', () => {
    const current = query({ q: 'C#', source: ['hiredly', 'ricebowl'], employmentType: ['FullTime'], page: 3 })
    const filters = activeFilters(current, labels)
    expect(filters.map((filter) => filter.label)).toEqual(['“C#”', 'Full-time', 'Hiredly', 'Ricebowl'])

    const next = filters.find((filter) => filter.key === 'source:hiredly')!.remove(current)
    expect(next.source).toEqual(['ricebowl'])
    expect(next.q).toBe('C#')
    expect(next.page).toBe(1)
  })

  it('shows availability only when it differs from the default, and never empties it', () => {
    expect(activeFilters(query(), labels)).toEqual([])
    const current = query({ availability: ['Stale'] })
    const [chip] = activeFilters(current, labels)
    expect(chip.label).toBe('Status: Stale')
    expect(chip.remove(current).availability).toEqual(['Active', 'Candidate'])
  })

  it('summarizes and clears the salary range with its currency and period', () => {
    const current = query({ minSalary: '4000', maxSalary: '6000', salaryCurrency: 'USD', salaryPeriod: 'Annual' })
    const [chip] = activeFilters(current, labels)
    expect(chip.label).toBe('USD 4,000 – 6,000 / year')
    expect(chip.remove(current)).toMatchObject({ minSalary: '', maxSalary: '', salaryCurrency: 'MYR', salaryPeriod: 'Monthly' })
  })
})

describe('salary formatting', () => {
  const salary = {
    minimum: 4000,
    maximum: 5000,
    currency: 'MYR',
    period: 'Monthly' as const,
    quality: 'Reliable' as const,
    originalText: 'RM 4000 - 5000 monthly',
    reasons: [],
  }

  it('formats ranges without converting', () => {
    expect(formatSalaryRange({ ...salary, period: 'Hourly', minimum: 25, maximum: 25 })).toBe('MYR 25 / hour')
    expect(formatSalaryRange({ ...salary, period: 'Annual', minimum: null, maximum: 60000 })).toBe('Up to MYR 60,000 / year')
    expect(formatSalaryRange(salary)).toBe('MYR 4,000 – 5,000 / month')
    expect(formatSalaryRange({ ...salary, maximum: null })).toBe('From MYR 4,000 / month')
    expect(formatSalaryRange({ ...salary, minimum: null, currency: null, period: null })).toBe('Up to 5,000')
  })

  it('falls back to the published text and labels undisclosed salaries', () => {
    expect(salarySummary({ ...salary, minimum: null, maximum: null, quality: 'Unknown' })).toBe('RM 4000 - 5000 monthly')
    expect(salarySummary({ ...salary, quality: 'NotDisclosed', minimum: null, maximum: null, originalText: null })).toBe(
      'Salary not disclosed',
    )
  })
})
