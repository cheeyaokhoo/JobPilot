import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, useLocation } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { MAX_POLL_FAILURES, POLL_INTERVAL_MS } from '../matching/useMatchingRun'
import { commuteDefaults } from '../test/commuteFixtures'
import { csrf, currentUser, json, mockFetch, never, noContent, problem, type Handler } from '../test/fetchMock'
import { RUN_1, RUN_2, hybrid, queued, recPage, ruleOnly, run, running } from '../test/matchingFixtures'
import { JOB_A, JOB_B, NEUTRAL, deferred, jobDetail, jobSummary } from '../test/personalFixtures'
import type { JobFilterOptions } from '../types/jobs'
import App from './App'

const OPTIONS: JobFilterOptions = {
  sources: [{ code: 'hiredly', name: 'Hiredly' }],
  employmentTypes: ['FullTime'],
  workArrangements: ['Unknown', 'OnSite', 'Hybrid', 'Remote'],
  availability: ['Active', 'Candidate'],
  salaryCurrencies: ['MYR'],
  salaryPeriods: ['Monthly'],
  salaryQualities: ['Reliable'],
  sorts: ['latest'],
  defaultPageSize: 20,
  maxPageSize: 100,
}

const LIST = 'GET /api/v1/recommendations'
const LATEST = 'GET /api/v1/matching/runs/latest'
const START = 'POST /api/v1/matching/runs'
const RUN_GET = `GET /api/v1/matching/runs/${RUN_1}`
const CANCEL = `POST /api/v1/matching/runs/${RUN_1}/cancel`
const H = hybrid()
const R = ruleOnly({ id: JOB_B, title: 'Data Analyst' })

import { D_TODAY, D_HISTORY_1 } from '../test/digestFixtures'

function routes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, currentUser),
    'GET /api/v1/security/csrf-token': csrf('token-1'),
    'GET /api/v1/jobs/filter-options': () => json(200, OPTIONS),
    [LATEST]: () => json(200, run()),
    [LIST]: () => json(200, recPage([H, R])),
    ...commuteDefaults,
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
const statusPanelNow = () => within(screen.getByRole('region', { name: 'Matching status' }))
const statusPanel = async () => within(await screen.findByRole('region', { name: 'Matching status' }))
const details = async () => within(await screen.findByRole('complementary', { name: 'Match details' }))
const tick = () => act(async () => {
  await vi.advanceTimersByTimeAsync(POLL_INTERVAL_MS)
})

beforeEach(() => {
  vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
})
afterEach(() => {
  vi.useRealTimers()
})

