import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { createMemoryRouter, RouterProvider, useLocation } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { commuteDefaults } from '../test/commuteFixtures'
import { csrf, currentUser, json, mockFetch, noContent, problem, type Handler } from '../test/fetchMock'
import {
  HISTORY,
  JOB_A,
  JOB_B,
  ROUND_1,
  ROUND_2,
  appliedRow,
  deferred,
  interview,
  jobSummary,
  personalDetail,
  personalPage,
  personalRow,
  summary,
} from '../test/personalFixtures'
import App from './App'

const LIST = 'GET /api/v1/my-jobs'
const SUMMARY = 'GET /api/v1/my-jobs/summary'
const DETAIL = `GET /api/v1/my-jobs/${JOB_A}`
const HISTORY_ROUTE = `GET /api/v1/my-jobs/${JOB_A}/application/history`
const INTERVIEWS = `GET /api/v1/my-jobs/${JOB_A}/interviews`

const saved = personalRow()
const applied = appliedRow('Interviewing', { interviews: [interview()] })

function routes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, currentUser),
    'GET /api/v1/security/csrf-token': csrf('token-1'),
    [SUMMARY]: () => json(200, summary({ saved: 3, submitted: 5, interviewing: 2, offered: 1, upcomingInterviews: 4, ignored: 6 })),
    [LIST]: () => json(200, personalPage([saved])),
    ...commuteDefaults,
    ...overrides,
  })
}

