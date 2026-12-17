import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { COMMUTE_POLL_INTERVAL_MS } from '../commute/CommuteScope'
import {
  C_CANCEL,
  C_LATEST,
  C_RUN_A,
  C_RUN_GET,
  C_RUN_OLD,
  C_SETTINGS,
  C_START,
  VERSION_2,
  available,
  commuteDefaults,
  commuteSettings,
  completion,
  progress,
} from '../test/commuteFixtures'
import { csrf, currentUser, json, mockFetch, never, noContent, problem, type Handler } from '../test/fetchMock'
import { hybrid, recPage, ruleOnly, run } from '../test/matchingFixtures'
import { JOB_A, JOB_B, deferred, jobDetail, jobPage, jobSummary, personalDetail, personalPage, personalRow, summary } from '../test/personalFixtures'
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

const H = hybrid()
const R = ruleOnly({ id: JOB_B, title: 'Data Analyst' })
const START_PATH = '/api/v1/commute/runs'

import { D_TODAY, D_HISTORY_1 } from '../test/digestFixtures'

function routes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, currentUser),
    'GET /api/v1/security/csrf-token': csrf('token-1'),
    'GET /api/v1/jobs/filter-options': () => json(200, OPTIONS),
    'GET /api/v1/matching/runs/latest': () => json(200, run()),
    'GET /api/v1/recommendations': () => json(200, recPage([H, R])),
    [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, H),
    [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail(H.job)),
    ...commuteDefaults,
    [C_SETTINGS]: () => json(200, commuteSettings()),
    ...overrides,
  })
}

function renderAt(path: string) {
  const router = createMemoryRouter([{ path: '*', element: <App /> }], { initialEntries: [path] })
  render(<RouterProvider router={router} />)
  return router
}

const card = async (title: string) => {
  const heading = await screen.findByRole('heading', { name: title, level: 3 })
  return within(heading.closest('li')!)
}
const commutePanel = async () => within((await screen.findByRole('heading', { name: 'Commute estimates' })).closest('section')!)
const commuteSection = async () => within(await screen.findByTestId('commute-information'))
const poll = () => act(() => vi.advanceTimersByTimeAsync(COMMUTE_POLL_INTERVAL_MS))
const fakeTimers = () => vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })

