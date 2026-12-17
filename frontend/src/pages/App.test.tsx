import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it, vi } from 'vitest'
import { apiRequest } from '../services/api'
import { csrf, currentUser, json, mockFetch, never, noContent, problem } from '../test/fetchMock'
import { digestLanding } from '../test/digestFixtures'
import App from './App'

const unauthorized = () => problem(401, { title: 'Unauthorized' })
const me = () => json(200, currentUser)
// Signed-in users land on the Daily Digest; these tests leave its requests pending.
const profileStatus = digestLanding

function renderAt(path: string) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <App />
    </MemoryRouter>,
  )
}

function fillLogin(email: string, password: string) {
  fireEvent.change(screen.getByLabelText('Email'), { target: { value: email } })
  fireEvent.change(screen.getByLabelText('Password'), { target: { value: password } })
  fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))
}

describe('authentication state and routing', () => {
  it('shows a loading state while the session is being checked', () => {
    mockFetch({ 'GET /api/v1/auth/me': never })

    renderAt('/')

    expect(screen.getByRole('status').textContent).toContain('Checking your session')
    expect(screen.queryByRole('heading', { name: 'Sign in' })).toBeNull()
    expect(screen.queryByRole('heading', { name: 'Daily Digest', level: 1 })).toBeNull()
  })

  it('redirects unauthenticated users from protected pages to Login', async () => {
    const mock = mockFetch({ 'GET /api/v1/auth/me': unauthorized })

    renderAt('/')

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
    expect(mock.callsTo('GET', '/api/v1/auth/me')[0].credentials).toBe('include')
  })

  it('redirects unknown routes for anonymous users to Login without looping', async () => {
    const mock = mockFetch({ 'GET /api/v1/auth/me': unauthorized })

    renderAt('/does-not-exist')

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
    expect(mock.callsTo('GET', '/api/v1/auth/me')).toHaveLength(1)
  })

  it('restores an authenticated session (e.g. after refresh) and allows access', async () => {
    mockFetch({ 'GET /api/v1/auth/me': me, ...profileStatus })

    renderAt('/')

    expect(await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })).toBeTruthy()
    expect(screen.getByText(currentUser.email)).toBeTruthy()
  })

  it('sends authenticated users away from Login', async () => {
    mockFetch({ 'GET /api/v1/auth/me': me, ...profileStatus })

    renderAt('/login')

    expect(await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })).toBeTruthy()
  })

  it('treats an unreachable server as signed out instead of hanging', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.reject(new TypeError('Failed to fetch'))))

    renderAt('/')

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
  })

  it('signs out locally and asks to sign in again when an authenticated request returns 401', async () => {
    mockFetch({ 'GET /api/v1/auth/me': [me, unauthorized], ...profileStatus })
    renderAt('/')
    await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })

    await act(async () => {
      await apiRequest('/api/v1/auth/me').catch(() => undefined)
    })

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
    expect(screen.getByText('Your session has ended. Please sign in again.')).toBeTruthy()
  })
})

