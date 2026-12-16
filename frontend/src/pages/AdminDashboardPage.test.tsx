import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { formatDateTime } from '../admin/format'
import { UNCERTAIN_OUTCOME_MESSAGE, parseExpiryDays } from '../admin/GenerateInvitationDialog'
import { apiRequest } from '../services/api'
import { isOpenedAsModal } from '../test/dialogPolyfill'
import { csrf, currentUser, json, mockFetch, never, noContent, problem, type Handler } from '../test/fetchMock'
import type { InvitationCapacity, InvitationSummary } from '../types/api'
import App from './App'

const CAPACITY = 'GET /api/v1/invitations/capacity'
const LIST_PAGE_1 = 'GET /api/v1/invitations?page=1&pageSize=25'
const LIST_PAGE_2 = 'GET /api/v1/invitations?page=2&pageSize=25'
const CREATE = 'POST /api/v1/invitations'
const CSRF = 'GET /api/v1/security/csrf-token'

const adminUser = { id: 'admin-1', email: 'admin@example.test', roles: ['Admin'] }
const SECRET_CODE = 'PLAINTEXT-SECRET-CODE-123'
const SECRET_HASH = 'A1B2C3D4E5F6VERIFIERHASH'

function capacity(overrides: Partial<InvitationCapacity> = {}): InvitationCapacity {
  return { maxUsers: 10, activeUsers: 2, reservedInvitations: 3, remainingSlots: 5, ...overrides }
}

function invitation(id: number, status: InvitationSummary['status'], extra: Partial<InvitationSummary> = {}) {
  return {
    id,
    status,
    createdAt: '2026-11-19T10:00:00Z',
    expiresAt: '2026-11-26T10:00:00Z',
    redeemedAt: null,
    createdByUserId: 'admin-1',
    redeemedByUserId: null,
    redeemedByEmail: null,
    revokedAt: null,
    ...extra,
  } satisfies InvitationSummary
}

const allStatuses = [
  invitation(4, 'unused'),
  invitation(3, 'redeemed', {
    redeemedAt: '2026-11-20T08:30:00Z',
    redeemedByUserId: 'user-9',
    redeemedByEmail: 'redeemer@example.test',
  }),
  invitation(2, 'expired', { expiresAt: '2026-11-18T10:00:00Z' }),
  invitation(1, 'revoked', { revokedAt: '2026-11-19T12:00:00Z' }),
]

function page(items: InvitationSummary[], totalCount = items.length, pageNumber = 1) {
  return () => json(200, { items, page: pageNumber, pageSize: 25, totalCount })
}

function adminRoutes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, adminUser),
    [CAPACITY]: () => json(200, capacity()),
    [LIST_PAGE_1]: page(allStatuses),
    [CSRF]: csrf('admin-token'),
    // Home page Search Profile status card; not exercised by these tests.
    'GET /api/v1/search-profile': never,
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

async function openDashboard() {
  renderAt('/admin')
  await screen.findByRole('heading', { name: 'Admin dashboard' })
}

async function waitForTable() {
  return screen.findByRole('table', { name: 'Invitations' })
}

afterEach(() => {
  // Remove any clipboard stub installed by a test.
  Reflect.deleteProperty(navigator, 'clipboard')
})

describe('admin authorization', () => {
  it('redirects anonymous users to Login without calling Admin APIs', async () => {
    const mock = mockFetch({ 'GET /api/v1/auth/me': () => problem(401, { title: 'Unauthorized' }) })

    renderAt('/admin')

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
    expect(mock.callsTo('GET', '/api/v1/invitations/capacity')).toHaveLength(0)
  })

  it('denies normal User accounts without calling Admin APIs', async () => {
    const mock = mockFetch({ 'GET /api/v1/auth/me': () => json(200, currentUser) })

    renderAt('/admin')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeTruthy()
    expect(screen.queryByRole('heading', { name: 'Admin dashboard' })).toBeNull()
    expect(screen.queryByRole('link', { name: 'Admin' })).toBeNull()
    expect(mock.calls.filter((call) => call.path.startsWith('/api/v1/invitations'))).toHaveLength(0)
  })

  it('does not show the Admin link to normal users on the home page', async () => {
    mockFetch({ 'GET /api/v1/auth/me': () => json(200, currentUser), 'GET /api/v1/search-profile': never })

    renderAt('/')

    await screen.findByRole('heading', { name: "You're signed in" })
    expect(screen.queryByRole('link', { name: 'Admin' })).toBeNull()
    expect(screen.queryByRole('link', { name: 'Open admin dashboard' })).toBeNull()
  })

  it('lets Admin users open the dashboard from the home page', async () => {
    adminRoutes()
    renderAt('/')
    await screen.findByRole('heading', { name: "You're signed in" })

    fireEvent.click(screen.getByRole('link', { name: 'Open admin dashboard' }))

    expect(await screen.findByRole('heading', { name: 'Admin dashboard' })).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Admin' })).toBeTruthy()
  })

  it('shows a permission message if the backend rejects the Admin request with 403', async () => {
    adminRoutes({
      [CAPACITY]: () => new Response(null, { status: 403 }),
      [LIST_PAGE_1]: () => new Response(null, { status: 403 }),
    })

    await openDashboard()

    expect(await screen.findAllByText("You don't have permission to manage invitations.")).toHaveLength(2)
  })
})