beforeEach(() => {
  vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
})
afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('Commute on Recommendations', () => {
  it('summarises the saved settings and keeps commute and matching independent', async () => {
    const api = routes({
      [C_SETTINGS]: () => json(200, commuteSettings({ departureTime: '07:30' })),
      [C_START]: never,
      'POST /api/v1/matching/runs': never,
    })
    renderAt('/recommendations')
    const panel = await commutePanel()
    expect(await panel.findByText('Morning commute · Driving · 7:30 AM')).toBeTruthy()
    expect(panel.getByText(/top 20 current recommendations, in ranking order/)).toBeTruthy()
    // Loading the page never starts a paid operation.
    expect(api.callsTo('POST', START_PATH)).toHaveLength(0)

    fireEvent.click(screen.getByRole('button', { name: 'Refresh matches' }))
    await waitFor(() => expect(api.callsTo('POST', '/api/v1/matching/runs')).toHaveLength(1))
    expect(api.callsTo('POST', START_PATH)).toHaveLength(0)

    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    await waitFor(() => expect(api.callsTo('POST', START_PATH)).toHaveLength(1))
    expect(api.callsTo('POST', '/api/v1/matching/runs')).toHaveLength(1)
    // The starting location is never shown outside the settings page.
    expect(screen.queryByText(/KL Sentral/)).toBeNull()
  })

  it('keeps the POST open, polls progress separately and shows estimates only from the POST body', async () => {
    fakeTimers()
    const post = deferred()
    const api = routes({
      // Read on page load, before the start, then by the first poll (not yet admitted), then the new run.
      [C_LATEST]: [
        () => json(200, progress({ id: C_RUN_OLD, status: 'Succeeded', completedAt: '2026-12-15T01:00:00Z' })),
        () => json(200, progress({ id: C_RUN_OLD, status: 'Succeeded', completedAt: '2026-12-15T01:00:00Z' })),
        () => json(200, progress({ id: C_RUN_OLD, status: 'Succeeded', completedAt: '2026-12-15T01:00:00Z' })),
        () => json(200, progress({ status: 'Queued', processed: 0 })),
      ],
      [C_RUN_GET]: [() => json(200, progress({ processed: 1 })), () => json(200, progress({ status: 'Succeeded', processed: 2, completedAt: '2026-12-16T01:00:05Z' }))],
      [C_START]: () => post.promise,
    })
    renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    await waitFor(() => expect(api.callsTo('POST', START_PATH)).toHaveLength(1))
    const call = api.callsTo('POST', START_PATH)[0]
    expect(call.body).toEqual({ mode: 'Recommendations' })
    expect(call.headers['X-XSRF-TOKEN']).toBe('token-1')

    expect(await panel.findByText('Commute estimates are temporary. Keep this page open to view your results.')).toBeTruthy()
    // Duplicate protection: no second start while the first is open.
    expect(panel.queryByRole('button', { name: 'Calculate commutes' })).toBeNull()
    expect(((await card('Data Analyst')).getByText('Data Analyst').closest('li') as HTMLElement).textContent).not.toMatch(/min/)

    // The previous latest run is not mistaken for the new one.
    await poll()
    expect(panel.getByText('Starting the commute calculation…')).toBeTruthy()
    await poll()
    expect(await panel.findByText('Queued')).toBeTruthy()
    await poll()
    expect(await panel.findByText(/1 of 2 workplaces checked/)).toBeTruthy()
    await poll()
    // A terminal poll is not the result: still no estimates until the POST answers.
    expect(await panel.findByText('Finished')).toBeTruthy()
    expect(screen.queryByText('28 min')).toBeNull()
    const pollsBefore = api.calls.length
    await poll()
    expect(api.calls.length).toBe(pollsBefore)

    post.resolve(json(200, completion([available(JOB_A), { jobId: JOB_B, state: 'Remote', precision: 'Remote', estimate: null, reasons: null }])))
    const first = await card('Junior .NET Backend Developer')
    expect(await first.findByText('28 min')).toBeTruthy()
    expect(first.getByText('14.2 km')).toBeTruthy()
    expect(first.getByText('Google Maps')).toBeTruthy()
    const second = await card('Data Analyst')
    expect(second.getByText('Remote — no commute')).toBeTruthy()
    expect(second.queryByText(/0 min|0 m\b|0\.0 km/)).toBeNull()
    expect(await panel.findByText(/1 estimate, 1 with no route needed \(remote or broad area\) for 2 jobs\./)).toBeTruthy()
    // Match score stays prominent and unchanged.
    expect(first.getByText('85')).toBeTruthy()
    expect(api.callsTo('POST', START_PATH)).toHaveLength(1)
  })

  it('cancels with an authenticated request and reports the cancelled run', async () => {
    fakeTimers()
    const post = deferred()
    const api = routes({
      [C_LATEST]: [() => problem(404, { title: 'Not Found' }), () => problem(404, { title: 'Not Found' }), () => json(200, progress())],
      [C_RUN_GET]: () => json(200, progress()),
      [C_START]: () => post.promise,
      [C_CANCEL]: () => new Response(null, { status: 202 }),
    })
    renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    const cancel = await panel.findByRole('button', { name: 'Cancel calculation' })
    // Not cancellable until the server's run id is known.
    expect((cancel as HTMLButtonElement).disabled).toBe(true)
    await poll()
    await waitFor(() => expect((panel.getByRole('button', { name: 'Cancel calculation' }) as HTMLButtonElement).disabled).toBe(false))
    fireEvent.click(panel.getByRole('button', { name: 'Cancel calculation' }))
    expect(await panel.findAllByText('Cancellation requested')).toHaveLength(2)
    const calls = api.callsTo('POST', `/api/v1/commute/runs/${C_RUN_A}/cancel`)
    expect(calls).toHaveLength(1)
    expect(calls[0].headers['X-XSRF-TOKEN']).toBe('token-1')

    post.resolve(json(200, completion([], { status: 'Cancelled', processed: 1, total: 2 })))
    expect(await panel.findByText('Calculation cancelled.')).toBeTruthy()
    expect(panel.getByText(/No estimates were delivered\./)).toBeTruthy()
    expect(api.callsTo('POST', START_PATH)).toHaveLength(1)
  })

  it('presents partial completion and budget exhaustion without retrying', async () => {
    fakeTimers()
    const api = routes({
      [C_START]: () =>
        json(
          200,
          completion([available(JOB_A), { jobId: JOB_B, state: 'BudgetExceeded', precision: 'Unknown', estimate: null, reasons: ['BudgetExceeded'] }], {
            status: 'Partial',
          }),
        ),
    })
    renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    expect(await panel.findByText('Calculation partly finished.')).toBeTruthy()
    expect(panel.getByText(/1 estimate, 1 without an estimate for 2 jobs\. Some jobs could not be estimated/)).toBeTruthy()
    expect((await card('Data Analyst')).getByText('Limit reached')).toBeTruthy()
    expect((await card('Junior .NET Backend Developer')).getByText('28 min')).toBeTruthy()
    await poll()
    await poll()
    expect(api.callsTo('POST', START_PATH)).toHaveLength(1)
  })

  it('needs a starting location: disabled without settings and explains a server 409', async () => {
    const api = routes({ [C_SETTINGS]: () => problem(404, { title: 'Not Found' }) })
    renderAt('/recommendations')
    const panel = await commutePanel()
    expect(await panel.findByText(/Set your starting location to calculate commutes\./)).toBeTruthy()
    expect((panel.getByRole('button', { name: 'Calculate commutes' }) as HTMLButtonElement).disabled).toBe(true)
    expect(panel.getByRole('link', { name: 'Commute settings' }).getAttribute('href')).toBe('/commute-settings')
    expect(api.callsTo('POST', START_PATH)).toHaveLength(0)
  })

  it('explains an OriginRequired conflict from the server', async () => {
    routes({ [C_START]: () => problem(409, { title: 'OriginRequired' }) })
    renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    expect(await panel.findByText(/Set and enable your starting location in Commute settings/)).toBeTruthy()
  })

  it('after a reload shows only the operational state of an earlier run and never restarts it', async () => {
    fakeTimers()
    const api = routes({
      [C_LATEST]: () => json(200, progress()),
      [C_RUN_GET]: [() => json(200, progress()), () => json(200, progress({ status: 'Succeeded', processed: 2, completedAt: '2026-12-16T01:00:05Z' }))],
    })
    renderAt('/recommendations')
    const panel = await commutePanel()
    expect(await panel.findByText(/started earlier, for example before this page was reloaded, is still running/)).toBeTruthy()
    expect(panel.queryByRole('button', { name: 'Calculate commutes' })).toBeNull()
    await poll()
    await poll()
    expect(await panel.findByText(/The earlier commute calculation has finished\. Its estimates were not delivered to this page/)).toBeTruthy()
    expect(screen.queryByText(/\d+ min/)).toBeNull()
    expect(api.callsTo('POST', START_PATH)).toHaveLength(0)
  })

  it('explains a lost connection, keeps polling to the real outcome and never resends', async () => {
    fakeTimers()
    const api = routes({
      [C_LATEST]: [() => problem(404, { title: 'Not Found' }), () => problem(404, { title: 'Not Found' }), () => json(200, progress())],
      [C_RUN_GET]: () => json(200, progress({ status: 'Succeeded', processed: 2, completedAt: '2026-12-16T01:00:05Z' })),
      [C_START]: () => Promise.reject(new TypeError('network')),
    })
    renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    expect(await panel.findByText(/The connection was lost before the results arrived/)).toBeTruthy()
    await poll()
    await poll()
    expect(await panel.findByText('Calculate commutes again to see estimates.')).toBeTruthy()
    expect(screen.queryByText(/\d+ min/)).toBeNull()
    expect(api.callsTo('POST', START_PATH)).toHaveLength(1)
  })

  it('drops estimates when the settings version changes in another tab', async () => {
    routes({
      [C_SETTINGS]: [() => json(200, commuteSettings()), () => json(200, commuteSettings()), () => json(200, commuteSettings({ version: VERSION_2 }))],
      [C_START]: () => json(200, completion([available(JOB_A)])),
    })
    renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    expect(await (await card('Junior .NET Backend Developer')).findByText('28 min')).toBeTruthy()
    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })
    expect(await panel.findByText('Your commute settings changed, so earlier estimates were cleared.')).toBeTruthy()
    expect(screen.queryByText('28 min')).toBeNull()
  })

  it('ignores a late response after the page was left, and shows nothing on return', async () => {
    const post = deferred()
    const api = routes({ [C_START]: () => post.promise, 'GET /api/v1/jobs': () => json(200, jobPage([])) })
    const router = renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    await waitFor(() => expect(api.callsTo('POST', START_PATH)).toHaveLength(1))
    fireEvent.click(screen.getByRole('link', { name: 'Job Explorer' }))
    await screen.findByRole('heading', { name: 'Job Explorer' })
    post.resolve(json(200, completion([available(JOB_A)])))
    await act(async () => {})
    fireEvent.click(screen.getByRole('link', { name: 'Recommendations' }))
    await card('Junior .NET Backend Developer')
    expect(screen.queryByText('28 min')).toBeNull()
    expect(router.state.location.pathname).toBe('/recommendations')
  })

  it('discards estimates on sign-out and does not show them to another account', async () => {
    const other = { id: 'user-2', email: 'other@example.test', roles: ['User'] }
    routes({
      [D_TODAY]: never,
      [D_HISTORY_1]: never,
      'GET /api/v1/auth/me': [() => json(200, currentUser), () => json(200, other)],
      'POST /api/v1/auth/logout': () => noContent(),
      'POST /api/v1/auth/login': () => noContent(),
      [C_START]: () => json(200, completion([available(JOB_A)])),
      'GET /api/v1/search-profile': never,
    })
    renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    expect(await (await card('Junior .NET Backend Developer')).findByText('28 min')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    fireEvent.change(await screen.findByLabelText('Email'), { target: { value: other.email } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'not-a-real-password-1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    await screen.findByText(other.email)
    expect(await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })).toBeTruthy()
    fireEvent.click(screen.getByRole('link', { name: 'Recommendations' }))
    await card('Junior .NET Backend Developer')
    expect(screen.queryByText('28 min')).toBeNull()
  })

  it('keeps measurements out of the URL and browser storage', async () => {
    const setItem = vi.spyOn(Storage.prototype, 'setItem')
    routes({ [C_START]: () => json(200, completion([available(JOB_A)])) })
    const router = renderAt('/recommendations')
    const panel = await commutePanel()
    await panel.findByText('Morning commute · Driving · 8:00 AM')
    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    await (await card('Junior .NET Backend Developer')).findByText('28 min')
    fireEvent.click(screen.getByRole('link', { name: /Junior \.NET Backend Developer/ }))
    await (await commuteSection()).findByText('28 min')
    expect(router.state.location.search).toBe(`?job=${JOB_A}`)
    expect(setItem).not.toHaveBeenCalled()
    expect(document.cookie).toBe('')
    expect(localStorage.length + sessionStorage.length).toBe(0)
  })

  it('shows several translated reasons for an unconfirmed workplace in the details', async () => {
    const api = routes({
      [C_START]: () =>
        json(
          200,
          completion([{ jobId: JOB_A, state: 'Unconfirmed', precision: 'Unknown', estimate: null, reasons: ['InsufficientWorkplaceEvidence', 'MultipleCandidates'] }], {
            status: 'Failed',
          }),
        ),
    })
    renderAt(`/recommendations?job=${JOB_A}`)
    const section = await commuteSection()
    fireEvent.click(section.getByRole('button', { name: 'Calculate commute' }))
    expect(await section.findByText('The actual workplace could not be confirmed.')).toBeTruthy()
    expect(section.getByText('The job listing does not give a specific enough workplace.')).toBeTruthy()
    expect(section.getByText('More than one location matched, so none could be chosen.')).toBeTruthy()
    expect(section.queryByText(/InsufficientWorkplaceEvidence/)).toBeNull()
    expect(section.getByRole('button', { name: 'Recalculate commute' })).toBeTruthy()
    expect(api.callsTo('POST', START_PATH)[0].body).toEqual({ mode: 'Single', jobId: JOB_A })
  })
})

