import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  C_DELETE,
  C_PUT,
  C_SETTINGS,
  C_VALIDATE,
  ORIGIN,
  VERSION_2,
  commuteDefaults,
  commuteSettings,
  progress,
} from '../test/commuteFixtures'
import { csrf, currentUser, json, mockFetch, never, noContent, problem, type Handler } from '../test/fetchMock'
import { deferred } from '../test/personalFixtures'
import App from './App'

function routes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, currentUser),
    'GET /api/v1/security/csrf-token': csrf('token-1'),
    ...commuteDefaults,
    ...overrides,
  })
}

function renderAt(path: string) {
  const router = createMemoryRouter([{ path: '*', element: <App /> }], { initialEntries: [path] })
  render(<RouterProvider router={router} />)
  return router
}

const addressInput = () => screen.findByLabelText(/^(Address|Landmark)$/)
const validationDone = (result: string, reasons: string[] | null = null) => () =>
  json(200, { run: progress({ status: result === 'Valid' ? 'Succeeded' : 'Failed', total: 0, processed: 0 }), items: [], validation: result, reasons })

afterEach(() => {
  vi.restoreAllMocks()
})

describe('Commute settings', () => {
  it('clears either location type and ignores a late check even after discarding edits', async () => {
    const { promise, resolve } = deferred()
    const api = routes({ [C_SETTINGS]: () => json(200, commuteSettings()), [C_VALIDATE]: () => promise })
    renderAt('/commute-settings')
    await addressInput()
    fireEvent.click(screen.getByRole('button', { name: 'Validate location' }))
    await waitFor(() => expect(api.callsTo('POST', '/api/v1/commute/settings/validate')).toHaveLength(1))
    fireEvent.click(screen.getByRole('radio', { name: 'Residential address' }))
    expect((await addressInput() as HTMLInputElement).value).toBe('')
    fireEvent.change(await addressInput(), { target: { value: '12 Jalan Mock, Mock City' } })
    fireEvent.click(screen.getByRole('radio', { name: 'Nearby public landmark' }))
    expect((await addressInput() as HTMLInputElement).value).toBe('')
    fireEvent.click(screen.getByRole('button', { name: 'Discard' }))
    resolve(validationDone('Valid')())
    expect(await screen.findByText(/Saved. The earlier check/)).toBeTruthy()
    expect(screen.queryByText('Starting location validated.')).toBeNull()
    expect(api.callsTo('PUT', '/api/v1/commute/settings')).toHaveLength(0)
  })

  it('is reached from the signed-in user area and loads the saved settings', async () => {
    routes({ [C_SETTINGS]: () => json(200, commuteSettings({ departureTime: '07:30' })), 'GET /api/v1/search-profile': never })
    renderAt('/search-profile')
    fireEvent.click(await screen.findByRole('link', { name: 'Commute settings' }))
    expect(await screen.findByRole('heading', { name: 'Commute settings', level: 1 })).toBeTruthy()
    expect(((await addressInput()) as HTMLInputElement).value).toBe(ORIGIN)
    expect((screen.getByRole('radio', { name: 'Nearby public landmark' }) as HTMLInputElement).checked).toBe(true)
    expect((screen.getByLabelText('Morning departure time') as HTMLInputElement).value).toBe('07:30')
    expect(screen.getByRole('switch', { name: 'Use commute analysis' }).getAttribute('aria-checked')).toBe('true')
    expect(screen.getByText('Driving')).toBeTruthy()
    expect(screen.getByText(/Malaysia time \(UTC\+8\)/)).toBeTruthy()
    expect(screen.getByText('All changes saved.')).toBeTruthy()
  })

  it('creates settings with the 08:00 default, Driving and the exact full-replacement body', async () => {
    const api = routes({ [C_PUT]: () => json(200, commuteSettings({ address: '12 Jalan Contoh 3, Petaling Jaya', kind: 'Address' })) })
    renderAt('/commute-settings')
    expect(await screen.findByText(/You have not set up commute settings yet/)).toBeTruthy()
    expect((screen.getByLabelText('Morning departure time') as HTMLInputElement).value).toBe('08:00')
    fireEvent.change(await addressInput(), { target: { value: '  12 Jalan Contoh 3, Petaling Jaya  ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByText('Commute settings saved.')).toBeTruthy()
    const put = api.callsTo('PUT', '/api/v1/commute/settings')
    expect(put).toHaveLength(1)
    expect(put[0].body).toEqual({ address: '12 Jalan Contoh 3, Petaling Jaya', kind: 'Address', departureTime: '08:00', transportMode: 'Driving', isEnabled: true })
    expect(put[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    // Saving never validates: that is a separate paid request.
    expect(api.callsTo('POST', '/api/v1/commute/settings/validate')).toHaveLength(0)
  })

  it('updates the departure time and can turn commute analysis off with a full replacement', async () => {
    const api = routes({
      [C_SETTINGS]: () => json(200, commuteSettings()),
      [C_PUT]: () => json(200, commuteSettings({ departureTime: '09:15', isEnabled: false, version: VERSION_2 })),
    })
    renderAt('/commute-settings')
    await addressInput()
    fireEvent.change(screen.getByLabelText('Morning departure time'), { target: { value: '09:15' } })
    fireEvent.click(screen.getByRole('switch', { name: 'Use commute analysis' }))
    expect(screen.getByText(/Turned off: commutes cannot be calculated/)).toBeTruthy()
    expect(screen.getByText('You have unsaved changes.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByText(/Commute settings saved\. Earlier commute estimates no longer apply/)).toBeTruthy()
    expect(api.callsTo('PUT', '/api/v1/commute/settings')[0].body).toEqual({
      address: ORIGIN,
      kind: 'Landmark',
      departureTime: '09:15',
      transportMode: 'Driving',
      isEnabled: false,
    })
    expect(screen.getByText('Turn on commute analysis and save to validate.')).toBeTruthy()
  })

  it('checks the input locally and shows server validation errors on the field', async () => {
    const api = routes({ [C_PUT]: () => problem(400, { title: 'One or more validation errors occurred.', errors: { request: ['Invalid commute input.'] } }) })
    renderAt('/commute-settings')
    fireEvent.change(await addressInput(), { target: { value: 'ab' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByText('Enter a starting location of at least 4 characters.')).toBeTruthy()
    fireEvent.change(await addressInput(), { target: { value: 'https://example.test/home' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByText('Enter an address or place name, not a web link.')).toBeTruthy()
    expect(api.callsTo('PUT', '/api/v1/commute/settings')).toHaveLength(0)

    fireEvent.change(await addressInput(), { target: { value: 'Some street name' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect((await screen.findAllByText(/Check the starting location: use 4–300 characters/)).length).toBeGreaterThan(0)
    expect((await addressInput()).getAttribute('aria-invalid')).toBe('true')
  })

  it('validates only on request, for the saved location, with translated reasons', async () => {
    const api = routes({
      [C_SETTINGS]: () => json(200, commuteSettings()),
      [C_VALIDATE]: [validationDone('Unconfirmed', ['MultipleCandidates', 'IdentityMismatch']), validationDone('Valid')],
    })
    renderAt('/commute-settings')
    await addressInput()
    expect(screen.getByText('Saved, not validated yet.')).toBeTruthy()
    expect(api.callsTo('POST', '/api/v1/commute/settings/validate')).toHaveLength(0)

    fireEvent.click(screen.getByRole('button', { name: 'Validate location' }))
    expect(await screen.findByText('The starting location could not be confirmed.')).toBeTruthy()
    expect(screen.getByText('More than one location matched, so none could be chosen.')).toBeTruthy()
    expect(screen.getByText('The location found did not match the building or place name.')).toBeTruthy()
    expect(screen.queryByText('MultipleCandidates')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Validate location' }))
    expect(await screen.findByText('Starting location validated.')).toBeTruthy()
    const calls = api.callsTo('POST', '/api/v1/commute/settings/validate')
    expect(calls).toHaveLength(2)
    expect(calls[0].body).toBeUndefined()
    expect(calls[0].headers['X-XSRF-TOKEN']).toBe('token-1')
  })

  it.each([
    ['503', () => problem(503, { title: 'Commute unavailable' }), /currently unavailable/],
    ['network', () => { throw new TypeError('offline') }, /connection was lost before the validation/],
    ['busy', () => problem(409, { title: 'Busy or settings changed' }), /commute calculation is running/],
  ] as const)('replaces the previous rejection after %s', async (_, retry, expected) => {
    const api = routes({
      [C_SETTINGS]: () => json(200, commuteSettings()),
      [C_VALIDATE]: [validationDone('Unconfirmed', ['IdentityMismatch']), retry],
    })
    renderAt('/commute-settings')
    await addressInput()
    const button = screen.getByRole('button', { name: 'Validate location' })
    fireEvent.click(button)
    await screen.findByText('The starting location could not be confirmed.')
    fireEvent.click(button)
    expect(await screen.findByText(expected)).toBeTruthy()
    expect(screen.queryByText('The starting location could not be confirmed.')).toBeNull()
    expect(api.callsTo('POST', '/api/v1/commute/settings/validate')).toHaveLength(2)
  })

  it('invalidates the validation when the location changes and blocks validating unsaved edits', async () => {
    const api = routes({ [C_SETTINGS]: () => json(200, commuteSettings()), [C_VALIDATE]: validationDone('Valid') })
    renderAt('/commute-settings')
    await addressInput()
    fireEvent.click(screen.getByRole('button', { name: 'Validate location' }))
    expect(await screen.findByText('Starting location validated.')).toBeTruthy()

    fireEvent.change(await addressInput(), { target: { value: `${ORIGIN} ` + 'Station' } })
    expect(screen.queryByText('Starting location validated.')).toBeNull()
    expect(screen.getByText('You changed the starting location, so the earlier check no longer applies. Save it, then validate again.')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Validate location' }) as HTMLButtonElement).disabled).toBe(true)

    // Going back to the saved text does not bring the old result back.
    fireEvent.change(await addressInput(), { target: { value: ORIGIN } })
    expect(screen.getByText('Saved. The earlier check was for a different location, so validate it again.')).toBeTruthy()
    fireEvent.click(screen.getByRole('radio', { name: 'Residential address' }))
    expect(screen.getByText('You changed the starting location, so the earlier check no longer applies. Save it, then validate again.')).toBeTruthy()
    expect(api.callsTo('POST', '/api/v1/commute/settings/validate')).toHaveLength(1)
  })

  it('keeps a validation when only the departure time is saved', async () => {
    routes({
      [C_SETTINGS]: () => json(200, commuteSettings()),
      [C_VALIDATE]: validationDone('Valid'),
      [C_PUT]: () => json(200, commuteSettings({ departureTime: '09:00', version: VERSION_2 })),
    })
    renderAt('/commute-settings')
    await addressInput()
    fireEvent.click(screen.getByRole('button', { name: 'Validate location' }))
    await screen.findByText('Starting location validated.')
    fireEvent.change(screen.getByLabelText('Morning departure time'), { target: { value: '09:00' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    await screen.findByText(/Commute settings saved/)
    expect(screen.getByText('Starting location validated.')).toBeTruthy()
  })

  it('reports validation conflicts without retrying', async () => {
    const api = routes({ [C_SETTINGS]: () => json(200, commuteSettings()), [C_VALIDATE]: () => problem(409, { title: 'Busy or settings changed' }) })
    renderAt('/commute-settings')
    await addressInput()
    fireEvent.click(screen.getByRole('button', { name: 'Validate location' }))
    expect(await screen.findByText(/A commute calculation is running, or your settings just changed/)).toBeTruthy()
    expect(api.callsTo('POST', '/api/v1/commute/settings/validate')).toHaveLength(1)
  })

  it('asks before deleting, keeps everything on cancel and resets after deletion', async () => {
    const api = routes({ [C_SETTINGS]: () => json(200, commuteSettings()), [C_DELETE]: () => noContent() })
    renderAt('/commute-settings')
    await addressInput()
    fireEvent.click(screen.getByRole('button', { name: 'Delete settings' }))
    let dialog = await screen.findByRole('dialog', { name: 'Delete commute settings?' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(api.callsTo('DELETE', '/api/v1/commute/settings')).toHaveLength(0)

    fireEvent.click(screen.getByRole('button', { name: 'Delete settings' }))
    dialog = await screen.findByRole('dialog', { name: 'Delete commute settings?' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete settings' }))
    expect(await screen.findByText(/Commute settings deleted/)).toBeTruthy()
    expect(api.callsTo('DELETE', '/api/v1/commute/settings')[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    expect(((await addressInput()) as HTMLInputElement).value).toBe('')
    expect(screen.queryByRole('button', { name: 'Delete settings' })).toBeNull()
  })

  it('shows a failed deletion inside the dialog', async () => {
    routes({ [C_SETTINGS]: () => json(200, commuteSettings()), [C_DELETE]: () => problem(503, { title: 'Commute unavailable' }) })
    renderAt('/commute-settings')
    await addressInput()
    fireEvent.click(screen.getByRole('button', { name: 'Delete settings' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete commute settings?' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete settings' }))
    expect(await within(dialog).findByText('Commute settings are currently unavailable.')).toBeTruthy()
  })

  it('guards unsaved changes on navigation and refresh', async () => {
    routes({ [C_SETTINGS]: () => json(200, commuteSettings()), 'GET /api/v1/jobs': never, 'GET /api/v1/jobs/filter-options': never })
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false)
    const router = renderAt('/commute-settings')
    fireEvent.change(await addressInput(), { target: { value: 'Another place, Kuala Lumpur' } })
    expect(window.dispatchEvent(new Event('beforeunload', { cancelable: true }))).toBe(false)
    fireEvent.click(screen.getByRole('link', { name: 'Job Explorer' }))
    expect(confirm).toHaveBeenCalledWith('You have unsaved commute settings. Leave this page and discard them?')
    expect(router.state.location.pathname).toBe('/commute-settings')

    fireEvent.click(screen.getByRole('button', { name: 'Discard' }))
    expect(window.dispatchEvent(new Event('beforeunload', { cancelable: true }))).toBe(true)
    fireEvent.click(screen.getByRole('link', { name: 'Job Explorer' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/jobs'))
    expect(confirm).toHaveBeenCalledTimes(1)
  })

  it('shows a load error with retry', async () => {
    routes({ [C_SETTINGS]: [() => problem(503, { title: 'Commute unavailable' }), () => json(200, commuteSettings())] })
    renderAt('/commute-settings')
    expect(await screen.findByText('Commute settings are currently unavailable.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(((await addressInput()) as HTMLInputElement).value).toBe(ORIGIN)
  })

  it('keeps the starting location out of the URL and browser storage', async () => {
    const setItem = vi.spyOn(Storage.prototype, 'setItem')
    const { promise, resolve } = deferred()
    routes({ [C_SETTINGS]: () => json(200, commuteSettings()), [C_PUT]: () => promise })
    const router = renderAt('/commute-settings')
    fireEvent.change(await addressInput(), { target: { value: 'Private Street 5, Shah Alam' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    resolve(json(200, commuteSettings({ address: 'Private Street 5, Shah Alam', version: VERSION_2 })))
    await screen.findByText(/Commute settings saved/)
    expect(router.state.location.search).toBe('')
    expect(setItem).not.toHaveBeenCalled()
    expect(document.cookie).not.toContain('Shah Alam')
  })
})
