import { act, fireEvent, render, renderHook, screen, waitFor, within } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { returnLabel } from '../company/navigation'
import { visibleEntries, formatDigestDate, toMatchView } from '../digest/format'
import { digestReturnTarget } from '../digest/navigation'
import { MAX_TODAY_POLL_FAILURES, useDigestToday } from '../digest/useDigestToday'
import { C_SETTINGS, C_START, commuteDefaults, commuteSettings, completion, available } from '../test/commuteFixtures'
import {
  DIGEST_OLD,
  DIGEST_TODAY,
  D_GET_OLD,
  D_HISTORY_1,
  D_HISTORY_2,
  D_SETTINGS_PUT,
  D_TODAY,
  FILTER_OPTIONS,
  JOB_C,
  digestDetail,
  digestSummary,
  emptyHistory,
  entry,
  historyPage,
  today,
} from '../test/digestFixtures'
import { csrf, currentUser, json, mockFetch, never, noContent, problem, type Handler } from '../test/fetchMock'
import { JOB_A, JOB_B, deferred, jobDetail, jobSummary } from '../test/personalFixtures'
import App from './App'

const IGNORED = { isSaved: false, isIgnored: true, applicationStatus: 'NotApplied' as const, hasApplication: false }
const SAVED = { isSaved: true, isIgnored: false, applicationStatus: 'NotApplied' as const, hasApplication: false }

const A = entry(1, { jobId: JOB_A, title: 'Backend Engineer' })
const B = entry(2, {
  jobId: JOB_B,
  title: 'Data Analyst',
  selectionReason: 'AdditionalPick',
  snapshot: { ...A.snapshot, matchScore: 70, matchGrade: 'Good' },
})
const C = entry(3, { jobId: JOB_C, title: 'Platform Lead', reviewed: true })
C.job = { ...C.job, personal: IGNORED }
const READY = digestDetail([A, B, C], {}, { newJobCount: 2, additionalCount: 1 })

function readyToday(detail = READY) {
  return () => json(200, today('Ready', detail))
}

function routes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, currentUser),
    'GET /api/v1/security/csrf-token': csrf('token-1'),
    [FILTER_OPTIONS]: never,
    'GET /api/v1/search-profile': never,
    [D_HISTORY_1]: emptyHistory,
    ...commuteDefaults,
    [`GET /api/v1/commute/jobs/${JOB_C}`]: () => json(200, { jobId: JOB_C, state: 'NotCalculated' }),
    [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail(A.job)),
    [`GET /api/v1/jobs/${JOB_B}`]: () => json(200, jobDetail(B.job)),
    [`GET /api/v1/jobs/${JOB_C}`]: () => json(200, jobDetail(C.job)),
    ...overrides,
  })
}

function renderAt(path: string) {
  const router = createMemoryRouter([{ path: '*', element: <App /> }], { initialEntries: [path] })
  render(<RouterProvider router={router} />)
  return router
}

const here = (router: ReturnType<typeof renderAt>) => `${router.state.location.pathname}${router.state.location.search}`
const list = () => within(screen.getByRole('region', { name: 'Digest jobs' }))
const cardTitles = () => list().queryAllByRole('heading', { level: 3 }).map((heading) => heading.textContent)
const detail = () => within(screen.getByRole('complementary', { name: 'Digest job details' }))

beforeEach(() => {
  vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined)
})

afterEach(() => {
  vi.useRealTimers()
})