describe('login', () => {
  it('renders the login form', async () => {
    mockFetch({ 'GET /api/v1/auth/me': unauthorized })
    renderAt('/login')

    await screen.findByRole('heading', { name: 'Sign in' })
    expect((screen.getByLabelText('Email') as HTMLInputElement).type).toBe('email')
    expect((screen.getByLabelText('Password') as HTMLInputElement).type).toBe('password')
    expect(screen.getByRole('button', { name: 'Sign in' })).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Create an account' }).getAttribute('href')).toBe('/register')
  })

  it('validates required fields without calling the API', async () => {
    const mock = mockFetch({ 'GET /api/v1/auth/me': unauthorized })
    renderAt('/login')
    await screen.findByRole('heading', { name: 'Sign in' })

    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(screen.getByText('Email is required.')).toBeTruthy()
    expect(screen.getByText('Password is required.')).toBeTruthy()
    expect(screen.getByLabelText('Email').getAttribute('aria-invalid')).toBe('true')
    expect(mock.callsTo('POST', '/api/v1/auth/login')).toHaveLength(0)
  })

  it('validates the email format', async () => {
    mockFetch({ 'GET /api/v1/auth/me': unauthorized })
    renderAt('/login')
    await screen.findByRole('heading', { name: 'Sign in' })

    fillLogin('not-an-email', 'secret')

    expect(screen.getByText('Enter a valid email address.')).toBeTruthy()
  })

  it('shows a generic message on 401 and clears the password', async () => {
    const mock = mockFetch({
      'GET /api/v1/auth/me': unauthorized,
      'GET /api/v1/security/csrf-token': csrf('anon-token'),
      'POST /api/v1/auth/login': () => problem(401, { title: 'Invalid email or password.' }),
    })
    renderAt('/login')
    await screen.findByRole('heading', { name: 'Sign in' })

    fillLogin('person@example.test', 'wrong-password')

    expect((await screen.findByRole('alert')).textContent).toBe('Invalid email or password.')
    expect((screen.getByLabelText('Password') as HTMLInputElement).value).toBe('')
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeTruthy()
    expect(mock.callsTo('POST', '/api/v1/auth/login')[0].headers['X-XSRF-TOKEN']).toBe('anon-token')
  })

  it('does not expose backend error details on unexpected failures', async () => {
    mockFetch({
      'GET /api/v1/auth/me': unauthorized,
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/login': () => problem(500, { title: 'Boom', detail: 'System.Exception: stack trace' }),
    })
    renderAt('/login')
    await screen.findByRole('heading', { name: 'Sign in' })

    fillLogin('person@example.test', 'secret')

    const alert = await screen.findByRole('alert')
    expect(alert.textContent).toBe('Sign-in failed. Please try again.')
  })

  it('explains a 429 rate-limit response, stays on Login and does not retry', async () => {
    const mock = mockFetch({
      'GET /api/v1/auth/me': unauthorized,
      'GET /api/v1/security/csrf-token': csrf('t'),
      // The backend rate limiter returns a bare 429 with no body.
      'POST /api/v1/auth/login': () => new Response(null, { status: 429 }),
    })
    renderAt('/login')
    await screen.findByRole('heading', { name: 'Sign in' })

    fillLogin('person@example.test', 'secret')

    expect((await screen.findByRole('alert')).textContent).toBe(
      'Too many sign-in attempts. Please wait a few minutes before trying again.',
    )
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Sign in' })).toHaveProperty('disabled', false)
    expect(mock.callsTo('POST', '/api/v1/auth/login')).toHaveLength(1)
    expect(mock.callsTo('GET', '/api/v1/auth/me')).toHaveLength(1)
  })

  it('signs in, loads the current identity, and navigates to the app', async () => {
    const mock = mockFetch({
      'GET /api/v1/auth/me': [unauthorized, me],
      ...profileStatus,
      'GET /api/v1/security/csrf-token': csrf('anon-token'),
      'POST /api/v1/auth/login': noContent,
    })
    renderAt('/')
    await screen.findByRole('heading', { name: 'Sign in' })

    fillLogin('  person@example.test ', 'Secret!1')
    expect(screen.getByRole('button', { name: 'Signing in…' })).toHaveProperty('disabled', true)

    expect(await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })).toBeTruthy()
    expect(mock.callsTo('POST', '/api/v1/auth/login')[0].body).toEqual({
      email: 'person@example.test',
      password: 'Secret!1',
    })
    expect(mock.unexpected).toEqual([])
  })
})

describe('logout', () => {
  it('posts logout with a CSRF token for the signed-in identity and returns to Login', async () => {
    const mock = mockFetch({
      'GET /api/v1/auth/me': [unauthorized, me],
      ...profileStatus,
      'GET /api/v1/security/csrf-token': [csrf('anon-token'), csrf('auth-token')],
      'POST /api/v1/auth/login': noContent,
      'POST /api/v1/auth/logout': noContent,
    })
    renderAt('/login')
    await screen.findByRole('heading', { name: 'Sign in' })
    fillLogin('person@example.test', 'Secret!1')
    await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })

    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
    const logout = mock.callsTo('POST', '/api/v1/auth/logout')
    expect(logout).toHaveLength(1)
    expect(logout[0].credentials).toBe('include')
    // The anonymous token must not be reused after sign-in.
    expect(logout[0].headers['X-XSRF-TOKEN']).toBe('auth-token')
  })

  it('treats 401 from logout as already signed out', async () => {
    mockFetch({
      'GET /api/v1/auth/me': me,
      ...profileStatus,
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/logout': unauthorized,
    })
    renderAt('/')
    await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })

    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeTruthy()
  })

  it('keeps the user signed in and shows an error when logout fails', async () => {
    mockFetch({
      'GET /api/v1/auth/me': me,
      ...profileStatus,
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/logout': () => problem(500, { title: 'Server error' }),
    })
    renderAt('/')
    await screen.findByRole('heading', { name: 'Daily Digest', level: 1 })

    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))

    expect((await screen.findByRole('alert')).textContent).toBe('Sign-out failed. Please try again.')
    expect(screen.getByRole('heading', { name: 'Daily Digest', level: 1 })).toBeTruthy()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Sign out' })).toHaveProperty('disabled', false))
  })
})
