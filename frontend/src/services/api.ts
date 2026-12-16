import type { CsrfTokenResponse, ProblemDetails, ValidationProblemDetails } from '../types/api'

const apiBaseUrl = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/$/, '')

const CSRF_HEADER = 'X-XSRF-TOKEN'
const CSRF_TOKEN_PATH = '/api/v1/security/csrf-token'
const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS', 'TRACE'])
// Title used by the backend's anti-forgery middleware (see backend Program.cs).
const ANTIFORGERY_FAILURE_TITLE = 'Invalid anti-forgery token'

export function apiUrl(path: string): string {
  const normalizedPath = path.startsWith('/') ? path : `/${path}`
  return `${apiBaseUrl}${normalizedPath}`
}

/** Error raised for non-2xx responses (status > 0) and network failures (status 0). */
export class ApiError extends Error {
  readonly status: number
  readonly problem: ValidationProblemDetails | null

  constructor(status: number, problem: ValidationProblemDetails | null, message?: string) {
    super(message ?? problem?.title ?? `Request failed with status ${status}`)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }

  get isNetworkError(): boolean {
    return this.status === 0
  }

  get isAntiforgeryFailure(): boolean {
    return this.status === 400 && this.problem?.title === ANTIFORGERY_FAILURE_TITLE
  }

  /** Validation messages for a given key from ASP.NET Validation Problem Details. */
  fieldErrors(key: string): string[] {
    return this.problem?.errors?.[key] ?? []
  }
}

// ---- CSRF token handling -------------------------------------------------
// The request token is kept in memory only. ASP.NET Core anti-forgery tokens
// are bound to the current identity, so the cached token must be discarded
// whenever the user signs in or out.

let csrfToken: string | null = null
let csrfTokenRequest: Promise<string> | null = null
let sessionVersion = 0

export function clearCsrfToken(): void {
  sessionVersion++
  resetToken()
}

function resetToken(): void {
  csrfToken = null
  csrfTokenRequest = null
}

async function getCsrfToken(): Promise<string> {
  if (csrfToken) return csrfToken
  if (!csrfTokenRequest) {
    const pending = (async () => {
      const response = await send(CSRF_TOKEN_PATH, { method: 'GET' })
      const body = (await readJson(response)) as CsrfTokenResponse | null
      if (!response.ok || !body?.requestToken) {
        throw new ApiError(response.status || 0, toProblem(body), 'Unable to obtain a security token.')
      }
      return body.requestToken
    })()
    csrfTokenRequest = pending
    pending.then(
      (token) => {
        if (csrfTokenRequest === pending) csrfToken = token
      },
      () => {
        if (csrfTokenRequest === pending) csrfTokenRequest = null
      },
    )
  }
  return csrfTokenRequest
}

// ---- 401 handling ----------------------------------------------------------

type UnauthorizedHandler = () => void
let unauthorizedHandler: UnauthorizedHandler | null = null

/** Registers the callback invoked when an authenticated request returns 401. */
export function setUnauthorizedHandler(handler: UnauthorizedHandler | null): void {
  unauthorizedHandler = handler
}

// ---- Requests ----------------------------------------------------------------

export interface ApiRequestOptions {
  method?: string
  body?: unknown
  /**
   * Set to false for endpoints where 401 has a local meaning (login with bad
   * credentials, the initial identity check) rather than "session expired".
   */
  notifyUnauthorized?: boolean
  /**
   * Optional abort signal. Aborting only stops waiting for the response; it never
   * cancels work the server has already accepted. There is no client timeout.
   */
  signal?: AbortSignal
}

export async function apiRequest<T = void>(path: string, options: ApiRequestOptions = {}): Promise<T> {
  const method = (options.method ?? 'GET').toUpperCase()
  const stateChanging = !SAFE_METHODS.has(method)

  const session = sessionVersion
  let response = await sendWithCsrf(path, method, options.body, stateChanging, session, options.signal)

  if (stateChanging && response.status === 400) {
    const problem = toProblem(await readJson(response.clone()))
    if (problem?.title === ANTIFORGERY_FAILURE_TITLE && session === sessionVersion) {
      // Retry only within the session that initiated the mutation.
      resetToken()
      response = await sendWithCsrf(path, method, options.body, stateChanging, session, options.signal)
    }
  }

  if (response.status === 401 && options.notifyUnauthorized !== false && session === sessionVersion) {
    clearCsrfToken()
    unauthorizedHandler?.()
  }

  if (!response.ok) {
    throw new ApiError(response.status, toProblem(await readJson(response)))
  }

  if (response.status === 204) return undefined as T
  return (await readJson(response)) as T
}

async function sendWithCsrf(
  path: string,
  method: string,
  body: unknown,
  stateChanging: boolean,
  session: number,
  signal?: AbortSignal,
): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (body !== undefined) headers['Content-Type'] = 'application/json'
  if (stateChanging) headers[CSRF_HEADER] = await getCsrfToken()
  if (session !== sessionVersion) throw new ApiError(401, null)
  return send(path, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
    ...(signal ? { signal } : {}),
  })
}

async function send(path: string, init: RequestInit): Promise<Response> {
  try {
    return await fetch(apiUrl(path), { ...init, credentials: 'include' })
  } catch {
    // Do not surface browser/network internals to the UI.
    throw new ApiError(0, null, 'Unable to reach the server.')
  }
}

async function readJson(response: Response): Promise<unknown> {
  const contentType = response.headers.get('Content-Type') ?? ''
  if (!contentType.includes('json')) return null
  try {
    return await response.json()
  } catch {
    return null
  }
}

function toProblem(value: unknown): ProblemDetails | null {
  return value !== null && typeof value === 'object' ? (value as ProblemDetails) : null
}
