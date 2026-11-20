import { fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { csrf, json, mockFetch, never, problem } from '../test/fetchMock'
import App from './App'

const unauthorized = () => problem(401, { title: 'Unauthorized' })

async function renderRegister() {
  render(
    <MemoryRouter initialEntries={['/register']}>
      <App />
    </MemoryRouter>,
  )
  await screen.findByRole('heading', { name: 'Create your account' })
}

function fill(values: { email?: string; password?: string; confirm?: string; code?: string }) {
  if (values.email !== undefined) fireEvent.change(screen.getByLabelText('Email'), { target: { value: values.email } })
  if (values.password !== undefined)
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: values.password } })
  if (values.confirm !== undefined)
    fireEvent.change(screen.getByLabelText('Confirm password'), { target: { value: values.confirm } })
  if (values.code !== undefined)
    fireEvent.change(screen.getByLabelText('Invitation code'), { target: { value: values.code } })
}

const submit = () => fireEvent.click(screen.getByRole('button', { name: 'Create account' }))

const valid = { email: 'new@example.test', password: 'Valid!Pass1', confirm: 'Valid!Pass1', code: 'invite-code' }

describe('registration', () => {
  it('renders the registration form without any role field', async () => {
    mockFetch({ 'GET /api/v1/auth/me': unauthorized })
    await renderRegister()

    for (const label of ['Email', 'Password', 'Confirm password', 'Invitation code']) {
      expect(screen.getByLabelText(label)).toBeTruthy()
    }
    expect(screen.queryByLabelText(/role/i)).toBeNull()
    expect(screen.getByRole('link', { name: 'Sign in' }).getAttribute('href')).toBe('/login')
  })

  it('validates all required fields without calling the API', async () => {
    const mock = mockFetch({ 'GET /api/v1/auth/me': unauthorized })
    await renderRegister()

    submit()

    expect(screen.getByText('Email is required.')).toBeTruthy()
    expect(screen.getByText('Password is required.')).toBeTruthy()
    expect(screen.getByText('Confirm your password.')).toBeTruthy()
    expect(screen.getByText('Invitation code is required.')).toBeTruthy()
    expect(mock.callsTo('POST', '/api/v1/auth/register')).toHaveLength(0)
  })

  it('validates password confirmation', async () => {
    const mock = mockFetch({ 'GET /api/v1/auth/me': unauthorized })
    await renderRegister()

    fill({ ...valid, confirm: 'Different!Pass1' })
    submit()

    expect(screen.getByText('Passwords do not match.')).toBeTruthy()
    expect(mock.callsTo('POST', '/api/v1/auth/register')).toHaveLength(0)
  })

  it('validates password strength', async () => {
    mockFetch({ 'GET /api/v1/auth/me': unauthorized })
    await renderRegister()

    fill({ ...valid, password: 'weak', confirm: 'weak' })
    submit()

    expect(screen.getByText(/Password does not meet the requirements/)).toBeTruthy()
  })

  it('registers with only the documented fields and continues to Login with success feedback', async () => {
    const mock = mockFetch({
      'GET /api/v1/auth/me': unauthorized,
      'GET /api/v1/security/csrf-token': csrf('anon-token'),
      'POST /api/v1/auth/register': () => json(201, { email: 'new@example.test' }),
    })
    await renderRegister()

    fill(valid)
    submit()

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
    expect(screen.getByText('Your account has been created. Sign in to continue.')).toBeTruthy()
    expect((screen.getByLabelText('Email') as HTMLInputElement).value).toBe('new@example.test')
    const [call] = mock.callsTo('POST', '/api/v1/auth/register')
    expect(call.body).toEqual({ email: 'new@example.test', password: 'Valid!Pass1', invitationCode: 'invite-code' })
    expect(call.headers['X-XSRF-TOKEN']).toBe('anon-token')
    // Registration must not be treated as sign-in.
    expect(mock.callsTo('POST', '/api/v1/auth/login')).toHaveLength(0)
  })

  it('shows an invitation error for invalid, expired, revoked, or redeemed codes', async () => {
    mockFetch({
      'GET /api/v1/auth/me': unauthorized,
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/register': () =>
        problem(400, {
          title: 'One or more validation errors occurred.',
          errors: { invitationCode: ['Invitation code is invalid or unavailable.'] },
        }),
    })
    await renderRegister()

    fill(valid)
    submit()

    expect(
      await screen.findByText('This invitation code is invalid, expired, revoked, or has already been used.'),
    ).toBeTruthy()
    expect(screen.getByLabelText('Invitation code').getAttribute('aria-invalid')).toBe('true')
  })

  it('shows an account error for duplicate email responses', async () => {
    mockFetch({
      'GET /api/v1/auth/me': unauthorized,
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/register': () =>
        problem(400, {
          title: 'One or more validation errors occurred.',
          errors: { account: ['The account details are invalid or unavailable.'] },
        }),
    })
    await renderRegister()

    fill(valid)
    submit()

    expect((await screen.findByRole('alert')).textContent).toContain('The email may already be registered')
  })

  it('shows a generic message for server errors', async () => {
    mockFetch({
      'GET /api/v1/auth/me': unauthorized,
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/register': () => problem(500, { title: 'Registration could not be completed.' }),
    })
    await renderRegister()

    fill(valid)
    submit()

    expect((await screen.findByRole('alert')).textContent).toBe(
      'Registration could not be completed. Please try again later.',
    )
  })

  it('prevents duplicate submissions while processing', async () => {
    const mock = mockFetch({
      'GET /api/v1/auth/me': unauthorized,
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/register': never,
    })
    await renderRegister()

    fill(valid)
    const form = screen.getByRole('form', { name: 'Create account' })
    fireEvent.submit(form)
    fireEvent.submit(form)
    await screen.findByRole('button', { name: 'Creating account…' })

    expect(screen.getByRole('button', { name: 'Creating account…' })).toHaveProperty('disabled', true)
    expect(mock.callsTo('GET', '/api/v1/security/csrf-token').length).toBeLessThanOrEqual(1)
    await new Promise((resolve) => setTimeout(resolve, 0))
    expect(mock.callsTo('POST', '/api/v1/auth/register')).toHaveLength(1)
  })
})
