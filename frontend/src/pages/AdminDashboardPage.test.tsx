import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { formatDateTime } from '../admin/format'
import { parseExpiryDays } from '../admin/GenerateInvitationDialog'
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
    mockFetch({ 'GET /api/v1/auth/me': () => json(200, currentUser) })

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
  async function openGenerateDialog() {
    await openDashboard()
    await waitForTable()
    fireEvent.click(screen.getByRole('button', { name: 'Generate invitation' }))
    return screen.findByRole('dialog', { name: 'Generate invitation' })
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

  it('shows manual-copy guidance when the clipboard is unavailable', async () => {
    adminRoutes({ [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-11-27T10:00:00Z' }) })
    const dialog = await openGenerateDialog()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))
    const result = await screen.findByRole('dialog', { name: 'Invitation generated' })

    fireEvent.click(within(result).getByRole('button', { name: 'Copy code' }))

    expect(await within(result).findByText('Copy failed. Select the code and copy it manually.')).toBeTruthy()
  })

  it('clears the code when the panel is dismissed and never shows it again', async () => {
    adminRoutes({ [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-11-27T10:00:00Z' }) })
    const dialog = await openGenerateDialog()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))
    const result = await screen.findByRole('dialog', { name: 'Invitation generated' })

    fireEvent.click(within(result).getByRole('button', { name: 'Done' }))

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.body.textContent).not.toContain(SECRET_CODE)

    fireEvent.click(screen.getByRole('button', { name: 'Generate invitation' }))
    expect(await screen.findByRole('dialog', { name: 'Generate invitation' })).toBeTruthy()
    expect(document.body.textContent).not.toContain(SECRET_CODE)
  })

  it('clears the code when the Escape key closes the panel', async () => {
    adminRoutes({ [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-11-27T10:00:00Z' }) })
    const dialog = await openGenerateDialog()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))
    await screen.findByRole('dialog', { name: 'Invitation generated' })

    fireEvent.keyDown(document, { key: 'Escape' })

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.body.textContent).not.toContain(SECRET_CODE)
  })

  it('clears the code when the user navigates away', async () => {
    adminRoutes({ [CREATE]: () => json(201, { id: 5, code: SECRET_CODE, expiresAt: '2026-11-27T10:00:00Z' }) })
    const dialog = await openGenerateDialog()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Generate' }))
    await screen.findByRole('dialog', { name: 'Invitation generated' })

    fireEvent.click(screen.getByRole('link', { name: 'Home' }))

    expect(await screen.findByRole('heading', { name: "You're signed in" })).toBeTruthy()
    expect(document.body.textContent).not.toContain(SECRET_CODE)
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
    fireEvent.click(screen.getByRole('button', { name: 'Revoke invitation 4' }))
    return screen.findByRole('dialog', { name: 'Revoke invitation #4?' })
  }

  it('requires confirmation and can be cancelled without a request', async () => {
    const mock = adminRoutes({ [DELETE_4]: noContent })
    const dialog = await openRevokeDialog()

    expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(0)
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(0)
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

  it('prevents duplicate submissions while the request is in progress', async () => {
    const mock = adminRoutes({ [DELETE_4]: never })
    const dialog = await openRevokeDialog()
    const confirm = within(dialog).getByRole('button', { name: 'Revoke invitation' })

    fireEvent.click(confirm)
    fireEvent.click(confirm)

    expect(await within(dialog).findByRole('button', { name: 'Revoking…' })).toHaveProperty('disabled', true)
    await new Promise((resolve) => setTimeout(resolve, 0))
    expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(1)
    // Escape is ignored while the request is in flight.
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.getByRole('dialog', { name: 'Revoke invitation #4?' })).toBeTruthy()
  })
})
