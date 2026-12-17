import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { csrf, currentUser, json, mockFetch, never, problem, type Handler } from '../test/fetchMock'
import type { SearchProfile } from '../types/api'
import { digestLanding } from '../test/digestFixtures'
import App from './App'

const PROFILE = '/api/v1/search-profile'
const GET_PROFILE = `GET ${PROFILE}`
const PUT_PROFILE = `PUT ${PROFILE}`

const notFound = () => problem(404, { title: 'Search profile not found.', code: 'SEARCH_PROFILE_NOT_FOUND' })

function savedProfile(overrides: Partial<SearchProfile> = {}): SearchProfile {
  return {
    id: 'profile-1',
    isEnabled: true,
    minimumSalary: 4000,
    maximumSalary: null,
    salaryCurrency: 'MYR',
    salaryPeriod: 'Monthly',
    highestEducation: 'Bachelor',
    fieldOfStudy: null,
    yearsOfExperience: 3,
    createdAt: '2026-11-20T10:00:00Z',
    updatedAt: '2026-11-21T10:00:00Z',
    keywords: [{ keyword: 'C#', type: 'Include' }],
    locations: [{ countryCode: 'MY', state: 'Selangor', city: null }],
    skills: ['SQL'],
    employmentTypes: ['FullTime'],
    workArrangements: [],
    ...overrides,
  }
}

function routes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, currentUser),
    'GET /api/v1/security/csrf-token': csrf('user-token'),
    // The status card is on the Daily Digest page; its other requests stay pending.
    ...digestLanding,
    ...overrides,
  })
}

function renderAt(path: string) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <App />
    </MemoryRouter>,
  )
}

const textbox = (name: string) => screen.getByRole('textbox', { name })
// The State input has Malaysian suggestions (datalist), so its role is combobox.
const stateInput = () => screen.getByRole('combobox', { name: 'State' })

function addChip(name: string, value: string) {
  fireEvent.change(textbox(name), { target: { value } })
  fireEvent.keyDown(textbox(name), { key: 'Enter' })
}

async function openEditor() {
  renderAt('/search-profile')
  await screen.findByRole('switch', { name: 'Use this profile for job recommendations' })
}

describe('Daily Digest Search Profile status card', () => {
  it('shows Not configured with a create link when no profile exists', async () => {
    routes({ [GET_PROFILE]: notFound })
    renderAt('/daily-digest')

    const card = await screen.findByRole('region', { name: 'Search profile' })
    expect(await within(card).findByText('Not configured')).toBeTruthy()
    expect(within(card).getByText(/Set up your search profile/)).toBeTruthy()

    fireEvent.click(within(card).getByRole('link', { name: 'Create profile' }))
    expect(await screen.findByRole('heading', { name: 'Search profile', level: 1 })).toBeTruthy()
    expect(await screen.findByRole('button', { name: 'Create profile' })).toBeTruthy()
  })

  it('shows Enabled or Disabled from the saved profile without listing its fields', async () => {
    routes({ [GET_PROFILE]: () => json(200, savedProfile({ isEnabled: true })) })
    const { unmount } = renderAt('/daily-digest')
    let card = await screen.findByRole('region', { name: 'Search profile' })
    expect(await within(card).findByText('Enabled')).toBeTruthy()
    expect(within(card).getByRole('link', { name: 'Edit profile' }).getAttribute('href')).toBe('/search-profile')
    expect(within(card).queryByText('C#')).toBeNull()
    unmount()

    routes({ [GET_PROFILE]: () => json(200, savedProfile({ isEnabled: false })) })
    renderAt('/daily-digest')
    card = await screen.findByRole('region', { name: 'Search profile' })
    expect(await within(card).findByText('Disabled')).toBeTruthy()
    expect(within(card).getByText(/excluded from job recommendations/)).toBeTruthy()
  })

  it('shows an unavailable message with Retry when the status cannot be loaded', async () => {
    const mock = routes({
      [GET_PROFILE]: [() => problem(500, { title: 'Server error' }), notFound],
    })
    renderAt('/daily-digest')

    const card = await screen.findByRole('region', { name: 'Search profile' })
    expect(await within(card).findByText('Search profile status is unavailable.')).toBeTruthy()
    fireEvent.click(within(card).getByRole('button', { name: 'Retry' }))
    expect(await within(card).findByText('Not configured')).toBeTruthy()
    expect(mock.callsTo('GET', PROFILE)).toHaveLength(2)
  })

  it('adds a Search profile link to the main navigation', async () => {
    routes({ [GET_PROFILE]: never })
    renderAt('/daily-digest')
    const nav = await screen.findByRole('navigation', { name: 'Main' })
    expect(within(nav).getByRole('link', { name: 'Search profile' }).getAttribute('href')).toBe('/search-profile')
  })
})