describe('Recommendations: matching runs', () => {
  it('shows the no-run state and starts a run with CSRF, no body and no owner id', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    const api = routes({
      [LATEST]: () => problem(404, { title: 'Not Found' }),
      [LIST]: () => json(200, recPage([])),
      [START]: () => json(202, queued()),
      [RUN_GET]: [() => json(200, running()), () => json(200, running({ analysedCount: 30, cacheHitCount: 4 })), () => json(200, run())],
    })
    renderAt('/recommendations')
    expect(await screen.findByText('You have not requested matching yet.')).toBeTruthy()
    expect(await screen.findByText('No matches yet')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Generate matches' }))
    expect(await (await statusPanel()).findByText('Queued')).toBeTruthy()
    expect(screen.getByText(/Matching requested/)).toBeTruthy()
    const post = api.callsTo('POST', '/api/v1/matching/runs')
    expect(post).toHaveLength(1)
    expect(post[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    expect(post[0].body).toBeUndefined()
    expect(post[0].credentials).toBe('include')
    expect(JSON.stringify(api.calls)).not.toContain(currentUser.id)
    // Leaving the run queued: no progress figures are invented.
    expect((await statusPanel()).queryByText('%')).toBeNull()

    await tick()
    expect(await (await statusPanel()).findByText('Matching in progress')).toBeTruthy()
    expect((await statusPanel()).getByText('12')).toBeTruthy()
    await tick()
    await waitFor(() => expect(statusPanelNow().getByText('4')).toBeTruthy())
    await tick()
    expect(await (await statusPanel()).findByText('Completed')).toBeTruthy()
    // The "requested" notice is out of date once the run has finished.
    expect(screen.queryByText(/Matching requested/)).toBeNull()
    // The finished run reloads the recommendations once; polling then stops.
    await waitFor(() => expect(api.callsTo('GET', '/api/v1/recommendations')).toHaveLength(2))
    await tick()
    await tick()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(3)
  })

  it('never overlaps progress requests', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    const slow = deferred()
    const api = routes({ [LATEST]: () => json(200, running()), [RUN_GET]: () => slow.promise })
    renderAt('/recommendations')
    await (await statusPanel()).findByText('Matching in progress')
    await tick()
    await tick()
    await tick()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(1)
    slow.resolve(json(200, running()))
  })

  it('stops polling when the page is left, without cancelling the run, and resumes on return', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    const api = routes({
      [LATEST]: () => json(200, running()),
      [RUN_GET]: () => json(200, running()),
      'GET /api/v1/jobs': () => json(200, { items: [], pagination: recPage([]).pagination }),
    })
    renderAt('/recommendations')
    await (await statusPanel()).findByText('Matching in progress')
    await tick()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(1)

    fireEvent.click(screen.getByRole('link', { name: 'Job Explorer' }))
    await screen.findByRole('heading', { name: 'Job Explorer' })
    await tick()
    await tick()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(1)
    expect(api.callsTo('POST', `/api/v1/matching/runs/${RUN_1}/cancel`)).toHaveLength(0)

    fireEvent.click(screen.getByRole('link', { name: 'Recommendations' }))
    await (await statusPanel()).findByText('Matching in progress')
    expect(api.callsTo('GET', '/api/v1/matching/runs/latest')).toHaveLength(2)
    await tick()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(2)
  })

  it('does not poll while the tab is hidden and checks again when it is visible', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    const hidden = vi.spyOn(document, 'hidden', 'get').mockReturnValue(true)
    const api = routes({ [LATEST]: () => json(200, running()), [RUN_GET]: () => json(200, run()) })
    renderAt('/recommendations')
    await (await statusPanel()).findByText('Matching in progress')
    await tick()
    await tick()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(0)

    hidden.mockReturnValue(false)
    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })
    expect(await (await statusPanel()).findByText('Completed')).toBeTruthy()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(1)
  })

  it('pauses after repeated progress failures and lets the user check again', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    const failures = Array.from({ length: MAX_POLL_FAILURES }, () => () => problem(503, { title: 'Unavailable' }))
    const api = routes({ [LATEST]: () => json(200, running()), [RUN_GET]: [...failures, () => json(200, run())] })
    renderAt('/recommendations')
    await (await statusPanel()).findByText('Matching in progress')
    for (let i = 0; i < MAX_POLL_FAILURES + 2; i++) await tick()
    expect(await (await statusPanel()).findByText(/Progress could not be refreshed/)).toBeTruthy()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(MAX_POLL_FAILURES)

    fireEvent.click((await statusPanel()).getByRole('button', { name: 'Check again' }))
    await tick()
    expect(await (await statusPanel()).findByText('Completed')).toBeTruthy()
  })

  it('distinguishes cancellation requested from cancellation completed', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    const api = routes({
      [LATEST]: () => json(200, running()),
      [CANCEL]: () => json(202, running()),
      [RUN_GET]: [() => json(200, running()), () => json(200, run({ status: 'Cancelled', errorSummary: 'Cancelled', recommendedCount: 0 }))],
    })
    renderAt('/recommendations')
    fireEvent.click(await (await statusPanel()).findByRole('button', { name: 'Cancel matching' }))
    // 202 means requested, not stopped.
    await waitFor(() => expect(statusPanelNow().getAllByText('Cancellation requested').length).toBeGreaterThan(0))
    expect((await statusPanel()).queryByText('Cancelled')).toBeNull()
    expect((await statusPanel()).getByRole('button', { name: 'Cancellation requested' }).hasAttribute('disabled')).toBe(true)
    expect(api.callsTo('POST', `/api/v1/matching/runs/${RUN_1}/cancel`)[0].headers['X-XSRF-TOKEN']).toBe('token-1')

    await tick()
    expect((await statusPanel()).queryByText('Cancelled')).toBeNull()
    await tick()
    expect(await (await statusPanel()).findByText('Cancelled')).toBeTruthy()
    expect((await statusPanel()).getByText(/cancelled before it finished/)).toBeTruthy()
    expect((await statusPanel()).getByRole('button', { name: 'Refresh matches' })).toBeTruthy()
  })

  it('reports a run that had already finished when cancelling', async () => {
    routes({
      [LATEST]: [() => json(200, running()), () => json(200, run())],
      [CANCEL]: () => problem(409, { title: 'Finished' }),
    })
    renderAt('/recommendations')
    fireEvent.click(await (await statusPanel()).findByRole('button', { name: 'Cancel matching' }))
    expect(await (await statusPanel()).findByText('The run had already finished, so there was nothing to cancel.')).toBeTruthy()
    expect(await (await statusPanel()).findByText('Completed')).toBeTruthy()
  })

  it('shows the cooldown from the server response and sends exactly one request', async () => {
    const api = routes({ [START]: () => problem(429, { title: 'Cooldown' }) })
    renderAt('/recommendations')
    const refresh = await (await statusPanel()).findByRole('button', { name: 'Refresh matches' })
    fireEvent.click(refresh)
    fireEvent.click(refresh)
    expect(await (await statusPanel()).findByText(/Matching was last requested .* once the refresh cooldown has passed/)).toBeTruthy()
    expect(api.callsTo('POST', '/api/v1/matching/runs')).toHaveLength(1)
  })

  it.each([
    ['ProfileRequired', 409, /needs an enabled Search Profile/],
    ['QueueFull', 429, /busy for everyone right now/],
  ])('explains %s', async (title, status, message) => {
    routes({ [START]: () => problem(status, { title }) })
    renderAt('/recommendations')
    fireEvent.click(await (await statusPanel()).findByRole('button', { name: 'Refresh matches' }))
    expect(await (await statusPanel()).findByText(message)).toBeTruthy()
    if (title === 'ProfileRequired') expect((await statusPanel()).getByRole('link', { name: 'Open Search Profile' }).getAttribute('href')).toBe('/search-profile')
  })

  it('shows the existing active run instead of starting a duplicate', async () => {
    const api = routes({
      [LATEST]: [() => json(200, run()), () => json(200, running({ id: RUN_2 }))],
      [START]: () => problem(409, { title: 'AlreadyActive' }),
      [`GET /api/v1/matching/runs/${RUN_2}`]: never,
    })
    renderAt('/recommendations')
    fireEvent.click(await (await statusPanel()).findByRole('button', { name: 'Refresh matches' }))
    expect(await (await statusPanel()).findByText('Matching in progress')).toBeTruthy()
    expect((await statusPanel()).getByText(/already in progress/)).toBeTruthy()
    expect(api.callsTo('POST', '/api/v1/matching/runs')).toHaveLength(1)
  })

  it('reloads the status after a network failure instead of retrying the request', async () => {
    const api = routes({
      [LATEST]: [() => json(200, run()), () => json(200, queued({ id: RUN_2 }))],
      [START]: () => {
        throw new TypeError('offline')
      },
      [`GET /api/v1/matching/runs/${RUN_2}`]: never,
    })
    renderAt('/recommendations')
    fireEvent.click(await (await statusPanel()).findByRole('button', { name: 'Refresh matches' }))
    expect(await (await statusPanel()).findByText(/may or may not have been received/)).toBeTruthy()
    expect(await (await statusPanel()).findByText('Queued')).toBeTruthy()
    expect(api.callsTo('POST', '/api/v1/matching/runs')).toHaveLength(1)
  })

  it.each([
    [run({ status: 'PartialFailure', errorSummary: 'BudgetExhausted' }), /daily AI analysis allowance was reached/],
    [run({ status: 'PartialFailure', errorSummary: 'InvalidItems' }), /did not pass validation/],
    [run({ status: 'Interrupted', errorSummary: 'Restart' }), /server stopped before the run finished/],
    [run({ status: 'Failed', errorSummary: 'Failed' }), /stopped before it could publish results/],
  ])('explains the run outcome %#', async (latest, note) => {
    routes({ [LATEST]: () => json(200, latest) })
    renderAt('/recommendations')
    expect(await (await statusPanel()).findByText(note)).toBeTruthy()
    // Coarse codes only: no provider details are shown.
    if (latest.status !== 'Failed') expect(screen.queryByText(latest.errorSummary!)).toBeNull()
  })

  it('signs out when the session has expired', async () => {
    routes({ [LATEST]: () => problem(401, { title: 'Unauthorized' }), [LIST]: never })
    renderAt('/recommendations')
    expect(await screen.findByRole('button', { name: 'Sign in' })).toBeTruthy()
  })
})

