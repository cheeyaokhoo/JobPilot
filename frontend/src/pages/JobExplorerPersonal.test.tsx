import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, useLocation } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { csrf, currentUser, json, mockFetch, never, noContent, problem, type Handler } from '../test/fetchMock'
import { JOB_A, JOB_B, NEUTRAL, deferred, jobDetail, jobPage, jobSummary } from '../test/personalFixtures'
import type { JobFilterOptions } from '../types/jobs'
import App from './App'

const OPTIONS: JobFilterOptions = {
  sources: [{ code: 'hiredly', name: 'Hiredly' }],
  employmentTypes: ['FullTime', 'Unknown'],
  workArrangements: ['Unknown', 'OnSite', 'Hybrid', 'Remote'],
  availability: ['Unknown', 'Candidate', 'Active', 'Stale', 'Closed', 'Expired'],
  salaryCurrencies: ['MYR'],
  salaryPeriods: ['Monthly', 'Annual', 'Hourly'],
  salaryQualities: ['NotDisclosed', 'Unknown', 'Suspicious', 'Reliable', 'Conflicting'],
  sorts: ['latest', 'relevance'],
  defaultPageSize: 20,
  maxPageSize: 100,
}

const LIST = 'GET /api/v1/jobs'
const A = jobSummary()
const B = jobSummary({ id: JOB_B, title: 'Data Analyst' })

import { digestLanding } from '../test/digestFixtures'

function routes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, currentUser),
    'GET /api/v1/jobs/filter-options': () => json(200, OPTIONS),
    'GET /api/v1/security/csrf-token': csrf('token-1'),
    [LIST]: () => json(200, jobPage([A, B])),
    ...overrides,
  })
}

let lastLocation = ''
function LocationProbe() {
  const location = useLocation()
  lastLocation = `${location.pathname}${location.search}`
  return null
}

function renderAt(path: string) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <App />
      <LocationProbe />
    </MemoryRouter>,
  )
}

const card = async (title: string) => {
  const heading = await screen.findByRole('heading', { name: title, level: 3 })
  return within(heading.closest('li')!)
}

beforeEach(() => {
  vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
})

