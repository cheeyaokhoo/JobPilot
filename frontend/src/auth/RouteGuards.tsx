import { useEffect, useRef } from 'react'
import { Navigate, Outlet, useLocation, type Location } from 'react-router-dom'
import LoadingScreen from '../components/LoadingScreen'
import AccessDeniedPage from '../pages/AccessDeniedPage'
import { useAuth } from './AuthContext'
import { isAdmin } from './roles'

export interface AuthRedirectState {
  from?: Pick<Location, 'pathname' | 'search' | 'hash'>
  registeredEmail?: string
}

const PUBLIC_AUTH_PATHS = new Set(['/login', '/register'])

/** Where signed-in users land when there is no protected page to return to. */
export const DEFAULT_SIGNED_IN_PATH = '/daily-digest'

/** Returns an in-app path to continue to after sign-in; never an external URL or an auth page. */
export function resolveRedirectTarget(state: unknown): string {
  const from = (state as AuthRedirectState | null)?.from
  if (!from || typeof from.pathname !== 'string') return DEFAULT_SIGNED_IN_PATH
  const { pathname } = from
  if (!pathname.startsWith('/') || pathname.startsWith('//') || PUBLIC_AUTH_PATHS.has(pathname)) return DEFAULT_SIGNED_IN_PATH
  return `${pathname}${from.search ?? ''}${from.hash ?? ''}`
}

/** Renders child routes only for authenticated users. */
export function RequireAuth() {
  const { status } = useAuth()
  // Only carry a deep link from an initially signed-out visit.
  const signedIn = useRef(false)
  useEffect(() => {
    if (status === 'authenticated') signedIn.current = true
  }, [status])
  const location = useLocation()

  if (status === 'loading') return <LoadingScreen />
  if (status === 'anonymous') {
    const state: AuthRedirectState = {
      from: { pathname: location.pathname, search: location.search, hash: location.hash },
    }
    return <Navigate to="/login" replace state={signedIn.current ? null : state} />
  }
  return <Outlet />
}

/**
 * Renders child routes only for users whose /auth/me roles include Admin.
 * Must be nested inside RequireAuth. This only controls what the UI shows;
 * the backend independently authorizes every Admin API request.
 */
export function RequireAdmin() {
  const { user } = useAuth()
  if (!isAdmin(user)) return <AccessDeniedPage />
  return <Outlet />
}

/** Keeps signed-in users away from Login/Register and sends them on to their destination. */
export function RedirectIfAuthenticated() {
  const { status } = useAuth()
  const location = useLocation()

  if (status === 'loading') return <LoadingScreen />
  if (status === 'authenticated') return <Navigate to={resolveRedirectTarget(location.state)} replace />
  return <Outlet />
}