describe('Recommendations: results and match details', () => {
  it('shows score, grade, coverage and mode on each card in server order', async () => {
    routes({ [LIST]: () => json(200, recPage([R, H])) })
    renderAt('/recommendations')
    const headings = await screen.findAllByRole('heading', { level: 3 })
    // Rule-based (lower score) first because the server ranked it first: no client re-sorting.
    expect(headings.map((heading) => heading.textContent)).toEqual(['Data Analyst', 'Junior .NET Backend Developer'])
    const first = await card('Data Analyst')
    expect(first.getByText('Rule-based')).toBeTruthy()
    expect(first.getByText('Good match')).toBeTruthy()
    const second = await card('Junior .NET Backend Developer')
    expect(second.getByText('AI-assisted')).toBeTruthy()
    expect(second.getByText('Strong match')).toBeTruthy()
    expect(second.getByText('85')).toBeTruthy()
    expect(second.getByText('Evidence 55%')).toBeTruthy()
    expect(second.getByText('MYR 6,000 – 8,000 / month')).toBeTruthy()
    expect(screen.getByRole('heading', { name: '2 recommendations' })).toBeTruthy()
  })

  it('explains a Hybrid match: breakdown with rule and AI parts, unknown and not-applicable dimensions', async () => {
    routes({ [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, H), [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail()) })
    renderAt(`/recommendations?job=${JOB_A}`)
    const panel = (await details())
    expect(await panel.findByRole('heading', { name: 'Junior .NET Backend Developer', level: 2 })).toBeTruthy()
    expect(panel.getByText(/It is not a chance of getting an interview or an offer/)).toBeTruthy()
    expect(panel.getByText(/Coverage is not AI confidence/)).toBeTruthy()
    expect(panel.getByText(/ranking score of 66/)).toBeTruthy()
    expect(panel.getByRole('heading', { name: 'AI-assisted analysis' })).toBeTruthy()

    const role = panel.getByText('Role match').closest('li')!
    expect(within(role).getByText('89')).toBeTruthy()
    expect(within(role).getByText('Rules 100 · AI 82')).toBeTruthy()
    const meter = within(role).getByRole('meter', { name: 'Role match' })
    expect(meter.getAttribute('aria-valuenow')).toBe('89')
    expect(meter.getAttribute('aria-valuetext')).toBe('89 out of 100')

    const experience = panel.getByText('Experience match').closest('li')!
    expect(within(experience).getByText('Insufficient evidence')).toBeTruthy()
    expect(within(experience).queryByRole('meter')).toBeNull()
    expect(within(experience).queryByText('0')).toBeNull()
    const salary = panel.getByText('Salary match').closest('li')!
    expect(within(salary).getByText('No preference in your profile')).toBeTruthy()
    expect(panel.getByRole('meter', { name: 'Evidence coverage' }).getAttribute('aria-valuenow')).toBe('55')
  })

  it('presents a RuleOnly match as a complete result without AI parts', async () => {
    routes({ [`GET /api/v1/recommendations/${JOB_B}`]: () => json(200, R), [`GET /api/v1/jobs/${JOB_B}`]: () => json(200, jobDetail(R.job)) })
    renderAt(`/recommendations?job=${JOB_B}`)
    const panel = (await details())
    expect(await panel.findByRole('heading', { name: 'Rule-based comparison' })).toBeTruthy()
    expect(panel.getByText(/AI analysis was not used for this job/)).toBeTruthy()
    expect(panel.queryByText(/AI \d/)).toBeNull()
    expect(within(panel.getByText('Skill match').closest('li')!).getByText('Rules 50')).toBeTruthy()
    // The rule-based summary that only repeats the heading is not shown twice.
    expect(panel.getAllByText('Rule-based comparison')).toHaveLength(1)
  })

  it('labels skills as profile evidence and never as proven gaps', async () => {
    routes({ [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, H), [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail()) })
    renderAt(`/recommendations?job=${JOB_A}`)
    const panel = (await details())
    await panel.findByText('Skills evidenced by your profile')
    expect(panel.getByText('Requirements not evidenced in your profile')).toBeTruthy()
    expect(panel.getByText(/You may still have them/)).toBeTruthy()
    expect(panel.getByText('Docker')).toBeTruthy()
    expect(panel.queryByText(/you lack|missing skills/i)).toBeNull()
  })

  it('renders AI and listing text as plain text', async () => {
    const attack = '<img src=x onerror="alert(1)"><b>bold</b>'
    routes({
      [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, hybrid({}, { summary: attack, strengths: [attack], matchedSkills: ['<script>x</script>'] })),
      [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail(jobSummary(), { description: attack })),
    })
    const { container } = renderAt(`/recommendations?job=${JOB_A}`)
    await (await details()).findAllByText(attack)
    expect(container.querySelector('img, b, script')).toBeNull()
    expect((await details()).getByText('<script>x</script>')).toBeTruthy()
  })

  it('shows only the backend-selected application link, safely, and opening it records nothing', async () => {
    const api = routes({ [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, H), [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail()) })
    renderAt(`/recommendations?job=${JOB_A}`)
    const apply = await (await details()).findByRole('link', { name: /Apply on Hiredly/ })
    expect(apply.getAttribute('href')).toBe('https://my.hiredly.com/jobs/backend?ref=x')
    expect(apply.getAttribute('target')).toBe('_blank')
    expect(apply.getAttribute('rel')).toBe('noopener noreferrer')
    apply.addEventListener('click', (event) => event.preventDefault())
    fireEvent.click(apply)
    expect(api.calls.filter((call) => call.method !== 'GET')).toHaveLength(0)
  })

  it('shows no application link when none is eligible', async () => {
    routes({
      [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, H),
      [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail(jobSummary(), { application: null })),
    })
    renderAt(`/recommendations?job=${JOB_A}`)
    expect(await (await details()).findByText(/No eligible application link is available/)).toBeTruthy()
    expect((await details()).queryByRole('link', { name: /Apply on/ })).toBeNull()
  })

  it('explains a job that is no longer recommended', async () => {
    routes({ [`GET /api/v1/recommendations/${JOB_A}`]: () => problem(404, { title: 'Not Found' }), [`GET /api/v1/jobs/${JOB_A}`]: never })
    renderAt(`/recommendations?job=${JOB_A}`)
    expect(await (await details()).findByRole('heading', { name: 'Not in your current recommendations' })).toBeTruthy()
    expect((await details()).getByRole('link', { name: 'Open in My Jobs' }).getAttribute('href')).toBe(`/my-jobs?job=${JOB_A}`)
  })

  it.each([
    ['finished without recommendations', run({ recommendedCount: 0 }), 'Matching finished without recommendations'],
    ['results no longer current', run({ recommendedCount: 5 }), 'Your earlier results are no longer current'],
    ['in progress', running(), 'Matching is in progress'],
    ['failed', run({ status: 'Failed', recommendedCount: 0 }), 'No recommendations available'],
  ])('distinguishes an empty list: %s', async (_name, latest, title) => {
    routes({ [LATEST]: () => json(200, latest), [LIST]: () => json(200, recPage([])), [RUN_GET]: never })
    renderAt('/recommendations')
    expect(await screen.findByText(title)).toBeTruthy()
  })

  it('keeps showing current results with a note while a new run is in progress', async () => {
    routes({ [LATEST]: () => json(200, running()), [RUN_GET]: never })
    renderAt('/recommendations')
    await card('Data Analyst')
    expect(screen.getByText(/These current results stay available until the new ones are ready/)).toBeTruthy()
  })
})