describe('invitation capacity', () => {
  it('renders the backend capacity figures', async () => {
    adminRoutes({ [CAPACITY]: () => json(200, capacity({ maxUsers: 8, activeUsers: 1, reservedInvitations: 4, remainingSlots: 3 })) })

    await openDashboard()

    expect((await screen.findByTestId('capacity-maxUsers')).textContent).toBe('8')
    expect(screen.getByTestId('capacity-activeUsers').textContent).toBe('1')
    expect(screen.getByTestId('capacity-reservedInvitations').textContent).toBe('4')
    expect(screen.getByTestId('capacity-remainingSlots').textContent).toBe('3')
    for (const label of ['Maximum Users', 'Active Users', 'Reserved Invitations', 'Remaining Slots']) {
      expect(screen.getByText(label)).toBeTruthy()
    }
  })

  it('shows a loading state while capacity is loading', async () => {
    adminRoutes({ [CAPACITY]: never })

    await openDashboard()

    expect(screen.getByText('Loading capacity…')).toBeTruthy()
    expect(screen.queryByTestId('capacity-maxUsers')).toBeNull()
  })

  it('shows an error with retry when capacity fails to load', async () => {
    const mock = adminRoutes({
      [CAPACITY]: [() => problem(500, { title: 'Server error', detail: 'stack trace' }), () => json(200, capacity())],
    })

    await openDashboard()

    expect(await screen.findByText('Capacity could not be loaded.')).toBeTruthy()
    expect(screen.queryByText(/stack trace/)).toBeNull()
    fireEvent.click(screen.getAllByRole('button', { name: 'Retry' })[0])
    expect((await screen.findByTestId('capacity-maxUsers')).textContent).toBe('10')
    expect(mock.callsTo('GET', '/api/v1/invitations/capacity')).toHaveLength(2)
  })
})