describe('Job Explorer personal controls', () => {
  it('saves from a card with the CSRF token, then shows the server-confirmed state', async () => {
    const api = routes({
      [LIST]: [() => json(200, jobPage([A, B])), () => json(200, jobPage([{ ...A, personal: { ...NEUTRAL, isSaved: true } }, B]))],
      [`PUT /api/v1/my-jobs/${JOB_A}/saved`]: () => noContent(),
    })
    renderAt('/jobs')
    const first = await card('Backend Engineer')
    fireEvent.click(first.getByRole('button', { name: 'Save' }))

    const notice = await screen.findByText('Saved “Backend Engineer”.')
    expect(notice.getAttribute('role')).toBe('status')
    expect(notice.closest('.fixed.pointer-events-none')).toBeTruthy()
    const saveCall = api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/saved`)
    expect(saveCall).toHaveLength(1)
    expect(saveCall[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    expect(saveCall[0].credentials).toBe('include')
    expect(saveCall[0].body).toBeUndefined()
    // No owner identifier is ever sent.
    expect(JSON.stringify(api.calls)).not.toContain(currentUser.id)

    await waitFor(() => expect(api.callsTo('GET', '/api/v1/jobs')).toHaveLength(2))
    const updated = await card('Backend Engineer')
    await waitFor(() => expect(updated.getByRole('button', { name: /Saved/ }).getAttribute('aria-pressed')).toBe('true'))
    // Both the pressed button and the Saved badge.
    expect(updated.getAllByText('Saved')).toHaveLength(2)
  })

  it('ignores a job: the server list drops it and the count comes from the server', async () => {
    routes({
      [LIST]: [() => json(200, jobPage([A, B])), () => json(200, jobPage([B]))],
      [`PUT /api/v1/my-jobs/${JOB_A}/ignored`]: () => noContent(),
    })
    renderAt('/jobs')
    fireEvent.click((await card('Backend Engineer')).getByRole('button', { name: 'Ignore' }))

    expect(await screen.findByText(/Ignored “Backend Engineer”\. Ignored jobs are hidden/)).toBeTruthy()
    expect(await screen.findByRole('heading', { name: '1 job' })).toBeTruthy()
    expect(screen.queryByRole('heading', { name: 'Backend Engineer', level: 3 })).toBeNull()
  })

  it('explains that ignoring a saved job also removes it from saved jobs', async () => {
    routes({
      [LIST]: () => json(200, jobPage([{ ...A, personal: { ...NEUTRAL, isSaved: true } }])),
      [`PUT /api/v1/my-jobs/${JOB_A}/ignored`]: () => noContent(),
    })
    renderAt('/jobs')
    fireEvent.click((await card('Backend Engineer')).getByRole('button', { name: 'Ignore' }))
    expect(await screen.findByText(/and removed it from saved jobs/)).toBeTruthy()
  })

  it('never offers Ignore for a job with an application record, including a corrected Not applied one', async () => {
    routes({
      [LIST]: () => json(200, jobPage([{ ...A, personal: { ...NEUTRAL, applicationStatus: 'NotApplied', hasApplication: true } }])),
    })
    renderAt('/jobs')
    const first = await card('Backend Engineer')
    const ignore = first.getByRole('button', { name: 'Ignore' })
    expect(ignore.hasAttribute('disabled')).toBe(true)
    expect(ignore.getAttribute('aria-describedby')).toBeTruthy()
    expect(first.getByText('Application:')).toBeTruthy()
  })

  it('reports an APPLICATION_EXISTS conflict and reloads the list', async () => {
    const api = routes({
      [`PUT /api/v1/my-jobs/${JOB_A}/ignored`]: () =>
        problem(409, { title: 'A tracked application cannot be ignored.', code: 'APPLICATION_EXISTS' }),
    })
    renderAt('/jobs')
    fireEvent.click((await card('Backend Engineer')).getByRole('button', { name: 'Ignore' }))
    expect(await screen.findByText(/has an application record, so it cannot be ignored/)).toBeTruthy()
    await waitFor(() => expect(api.callsTo('GET', '/api/v1/jobs')).toHaveLength(2))
  })

  it('sends one request however often a pending action is clicked, and recovers after a failure', async () => {
    const pending = deferred()
    const api = routes({ [`PUT /api/v1/my-jobs/${JOB_A}/saved`]: [() => pending.promise, () => json(500, {})] })
    renderAt('/jobs')
    const first = await card('Backend Engineer')
    const save = first.getByRole('button', { name: 'Save' })
    fireEvent.click(save)
    fireEvent.click(save)
    fireEvent.click(save)
    await waitFor(() => expect(first.getByRole('button', { name: /Saving/ }).hasAttribute('disabled')).toBe(true))
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/saved`)).toHaveLength(1)

    await act(async () => pending.resolve(json(500, {})))
    expect(await screen.findByText(/change could not be saved\. The server had a problem/)).toBeTruthy()
    // Server state was not changed, so the button is back to Save and usable again.
    expect(first.getByRole('button', { name: 'Save' }).hasAttribute('disabled')).toBe(false)
  })

  it('shows ignored jobs with includeIgnored=true kept in the URL, and restores one', async () => {
    const ignored = { ...A, personal: { ...NEUTRAL, isIgnored: true } }
    const api = routes({
      'GET /api/v1/jobs?includeIgnored=true': [() => json(200, jobPage([ignored, B])), () => json(200, jobPage([A, B]))],
      [`DELETE /api/v1/my-jobs/${JOB_A}/ignored`]: () => noContent(),
    })
    renderAt('/jobs')
    await card('Data Analyst')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Show ignored jobs' }))

    await waitFor(() => expect(lastLocation).toBe('/jobs?includeIgnored=true'))
    expect(screen.getByRole('button', { name: 'Remove filter: Including ignored jobs' })).toBeTruthy()
    const first = await card('Backend Engineer')
    fireEvent.click(first.getByRole('button', { name: 'Restore' }))
    expect(await screen.findByText(/Restored “Backend Engineer”\. It is no longer ignored and is not saved\./)).toBeTruthy()
    expect(api.callsTo('DELETE', `/api/v1/my-jobs/${JOB_A}/ignored`)[0].headers['X-XSRF-TOKEN']).toBe('token-1')
  })

  it('moves to the new last page when ignoring empties the current page', async () => {
    routes({
      'GET /api/v1/jobs?page=2': [
        () => json(200, jobPage([B], { page: 2, totalItems: 21, totalPages: 2, hasPreviousPage: true })),
        () => json(200, jobPage([], { page: 2, totalItems: 20, totalPages: 1, hasPreviousPage: true })),
      ],
      [LIST]: () => json(200, jobPage([A], { totalItems: 20, totalPages: 1 })),
      [`PUT /api/v1/my-jobs/${JOB_B}/ignored`]: () => noContent(),
    })
    renderAt('/jobs?page=2')
    fireEvent.click((await card('Data Analyst')).getByRole('button', { name: 'Ignore' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs'))
    expect(await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })).toBeTruthy()
  })
})