describe('Recommendations: filters and pagination', () => {
  it('sends server filters from the URL, resets to page 1 and clears them', async () => {
    const api = routes({
      'GET /api/v1/recommendations?grade=Strong&page=2': () => json(200, recPage([H], { page: 2, totalItems: 21, totalPages: 2, hasPreviousPage: true })),
      'GET /api/v1/recommendations?grade=Strong&minScore=80': () => json(200, recPage([H])),
      'GET /api/v1/recommendations?grade=Strong&minScore=80&mode=Hybrid': () => json(200, recPage([H])),
      'GET /api/v1/recommendations?q=C%23+dev&grade=Strong&minScore=80&mode=Hybrid': () => json(200, recPage([])),
    })
    // Unsupported values in a hand-edited URL are dropped, not sent.
    renderAt('/recommendations?grade=Strong&page=2&mode=Magic&minScore=101')
    await card('Junior .NET Backend Developer')
    expect(screen.getByRole('heading', { name: '21 recommendations match these filters' })).toBeTruthy()

    fireEvent.change(screen.getByLabelText('Minimum match score'), { target: { value: '80' } })
    await waitFor(() => expect(lastLocation).toBe('/recommendations?grade=Strong&minScore=80'))
    fireEvent.change(screen.getByLabelText('Analysis'), { target: { value: 'Hybrid' } })
    await waitFor(() => expect(lastLocation).toBe('/recommendations?grade=Strong&minScore=80&mode=Hybrid'))
    fireEvent.change(screen.getByLabelText('Search recommendations'), { target: { value: 'C# dev' } })
    fireEvent.click(screen.getByRole('button', { name: 'Search' }))
    expect(await screen.findByText('No recommendations match these filters')).toBeTruthy()

    fireEvent.click(screen.getAllByRole('button', { name: 'Clear filters' })[0])
    await waitFor(() => expect(lastLocation).toBe('/recommendations'))
    await card('Data Analyst')
    expect(api.unexpected).toHaveLength(0)
  })

  it('keeps a keyword typed as soon as the search box appears', async () => {
    routes({ 'GET /api/v1/recommendations?q=Java': () => json(200, recPage([H])) })
    // Type inside a MutationObserver callback: it runs right after React commits the
    // page and before React's scheduled effects, like a very fast user.
    let typed = false
    const observer = new MutationObserver(() => {
      const box = screen.queryByLabelText('Search recommendations')
      if (!typed && box) {
        typed = true
        fireEvent.change(box, { target: { value: 'Java' } })
      }
    })
    observer.observe(document.body, { childList: true, subtree: true })
    renderAt('/recommendations')
    await waitFor(() => expect(typed).toBe(true))
    observer.disconnect()
    expect((screen.getByLabelText('Search recommendations') as HTMLInputElement).value).toBe('Java')
    fireEvent.click(screen.getByRole('button', { name: 'Search' }))
    await waitFor(() => expect(lastLocation).toBe('/recommendations?q=Java'))
  })

  it('pages with server totals and recovers from a page past the end', async () => {
    routes({
      'GET /api/v1/recommendations?page=3': () => json(200, recPage([], { page: 3, totalItems: 25, totalPages: 2 })),
      'GET /api/v1/recommendations?page=2': () => json(200, recPage([R], { page: 2, totalItems: 25, totalPages: 2, hasPreviousPage: true })),
    })
    renderAt('/recommendations?page=3')
    fireEvent.click(await screen.findByRole('button', { name: 'Go to page 2' }))
    await card('Data Analyst')
    expect(lastLocation).toBe('/recommendations?page=2')
    expect(screen.getByText('#21')).toBeTruthy()
  })

  it('ignores a slow response for filters that were changed again', async () => {
    const slow = deferred()
    routes({
      'GET /api/v1/recommendations?grade=Low': () => slow.promise,
      'GET /api/v1/recommendations?grade=Strong': () => json(200, recPage([H])),
    })
    renderAt('/recommendations')
    await card('Data Analyst')
    fireEvent.change(screen.getByLabelText('Match grade'), { target: { value: 'Low' } })
    fireEvent.change(screen.getByLabelText('Match grade'), { target: { value: 'Strong' } })
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Data Analyst', level: 3 })).toBeNull())
    slow.resolve(json(200, recPage([R])))
    await new Promise((resolve) => setTimeout(resolve, 20))
    expect(screen.queryByRole('heading', { name: 'Data Analyst', level: 3 })).toBeNull()
    expect(await card('Junior .NET Backend Developer')).toBeTruthy()
  })
})