describe('invitation list', () => {
  it('renders invitation records with readable statuses, local timestamps and placeholders', async () => {
    adminRoutes()
    await openDashboard()
    await waitForTable()

    const columns = screen.getAllByRole('columnheader').map((header) => header.textContent)
    expect(columns).toEqual([
      'Invitation ID',
      'Status',
      'Created At',
      'Expires At',
      'Redeemed At',
      'Redeemed By',
      'Actions',
    ])

    const expected: Record<number, string> = { 4: 'Unused', 3: 'Redeemed', 2: 'Expired', 1: 'Revoked' }
    for (const [id, label] of Object.entries(expected)) {
      const row = within(screen.getByTestId(`invitation-row-${id}`))
      expect(row.getByText(`#${id}`)).toBeTruthy()
      expect(row.getByText(label)).toBeTruthy()
    }

    const redeemed = within(screen.getByTestId('invitation-row-3'))
    expect(redeemed.getByText('redeemer@example.test')).toBeTruthy()
    expect(redeemed.getByText(formatDateTime('2026-11-20T08:30:00Z'))).toBeTruthy()
    expect(redeemed.getByText(formatDateTime('2026-11-20T08:30:00Z')).getAttribute('datetime')).toBe(
      '2026-11-20T08:30:00Z',
    )

    const unused = within(screen.getByTestId('invitation-row-4'))
    expect(unused.getByText(formatDateTime('2026-11-19T10:00:00Z'))).toBeTruthy()
    // Redeemed At, Redeemed By and (non-applicable) placeholders.
    expect(unused.getAllByText('—').length).toBeGreaterThanOrEqual(2)
  })

  it('never displays invitation codes or verifier hashes even if present in a response', async () => {
    adminRoutes({
      [LIST_PAGE_1]: page([{ ...invitation(7, 'unused'), code: SECRET_CODE, codeHash: SECRET_HASH } as InvitationSummary]),
    })
    await openDashboard()
    await waitForTable()

    expect(document.body.textContent).not.toContain(SECRET_CODE)
    expect(document.body.textContent).not.toContain(SECRET_HASH)
  })

  it('offers an active Revoke action only for unused invitations', async () => {
    adminRoutes()
    await openDashboard()
    await waitForTable()

    expect(within(screen.getByTestId('invitation-row-4')).getByRole('button', { name: 'Revoke invitation 4' })).toBeTruthy()
    for (const id of [3, 2, 1]) {
      expect(within(screen.getByTestId(`invitation-row-${id}`)).queryByRole('button')).toBeNull()
    }
  })

  it('paginates using page, pageSize and totalCount', async () => {
    const mock = adminRoutes({
      [LIST_PAGE_1]: page([invitation(30, 'unused')], 30, 1),
      [LIST_PAGE_2]: page([invitation(5, 'expired')], 30, 2),
    })
    await openDashboard()
    await waitForTable()

    expect(screen.getByText(/Page 1 of 2/)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Previous' })).toHaveProperty('disabled', true)

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))

    expect(await screen.findByTestId('invitation-row-5')).toBeTruthy()
    expect(screen.getByText(/Page 2 of 2/)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Next' })).toHaveProperty('disabled', true)
    expect(mock.callsTo('GET', '/api/v1/invitations?page=2&pageSize=25')).toHaveLength(1)

    fireEvent.click(screen.getByRole('button', { name: 'Previous' }))
    expect(await screen.findByTestId('invitation-row-30')).toBeTruthy()
  })

  it('shows a loading state while invitations are loading', async () => {
    adminRoutes({ [LIST_PAGE_1]: never })
    await openDashboard()

    expect(screen.getByText('Loading invitations…')).toBeTruthy()
  })

  it('shows an empty state when no invitations exist', async () => {
    adminRoutes({ [LIST_PAGE_1]: page([], 0) })
    await openDashboard()

    expect(await screen.findByText('No invitations yet')).toBeTruthy()
    expect(screen.queryByRole('table')).toBeNull()
  })

  it('shows an error state with retry when invitations fail to load', async () => {
    adminRoutes({ [LIST_PAGE_1]: [() => problem(500, { title: 'Server error' }), page(allStatuses)] })
    await openDashboard()

    expect(await screen.findByText('Invitations could not be loaded.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await waitForTable()).toBeTruthy()
  })
})

describe('invitation generation', () => {
  // fireEvent.click does not move focus, so focus the trigger first as a browser click would.
  function clickTrigger(name = 'Generate invitation') {
    const trigger = screen.getByRole('button', { name })
    trigger.focus()
    fireEvent.click(trigger)
    return trigger
  }

  async function openGenerateDialog() {
    await openDashboard()
    await waitForTable()
    clickTrigger()
    return screen.findByRole('dialog', { name: 'Generate invitation' })
  }

  /** Opens the dashboard, generates an invitation and returns the result dialog. */
  async function generateCode(overrides: Record<string, Handler | Handler[]> = {}) {
    adminRoutes({
      [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-11-27T10:00:00Z' }),
      ...overrides,
    })
    const dialog = await openGenerateDialog()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))
    return screen.findByRole('dialog', { name: 'Invitation generated' })
  }

  it('generates with the backend default expiry, shows the one-time code and refreshes data', async () => {
    const mock = adminRoutes({
      [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-11-27T10:00:00Z' }),
      [CAPACITY]: [() => json(200, capacity()), () => json(200, capacity({ reservedInvitations: 4, remainingSlots: 4 }))],
      [LIST_PAGE_1]: [page(allStatuses), page([invitation(5, 'unused'), ...allStatuses])],
    })
    const consoleSpies = (['log', 'info', 'debug', 'warn', 'error'] as const).map((method) =>
      vi.spyOn(console, method).mockImplementation(() => undefined),
    )
    const dialog = await openGenerateDialog()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))

    const result = await screen.findByRole('dialog', { name: 'Invitation generated' })
    expect(within(result).getByTestId('invitation-code').textContent).toBe(SECRET_CODE)
    expect(within(result).getByText(formatDateTime('2026-11-27T10:00:00Z'))).toBeTruthy()

    const [create] = mock.callsTo('POST', '/api/v1/invitations')
    expect(create.body).toEqual({})
    expect(create.headers['X-XSRF-TOKEN']).toBe('admin-token')
    expect(create.credentials).toBe('include')

    await waitFor(() => expect(screen.getByTestId('capacity-remainingSlots').textContent).toBe('4'))
    expect(await screen.findByTestId('invitation-row-5')).toBeTruthy()
    expect(mock.callsTo('GET', '/api/v1/invitations/capacity')).toHaveLength(2)

    // The code is held only in component memory.
    expect(localStorage.length).toBe(0)
    expect(sessionStorage.length).toBe(0)
    for (const spy of consoleSpies) {
      expect(spy.mock.calls.flat().join(' ')).not.toContain(SECRET_CODE)
    }
  })

  it('sends a custom expiry when provided', async () => {
    const mock = adminRoutes({ [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-12-03T10:00:00Z' }) })
    const dialog = await openGenerateDialog()

    fireEvent.change(within(dialog).getByLabelText('Expiry (days, optional)'), { target: { value: '14' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))

    await screen.findByRole('dialog', { name: 'Invitation generated' })
    expect(mock.callsTo('POST', '/api/v1/invitations')[0].body).toEqual({ expiryDays: 14 })
  })

  it.each(['0', '31', '2.5', 'abc', '-3'])('rejects invalid expiry %j without calling the API', async (value) => {
    const mock = adminRoutes()
    const dialog = await openGenerateDialog()

    fireEvent.change(within(dialog).getByLabelText('Expiry (days, optional)'), { target: { value } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))

    expect(within(dialog).getByLabelText('Expiry (days, optional)').getAttribute('aria-invalid')).toBe('true')
    expect(mock.callsTo('POST', '/api/v1/invitations')).toHaveLength(0)
  })

  it('maps a backend expiry validation error to the field', async () => {
    adminRoutes({
      [CREATE]: () => problem(400, { title: 'Validation', errors: { expiryDays: ['Expiry must be between 1 and 30 days.'] } }),
    })
    const dialog = await openGenerateDialog()

    fireEvent.change(within(dialog).getByLabelText('Expiry (days, optional)'), { target: { value: '5' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))

    expect(await within(dialog).findByText('Expiry must be between 1 and 30 days.')).toBeTruthy()
  })

  it('explains a 409 capacity error', async () => {
    adminRoutes({ [CREATE]: () => problem(409, { title: 'User capacity has been reached.' }) })
    const dialog = await openGenerateDialog()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))

    expect((await within(dialog).findByRole('alert')).textContent).toContain('User capacity has been reached.')
    expect(screen.queryByRole('dialog', { name: 'Invitation generated' })).toBeNull()
  })

  it('copies the code to the clipboard with feedback', async () => {
    const writeText = vi.fn(() => Promise.resolve())
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true })
    adminRoutes({ [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-11-27T10:00:00Z' }) })
    const dialog = await openGenerateDialog()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))
    const result = await screen.findByRole('dialog', { name: 'Invitation generated' })

    fireEvent.click(within(result).getByRole('button', { name: 'Copy code' }))

    expect(await within(result).findByText('Code copied to clipboard.')).toBeTruthy()
    expect(writeText).toHaveBeenCalledWith(SECRET_CODE)
  })

  it('shows manual-copy guidance and selects the code when the clipboard is unavailable', async () => {
    const result = await generateCode()

    fireEvent.click(within(result).getByRole('button', { name: 'Copy code' }))

    expect(await within(result).findByText(/Copy failed\. The code is selected/)).toBeTruthy()
    expect(within(result).queryByText('Code copied to clipboard.')).toBeNull()
    expect(window.getSelection()?.toString()).toBe(SECRET_CODE)
  })

  it('does not report success when the browser denies clipboard permission', async () => {
    const writeText = vi.fn(() => Promise.reject(new DOMException('Write permission denied.', 'NotAllowedError')))
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true })
    const result = await generateCode()

    fireEvent.click(within(result).getByRole('button', { name: 'Copy code' }))

    expect(await within(result).findByText(/Copy failed/)).toBeTruthy()
    expect(writeText).toHaveBeenCalledTimes(1)
    expect(within(result).queryByText('Code copied to clipboard.')).toBeNull()
    expect(within(result).queryByRole('button', { name: 'Copied' })).toBeNull()
    // Copying never closes the result view.
    expect(within(result).getByTestId('invitation-code').textContent).toBe(SECRET_CODE)
  })

  it('opens the result as a modal, moves focus to Copy and describes the one-time rule', async () => {
    const result = await generateCode()

    expect(isOpenedAsModal(result as HTMLDialogElement)).toBe(true)
    expect(document.activeElement).toBe(within(result).getByRole('button', { name: 'Copy code' }))
    const descriptionId = result.getAttribute('aria-describedby')
    expect(descriptionId && document.getElementById(descriptionId)?.textContent).toMatch(/shown only once/)
    // The code can be reached with the keyboard for manual copying.
    expect(within(result).getByRole('textbox', { name: 'Invitation code' }).getAttribute('tabindex')).toBe('0')
  })

  it('keeps the result view open when Escape is pressed', async () => {
    const result = await generateCode()

    fireEvent.keyDown(document.activeElement!, { key: 'Escape' })
    fireEvent.keyDown(result, { key: 'Escape' })

    expect(screen.getByRole('dialog', { name: 'Invitation generated' })).toBe(result)
    expect(within(result).getByTestId('invitation-code').textContent).toBe(SECRET_CODE)
  })

  it('keeps the result view open when the backdrop is clicked', async () => {
    const result = await generateCode()

    // A click whose target is the <dialog> element itself is a backdrop click.
    const mouseDownDefaultAllowed = fireEvent.mouseDown(result)
    fireEvent.click(result)

    expect(screen.getByRole('dialog', { name: 'Invitation generated' })).toBe(result)
    expect(within(result).getByTestId('invitation-code').textContent).toBe(SECRET_CODE)
    // The backdrop press does not steal focus from the Copy button.
    expect(mouseDownDefaultAllowed).toBe(false)
    expect(document.activeElement).toBe(within(result).getByRole('button', { name: 'Copy code' }))
  })

  it('prevents the browser from cancelling the result view natively', async () => {
    const result = (await generateCode()) as HTMLDialogElement
    const cancel = new Event('cancel', { cancelable: true })

    fireEvent(result, cancel)

    expect(cancel.defaultPrevented).toBe(true)
    expect(result.open).toBe(true)
    expect(within(result).getByTestId('invitation-code').textContent).toBe(SECRET_CODE)
  })

  it('synchronizes reload protection with the visible AdminDashboard result', async () => {

    const unloadAllowed: boolean[] = []
    const observer = new MutationObserver(() => {
      if (!unloadAllowed.length && screen.queryByTestId('invitation-code'))
        unloadAllowed.push(window.dispatchEvent(new Event('beforeunload', { cancelable: true })))
    })
    observer.observe(document.body, { childList: true, subtree: true, characterData: true })
    try {
      await generateCode()
      expect(unloadAllowed).toEqual([false])
    } finally {
      observer.disconnect()
    }
  })

  it('warns before the page is unloaded while the code is shown', async () => {
    const result = await generateCode()
    const whileShown = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(whileShown)
    expect(whileShown.defaultPrevented).toBe(true)

    fireEvent.click(within(result).getByRole('button', { name: 'Done' }))

    const afterDone = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(afterDone)
    expect(afterDone.defaultPrevented).toBe(false)
  })

  it('Done clears the code, closes the dialog and returns focus to the trigger', async () => {
    const result = await generateCode()

    fireEvent.click(within(result).getByRole('button', { name: 'Done' }))

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.body.textContent).not.toContain(SECRET_CODE)
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Generate invitation' }))

    fireEvent.click(screen.getByRole('button', { name: 'Generate invitation' }))
    expect(await screen.findByRole('dialog', { name: 'Generate invitation' })).toBeTruthy()
    expect(document.body.textContent).not.toContain(SECRET_CODE)
  })

  it('discards the code when the dashboard unmounts', async () => {
    adminRoutes({ [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-11-27T10:00:00Z' }) })
    const view = renderAt('/admin')
    await waitForTable()
    fireEvent.click(screen.getByRole('button', { name: 'Generate invitation' }))
    const dialog = await screen.findByRole('dialog', { name: 'Generate invitation' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))
    await screen.findByRole('dialog', { name: 'Invitation generated' })

    view.unmount()

    expect(document.body.textContent).not.toContain(SECRET_CODE)
    expect(localStorage.length).toBe(0)
    expect(sessionStorage.length).toBe(0)
    // Focus is left in a valid place, not on a detached element.
    expect(document.activeElement === document.body || document.body.contains(document.activeElement)).toBe(true)
  })

  it('discards the code when the session ends while it is shown', async () => {
    await generateCode({
      'GET /api/v1/auth/me': [() => json(200, adminUser), () => problem(401, { title: 'Unauthorized' })],
    })

    // Any authenticated request that returns 401 signs the user out locally.
    await act(async () => {
      await apiRequest('/api/v1/auth/me').catch(() => undefined)
    })

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
    expect(document.body.textContent).not.toContain(SECRET_CODE)
  })

  it('lets the initial form be cancelled with Cancel, Escape or the backdrop', async () => {
    adminRoutes()
    await openDashboard()
    await waitForTable()

    const trigger = clickTrigger()
    let dialog = await screen.findByRole('dialog', { name: 'Generate invitation' })
    expect(document.activeElement).toBe(within(dialog).getByLabelText('Expiry (days, optional)'))
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.activeElement).toBe(trigger)

    clickTrigger()
    dialog = await screen.findByRole('dialog', { name: 'Generate invitation' })
    fireEvent.keyDown(within(dialog).getByLabelText('Expiry (days, optional)'), { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.activeElement).toBe(trigger)

    clickTrigger()
    dialog = await screen.findByRole('dialog', { name: 'Generate invitation' })
    fireEvent.mouseDown(dialog)
    fireEvent.click(dialog)
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('does not close the form with Escape while the request is in flight', async () => {
    adminRoutes({ [CREATE]: never })
    const dialog = await openGenerateDialog()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))
    await within(dialog).findByRole('button', { name: 'Generating…' })
    fireEvent.keyDown(dialog, { key: 'Escape' })
    fireEvent.mouseDown(dialog)
    fireEvent.click(dialog)

    expect(screen.getByRole('dialog', { name: 'Generate invitation' })).toBe(dialog)
  })

  it('sends only one create request when the form is submitted twice before re-rendering', async () => {
    const mock = adminRoutes({ [CREATE]: never })
    const dialog = await openGenerateDialog()
    const form = within(dialog).getByRole('form', { name: 'Generate invitation' })

    // Both submit events are dispatched in one act(), before React re-renders and
    // disables the button, so only the in-flight guard can stop the second one.
    act(() => {
      form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }))
      form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }))
    })
    await waitFor(() => expect(mock.callsTo('POST', '/api/v1/invitations')).toHaveLength(1))
    await act(async () => {
      await Promise.resolve()
    })

    expect(mock.callsTo('POST', '/api/v1/invitations')).toHaveLength(1)
  })

  it.each([
    ['a lost response', () => Promise.reject(new TypeError('Failed to fetch'))],
    ['a gateway timeout', () => problem(504, { title: 'Gateway Timeout' })],
  ])('warns that the outcome is uncertain after %s and refreshes the list without retrying', async (_, failure) => {
    const mock = adminRoutes({ [CREATE]: failure as Handler })
    const dialog = await openGenerateDialog()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))

    expect((await within(dialog).findByRole('alert')).textContent).toBe(UNCERTAIN_OUTCOME_MESSAGE)
    await waitFor(() => expect(mock.callsTo('GET', '/api/v1/invitations?page=1&pageSize=25')).toHaveLength(2))
    expect(mock.callsTo('GET', '/api/v1/invitations/capacity')).toHaveLength(2)
    expect(mock.callsTo('POST', '/api/v1/invitations')).toHaveLength(1)
  })
})

