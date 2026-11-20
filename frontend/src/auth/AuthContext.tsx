import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { ApiError, clearCsrfToken, setUnauthorizedHandler } from '../services/api'
import * as authApi from '../services/auth'
import type { CurrentUser } from '../types/api'

export type AuthStatus = 'loading' | 'authenticated' | 'anonymous'

interface AuthState {
  status: AuthStatus
  user: CurrentUser | null
  /** True when an authenticated request returned 401 (expired or revoked session). */
  sessionExpired: boolean
}

export interface AuthContextValue extends AuthState {
  login: (email: string, password: string) => Promise<void>
  logout: () => Promise<void>
}

const AuthContext = createContext<AuthContextValue | null>(null)

const anonymous: AuthState = { status: 'anonymous', user: null, sessionExpired: false }

async function loadCurrentUser(): Promise<CurrentUser | null> {
  try {
    return await authApi.getCurrentUser()
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) return null
    throw error
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<AuthState>({ status: 'loading', user: null, sessionExpired: false })

  // Restore the session from the HttpOnly cookie on first load / refresh.
  // If the server is unreachable, fall back to signed out so the user can
  // retry from the login page instead of seeing a stuck loader.
  useEffect(() => {
    let active = true
    loadCurrentUser()
      .then((user) => {
        if (active) setState(user ? { status: 'authenticated', user, sessionExpired: false } : anonymous)
      })
      .catch(() => {
        if (active) setState(anonymous)
      })
    return () => {
      active = false
    }
  }, [])

  // Any authenticated request that returns 401 signs the user out locally.
  useEffect(() => {
    setUnauthorizedHandler(() => {
      setState((current) =>
        current.status === 'authenticated' ? { status: 'anonymous', user: null, sessionExpired: true } : current,
      )
    })
    return () => setUnauthorizedHandler(null)
  }, [])

  const login = useCallback(async (email: string, password: string) => {
    await authApi.login({ email, password })
    // The anti-forgery token is bound to the identity that requested it.
    clearCsrfToken()
    const user = await loadCurrentUser()
    if (!user) throw new ApiError(401, null, 'Sign-in could not be confirmed.')
    setState({ status: 'authenticated', user, sessionExpired: false })
  }, [])

  const logout = useCallback(async () => {
    try {
      await authApi.logout()
    } catch (error) {
      // 401 means the session had already ended; anything else is a real failure.
      if (!(error instanceof ApiError && error.status === 401)) throw error
    }
    clearCsrfToken()
    setState(anonymous)
  }, [])

  const value = useMemo<AuthContextValue>(() => ({ ...state, login, logout }), [state, login, logout])

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext)
  if (!context) throw new Error('useAuth must be used within an AuthProvider')
  return context
}