describe('Recommendations: personal job actions', () => {
  it('saves without removing the recommendation', async () => {
    const saved = hybrid({ personal: { ...NEUTRAL, isSaved: true } })
    const api = routes({
      [LIST]: [() => json(200, recPage([H, R])), () => json(200, recPage([saved, R]))],
      [`PUT /api/v1/my-jobs/${JOB_A}/saved`]: () => noContent(),
    })
    renderAt('/recommendations')
    fireEvent.click((await card('Junior .NET Backend Developer')).getByRole('button', { name: 'Save' }))
    expect(await screen.findByText('Saved “Junior .NET Backend Developer”.')).toBeTruthy()
    await waitFor(() => expect(api.callsTo('GET', '/api/v1/recommendations')).toHaveLength(2))
    const updated = await card('Junior .NET Backend Developer')
    await waitFor(() => expect(updated.getByRole('button', { name: /Saved/ }).getAttribute('aria-pressed')).toBe('true'))
  })

  it('ignoring removes the job after the server confirms it', async () => {
    const api = routes({
      [LIST]: [() => json(200, recPage([H, R])), () => json(200, recPage([R]))],
      [`PUT /api/v1/my-jobs/${JOB_A}/ignored`]: () => noContent(),
    })
    renderAt('/recommendations')
    fireEvent.click((await card('Junior .NET Backend Developer')).getByRole('button', { name: 'Ignore' }))
    const notice = await screen.findByText(/Job removed from your recommendations\./)
    expect(notice.textContent).not.toContain('Job Explorer')
    expect(notice.closest('.fixed.pointer-events-none')).toBeTruthy()
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Junior .NET Backend Developer', level: 3 })).toBeNull())
    expect(screen.getByRole('heading', { name: '1 recommendation' })).toBeTruthy()
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/ignored`)[0].headers['X-XSRF-TOKEN']).toBe('token-1')
  })

  it('marking as applied happens only on the explicit button and removes the recommendation', async () => {
    const api = routes({
      [LIST]: [() => json(200, recPage([H, R])), () => json(200, recPage([R]))],
      [`GET /api/v1/recommendations/${JOB_A}`]: [() => json(200, H), () => problem(404, { title: 'Not Found' })],
      [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail()),
      [`PUT /api/v1/my-jobs/${JOB_A}/application`]: () => noContent(),
    })
    renderAt(`/recommendations?job=${JOB_A}`)
    const button = await (await details()).findByRole('button', { name: 'Mark as applied' })
    expect(api.calls.filter((call) => call.method !== 'GET')).toHaveLength(0)
    fireEvent.click(button)
    expect(await screen.findByText('Marked “Junior .NET Backend Developer” as applied.')).toBeTruthy()
    expect(await (await details()).findByRole('heading', { name: 'Not in your current recommendations' })).toBeTruthy()
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Junior .NET Backend Developer', level: 3 })).toBeNull())
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/application`)).toHaveLength(1)
  })

  it('reports a failed change without changing the list', async () => {
    routes({ [`PUT /api/v1/my-jobs/${JOB_A}/saved`]: () => problem(500, { title: 'Error' }) })
    renderAt('/recommendations')
    fireEvent.click((await card('Junior .NET Backend Developer')).getByRole('button', { name: 'Save' }))
    expect(await screen.findByText(/“Junior .NET Backend Developer”: .*server had a problem/)).toBeTruthy()
    expect((await card('Junior .NET Backend Developer')).getByRole('button', { name: 'Save' }).getAttribute('aria-pressed')).toBe('false')
  })
})

