import { vi } from 'vitest'

export type Handler = (init: RequestInit) => Response | Promise<Response>

export interface RecordedCall {
  method: string
  path: string
  headers: Record<string, string>
  body: unknown
  credentials: RequestCredentials | undefined
}

export function json(status: number, body: unknown, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': contentType } })
}

export function problem(status: number, body: Record<string, unknown>): Response {
  return json(status, { status, ...body }, 'application/problem+json')
}

export function noContent(): Response {
  return new Response(null, { status: 204 })
}

export function never(): Promise<Response> {
  return new Promise<Response>(() => {})
}

export const csrf = (token: string): Handler => () => json(200, { requestToken: token })

// Unexpected routes hit during the current test; checked and cleared by the global afterEach.
let pendingUnexpected: string[] = []

export function takeUnexpectedFetches(): string[] {
  const result = pendingUnexpected
  pendingUnexpected = []
  return result
}

/**
 * Stubs global fetch with a "METHOD /path" route table. A route may be a
 * single handler or a queue of handlers (the last one repeats).
 */
export function mockFetch(routes: Record<string, Handler | Handler[]>) {
  const calls: RecordedCall[] = []
  const unexpected: string[] = []

  const fn = vi.fn(async (input: RequestInfo | URL, init: RequestInit = {}) => {
    const path = typeof input === 'string' ? input : input instanceof URL ? input.pathname : input.url
    const method = (init.method ?? 'GET').toUpperCase()
    const key = `${method} ${path}`
    calls.push({
      method,
      path,
      headers: { ...(init.headers as Record<string, string> | undefined) },
      body: typeof init.body === 'string' ? JSON.parse(init.body) : undefined,
      credentials: init.credentials,
    })
    const route = routes[key]
    if (!route) {
      // Strict: record it so the global afterEach fails the test, and reject so
      // the code under test cannot treat it as a real server response.
      unexpected.push(key)
      pendingUnexpected.push(key)
      throw new Error(`Unexpected fetch: ${key}`)
    }
    const handler = Array.isArray(route) ? (route.length > 1 ? route.shift()! : route[0]) : route
    return handler(init)
  })

  vi.stubGlobal('fetch', fn)

  return {
    fn,
    calls,
    unexpected,
    callsTo: (method: string, path: string) => calls.filter((call) => call.method === method && call.path === path),
  }
}

export const currentUser = { id: 'user-1', email: 'person@example.test', roles: ['User'] }