describe('Job Explorer applications', () => {
  it('marks a job as applied only from the explicit action; Apply never records anything', async () => {
    const api = routes({
      [`GET /api/v1/jobs/${JOB_A}`]: [
        () => json(200, jobDetail()),
        () => json(200, jobDetail({ ...A, personal: { ...NEUTRAL, applicationStatus: 'Applied', hasApplication: true } })),
      ],
      [`PUT /api/v1/my-jobs/${JOB_A}/application`]: () => noContent(),
    })
    renderAt(`/jobs?job=${JOB_A}`)
    const panel = within(await screen.findByRole('complementary'))
    const apply = await panel.findByRole('link', { name: /Apply on Hiredly/ })
    expect(apply.getAttribute('rel')).toBe('noopener noreferrer')
    apply.addEventListener('click', (event) => event.preventDefault())
    fireEvent.click(apply)
    expect(api.calls.some((call) => call.path.startsWith('/api/v1/my-jobs'))).toBe(false)

    fireEvent.click(panel.getByRole('button', { name: 'Mark as applied' }))
    expect(await panel.findByText('Marked “Backend Engineer” as applied.')).toBeTruthy()
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/application`)).toHaveLength(1)
    // Details refresh to the confirmed status; the button disappears, focus is not moved to the title.
    expect((await panel.findByText('Application:')).parentElement!.textContent).toBe('Application:Applied')
    await waitFor(() => expect(panel.queryByRole('button', { name: 'Mark as applied' })).toBeNull())
    expect(panel.getByRole('link', { name: /Application, notes and interviews in My Jobs/ }).getAttribute('href')).toBe(
      `/my-jobs?job=${JOB_A}`,
    )
  })

  it('reactivates a corrected Not applied record with the status change, not by re-creating it', async () => {
    const api = routes({
      [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail({ ...A, personal: { ...NEUTRAL, hasApplication: true } })),
      [`PATCH /api/v1/my-jobs/${JOB_A}/application/status`]: () => noContent(),
    })
    renderAt(`/jobs?job=${JOB_A}`)
    const panel = within(await screen.findByRole('complementary'))
    fireEvent.click(await panel.findByRole('button', { name: 'Mark as applied again' }))
    expect(await panel.findByText(/as applied again\. Earlier history is kept\./)).toBeTruthy()
    expect(api.callsTo('PATCH', `/api/v1/my-jobs/${JOB_A}/application/status`)[0].body).toEqual({ status: 'Applied' })
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/application`)).toHaveLength(0)
  })

  it('keeps an ignored job reachable by direct link and explains why it is hidden', async () => {
    routes({ [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail({ ...A, personal: { ...NEUTRAL, isIgnored: true } })) })
    renderAt(`/jobs?job=${JOB_A}`)
    const panel = within(await screen.findByRole('complementary'))
    expect(await panel.findByText(/You ignored this job/)).toBeTruthy()
    expect(panel.getByRole('button', { name: 'Restore' })).toBeTruthy()
  })
})

describe('Private state across accounts', () => {
  it('drops the previous user’s personal state and security token after switching account', async () => {
    const other = { id: 'user-2', email: 'other@example.test', roles: ['User'] }
    const api = mockFetch({
      ...digestLanding,
      'GET /api/v1/auth/me': [() => json(200, currentUser), () => json(200, other)],
      'GET /api/v1/jobs/filter-options': () => json(200, OPTIONS),
      'GET /api/v1/security/csrf-token': [csrf('token-a'), csrf('token-a'), csrf('token-b')],
      'POST /api/v1/auth/logout': () => noContent(),
      'POST /api/v1/auth/login': () => noContent(),
      [LIST]: [() => json(200, jobPage([{ ...A, personal: { ...NEUTRAL, isSaved: true } }])), () => json(200, jobPage([A]))],
      [`PUT /api/v1/my-jobs/${JOB_A}/saved`]: () => noContent(),
      'GET /api/v1/search-profile': never,
    })
    renderAt('/jobs')
    expect(await (await card('Backend Engineer')).findAllByText('Saved')).toHaveLength(2)

    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    fireEvent.change(await screen.findByLabelText('Email'), { target: { value: other.email } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'not-a-real-password-1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    await screen.findByText(other.email)
    expect(await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })).toBeTruthy()
    fireEvent.click(screen.getByRole('link', { name: 'Job Explorer' }))

    const fresh = await card('Backend Engineer')
    await waitFor(() => expect(api.callsTo('GET', '/api/v1/jobs')).toHaveLength(2))
    expect(fresh.queryAllByText('Saved')).toHaveLength(0)
    fireEvent.click(fresh.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/saved`)).toHaveLength(1))
    // A new token was requested for the new identity instead of reusing user A's.
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/saved`)[0].headers['X-XSRF-TOKEN']).toBe('token-b')
  })
})