describe('Recommendations: privacy and layout', () => {
  it('drops the previous user’s recommendations after switching account', async () => {
    const other = { id: 'user-2', email: 'other@example.test', roles: ['User'] }
    const api = mockFetch({
      [D_TODAY]: never,
      [D_HISTORY_1]: never,
      'GET /api/v1/auth/me': [() => json(200, currentUser), () => json(200, other)],
      'GET /api/v1/security/csrf-token': csrf('token-a'),
      'GET /api/v1/jobs/filter-options': () => json(200, OPTIONS),
      'POST /api/v1/auth/logout': () => noContent(),
      'POST /api/v1/auth/login': () => noContent(),
      [LATEST]: [() => json(200, run()), () => problem(404, { title: 'Not Found' })],
      [LIST]: [() => json(200, recPage([H])), () => json(200, recPage([]))],
      'GET /api/v1/search-profile': never,
      ...commuteDefaults,
    })
    renderAt('/recommendations')
    await card('Junior .NET Backend Developer')
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    fireEvent.change(await screen.findByLabelText('Email'), { target: { value: other.email } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'not-a-real-password-1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    await screen.findByText(other.email)
    expect(await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })).toBeTruthy()
    fireEvent.click(screen.getByRole('link', { name: 'Recommendations' }))
    expect(await screen.findByText('No matches yet')).toBeTruthy()
    expect(screen.queryByText('Junior .NET Backend Developer')).toBeNull()
    expect(api.callsTo('GET', '/api/v1/recommendations')).toHaveLength(2)
    // Nothing private is written to browser storage.
    expect(window.localStorage.length + window.sessionStorage.length).toBe(0)
  })

  it('stops polling when the user signs out during a run', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    const api = routes({
      [LATEST]: () => json(200, running()),
      [RUN_GET]: () => json(200, running()),
      'POST /api/v1/auth/logout': () => noContent(),
    })
    renderAt('/recommendations')
    await (await statusPanel()).findByText('Matching in progress')
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    expect(await screen.findByRole('button', { name: 'Sign in' })).toBeTruthy()
    const before = api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`).length
    await tick()
    await tick()
    expect(api.callsTo('GET', `/api/v1/matching/runs/${RUN_1}`)).toHaveLength(before)
    expect(api.callsTo('POST', `/api/v1/matching/runs/${RUN_1}/cancel`)).toHaveLength(0)
  })

  it('rejects a malformed job link without requesting it', async () => {
    const api = routes()
    renderAt('/recommendations?job=..%2Fadmin')
    expect(await (await details()).findByText('This link is not valid.')).toBeTruthy()
    expect(api.calls.some((call) => call.path.includes('admin'))).toBe(false)
  })

  it('opens details full width on small screens and returns to the list', async () => {
    routes({ [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, H), [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail()) })
    renderAt('/recommendations')
    fireEvent.click((await card('Junior .NET Backend Developer')).getByRole('link', { name: 'Junior .NET Backend Developer' }))
    const heading = await (await details()).findByRole('heading', { name: 'Junior .NET Backend Developer', level: 2 })
    await waitFor(() => expect(document.activeElement).toBe(heading))
    expect(lastLocation).toBe(`/recommendations?job=${JOB_A}`)
    expect(screen.getByRole('region', { name: /recommendations/ }).className).toContain('hidden')
    fireEvent.click((await details()).getByRole('button', { name: 'Back to recommendations' }))
    await waitFor(() => expect(lastLocation).toBe('/recommendations'))
    expect(await card('Junior .NET Backend Developer')).toBeTruthy()
  })
})

describe('Recommendation company link (Phase 7C)', () => {
  const COMPANY = 'e1e1e1e1-e1e1-4e1e-8e1e-e1e1e1e1e1e1'

  it('links a linked company from the recommendation details without requesting company data', async () => {
    const linked = hybrid({ companyId: COMPANY, companyReportAt: '2026-12-15T02:00:00Z' })
    const api = routes({ [LIST]: () => json(200, recPage([linked, R])), [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, linked), [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail()) })
    renderAt(`/recommendations?job=${JOB_A}`)
    const panel = await details()
    const link = await panel.findByRole('link', { name: `View company intelligence for ${linked.job.companyName}` })
    expect(link.getAttribute('href')).toBe(`/companies/${COMPANY}`)
    expect(link.textContent).toContain('report available')
    expect(api.calls.some((call) => call.path.startsWith('/api/v1/companies'))).toBe(false)
  })

  it('shows plain text when the recommendation has no company ID', async () => {
    routes({ [`GET /api/v1/recommendations/${JOB_A}`]: () => json(200, H), [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail()) })
    renderAt(`/recommendations?job=${JOB_A}`)
    const panel = await details()
    await panel.findByRole('heading', { name: 'Junior .NET Backend Developer', level: 2 })
    expect(panel.queryByRole('link', { name: /View company intelligence/ })).toBeNull()
  })
})