describe('parseExpiryDays', () => {
  it('treats blank as the backend default and accepts 1–30', () => {
    expect(parseExpiryDays('')).toEqual({})
    expect(parseExpiryDays('  ')).toEqual({})
    expect(parseExpiryDays('1')).toEqual({ value: 1 })
    expect(parseExpiryDays(' 30 ')).toEqual({ value: 30 })
  })
})

describe('invitation revocation', () => {
  const DELETE_4 = 'DELETE /api/v1/invitations/4'

  async function openRevokeDialog() {
    await openDashboard()
    await waitForTable()
    const trigger = screen.getByRole('button', { name: 'Revoke invitation 4' })
    trigger.focus() // as a real click would
    fireEvent.click(trigger)
    return screen.findByRole('dialog', { name: 'Revoke invitation #4?' })
  }

  it('requires confirmation and can be cancelled without a request', async () => {
    const mock = adminRoutes({ [DELETE_4]: noContent })
    const dialog = await openRevokeDialog()

    expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(0)
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(0)
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Revoke invitation 4' }))
  })

  it('revokes with CSRF after confirmation and refreshes the list and capacity', async () => {
    const mock = adminRoutes({
      [DELETE_4]: noContent,
      [CAPACITY]: [() => json(200, capacity()), () => json(200, capacity({ reservedInvitations: 2, remainingSlots: 6 }))],
      [LIST_PAGE_1]: [page(allStatuses), page([invitation(4, 'revoked', { revokedAt: '2026-11-20T09:00:00Z' }), ...allStatuses.slice(1)])],
    })
    const dialog = await openRevokeDialog()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke invitation' }))

    expect(await screen.findByText('Invitation #4 was revoked.')).toBeTruthy()
    const [request] = mock.callsTo('DELETE', '/api/v1/invitations/4')
    expect(request.headers['X-XSRF-TOKEN']).toBe('admin-token')
    expect(request.credentials).toBe('include')
    await waitFor(() => expect(screen.getByTestId('capacity-remainingSlots').textContent).toBe('6'))
    await waitFor(() =>
      expect(within(screen.getByTestId('invitation-row-4')).getByText('Revoked')).toBeTruthy(),
    )
    expect(within(screen.getByTestId('invitation-row-4')).queryByRole('button')).toBeNull()
    expect(mock.callsTo('GET', '/api/v1/invitations?page=1&pageSize=25')).toHaveLength(2)
  })

  it('explains a 404 and refreshes the list', async () => {
    const mock = adminRoutes({ [DELETE_4]: () => new Response(null, { status: 404 }) })
    const dialog = await openRevokeDialog()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke invitation' }))

    expect(
      await screen.findByText(
        'Invitation #4 can no longer be revoked. It may already have expired, been redeemed, or been revoked.',
      ),
    ).toBeTruthy()
    expect(screen.queryByRole('dialog')).toBeNull()
    await waitFor(() => expect(mock.callsTo('GET', '/api/v1/invitations?page=1&pageSize=25')).toHaveLength(2))
  })

  it('sends only one revoke request when confirmed twice before re-rendering', async () => {
    const mock = adminRoutes({ [DELETE_4]: never })
    const dialog = await openRevokeDialog()
    const confirm = within(dialog).getByRole('button', { name: 'Revoke invitation' })

    // Both clicks happen in one act(), before the button is disabled, so only the
    // in-flight guard can prevent the second request.
    act(() => {
      confirm.click()
      confirm.click()
    })
    await waitFor(() => expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(1))
    await act(async () => {
      await Promise.resolve()
    })

    expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(1)
  })

  it('cannot be dismissed with Escape or the backdrop while the request is in flight', async () => {
    adminRoutes({ [DELETE_4]: never })
    const dialog = await openRevokeDialog()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke invitation' }))
    await within(dialog).findByRole('button', { name: 'Revoking…' })
    fireEvent.keyDown(dialog, { key: 'Escape' })
    fireEvent.mouseDown(dialog)
    fireEvent.click(dialog)

    expect(screen.getByRole('dialog', { name: 'Revoke invitation #4?' })).toBe(dialog)
  })

  it('keeps the dialog open with an inline error when revocation fails unexpectedly', async () => {
    const mock = adminRoutes({ [DELETE_4]: [() => problem(500, { title: 'Server error' }), noContent] })
    const dialog = await openRevokeDialog()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke invitation' }))

    expect((await within(dialog).findByRole('alert')).textContent).toBe(
      'The invitation could not be revoked. Please try again.',
    )
    const retry = within(dialog).getByRole('button', { name: 'Revoke invitation' })
    expect(retry).toHaveProperty('disabled', false)

    fireEvent.click(retry)
    expect(await screen.findByText('Invitation #4 was revoked.')).toBeTruthy()
    expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(2)
  })

  it('moves focus to the outcome message after the dialog closes', async () => {
    adminRoutes({ [DELETE_4]: noContent })
    const dialog = await openRevokeDialog()
    expect(document.activeElement).toBe(within(dialog).getByRole('button', { name: 'Cancel' }))

    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke invitation' }))

    await screen.findByText('Invitation #4 was revoked.')
    expect(document.activeElement).toBe(screen.getByTestId('dashboard-notice'))
  })
})