describe('Daily Digest routing and navigation', () => {
  it('is the default page after sign-in and from /', async () => {
    routes({ [D_TODAY]: never })
    const router = renderAt('/')
    expect(await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })).toBeTruthy()
    expect(router.state.location.pathname).toBe('/daily-digest')
  })

  it('keeps a protected deep link as the destination after sign-in', async () => {
    const api = mockFetch({
      'GET /api/v1/auth/me': [() => problem(401, { title: 'Unauthorized' }), () => json(200, currentUser)],
      'GET /api/v1/security/csrf-token': csrf('anon'),
      'POST /api/v1/auth/login': noContent,
      'GET /api/v1/my-jobs/summary': never,
      'GET /api/v1/my-jobs': never,
    })
    const router = renderAt('/my-jobs')
    await screen.findByRole('heading', { name: 'Sign in' })
    fireEvent.change(screen.getByLabelText('Email'), { target: { value: 'person@example.test' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'Secret!1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/my-jobs'))
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(0)
  })

  it('lists Daily Digest, Job Explorer, Recommendations and My Jobs first, keeping settings and profile entries', async () => {
    routes({ [D_TODAY]: never })
    renderAt('/daily-digest')
    const nav = within(await screen.findByRole('navigation', { name: 'Main' }))
    const names = nav.getAllByRole('link').map((link) => link.textContent)
    expect(names.slice(0, 4)).toEqual(['Daily Digest', 'Job Explorer', 'Recommendations', 'My Jobs'])
    expect(names).toContain('Search profile')
    expect(screen.getByRole('link', { name: 'Commute settings' })).toBeTruthy()
    expect(nav.getByRole('link', { name: 'Daily Digest' }).getAttribute('aria-current')).toBe('page')
  })

  it('labels company returns and validates the Search Profile return target', () => {
    expect(returnLabel('/daily-digest')).toBe('Back to Daily Digest')
    expect(digestReturnTarget({ digestReturn: { search: '?view=all' } })).toBe('/daily-digest?view=all')
    expect(digestReturnTarget({ digestReturn: { search: '//evil.example' } })).toBeNull()
    expect(digestReturnTarget(null)).toBeNull()
  })
})

describe('Daily Digest first use and settings', () => {
  it('explains the Digest and turns it on once, with CSRF and only { enabled }', async () => {
    const put = deferred()
    const api = routes({
      [D_TODAY]: [() => json(200, today('Disabled', null, { enabled: false, schedulerEnabled: true })), () => json(200, today('WaitingForSchedule'))],
      [D_SETTINGS_PUT]: () => put.promise,
    })
    renderAt('/daily-digest')
    const onboarding = within(await screen.findByTestId('digest-onboarding'))
    for (const text of [/Up to 20 jobs/, /08:00 Malaysia time/, /last 30 days are not repeated/, /never calculated automatically/]) {
      expect(onboarding.getByText(text)).toBeTruthy()
    }
    expect(onboarding.getByRole('link', { name: 'Search Profile' }).getAttribute('href')).toBe('/search-profile')
    expect(screen.queryByTestId('digest-settings')).toBeNull()

    const button = onboarding.getByRole('button', { name: 'Turn on Daily Digest' })
    fireEvent.click(button)
    fireEvent.click(button)
    expect(await onboarding.findByRole('button', { name: 'Turning on…' })).toHaveProperty('disabled', true)
    put.resolve(json(200, { enabled: true, schedulerEnabled: true }))
    expect(await screen.findByRole('heading', { name: 'Today’s Digest has not been prepared yet' })).toBeTruthy()

    const puts = api.callsTo('PUT', '/api/v1/daily-digest/settings')
    expect(puts).toHaveLength(1)
    expect(puts[0].body).toEqual({ enabled: true })
    expect(puts[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(2)
    expect(screen.getByRole('switch', { name: 'Daily Digest' }).getAttribute('aria-checked')).toBe('true')
    expect(screen.getByText('Weekdays · 08:00 Malaysia time · up to 20 jobs')).toBeTruthy()
    // The schedule is information only.
    expect(screen.queryByRole('spinbutton')).toBeNull()
    expect(screen.queryByLabelText(/time zone|weekend/i)).toBeNull()
  })

  it('turns it off from the toggle while keeping the published Digest and history', async () => {
    const api = routes({
      [D_TODAY]: [readyToday(), () => json(200, today('Ready', READY, { enabled: false, schedulerEnabled: true }))],
      [D_SETTINGS_PUT]: () => json(200, { enabled: false, schedulerEnabled: true }),
      [D_HISTORY_1]: () => json(200, historyPage([digestSummary()])),
    })
    renderAt('/daily-digest')
    await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })
    fireEvent.click(screen.getByRole('switch', { name: 'Daily Digest' }))
    expect(await screen.findByText('Off. Previous Digests stay available.')).toBeTruthy()
    expect(api.callsTo('PUT', '/api/v1/daily-digest/settings')[0].body).toEqual({ enabled: false })
    expect(screen.getByRole('heading', { name: 'Backend Engineer', level: 3 })).toBeTruthy()
    expect(within(screen.getByRole('region', { name: 'Previous Digests' })).getByText(/3 jobs/)).toBeTruthy()
  })

  it('reports a failed save without changing the setting', async () => {
    routes({
      [D_TODAY]: () => json(200, today('Disabled', null, { enabled: false, schedulerEnabled: true })),
      [D_SETTINGS_PUT]: () => problem(500, { title: 'Server error' }),
    })
    renderAt('/daily-digest')
    fireEvent.click(await screen.findByRole('button', { name: 'Turn on Daily Digest' }))
    expect(await screen.findByText('Your Daily Digest setting could not be saved. Please try again.')).toBeTruthy()
    expect(screen.getByTestId('digest-onboarding')).toBeTruthy()
  })
})