function explorerRoutes(detail = jobDetail(jobSummary()), overrides: Record<string, Handler | Handler[]> = {}) {
  return routes({
    'GET /api/v1/jobs': () => json(200, jobPage([detail.job])),
    [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, detail),
    ...overrides,
  })
}

describe('Commute on Job Explorer', () => {
  it('calculates one job on request and shows the full details', async () => {
    const api = explorerRoutes(jobDetail(jobSummary(), { commute: 'NotCalculated' }), { [C_START]: () => json(200, completion([available(JOB_A)])) })
    renderAt(`/jobs?job=${JOB_A}`)
    const section = await commuteSection()
    expect(section.getByText('No commute estimate yet.')).toBeTruthy()
    // Opening the details sends nothing paid.
    expect(api.callsTo('POST', START_PATH)).toHaveLength(0)
    fireEvent.click(section.getByRole('button', { name: 'Calculate commute' }))
    expect(await section.findByText('28 min')).toBeTruthy()
    expect(section.getByText('14.2 km')).toBeTruthy()
    expect(section.getByText(/17 Dec 2026.*8:00.*\(Malaysia time\)/)).toBeTruthy()
    expect(section.getByText(/Traffic-aware estimate\. Traffic is a prediction/)).toBeTruthy()
    expect(section.getByText('Confirmed workplace')).toBeTruthy()
    expect(section.getByText('The workplace comes from this job listing.')).toBeTruthy()
    expect(section.getByText('Google Maps')).toBeTruthy()
    expect(section.getByRole('button', { name: 'Recalculate commute' })).toBeTruthy()
    const route = section.getByRole('button', { name: 'View commute route' }) as HTMLButtonElement
    expect(route.disabled).toBe(true)
    expect(section.getByText('Route maps are not available yet.')).toBeTruthy()
    const call = api.callsTo('POST', START_PATH)
    expect(call).toHaveLength(1)
    expect(call[0].body).toEqual({ mode: 'Single', jobId: JOB_A })
    expect(call[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    // There is no batch calculation outside Recommendations.
    expect(screen.queryByRole('button', { name: 'Calculate commutes' })).toBeNull()
  })

  it('explains a probable workplace', async () => {
    explorerRoutes(undefined, { [C_START]: () => json(200, completion([available(JOB_A, { precision: 'Probable' })])) })
    renderAt(`/jobs?job=${JOB_A}`)
    const section = await commuteSection()
    fireEvent.click(section.getByRole('button', { name: 'Calculate commute' }))
    expect(await section.findByText('Probable workplace')).toBeTruthy()
    expect(section.getByText(/A verified office of this company\. The exact workplace for this job is uncertain\./)).toBeTruthy()
  })

  it.each([
    ['Remote', 'Remote position — no commute required.'],
    ['AreaOnly', 'The workplace location is too broad to estimate a route.'],
    ['OriginRequired', 'Set your starting location to calculate a commute.'],
    ['BudgetExceeded', 'The commute calculation limit has been reached.'],
    ['Unavailable', 'A commute estimate is currently unavailable.'],
    ['Stale', 'Estimates are not kept after they are shown. Recalculate to see a current estimate.'],
  ] as const)('shows the %s state without measurements', async (state, message) => {
    explorerRoutes(jobDetail(jobSummary(), { commute: state }))
    renderAt(`/jobs?job=${JOB_A}`)
    const section = await commuteSection()
    expect(section.getByText(message)).toBeTruthy()
    expect(section.queryByText(/\d+ min|\d km/)).toBeNull()
    const button = section.queryByRole('button', { name: /calculate commute/i })
    if (state === 'Remote' || state === 'OriginRequired') expect(button).toBeNull()
    else expect(button).toBeTruthy()
    if (state === 'OriginRequired') expect(section.getByRole('link', { name: 'Open commute settings' }).getAttribute('href')).toBe('/commute-settings')
    if (state === 'Stale') expect(section.getByRole('button', { name: 'Recalculate commute' })).toBeTruthy()
  })

  it('follows backend eligibility: no calculation for a closed listing', async () => {
    explorerRoutes(jobDetail(jobSummary({ availability: 'Closed' }), { commute: 'NotCalculated' }))
    renderAt(`/jobs?job=${JOB_A}`)
    const section = await commuteSection()
    expect(section.getByText('Commutes can only be calculated for open or unverified listings.')).toBeTruthy()
    expect(section.queryByRole('button', { name: 'Calculate commute' })).toBeNull()
  })

  it('treats Available measurements without positive values as unavailable', async () => {
    explorerRoutes(undefined, { [C_START]: () => json(200, completion([available(JOB_A, { estimate: null })])) })
    renderAt(`/jobs?job=${JOB_A}`)
    const section = await commuteSection()
    fireEvent.click(section.getByRole('button', { name: 'Calculate commute' }))
    expect(await section.findByText('A commute estimate is currently unavailable.')).toBeTruthy()
    expect(section.queryByText(/\d+ min/)).toBeNull()
  })

  it('shows progress and blocks a second request while the single job calculates', async () => {
    const post = deferred()
    const api = explorerRoutes(undefined, { [C_START]: () => post.promise })
    renderAt(`/jobs?job=${JOB_A}`)
    const section = await commuteSection()
    fireEvent.click(section.getByRole('button', { name: 'Calculate commute' }))
    expect(await section.findByText('Calculating the commute…')).toBeTruthy()
    expect(section.queryByRole('button', { name: 'Calculate commute' })).toBeNull()
    expect(section.getByText('Commute estimates are temporary. Keep this page open to view your results.')).toBeTruthy()
    await waitFor(() => expect(api.callsTo('POST', START_PATH)).toHaveLength(1))
    post.resolve(json(200, completion([available(JOB_A)])))
    expect(await section.findByText('28 min')).toBeTruthy()
    expect(api.callsTo('POST', START_PATH)).toHaveLength(1)
  })
})

describe('Commute on My Jobs', () => {
  it('reads the operational state and calculates one job only', async () => {
    const row = personalRow()
    const api = mockFetch({
      'GET /api/v1/auth/me': () => json(200, currentUser),
      'GET /api/v1/security/csrf-token': csrf('token-1'),
      'GET /api/v1/my-jobs/summary': () => json(200, summary()),
      'GET /api/v1/my-jobs': () => json(200, personalPage([row])),
      [`GET /api/v1/my-jobs/${JOB_A}`]: () => json(200, personalDetail(row)),
      ...commuteDefaults,
      [`GET /api/v1/commute/jobs/${JOB_A}`]: () => json(200, { jobId: JOB_A, state: 'Stale' }),
      [C_SETTINGS]: () => json(200, commuteSettings()),
      [C_START]: () => json(200, completion([available(JOB_A)])),
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const section = await commuteSection()
    expect(section.getByText(/Estimates are not kept after they are shown/)).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Calculate commutes' })).toBeNull()
    fireEvent.click(section.getByRole('button', { name: 'Recalculate commute' }))
    expect(await section.findByText('28 min')).toBeTruthy()
    expect(api.callsTo('POST', START_PATH)[0].body).toEqual({ mode: 'Single', jobId: JOB_A })
    expect(api.callsTo('GET', `/api/v1/commute/jobs/${JOB_A}`)).toHaveLength(1)
  })
})