describe('Search Profile page', () => {
  it('creates a profile from defaults and submits the complete payload with CSRF and no UserId', async () => {
    const mock = routes({
      [GET_PROFILE]: notFound,
      [PUT_PROFILE]: () => json(201, savedProfile()),
    })
    await openEditor()

    expect(screen.getByText(/haven't set up a search profile yet/)).toBeTruthy()
    expect(screen.getByRole('switch', { name: 'Use this profile for job recommendations' }).getAttribute('aria-checked')).toBe(
      'true',
    )

    fireEvent.change(textbox('Minimum'), { target: { value: '4000' } })
    fireEvent.click(screen.getByRole('checkbox', { name: 'Full-time' }))
    addChip('Include keywords', ' C# ')
    addChip('Exclude keywords', 'Sales')
    fireEvent.click(screen.getByRole('button', { name: 'Add location' }))
    fireEvent.change(stateInput(), { target: { value: 'Selangor' } })
    addChip('Skills', 'SQL')

    fireEvent.click(screen.getByRole('button', { name: 'Create profile' }))

    expect(await screen.findByText('Your search profile was created.')).toBeTruthy()
    const [put] = mock.callsTo('PUT', PROFILE)
    expect(put.headers['X-XSRF-TOKEN']).toBe('user-token')
    expect(put.credentials).toBe('include')
    expect(put.body).toEqual({
      isEnabled: true,
      jobPreferences: {
        minimumSalary: 4000,
        maximumSalary: null,
        salaryCurrency: 'MYR',
        salaryPeriod: 'Monthly',
        employmentTypes: ['FullTime'],
        workArrangements: [],
      },
      keywords: [
        { keyword: 'C#', type: 'Include' },
        { keyword: 'Sales', type: 'Exclude' },
      ],
      locations: [{ countryCode: 'MY', state: 'Selangor', city: null }],
      professionalBackground: { highestEducation: null, fieldOfStudy: null, yearsOfExperience: null, skills: ['SQL'] },
    })
    expect(JSON.stringify(put.body)).not.toMatch(/userId/i)
    expect(screen.getByRole('button', { name: 'Save changes' })).toHaveProperty('disabled', true)
  })

  it('loads an existing profile, enables Save only after a change, and can discard edits', async () => {
    routes({ [GET_PROFILE]: () => json(200, savedProfile()) })
    await openEditor()

    expect((textbox('Minimum') as HTMLInputElement).value).toBe('4000')
    expect(screen.getByRole('button', { name: 'Remove C#' })).toBeTruthy()
    expect((stateInput() as HTMLInputElement).value).toBe('Selangor')
    expect(screen.getByText('Malaysia')).toBeTruthy()
    const save = screen.getByRole('button', { name: 'Save changes' })
    expect(save).toHaveProperty('disabled', true)

    fireEvent.click(screen.getByRole('switch', { name: 'Use this profile for job recommendations' }))
    expect(screen.getByText(/excluded from future job recommendations/)).toBeTruthy()
    expect(save).toHaveProperty('disabled', false)
    expect(screen.getByText('You have unsaved changes.')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Discard' }))
    expect(screen.getByRole('switch', { name: 'Use this profile for job recommendations' }).getAttribute('aria-checked')).toBe(
      'true',
    )
    expect(save).toHaveProperty('disabled', true)
  })

  it('blocks a keyword that is already in the other list', async () => {
    routes({ [GET_PROFILE]: () => json(200, savedProfile()) })
    await openEditor()

    addChip('Exclude keywords', 'c#')

    expect(screen.getByText('"c#" is already an include keyword.')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Remove c#' })).toBeNull()
  })

  it('splits pasted or typed comma-separated entries into separate chips', async () => {
    routes({ [GET_PROFILE]: () => json(200, savedProfile()) })
    await openEditor()

    fireEvent.change(textbox('Skills'), { target: { value: 'React, Unity,  , sql, Blen' } })

    expect(screen.getByRole('button', { name: 'Remove React' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Remove Unity' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Remove React, Unity' })).toBeNull()
    // "sql" duplicates the saved "SQL" skill, so it stays in the input with an error.
    expect((textbox('Skills') as HTMLInputElement).value).toBe('sql, Blen')
    expect(screen.getByText('"sql" is already in this list.')).toBeTruthy()
  })

  it('does not save a location without a state or city and focuses it', async () => {
    const mock = routes({ [GET_PROFILE]: notFound })
    await openEditor()

    fireEvent.click(screen.getByRole('button', { name: 'Add location' }))
    fireEvent.click(screen.getByRole('button', { name: 'Create profile' }))

    expect(await screen.findByText('Enter a state or a city.')).toBeTruthy()
    expect(screen.getByRole('alert').textContent).toContain('Please fix the highlighted field')
    await waitFor(() => expect(document.activeElement).toBe(stateInput()))
    expect(mock.callsTo('PUT', PROFILE)).toHaveLength(0)
  })

  it('does not save when the minimum salary exceeds the maximum', async () => {
    const mock = routes({ [GET_PROFILE]: notFound })
    await openEditor()

    fireEvent.change(textbox('Minimum'), { target: { value: '8000' } })
    fireEvent.change(textbox('Maximum'), { target: { value: '5000' } })
    fireEvent.click(screen.getByRole('button', { name: 'Create profile' }))

    expect(await screen.findByText('Maximum salary must be at least the minimum salary.')).toBeTruthy()
    expect(mock.callsTo('PUT', PROFILE)).toHaveLength(0)
  })

  it('synchronizes reload protection with the visible SearchProfile result', async () => {
    routes({ [GET_PROFILE]: () => json(200, savedProfile()), [PUT_PROFILE]: () => json(200, savedProfile()) })
    await openEditor()
    fireEvent.change(textbox('Minimum'), { target: { value: '5000' } })
    const unloadAllowed: boolean[] = []
    const observer = new MutationObserver(() => {
      if (!unloadAllowed.length && screen.queryByText('Your search profile was saved.'))
        unloadAllowed.push(window.dispatchEvent(new Event('beforeunload', { cancelable: true })))
    })
    observer.observe(document.body, { childList: true, subtree: true, characterData: true })
    try {
      fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
      await screen.findByText('Your search profile was saved.')
      expect(unloadAllowed).toEqual([true])
    } finally {
      observer.disconnect()
    }
  })

  it('shows backend validation errors on the matching fields', async () => {
    routes({
      [GET_PROFILE]: () => json(200, savedProfile()),
      [PUT_PROFILE]: () =>
        problem(400, {
          title: 'One or more validation errors occurred.',
          errors: { 'professionalBackground.yearsOfExperience': ['Experience must be between 0 and 60.'] },
        }),
    })
    await openEditor()

    fireEvent.change(textbox('Years of experience'), { target: { value: '5' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText('Experience must be between 0 and 60.')).toBeTruthy()
    expect(textbox('Years of experience').getAttribute('aria-invalid')).toBe('true')
  })

  it('reloads the saved profile after a conflict and keeps the unsaved edits', async () => {
    const mock = routes({
      [GET_PROFILE]: [() => json(200, savedProfile()), () => json(200, savedProfile({ updatedAt: '2026-11-22T10:00:00Z' }))],
      [PUT_PROFILE]: () => problem(409, { title: 'A Search Profile conflict occurred.', code: 'SEARCH_PROFILE_CONFLICT' }),
    })
    await openEditor()

    fireEvent.change(textbox('Minimum'), { target: { value: '5000' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText(/Your profile was changed elsewhere/)).toBeTruthy()
    expect(mock.callsTo('GET', PROFILE)).toHaveLength(2)
    expect((textbox('Minimum') as HTMLInputElement).value).toBe('5000')
    expect(screen.getByText('You have unsaved changes.')).toBeTruthy()
  })

  it('shows an error with Retry instead of the form when the profile cannot be loaded', async () => {
    routes({ [GET_PROFILE]: [() => problem(500, { title: 'Server error' }), notFound] })
    renderAt('/search-profile')

    expect(await screen.findByText('Your search profile could not be loaded.')).toBeTruthy()
    expect(screen.queryByRole('switch')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByRole('button', { name: 'Create profile' })).toBeTruthy()
  })
})