/** Routes for one applied job opened in the record panel. */
function appliedJobRoutes(overrides: Record<string, Handler | Handler[]> = {}) {
  return routes({
    [LIST]: () => json(200, personalPage([applied])),
    [DETAIL]: () => json(200, personalDetail(applied, 'Call recruiter\n<b>Ask about salary</b>')),
    [HISTORY_ROUTE]: () => json(200, HISTORY),
    [INTERVIEWS]: () => json(200, [interview()]),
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
  const router = createMemoryRouter([{ path: '*', element: <><App /><LocationProbe /></> }], { initialEntries: [path] })
  return render(<RouterProvider router={router} />)
}

const panel = async () => within(await screen.findByRole('complementary', { name: 'Job record' }))
const sectionElement = async (scope: ReturnType<typeof within>, name: string) => (await scope.findByRole('heading', { name })).closest('section')!
const section = async (scope: ReturnType<typeof within>, name: string) => within(await sectionElement(scope, name))

beforeEach(() => {
  vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
})

afterEach(() => {
  vi.restoreAllMocks()
})

describe('My Jobs dashboard', () => {
  it('is in the main navigation and shows the six server counts', async () => {
    const api = routes({ 'GET /api/v1/search-profile': () => problem(404, { code: 'SEARCH_PROFILE_NOT_FOUND' }) })
    renderAt('/search-profile')
    fireEvent.click(await screen.findByRole('link', { name: 'My Jobs' }))
    expect(await screen.findByRole('heading', { name: 'My Jobs', level: 1 })).toBeTruthy()

    const stats = within(screen.getByRole('region', { name: 'Statistics' }))
    for (const [count, label] of [
      ['3', 'Saved jobs'],
      ['5', 'Applications'],
      ['2', 'Interviewing'],
      ['1', 'Offers'],
      ['4', 'Upcoming interviews'],
      ['6', 'Ignored jobs'],
    ]) {
      expect((await stats.findByText(label)).closest('a')!.textContent).toContain(count)
    }
    expect(stats.getByText('Offers').closest('a')!.getAttribute('href')).toBe('/my-jobs?view=applications&applicationStatus=Offered')
    expect(api.callsTo('GET', '/api/v1/my-jobs')).toHaveLength(1)
    expect(api.callsTo('GET', '/api/v1/security/csrf-token')).toHaveLength(0)
  })

  it('welcomes a new user with an empty state', async () => {
    routes({ [SUMMARY]: () => json(200, summary()), [LIST]: () => json(200, personalPage([])) })
    renderAt('/my-jobs')
    expect(await screen.findByText('Nothing tracked yet')).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Browse jobs' }).getAttribute('href')).toBe('/jobs')
  })

  it.each([
    ['Saved', 'view=saved&sort=saved', '/my-jobs?view=saved', 'No saved jobs'],
    ['Applications', 'view=applications&sort=statusChanged', '/my-jobs?view=applications', 'No applications yet'],
    ['Interviews', 'view=interviews&sort=interview', '/my-jobs?view=interviews', 'No interviews recorded'],
    ['Ignored', 'view=ignored&sort=ignored', '/my-jobs?view=ignored', 'No ignored jobs'],
  ])('opens the %s view with server-side filtering', async (tab, apiQuery, url, empty) => {
    const api = routes({ [`${LIST}?${apiQuery}`]: () => json(200, personalPage([])) })
    renderAt('/my-jobs')
    await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })
    fireEvent.click(screen.getByRole('link', { name: tab }))
    expect(await screen.findByText(empty)).toBeTruthy()
    expect(lastLocation).toBe(url)
    expect(screen.getByRole('link', { name: tab }).getAttribute('aria-current')).toBe('page')
    expect(api.callsTo('GET', `/api/v1/my-jobs?${apiQuery}`)).toHaveLength(1)
  })

  it('restores view, filters, sort and page from the URL', async () => {
    const api = routes({
      [`${LIST}?view=applications&q=engineer&applicationStatus=Offered&page=2&sort=applied`]: () =>
        json(200, personalPage([appliedRow('Offered')], { page: 2, totalItems: 21, totalPages: 2, hasPreviousPage: true })),
    })
    renderAt('/my-jobs?view=applications&q=engineer&applicationStatus=Offered&sort=applied&page=2')
    expect(await screen.findByRole('heading', { name: '21 applications' })).toBeTruthy()
    expect((screen.getByRole('searchbox') as HTMLInputElement).value).toBe('engineer')
    expect((screen.getByLabelText('Application status') as HTMLSelectElement).value).toBe('Offered')
    expect((screen.getByLabelText('Sort by') as HTMLSelectElement).value).toBe('applied')
    expect(api.unexpected).toHaveLength(0)
  })

  it('filters by keyword on submit and by status, always from page 1', async () => {
    const api = routes({
      [`${LIST}?page=2`]: () => json(200, personalPage([saved], { page: 2, totalItems: 21, totalPages: 2, hasPreviousPage: true })),
      [`${LIST}?q=C%23`]: () => json(200, personalPage([saved])),
      [`${LIST}?q=C%23&applicationStatus=Screening`]: () => json(200, personalPage([])),
      [`${LIST}?q=C%23&applicationStatus=Screening&interviewStatus=Completed`]: () => json(200, personalPage([])),
    })
    renderAt('/my-jobs?page=2')
    await screen.findByRole('heading', { name: '21 jobs' })
    fireEvent.change(screen.getByRole('searchbox'), { target: { value: 'C#' } })
    expect(api.callsTo('GET', '/api/v1/my-jobs?q=C%23')).toHaveLength(0)
    fireEvent.submit(screen.getByRole('search', { name: 'My jobs' }))
    await waitFor(() => expect(lastLocation).toBe('/my-jobs?q=C%23'))

    fireEvent.change(screen.getByLabelText('Application status'), { target: { value: 'Screening' } })
    expect(await screen.findByText('Nothing matches these filters')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Interview status'), { target: { value: 'Completed' } })
    await waitFor(() => expect(lastLocation).toBe('/my-jobs?q=C%23&applicationStatus=Screening&interviewStatus=Completed'))
  })

  it('keeps a keyword typed as soon as the search box appears', async () => {
    routes({ [`${LIST}?q=C%23`]: () => json(200, personalPage([saved])) })
    // Type inside a MutationObserver callback: it runs right after React commits the
    // page and before React's scheduled effects, like a very fast user.
    let typed = false
    const observer = new MutationObserver(() => {
      const box = screen.queryByRole('searchbox')
      if (!typed && box) {
        typed = true
        fireEvent.change(box, { target: { value: 'C#' } })
      }
    })
    observer.observe(document.body, { childList: true, subtree: true })
    renderAt('/my-jobs')
    await waitFor(() => expect(typed).toBe(true))
    observer.disconnect()
    expect((screen.getByRole('searchbox') as HTMLInputElement).value).toBe('C#')
    fireEvent.submit(screen.getByRole('search', { name: 'My jobs' }))
    await waitFor(() => expect(lastLocation).toBe('/my-jobs?q=C%23'))
  })

  it('paginates on the server', async () => {
    const api = routes({
      [LIST]: () => json(200, personalPage([saved], { totalItems: 25, totalPages: 2, hasNextPage: true })),
      [`${LIST}?page=2`]: () => json(200, personalPage([applied], { page: 2, totalItems: 25, totalPages: 2, hasPreviousPage: true })),
    })
    renderAt('/my-jobs')
    await screen.findByRole('heading', { name: '25 jobs' })
    fireEvent.click(screen.getByRole('button', { name: 'Page 2' }))
    await waitFor(() => expect(api.callsTo('GET', '/api/v1/my-jobs?page=2')).toHaveLength(1))
    expect(lastLocation).toBe('/my-jobs?page=2')
  })

  it('ignores a late response for a view the user already left', async () => {
    const late = deferred()
    routes({
      [`${LIST}?view=saved&sort=saved`]: () => late.promise,
      [`${LIST}?view=ignored&sort=ignored`]: () => json(200, personalPage([personalRow({ job: jobSummary({ id: JOB_B, title: 'Ignored Role' }) })])),
    })
    renderAt('/my-jobs')
    await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })
    fireEvent.click(screen.getByRole('link', { name: 'Saved' }))
    fireEvent.click(screen.getByRole('link', { name: 'Ignored' }))
    expect(await screen.findByRole('heading', { name: 'Ignored Role', level: 3 })).toBeTruthy()
    await act(async () => late.resolve(json(200, personalPage([personalRow({ job: jobSummary({ title: 'Stale Saved' }) })]))))
    expect(screen.queryByText('Stale Saved')).toBeNull()
    expect(screen.getByText('Ignored Role')).toBeTruthy()
  })

  it('returns to sign-in when the session has ended', async () => {
    routes({ [LIST]: () => problem(401, {}), [SUMMARY]: () => problem(401, {}) })
    renderAt('/my-jobs')
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
  })

  it('reports a server failure and retries', async () => {
    routes({ [LIST]: [() => json(503, {}), () => json(200, personalPage([saved]))] })
    renderAt('/my-jobs')
    expect(await screen.findByText(/server had a problem/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByRole('heading', { name: 'Backend Engineer', level: 3 })).toBeTruthy()
  })
})