describe('Daily Digest statuses', () => {
  it.each([
    ['ProfileRequired', 'Your Search Profile is needed'],
    ['SchedulerDisabled', 'Digest preparation is paused'],
    ['WaitingForSchedule', 'Today’s Digest has not been prepared yet'],
    ['Preparing', 'Today’s Digest is being prepared'],
    ['Failed', 'Today’s Digest could not be prepared'],
    ['Weekend', 'No Digest on weekends'],
    ['MissedWindow', 'No Digest today'],
  ])('shows %s from the server status', async (status, heading) => {
    routes({ [D_TODAY]: () => json(200, today(status)) })
    renderAt('/daily-digest')
    const panel = within(await screen.findByTestId('digest-status'))
    expect(panel.getByRole('heading', { name: heading })).toBeTruthy()
    expect(screen.queryByRole('alert')).toBeNull()
    // Only Preparing says that work is running; nothing shows a countdown or a percentage.
    expect(/being prepared|checks again/.test(panel.getByRole('heading').closest('section')!.textContent!)).toBe(status === 'Preparing')
    expect(/\d+\s?%|remaining time|minutes left/i.test(document.body.textContent!)).toBe(false)
  })

  it('links ProfileRequired to the Search Profile with a way back', async () => {
    routes({
      [D_TODAY]: () => json(200, today('ProfileRequired')),
      'GET /api/v1/search-profile': () => problem(404, { code: 'SEARCH_PROFILE_NOT_FOUND' }),
      [D_HISTORY_2]: emptyHistory,
    })
    const router = renderAt('/daily-digest?history=2')
    fireEvent.click(await screen.findByRole('link', { name: 'Open Search Profile' }))
    expect(await screen.findByRole('heading', { name: 'Search profile', level: 1 })).toBeTruthy()
    fireEvent.click(screen.getByRole('link', { name: /Back to Daily Digest/ }))
    await waitFor(() => expect(here(router)).toBe('/daily-digest?history=2'))
  })

  it('treats a published Digest with no jobs as a normal result', async () => {
    routes({ [D_TODAY]: () => json(200, today('Empty', digestDetail([], {}, { newJobCount: 0, additionalCount: 0, matchingMode: 'None' }))) })
    renderAt('/daily-digest')
    expect(await screen.findByRole('heading', { name: 'No jobs in this Digest' })).toBeTruthy()
    expect(screen.getByText(/Nothing went wrong/)).toBeTruthy()
    expect(screen.queryByRole('alert')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Calculate commutes' })).toBeNull()
  })

  it('shows the Malaysia date, publication time and the server counts', async () => {
    routes({ [D_TODAY]: readyToday() })
    renderAt('/daily-digest')
    expect((await screen.findByTestId('digest-date')).textContent).toBe(`${formatDigestDate('2026-12-17')} · published 8:00 am Malaysia time`)
    const summary = within(screen.getByTestId('digest-summary'))
    const values = summary.getAllByRole('definition').map((node) => node.textContent)
    expect(values).toEqual(['3', '2', '1', '1', '2'])
    const bar = summary.getByRole('progressbar', { name: 'Jobs reviewed' })
    expect(bar.getAttribute('aria-valuenow')).toBe('1')
    expect(bar.getAttribute('aria-valuemax')).toBe('3')
    expect(bar.getAttribute('aria-valuetext')).toBe('1 of 3 reviewed')
  })

  it('shows an error with Try again when today cannot be read', async () => {
    const api = routes({ [D_TODAY]: [() => problem(500, { title: 'Server error' }), readyToday()] })
    renderAt('/daily-digest')
    expect(await screen.findByText('Today’s Digest could not be loaded.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })).toBeTruthy()
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(2)
  })
})

describe('Daily Digest polling', () => {
  function hook() {
    return renderHook(({ key }) => useDigestToday(key), { initialProps: { key: '0' } })
  }
  const advance = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms))
  const settle = () => advance(0)

  it('follows the server hint into preparation and then publication', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const api = mockFetch({ [D_TODAY]: [
      () => json(200, { ...today('WaitingForSchedule'), nextCheckSeconds: 60 }),
      () => json(200, today('Preparing')), readyToday(),
    ] })
    hook()
    await settle()
    const reads = () => api.callsTo('GET', '/api/v1/daily-digest/today').length
    await advance(59_999)
    expect(reads()).toBe(1)
    await advance(1)
    expect(reads()).toBe(2)
    await advance(10_000)
    expect(reads()).toBe(3)
    await advance(60_000)
    expect(reads()).toBe(3)
  })

  it('polls only while Preparing, without overlap, and stops when published', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const slow = deferred()
    const api = mockFetch({ [D_TODAY]: [() => json(200, today('Preparing')), () => slow.promise, readyToday()] })
    const { result } = hook()
    await settle()
    expect(result.current.load.status).toBe('ready')
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(1)
    await advance(10_000)
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(2)
    // The slow response is still open: nothing else is sent.
    await advance(30_000)
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(2)
    slow.resolve(json(200, today('Preparing')))
    await advance(10_000)
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(3)
    await settle()
    expect(result.current.load.status === 'ready' && result.current.load.today.status).toBe('Ready')
    await advance(120_000)
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(3)
  })

  it('queues Try again behind an open request instead of sending a second one', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const open = deferred()
    const api = mockFetch({ [D_TODAY]: [() => open.promise, () => json(200, today('Weekend'))] })
    const { result } = hook()
    act(() => result.current.reload())
    act(() => result.current.reload())
    await settle()
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(1)
    open.resolve(json(200, today('Preparing')))
    await settle()
    await settle()
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(2)
    expect(result.current.load.status === 'ready' && result.current.load.today.status).toBe('Weekend')
  })

  it.each(['WaitingForSchedule', 'SchedulerDisabled', 'Failed', 'Disabled', 'Weekend'])('does not poll while %s', async (status) => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const api = mockFetch({ [D_TODAY]: () => json(200, today(status)) })
    const { result } = hook()
    await settle()
    expect(result.current.load.status).toBe('ready')
    await advance(600_000)
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(1)
  })

  it('pauses while the page is hidden and resumes when it is shown', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const api = mockFetch({ [D_TODAY]: () => json(200, today('Preparing')) })
    const hidden = vi.spyOn(document, 'hidden', 'get').mockReturnValue(true)
    const { result } = hook()
    await settle()
    expect(result.current.load.status).toBe('ready')
    await advance(60_000)
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(1)
    hidden.mockReturnValue(false)
    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })
    await settle()
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(2)
  })

  it('stops after repeated failures and resumes on request', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const fail = () => problem(503, { title: 'Unavailable' })
    const api = mockFetch({ [D_TODAY]: [() => json(200, today('Preparing')), fail, fail, fail, () => json(200, today('Preparing'))] })
    const { result } = hook()
    await settle()
    expect(result.current.load.status).toBe('ready')
    for (let index = 0; index < MAX_TODAY_POLL_FAILURES; index++) await advance(10_000)
    expect(result.current.pollPaused).toBe(true)
    expect(result.current.load.status === 'error' && result.current.load.previous?.status).toBe('Preparing')
    await advance(120_000)
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(1 + MAX_TODAY_POLL_FAILURES)
    act(() => result.current.reload())
    await settle()
    expect(result.current.pollPaused).toBe(false)
    await settle()
    expect(result.current.load.status).toBe('ready')
  })

  it('ignores a late response after unmount (sign-out or account change) and sends nothing more', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const late = deferred()
    const api = mockFetch({ [D_TODAY]: [() => json(200, today('Preparing')), () => late.promise] })
    const { result, unmount } = hook()
    await settle()
    expect(result.current.load.status).toBe('ready')
    await advance(10_000)
    unmount()
    late.resolve(json(200, readyToday()()))
    await advance(60_000)
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(2)
  })

  it('ignores a response for an earlier key', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const first = deferred()
    mockFetch({ [D_TODAY]: [() => first.promise, () => json(200, today('Weekend'))] })
    const { result, rerender } = hook()
    rerender({ key: '1' })
    await settle()
    expect(result.current.load.status === 'ready' && result.current.load.today.status).toBe('Weekend')
    first.resolve(json(200, today('Preparing')))
    await act(async () => {
      await Promise.resolve()
    })
    expect(result.current.load.status === 'ready' && result.current.load.today.status).toBe('Weekend')
  })
})

