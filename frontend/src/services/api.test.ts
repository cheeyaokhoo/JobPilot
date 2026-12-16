import { describe, expect, it, vi } from 'vitest'
import { csrf, json, mockFetch, noContent, problem } from '../test/fetchMock'
import { ApiError, apiRequest, clearCsrfToken, setUnauthorizedHandler } from './api'
import { register } from './auth'
import { deferred } from '../test/personalFixtures'

const antiforgeryFailure = () => problem(400, { title: 'Invalid anti-forgery token' })

describe('api client', () => {
  it('does not replay old mutations or expire a new session on delayed responses', async () => {
    const late = deferred()
    const expired = deferred()
    const handler = vi.fn()
    setUnauthorizedHandler(handler)
    const api = mockFetch({
      'GET /api/v1/security/csrf-token': csrf('old'),
      'PUT /api/v1/my-jobs/a/notes': () => late.promise,
      'GET /api/v1/my-jobs': () => expired.promise,
    })
    const write = apiRequest('/api/v1/my-jobs/a/notes', { method: 'PUT' })
    const read = apiRequest('/api/v1/my-jobs')
    await vi.waitFor(() => expect(api.callsTo('PUT', '/api/v1/my-jobs/a/notes')).toHaveLength(1))
    clearCsrfToken()
    late.resolve(antiforgeryFailure())
    expired.resolve(problem(401, {}))
    await expect(write).rejects.toMatchObject({ status: 400 })
    await expect(read).rejects.toMatchObject({ status: 401 })
    expect(handler).not.toHaveBeenCalled()
    expect(api.callsTo('PUT', '/api/v1/my-jobs/a/notes')).toHaveLength(1)
  })

  it('sends GET requests with credentials and without a CSRF header', async () => {
    const mock = mockFetch({ 'GET /api/v1/auth/me': () => json(200, { id: '1', email: 'a@b.test', roles: [] }) })

    await apiRequest('/api/v1/auth/me')

    expect(mock.calls).toHaveLength(1)
    expect(mock.calls[0].credentials).toBe('include')
    expect(mock.calls[0].headers['X-XSRF-TOKEN']).toBeUndefined()
  })

  it('obtains a CSRF token and attaches X-XSRF-TOKEN to state-changing requests', async () => {
    const mock = mockFetch({
      'GET /api/v1/security/csrf-token': csrf('token-1'),
      'POST /api/v1/auth/login': noContent,
    })

    await apiRequest('/api/v1/auth/login', { method: 'POST', body: { email: 'a@b.test', password: 'x' } })
    await apiRequest('/api/v1/auth/login', { method: 'POST', body: { email: 'a@b.test', password: 'x' } })

    expect(mock.callsTo('GET', '/api/v1/security/csrf-token')).toHaveLength(1)
    const posts = mock.callsTo('POST', '/api/v1/auth/login')
    expect(posts.map((call) => call.headers['X-XSRF-TOKEN'])).toEqual(['token-1', 'token-1'])
    expect(posts.every((call) => call.credentials === 'include')).toBe(true)
    expect(mock.unexpected).toEqual([])
  })

  it('fetches a fresh token after clearCsrfToken', async () => {
    const mock = mockFetch({
      'GET /api/v1/security/csrf-token': [csrf('token-1'), csrf('token-2')],
      'POST /api/v1/auth/logout': noContent,
    })

    await apiRequest('/api/v1/auth/logout', { method: 'POST' })
    clearCsrfToken()
    await apiRequest('/api/v1/auth/logout', { method: 'POST' })

    expect(mock.callsTo('POST', '/api/v1/auth/logout').map((call) => call.headers['X-XSRF-TOKEN'])).toEqual([
      'token-1',
      'token-2',
    ])
  })

  it('retries once with a new token after an anti-forgery failure', async () => {
    const mock = mockFetch({
      'GET /api/v1/security/csrf-token': [csrf('stale'), csrf('fresh')],
      'POST /api/v1/auth/logout': [antiforgeryFailure, noContent],
    })

    await apiRequest('/api/v1/auth/logout', { method: 'POST' })

    expect(mock.callsTo('POST', '/api/v1/auth/logout').map((call) => call.headers['X-XSRF-TOKEN'])).toEqual([
      'stale',
      'fresh',
    ])
  })

  it('does not retry indefinitely when the anti-forgery check keeps failing', async () => {
    const mock = mockFetch({
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/logout': antiforgeryFailure,
    })

    const error = await apiRequest('/api/v1/auth/logout', { method: 'POST' }).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).isAntiforgeryFailure).toBe(true)
    expect(mock.callsTo('POST', '/api/v1/auth/logout')).toHaveLength(2)
  })

  it('notifies the unauthorized handler on 401 and raises ApiError', async () => {
    mockFetch({ 'GET /api/v1/auth/me': () => problem(401, { title: 'Unauthorized' }) })
    const onUnauthorized = vi.fn()
    setUnauthorizedHandler(onUnauthorized)

    const error = await apiRequest('/api/v1/auth/me').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).status).toBe(401)
    expect(onUnauthorized).toHaveBeenCalledTimes(1)
  })

  it('does not notify the unauthorized handler when the caller opts out', async () => {
    mockFetch({ 'GET /api/v1/auth/me': () => problem(401, { title: 'Unauthorized' }) })
    const onUnauthorized = vi.fn()
    setUnauthorizedHandler(onUnauthorized)

    await apiRequest('/api/v1/auth/me', { notifyUnauthorized: false }).catch(() => undefined)

    expect(onUnauthorized).not.toHaveBeenCalled()
  })

  it('raises ApiError with the status for 403 responses', async () => {
    mockFetch({ 'GET /api/v1/auth/me': () => new Response(null, { status: 403 }) })

    const error = await apiRequest('/api/v1/auth/me').catch((e: unknown) => e)

    expect((error as ApiError).status).toBe(403)
    expect((error as ApiError).problem).toBeNull()
  })

  it('reports network failures as status 0 without leaking details', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.reject(new TypeError('connect ECONNREFUSED 127.0.0.1:7241'))))

    const error = await apiRequest('/api/v1/auth/me').catch((e: unknown) => e)

    expect((error as ApiError).isNetworkError).toBe(true)
    expect((error as ApiError).message).toBe('Unable to reach the server.')
  })

  it('register sends only the documented fields', async () => {
    const mock = mockFetch({
      'GET /api/v1/security/csrf-token': csrf('t'),
      'POST /api/v1/auth/register': () => json(201, { email: 'a@b.test' }),
    })
    const request = { email: 'a@b.test', password: 'Pa$$w0rd', invitationCode: 'code', role: 'Admin' }

    const result = await register(request)

    expect(result).toEqual({ email: 'a@b.test' })
    expect(mock.callsTo('POST', '/api/v1/auth/register')[0].body).toEqual({
      email: 'a@b.test',
      password: 'Pa$$w0rd',
      invitationCode: 'code',
    })
  })
})