describe('My Jobs record panel', () => {
  it('shows listing availability and application progress separately, with history and notes as text', async () => {
    const expired = appliedRow('Interviewing', { job: { ...applied.job, availability: 'Expired' } })
    appliedJobRoutes({
      [LIST]: () => json(200, personalPage([expired])),
      [DETAIL]: () => json(200, personalDetail(expired, 'Call recruiter\n<b>Ask about salary</b>')),
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    expect(await record.findByRole('heading', { name: 'Backend Engineer', level: 2 })).toBeTruthy()
    expect(record.getByText('Expired')).toBeTruthy()
    expect(record.getByText(/Your own records for it are kept/)).toBeTruthy()

    const application = await section(record, 'Application')
    expect(application.getAllByText('Interviewing').length).toBeGreaterThan(0)
    const history = within(await record.findByRole('list', { name: 'Status history, oldest first' }))
    const entries = history.getAllByRole('listitem').map((item) => item.textContent)
    expect(entries).toHaveLength(3)
    expect(entries[0]).toContain('Marked as applied')
    expect(entries[1]).toContain('Applied')
    expect(entries[1]).toContain('Screening')
    expect(entries[2]).toContain('Interviewing')

    const notes = await section(record, 'Personal notes')
    // Markup in notes is shown literally and never interpreted.
    expect(notes.getByText(/<b>Ask about salary<\/b>/)).toBeTruthy()
    expect((await sectionElement(record, 'Personal notes')).querySelector('b')).toBeNull()
  })

  it('changes the status freely and refreshes the record, history and statistics', async () => {
    const api = appliedJobRoutes({ [`PATCH /api/v1/my-jobs/${JOB_A}/application/status`]: () => noContent() })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    await record.findByRole('list', { name: 'Status history, oldest first' })
    const counts = () => [SUMMARY, LIST, DETAIL, HISTORY_ROUTE].map((key) => api.callsTo('GET', key.slice(4)).length)
    const before = counts()

    // Backwards and sideways changes are allowed; there is no client-side state machine.
    fireEvent.change(record.getByLabelText('Change status'), { target: { value: 'Applied' } })
    fireEvent.click(record.getByRole('button', { name: 'Update status' }))
    expect(await record.findByText('Status changed to Applied.')).toBeTruthy()
    const patch = api.callsTo('PATCH', `/api/v1/my-jobs/${JOB_A}/application/status`)
    expect(patch[0].body).toEqual({ status: 'Applied' })
    expect(patch[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    await waitFor(() => counts().forEach((count, index) => expect(count).toBe(before[index] + 1)))
  })

  it.each(['Applied', 'Screening', 'Interviewing', 'Offered', 'Accepted', 'Rejected', 'Withdrawn', 'Declined'] as const)(
    'offers and sends the %s status',
    async (status) => {
      const start = status === 'Applied' ? 'Screening' : 'Applied'
      const row = appliedRow(start)
      const api = appliedJobRoutes({
        [LIST]: () => json(200, personalPage([row])),
        [DETAIL]: () => json(200, personalDetail(row)),
        [`PATCH /api/v1/my-jobs/${JOB_A}/application/status`]: () => noContent(),
      })
      renderAt(`/my-jobs?job=${JOB_A}`)
      const record = await panel()
      fireEvent.change(await record.findByLabelText('Change status'), { target: { value: status } })
      fireEvent.click(record.getByRole('button', { name: 'Update status' }))
      await waitFor(() => expect(api.callsTo('PATCH', `/api/v1/my-jobs/${JOB_A}/application/status`)[0]?.body).toEqual({ status }))
    },
  )

  it('keeps a status chosen as soon as the record appears', async () => {
    const api = appliedJobRoutes({ [`PATCH /api/v1/my-jobs/${JOB_A}/application/status`]: () => noContent() })
    // Choose the status inside a MutationObserver callback: it runs right after React
    // commits the record and before React's scheduled effects, like a very fast user.
    let chosen = false
    const observer = new MutationObserver(() => {
      const select = screen.queryByLabelText('Change status')
      if (!chosen && select instanceof HTMLSelectElement) {
        chosen = true
        fireEvent.change(select, { target: { value: 'Rejected' } })
      }
    })
    observer.observe(document.body, { childList: true, subtree: true })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    await waitFor(() => expect(chosen).toBe(true))
    observer.disconnect()
    expect((record.getByLabelText('Change status') as HTMLSelectElement).value).toBe('Rejected')
    fireEvent.click(record.getByRole('button', { name: 'Update status' }))
    await waitFor(() => expect(api.callsTo('PATCH', `/api/v1/my-jobs/${JOB_A}/application/status`)[0]?.body).toEqual({ status: 'Rejected' }))
  })

  it('asks before correcting to Not applied and explains what is kept', async () => {
    const api = appliedJobRoutes({ [`PATCH /api/v1/my-jobs/${JOB_A}/application/status`]: () => noContent() })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    fireEvent.change(await record.findByLabelText('Change status'), { target: { value: 'NotApplied' } })
    fireEvent.click(record.getByRole('button', { name: 'Update status' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Mark as not applied?' }))
    expect(dialog.getByText(/status history, the original applied date and every interview/)).toBeTruthy()
    fireEvent.click(dialog.getByRole('button', { name: 'Cancel' }))
    expect(api.callsTo('PATCH', `/api/v1/my-jobs/${JOB_A}/application/status`)).toHaveLength(0)

    fireEvent.click(record.getByRole('button', { name: 'Update status' }))
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Mark as not applied' }))
    expect(await record.findByText(/history and interviews are kept/)).toBeTruthy()
    expect(api.callsTo('PATCH', `/api/v1/my-jobs/${JOB_A}/application/status`)[0].body).toEqual({ status: 'NotApplied' })
  })

  it('keeps a corrected Not applied record manageable, with history and interviews', async () => {
    const corrected = appliedRow('NotApplied', { interviews: [interview()] })
    appliedJobRoutes({
      [LIST]: () => json(200, personalPage([corrected])),
      [DETAIL]: () => json(200, personalDetail(corrected)),
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    expect(await record.findByText(/corrected to “Not applied”/)).toBeTruthy()
    expect(record.getByRole('button', { name: 'Mark as applied again' })).toBeTruthy()
    expect(record.getByRole('button', { name: 'Ignore' }).hasAttribute('disabled')).toBe(true)
    expect(await record.findByRole('list', { name: 'Interview rounds' })).toBeTruthy()
  })

  it('edits, clears and validates notes, keeping line breaks', async () => {
    const api = appliedJobRoutes({ [`PUT /api/v1/my-jobs/${JOB_A}/notes`]: () => noContent() })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    const notesSection = await sectionElement(record, 'Personal notes')
    const notes = () => within(notesSection)
    fireEvent.click(await notes().findByRole('button', { name: 'Edit notes' }))
    const box = notes().getByLabelText('Personal notes')
    fireEvent.change(box, { target: { value: 'Line one\nLine two' } })
    expect(notes().getByText('17 / 10,000 characters')).toBeTruthy()
    fireEvent.click(notes().getByRole('button', { name: 'Save notes' }))
    expect(await notes().findByText('Notes saved.')).toBeTruthy()
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/notes`)[0].body).toEqual({ personalNotes: 'Line one\nLine two' })

    fireEvent.click(notes().getByRole('button', { name: 'Edit notes' }))
    fireEvent.change(notes().getByLabelText('Personal notes'), { target: { value: 'x'.repeat(10001) } })
    expect(notes().getByText(/at most 10,000 characters/)).toBeTruthy()
    expect(notes().getByRole('button', { name: 'Save notes' }).hasAttribute('disabled')).toBe(true)

    fireEvent.click(notes().getByRole('button', { name: 'Clear' }))
    fireEvent.click(notes().getByRole('button', { name: 'Save notes' }))
    expect(await notes().findByText('Notes cleared.')).toBeTruthy()
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/notes`)[1].body).toEqual({ personalNotes: null })
  })

  it('shows API validation errors for notes without losing the draft', async () => {
    appliedJobRoutes({
      [`PUT /api/v1/my-jobs/${JOB_A}/notes`]: () =>
        problem(400, { title: 'One or more validation errors occurred.', errors: { personalNotes: ['Invalid or unsupported value.'] } }),
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    const notesSection = await sectionElement(record, 'Personal notes')
    const notes = () => within(notesSection)
    fireEvent.click(await notes().findByRole('button', { name: 'Edit notes' }))
    fireEvent.change(notes().getByLabelText('Personal notes'), { target: { value: 'Draft' } })
    fireEvent.click(notes().getByRole('button', { name: 'Save notes' }))
    expect(await notes().findByText(/Notes: Invalid or unsupported value\./)).toBeTruthy()
    expect((notes().getByLabelText('Personal notes') as HTMLTextAreaElement).value).toBe('Draft')
  })

  it.each(['Daily Digest', 'Job Explorer', 'My Jobs', 'Search profile'])('guards dirty notes on %s navigation and refresh', async (name) => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false)
    appliedJobRoutes({ [`PUT /api/v1/my-jobs/${JOB_A}/notes`]: () => noContent() })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const notes = await section(await panel(), 'Personal notes')
    fireEvent.click(await notes.findByRole('button', { name: 'Edit notes' }))
    const draft = notes.getByLabelText('Personal notes') as HTMLTextAreaElement
    fireEvent.change(draft, { target: { value: 'Unsaved' } })
    fireEvent.click(within(screen.getByRole('navigation', { name: 'Main' })).getByRole('link', { name }))
    expect(confirm).toHaveBeenCalledTimes(1)
    expect(lastLocation).toBe(`/my-jobs?job=${JOB_A}`)
    expect(draft.value).toBe('Unsaved')
    expect(window.dispatchEvent(new Event('beforeunload', { cancelable: true }))).toBe(false)
    fireEvent.click(notes.getByRole('button', { name: 'Save notes' }))
    await notes.findByText('Notes saved.')
    expect(window.dispatchEvent(new Event('beforeunload', { cancelable: true }))).toBe(true)
    fireEvent.click(screen.getByRole('link', { name: 'My Jobs' }))
    await waitFor(() => expect(lastLocation).toBe('/my-jobs'))
    expect(confirm).toHaveBeenCalledTimes(1)
  })

  it('drops the unsaved-notes guard in the same update that shows the saved notes', async () => {
    appliedJobRoutes({ [`PUT /api/v1/my-jobs/${JOB_A}/notes`]: () => noContent() })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const notesSection = await sectionElement(await panel(), 'Personal notes')
    const notes = within(notesSection)
    fireEvent.click(await notes.findByRole('button', { name: 'Edit notes' }))
    fireEvent.change(notes.getByLabelText('Personal notes'), { target: { value: 'Unsaved' } })
    // A MutationObserver callback runs right after React commits the DOM and before
    // React's scheduled effects, so it sees the guard exactly as the user would.
    const guardWhenSavedShown: boolean[] = []
    const observer = new MutationObserver(() => {
      if (guardWhenSavedShown.length === 0 && notesSection.textContent?.includes('Notes saved.'))
        guardWhenSavedShown.push(!window.dispatchEvent(new Event('beforeunload', { cancelable: true })))
    })
    observer.observe(notesSection, { childList: true, subtree: true, characterData: true })
    fireEvent.click(notes.getByRole('button', { name: 'Save notes' }))
    await notes.findByText('Notes saved.')
    observer.disconnect()
    expect(guardWhenSavedShown).toEqual([false])
  })

  it('warns before discarding unsaved notes when another job is selected', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false)
    appliedJobRoutes({
      [LIST]: () => json(200, personalPage([applied, personalRow({ job: jobSummary({ id: JOB_B, title: 'Other Job' }) })])),
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    const notes = await section(record, 'Personal notes')
    fireEvent.click(await notes.findByRole('button', { name: 'Edit notes' }))
    fireEvent.change(notes.getByLabelText('Personal notes'), { target: { value: 'Unsaved' } })
    fireEvent.click(await screen.findByRole('link', { name: /Other Job/ }))
    expect(confirm).toHaveBeenCalledWith('You have unsaved notes. Discard them?')
    expect(lastLocation).toBe(`/my-jobs?job=${JOB_A}`)
  })

  it('lets a user keep notes on a job without saving or applying', async () => {
    const created = personalRow({ job: jobSummary(), savedAt: null })
    const api = routes({
      [DETAIL]: [() => problem(404, { title: 'Resource not found.' }), () => json(200, personalDetail(created, 'Remember this'))],
      [`PUT /api/v1/my-jobs/${JOB_A}/notes`]: () => noContent(),
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    expect(await record.findByRole('heading', { name: 'Nothing saved for this job' })).toBeTruthy()
    fireEvent.click(record.getByRole('button', { name: 'Add notes' }))
    fireEvent.change(record.getByRole('textbox', { name: 'Personal notes' }), { target: { value: 'Remember this' } })
    fireEvent.click(record.getByRole('button', { name: 'Save notes' }))
    expect(await record.findByRole('heading', { name: 'Backend Engineer', level: 2 })).toBeTruthy()
    expect(api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/notes`)[0].body).toEqual({ personalNotes: 'Remember this' })
  })
})

describe('My Jobs interviews', () => {
  it('adds a second round in local time and lists both', async () => {
    const second = interview({ id: ROUND_2, scheduledAt: '2027-01-20T01:30:00Z', interviewType: 'OnSite', locationOrMeetingLink: null, notes: null })
    const api = appliedJobRoutes({
      [INTERVIEWS]: [() => json(200, [interview()]), () => json(200, [interview(), second])],
      [`POST /api/v1/my-jobs/${JOB_A}/interviews`]: () => json(201, second),
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    await record.findByRole('list', { name: 'Interview rounds' })
    fireEvent.click(record.getByRole('button', { name: 'Add interview' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Add interview' }))
    fireEvent.click(dialog.getByRole('button', { name: 'Add interview' }))
    expect(await dialog.findByText('Enter the date and time.')).toBeTruthy()
    expect(api.callsTo('POST', `/api/v1/my-jobs/${JOB_A}/interviews`)).toHaveLength(0)

    fireEvent.change(dialog.getByLabelText('Date and time'), { target: { value: '2027-01-20T09:30' } })
    fireEvent.change(dialog.getByLabelText('Interview type'), { target: { value: 'OnSite' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Add interview' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())

    const body = api.callsTo('POST', `/api/v1/my-jobs/${JOB_A}/interviews`)[0].body as Record<string, string>
    expect(body).toMatchObject({ interviewType: 'OnSite', status: 'Scheduled', locationOrMeetingLink: null, notes: null })
    expect(body.scheduledAt).toMatch(/^2027-01-20T09:30:00[+-]\d{2}:\d{2}$/)
    expect(new Date(body.scheduledAt).getTime()).toBe(new Date(2027, 0, 20, 9, 30).getTime())
    const rounds = within(await record.findByRole('list', { name: 'Interview rounds' }))
    await waitFor(() => expect(rounds.getAllByRole('listitem')).toHaveLength(2))
    // A meeting link is shown as text only.
    expect(rounds.getByText('https://meet.example.test/abc').closest('a')).toBeNull()
  })

  it('reschedules, completes and cancels rounds with full replacement bodies', async () => {
    const api = appliedJobRoutes({ [`PUT /api/v1/my-jobs/${JOB_A}/interviews/${ROUND_1}`]: () => noContent() })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    const rounds = within(await record.findByRole('list', { name: 'Interview rounds' }))
    const puts = () => api.callsTo('PUT', `/api/v1/my-jobs/${JOB_A}/interviews/${ROUND_1}`)

    fireEvent.click(rounds.getByRole('button', { name: 'Mark completed' }))
    expect(await record.findByText('Interview marked as completed.')).toBeTruthy()
    expect(puts()[0].body).toEqual({ ...pick(interview()), status: 'Completed' })

    fireEvent.click(rounds.getByRole('button', { name: 'Mark cancelled' }))
    expect(await record.findByText('Interview marked as cancelled.')).toBeTruthy()
    expect(puts()[1].body).toEqual({ ...pick(interview()), status: 'Cancelled' })

    fireEvent.click(rounds.getByRole('button', { name: 'Edit or reschedule' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Edit interview' }))
    fireEvent.change(dialog.getByLabelText('Date and time'), { target: { value: '2027-02-01T15:00' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Save changes' }))
    await waitFor(() => expect(puts()).toHaveLength(3))
    const body = puts()[2].body as Record<string, string>
    expect(new Date(body.scheduledAt).getTime()).toBe(new Date(2027, 1, 1, 15, 0).getTime())
    expect(body).toMatchObject({ interviewType: 'Video', notes: 'Round 1\nBring portfolio', status: 'Scheduled' })
    // Interviews never change the application status.
    expect(api.callsTo('PATCH', `/api/v1/my-jobs/${JOB_A}/application/status`)).toHaveLength(0)
  })

  it('reloads interviews after an ambiguous network failure instead of retrying the POST', async () => {
    const api = appliedJobRoutes({
      [`POST /api/v1/my-jobs/${JOB_A}/interviews`]: () => {
        throw new TypeError('Failed to fetch')
      },
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    await record.findByRole('list', { name: 'Interview rounds' })
    fireEvent.click(record.getByRole('button', { name: 'Add interview' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Add interview' }))
    fireEvent.change(dialog.getByLabelText('Date and time'), { target: { value: '2027-01-20T09:30' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Add interview' }))
    expect(await dialog.findByText(/may not have been saved/)).toBeTruthy()
    await waitFor(() => expect(api.callsTo('GET', `/api/v1/my-jobs/${JOB_A}/interviews`)).toHaveLength(2))
    expect(api.callsTo('POST', `/api/v1/my-jobs/${JOB_A}/interviews`)).toHaveLength(1)
  })

  it('reports a record that is not accessible', async () => {
    appliedJobRoutes({ [`PUT /api/v1/my-jobs/${JOB_A}/interviews/${ROUND_1}`]: () => problem(404, { title: 'Resource not found.' }) })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    fireEvent.click(within(await record.findByRole('list', { name: 'Interview rounds' })).getByRole('button', { name: 'Mark completed' }))
    expect(await record.findByText(/no longer available to you/)).toBeTruthy()
  })
})

describe('My Jobs on small screens', () => {
  it('shows the record instead of the list and returns to the same list', async () => {
    // jsdom has no matchMedia, so the single-column layout is used.
    appliedJobRoutes({ [`${LIST}?view=applications&sort=statusChanged`]: () => json(200, personalPage([applied])) })
    renderAt('/my-jobs?view=applications')
    fireEvent.click(await screen.findByRole('link', { name: /Backend Engineer/ }))
    await waitFor(() => expect(lastLocation).toBe(`/my-jobs?view=applications&job=${JOB_A}`))
    const record = await panel()
    expect(await record.findByRole('heading', { name: 'Backend Engineer', level: 2 })).toBeTruthy()
    expect(screen.getByRole('region', { name: '1 application' }).className).toContain('hidden')

    fireEvent.click(record.getByRole('button', { name: 'Back to my jobs' }))
    await waitFor(() => expect(lastLocation).toBe('/my-jobs?view=applications'))
    expect(screen.queryByRole('complementary', { name: 'Job record' })?.className ?? 'hidden').toContain('hidden')
  })
})

function pick(value: ReturnType<typeof interview>) {
  return {
    scheduledAt: value.scheduledAt,
    interviewType: value.interviewType,
    locationOrMeetingLink: value.locationOrMeetingLink,
    notes: value.notes,
  }
}

describe('My Jobs company link (Phase 7C)', () => {
  const COMPANY = 'e1e1e1e1-e1e1-4e1e-8e1e-e1e1e1e1e1e1'

  it('links the company from the job record and goes there with a way back', async () => {
    const linked = appliedRow('Interviewing', { interviews: [interview()], job: { ...applied.job, companyId: COMPANY, companyReportAt: null } })
    appliedJobRoutes({
      [LIST]: () => json(200, personalPage([linked])),
      [DETAIL]: () => json(200, personalDetail(linked)),
      [`GET /api/v1/companies/${COMPANY}`]: () => json(200, { id: COMPANY, name: 'Acme Sdn Bhd', status: 'NotResearched', publishedAt: null, expiresAt: null, retryAt: null, report: null, sources: [], latestRun: null, enabled: true }),
      [`GET /api/v1/companies/${COMPANY}/jobs?page=1&pageSize=10`]: () => json(200, { items: [], pagination: { page: 1, pageSize: 10, totalItems: 0, totalPages: 0, hasNextPage: false, hasPreviousPage: false } }),
    })
    renderAt(`/my-jobs?job=${JOB_A}`)
    const record = await panel()
    const link = await record.findByRole('link', { name: 'View company intelligence for Acme Sdn Bhd' })
    expect(link.textContent).not.toContain('report available')
    fireEvent.click(link)
    expect(await screen.findByRole('heading', { name: 'Acme Sdn Bhd', level: 1 })).toBeTruthy()
    expect(lastLocation).toBe(`/companies/${COMPANY}`)
    fireEvent.click(screen.getByRole('link', { name: '← Back to My Jobs' }))
    await waitFor(() => expect(lastLocation).toBe(`/my-jobs?job=${JOB_A}`))
  })
})