describe('Daily Digest review workflow', () => {
  it('shows To Review by default in the original order and All jobs with every rank', async () => {
    routes({ [D_TODAY]: readyToday() })
    const router = renderAt('/daily-digest')
    await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })
    expect(cardTitles()).toEqual(['Backend Engineer', 'Data Analyst'])
    expect(list().getByRole('button', { name: 'To review (2)' }).getAttribute('aria-pressed')).toBe('true')
    expect(list().getByText('Newly discovered')).toBeTruthy()
    expect(list().getByText('Additional pick')).toBeTruthy()

    fireEvent.click(list().getByRole('button', { name: 'All jobs (3)' }))
    await waitFor(() => expect(cardTitles()).toEqual(['Backend Engineer', 'Data Analyst', 'Platform Lead']))
    expect(here(router)).toBe('/daily-digest?view=all')
    const lead = within(list().getByRole('heading', { name: 'Platform Lead' }).closest('li')!)
    expect(lead.getByText('#3')).toBeTruthy()
    expect(lead.getByText('Ignored')).toBeTruthy()
    expect(lead.getByText('82')).toBeTruthy()
  })

  it('keeps saved jobs in To Review and never reorders by score', () => {
    const saved = { ...B, job: { ...B.job, personal: SAVED }, snapshot: { ...B.snapshot, matchScore: 99 } }
    expect(visibleEntries([C, saved, A], 'review').map((item) => item.rank)).toEqual([1, 2])
    expect(visibleEntries([C, saved, A], 'all').map((item) => item.rank)).toEqual([1, 2, 3])
  })

  it('after Ignore, re-reads the Digest, updates progress, keeps the job in All and selects the next job', async () => {
    const afterIgnore = digestDetail([{ ...A, reviewed: true, job: { ...A.job, personal: IGNORED } }, B, C])
    const api = routes({
      [D_TODAY]: [readyToday(), () => json(200, today('Ready', afterIgnore))],
      [`PUT /api/v1/my-jobs/${JOB_A}/ignored`]: noContent,
    })
    const router = renderAt(`/daily-digest?job=${JOB_A}`)
    await waitFor(() => expect(detail().getByRole('heading', { name: 'Backend Engineer', level: 2 })).toBeTruthy())
    fireEvent.click(detail().getByRole('button', { name: 'Ignore' }))

    // The router's location updates before React renders it: wait for both.
    await waitFor(() => {
      expect(here(router)).toBe(`/daily-digest?job=${JOB_B}`)
      expect(detail().getByRole('heading', { name: 'Data Analyst', level: 2 })).toBeTruthy()
    })
    expect(cardTitles()).toEqual(['Data Analyst'])
    const bar = screen.getByRole('progressbar', { name: 'Jobs reviewed' })
    expect(bar.getAttribute('aria-valuetext')).toBe('2 of 3 reviewed')
    expect(api.callsTo('GET', '/api/v1/daily-digest/today')).toHaveLength(2)
    expect(api.callsTo('GET', `/api/v1/jobs/${JOB_A}`).length).toBeGreaterThanOrEqual(1)

    fireEvent.click(list().getByRole('button', { name: 'All jobs (3)' }))
    await waitFor(() => expect(cardTitles()).toEqual(['Backend Engineer', 'Data Analyst', 'Platform Lead']))
  })

  it('returns a restored job to To Review', async () => {
    const restored = digestDetail([A, B, { ...C, reviewed: false, job: { ...C.job, personal: { ...IGNORED, isIgnored: false } } }])
    routes({
      [D_TODAY]: [readyToday(), () => json(200, today('Ready', restored))],
      [`DELETE /api/v1/my-jobs/${JOB_C}/ignored`]: noContent,
    })
    renderAt(`/daily-digest?view=all&job=${JOB_C}`)
    await waitFor(() => expect(detail().getByRole('heading', { name: 'Platform Lead', level: 2 })).toBeTruthy())
    fireEvent.click(detail().getByRole('button', { name: 'Restore' }))
    await waitFor(() => expect(list().getByRole('button', { name: 'To review (3)' })).toBeTruthy())
    fireEvent.click(list().getByRole('button', { name: 'To review (3)' }))
    await waitFor(() => expect(cardTitles()).toEqual(['Backend Engineer', 'Data Analyst', 'Platform Lead']))
  })

  it('shows a closing message when everything is reviewed', async () => {
    const done = digestDetail([{ ...A, reviewed: true }, { ...B, reviewed: true }])
    routes({ [D_TODAY]: () => json(200, today('Ready', done)) })
    renderAt('/daily-digest')
    expect(await screen.findByTestId('digest-all-reviewed')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Show all jobs' }))
    await waitFor(() => expect(cardTitles()).toEqual(['Backend Engineer', 'Data Analyst']))
  })
})

