import { useState } from 'react'
import { NavLink } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { isAdmin } from '../auth/roles'
import Alert from './Alert'

const navLinkClass = ({ isActive }: { isActive: boolean }) =>
  `rounded-md px-2.5 py-1.5 text-sm font-medium transition-colors ${
    isActive ? 'bg-indigo-50 text-indigo-700' : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900'
  }`

/** Header for authenticated pages: navigation, current user and sign-out. */
export default function AppHeader() {
  const { user, logout } = useAuth()
  const [signingOut, setSigningOut] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function handleLogout() {
    if (signingOut) return
    setSigningOut(true)
    setError(null)
    try {
      await logout()
      // Auth state is now anonymous; RequireAuth redirects to /login.
    } catch {
      setError('Sign-out failed. Please try again.')
      setSigningOut(false)
    }
  }

  return (
    <>
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-3 px-4 py-4 sm:px-6">
          <div className="flex items-center gap-4">
            <p className="text-sm font-semibold tracking-wide text-indigo-700">JOBPILOT</p>
            <nav aria-label="Main" className="flex items-center gap-1">
              <NavLink to="/" end className={navLinkClass}>
                Home
              </NavLink>
              {isAdmin(user) && (
                <NavLink to="/admin" className={navLinkClass}>
                  Admin
                </NavLink>
              )}
            </nav>
          </div>
          <div className="flex min-w-0 items-center gap-4">
            <span className="truncate text-sm text-slate-600" title={user?.email}>
              {user?.email}
            </span>
            <button
              type="button"
              onClick={handleLogout}
              disabled={signingOut}
              className="shrink-0 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 shadow-sm transition-colors hover:bg-slate-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 disabled:cursor-not-allowed disabled:opacity-60"
            >
              {signingOut ? 'Signing out…' : 'Sign out'}
            </button>
          </div>
        </div>
      </header>
      {error && (
        <div className="mx-auto max-w-6xl px-4 pt-6 sm:px-6">
          <Alert tone="error">{error}</Alert>
        </div>
      )}
    </>
  )
}