describe('Daily Digest detail', () => {
  it('separates the published snapshot from the current listing and application link', async () => {
    const current = jobDetail(jobSummary({ id: JOB_A, title: 'Backend Engineer (updated)' }), { description: 'Current description <b>text</b>' })
    routes({ [D_TODAY]: readyToday(), [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, current) })
    renderAt(`/daily-digest?job=${JOB_A}`)
    await screen.findByRole('complementary', { name: 'Digest job details' })
    expect(await detail().findByRole('heading', { name: 'Backend Engineer (updated)', level: 2 })).toBeTruthy()
    const apply = await detail().findByRole('link', { name: /Apply on/ })
    expect(apply.getAttribute('href')).toBe(current.application!.url)
    expect(detail().getByText(/does not mark the job as applied/)).toBeTruthy()
    expect(detail().getByText('Current description <b>text</b>')).toBeTruthy()

    const snapshot = within(detail().getByTestId('digest-snapshot'))
    expect(snapshot.getByRole('heading', { name: 'Match details when this Digest was published' })).toBeTruthy()
    expect(snapshot.getByText(/do not change if your Search Profile or the listing changes later/)).toBeTruthy()
    expect(snapshot.getByText('C#')).toBeTruthy()
    expect(snapshot.getByText('Azure')).toBeTruthy()
    expect(snapshot.getByText('Kubernetes')).toBeTruthy()
    expect(snapshot.getByText('Travel')).toBeTruthy()
    expect(snapshot.getByText('Strong role fit')).toBeTruthy()
    expect(snapshot.getByText('Salary not stated')).toBeTruthy()
    expect(snapshot.getByText(/It is not a chance of getting an interview/)).toBeTruthy()
    expect(snapshot.getByText('Score breakdown')).toBeTruthy()
  })

  it('keeps a closed job at its rank without an application link', async () => {
    const closed = { ...A, job: { ...A.job, availability: 'Closed' as const } }
    routes({
      [D_TODAY]: readyToday(digestDetail([closed, B])),
      [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail(closed.job)),
    })
    renderAt(`/daily-digest?job=${JOB_A}`)
    await screen.findByRole('complementary', { name: 'Digest job details' })
    expect(await detail().findByTestId('digest-closed')).toBeTruthy()
    expect(detail().queryByRole('link', { name: /Apply on/ })).toBeNull()
    expect(detail().getByText(/#1 in this Digest/)).toBeTruthy()
    expect(cardTitles()).toEqual(['Backend Engineer', 'Data Analyst'])
  })

  it('does not call an unverified or unknown listing closed', async () => {
    const unknown = { ...A, job: { ...A.job, availability: 'Unknown' as const } }
    routes({
      [D_TODAY]: readyToday(digestDetail([unknown, B])),
      [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail(unknown.job, { application: null })),
    })
    renderAt(`/daily-digest?job=${JOB_A}`)
    await screen.findByRole('complementary', { name: 'Digest job details' })
    expect(await detail().findByText(/No eligible application link is available/)).toBeTruthy()
    expect(detail().queryByTestId('digest-closed')).toBeNull()
  })

  it('shows snapshots without a score or grade as stored', () => {
    const view = toMatchView({ ...A.snapshot, matchScore: null, matchGrade: null })
    expect(view.matchScore).toBeNull()
    expect(view.matchGrade).toBeNull()
    expect(view.matchedSkills).toEqual(['C#'])
  })

  it('links the company without fetching research', async () => {
    const linked = { ...A, job: { ...A.job, companyId: 'e1e1e1e1-e1e1-4e1e-8e1e-e1e1e1e1e1e1', companyReportAt: null } }
    const api = routes({ [D_TODAY]: readyToday(digestDetail([linked, B])), [`GET /api/v1/jobs/${JOB_A}`]: () => json(200, jobDetail(linked.job)) })
    renderAt(`/daily-digest?job=${JOB_A}`)
    await screen.findByRole('complementary', { name: 'Digest job details' })
    const links = await detail().findAllByRole('link', { name: /Acme Sdn Bhd/ })
    for (const link of links) expect(link.getAttribute('href')).toBe('/companies/e1e1e1e1-e1e1-4e1e-8e1e-e1e1e1e1e1e1')
    expect(api.calls.filter((call) => call.path.startsWith('/api/v1/companies'))).toHaveLength(0)
  })
})

describe('Daily Digest company return', () => {
  it('comes Back from a company page to the same Digest view and job', async () => {
    const companyId = 'e1e1e1e1-e1e1-4e1e-8e1e-e1e1e1e1e1e1'
    const linked = { ...B, job: { ...B.job, companyId, companyReportAt: null } }
    routes({
      [D_TODAY]: readyToday(digestDetail([A, linked, C])),
      [`GET /api/v1/jobs/${JOB_B}`]: () => json(200, jobDetail(linked.job)),
      [`GET /api/v1/companies/${companyId}`]: never,
      [`GET /api/v1/companies/${companyId}/jobs?page=1&pageSize=10`]: never,
    })
    const router = renderAt(`/daily-digest?view=all&job=${JOB_B}`)
    await screen.findByRole('complementary', { name: 'Digest job details' })
    fireEvent.click(await detail().findByRole('link', { name: /View company intelligence/ }))
    const back = await screen.findByRole('link', { name: /Back to Daily Digest/ })
    fireEvent.click(back)
    await waitFor(() => expect(here(router)).toBe(`/daily-digest?view=all&job=${JOB_B}`))
  })
})

describe('Daily Digest history', () => {
  it('lists previous Digests by server page and opens one with a historical indicator', async () => {
    const old = digestSummary({ id: DIGEST_OLD, digestDate: '2026-12-16', jobCount: 1, newJobCount: 1, additionalCount: 0 })
    const api = routes({
      [D_TODAY]: readyToday(),
      [D_HISTORY_1]: () => json(200, historyPage([digestSummary(), old], { totalItems: 12, totalPages: 2, hasNextPage: true })),
      [D_HISTORY_2]: () => json(200, historyPage([old], { page: 2, totalItems: 12, totalPages: 2, hasPreviousPage: true })),
      [D_GET_OLD]: () => json(200, digestDetail([entry(1, { jobId: JOB_B, title: 'Data Analyst' })], {}, { id: DIGEST_OLD, digestDate: '2026-12-16' })),
    })
    const router = renderAt('/daily-digest')
    const history = within(await screen.findByRole('region', { name: 'Previous Digests' }))
    expect(await history.findByText('1 job · 1 new · 0 additional')).toBeTruthy()
    expect(api.calls.filter((call) => call.path.startsWith(`/api/v1/daily-digest/${DIGEST_OLD}`))).toHaveLength(0)

    fireEvent.click(history.getByRole('button', { name: /next/i }))
    await waitFor(() => expect(here(router)).toBe('/daily-digest?history=2'))
    await waitFor(() => expect(api.callsTo('GET', '/api/v1/daily-digest/history?page=2&pageSize=10')).toHaveLength(1))

    fireEvent.click(await history.findByRole('link', { name: /Wed, 16 Dec 2026/ }))
    await waitFor(() => expect(here(router)).toBe(`/daily-digest?digest=${DIGEST_OLD}&history=2`))
    expect(await screen.findByTestId('digest-historical')).toBeTruthy()
    expect(window.scrollTo).toHaveBeenCalledWith({ top: 0 })
    expect((await screen.findByTestId('digest-date')).textContent).toContain(formatDigestDate('2026-12-16'))
    expect(await screen.findByRole('heading', { name: 'Data Analyst', level: 3 })).toBeTruthy()

    fireEvent.click(screen.getByRole('link', { name: 'Back to today' }))
    await waitFor(() => expect(here(router)).toBe('/daily-digest?history=2'))
    expect(await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })).toBeTruthy()
    expect(screen.queryByTestId('digest-historical')).toBeNull()
  })

  it('reports an unavailable Digest without showing another account’s data', async () => {
    routes({ [D_TODAY]: readyToday(), [D_GET_OLD]: () => problem(404, { title: 'Not Found' }) })
    renderAt(`/daily-digest?digest=${DIGEST_OLD}`)
    expect(await screen.findByRole('heading', { name: 'This Digest is not available' })).toBeTruthy()
    expect(screen.queryByRole('heading', { name: 'Backend Engineer', level: 3 })).toBeNull()
  })

  it('ignores a malformed Digest id', async () => {
    const api = routes({ [D_TODAY]: readyToday() })
    renderAt('/daily-digest?digest=../../admin')
    expect(await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })).toBeTruthy()
    expect(api.calls.filter((call) => call.path.includes('admin'))).toHaveLength(0)
  })
})

describe('Daily Digest commute', () => {
  it('calculates only on request: the batch sends the Digest and one job sends its Digest and job', async () => {
    const api = routes({
      [D_TODAY]: readyToday(),
      [C_SETTINGS]: () => json(200, commuteSettings()),
      [C_START]: [() => json(200, completion([available(JOB_A), available(JOB_B)], { status: 'Succeeded', processed: 2, total: 2 })), () => json(200, completion([available(JOB_A)], { status: 'Succeeded', processed: 1, total: 1 }))],
    })
    renderAt(`/daily-digest?job=${JOB_A}`)
    const panel = within((await screen.findByRole('heading', { name: 'Commute estimates' })).closest('section')!)
    await panel.findByText(/Morning commute · Driving/)
    expect(api.callsTo('POST', '/api/v1/commute/runs')).toHaveLength(0)
    expect(panel.getByText(/open jobs in this Digest, in Digest order/)).toBeTruthy()

    fireEvent.click(panel.getByRole('button', { name: 'Calculate commutes' }))
    expect(await panel.findByText(/Estimates are shown on the Digest cards and job details\./)).toBeTruthy()
    expect(api.callsTo('POST', '/api/v1/commute/runs')[0].body).toEqual({ mode: 'Digest', digestId: DIGEST_TODAY })
    expect(api.callsTo('POST', '/api/v1/commute/runs')[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    // Rankings do not change.
    expect(cardTitles()).toEqual(['Backend Engineer', 'Data Analyst'])

    fireEvent.click(panel.getByRole('button', { name: 'Dismiss' }))
    const single = within(await detail().findByTestId('commute-information'))
    fireEvent.click(await single.findByRole('button', { name: /calculate commute/i }))
    await waitFor(() => expect(api.callsTo('POST', '/api/v1/commute/runs')).toHaveLength(2))
    expect(api.callsTo('POST', '/api/v1/commute/runs')[1].body).toEqual({ mode: 'Digest', digestId: DIGEST_TODAY, jobId: JOB_A })
  })

  it('guides to Commute settings when no origin is saved', async () => {
    routes({ [D_TODAY]: readyToday() })
    renderAt('/daily-digest')
    const panel = within((await screen.findByRole('heading', { name: 'Commute estimates' })).closest('section')!)
    expect(await panel.findByText('Set your starting location to calculate commutes.')).toBeTruthy()
    expect(panel.getByRole('link', { name: 'Commute settings' }).getAttribute('href')).toBe('/commute-settings')
    expect(panel.getByRole('button', { name: 'Calculate commutes' })).toHaveProperty('disabled', true)
  })
})

describe('Daily Digest privacy and accessibility', () => {
  it('stores nothing in the browser and renders source text as text', async () => {
    const setItem = vi.spyOn(Storage.prototype, 'setItem')
    const hostile = { ...A, job: { ...A.job, title: '<img src=x onerror=alert(1)>' } }
    routes({ [D_TODAY]: readyToday(digestDetail([hostile, B])) })
    renderAt('/daily-digest')
    expect(await screen.findByRole('heading', { name: '<img src=x onerror=alert(1)>', level: 3 })).toBeTruthy()
    expect(document.querySelector('img')).toBeNull()
    expect(setItem).not.toHaveBeenCalled()
  })

  it('gives the cards, view switch and progress accessible names', async () => {
    routes({ [D_TODAY]: readyToday() })
    renderAt('/daily-digest')
    const link = (await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })).closest('a')!
    expect(link.getAttribute('aria-labelledby')).toBe(`digest-title-${JOB_A}`)
    expect(screen.getByRole('group', { name: 'Digest view' })).toBeTruthy()
    expect(screen.getByRole('progressbar', { name: 'Jobs reviewed' })).toBeTruthy()
  })
})
