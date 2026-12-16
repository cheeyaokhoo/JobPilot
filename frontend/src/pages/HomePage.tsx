import { Link } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { isAdmin } from '../auth/roles'
import AppHeader from '../components/AppHeader'
import SearchProfileStatusCard from '../searchProfile/SearchProfileStatusCard'

// Minimal authenticated placeholder. The job dashboard is a later phase.
export default function HomePage() {
  const { user } = useAuth()

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />

      <main className="mx-auto max-w-6xl space-y-6 px-4 py-10 sm:px-6">
        <section className="rounded-2xl border border-slate-200 bg-white p-6 shadow-sm sm:p-8">
          <h1 className="text-2xl font-semibold tracking-tight">You're signed in</h1>
          <p className="mt-3 max-w-xl leading-7 text-slate-600">
            Welcome to JobPilot. Browse every collected job in{' '}
            <Link to="/jobs" className="font-medium text-indigo-700 hover:text-indigo-900">
              Job Explorer
            </Link>
            .
          </p>
          {user && user.roles.length > 0 && (
            <p className="mt-4 text-sm text-slate-500">
              Role: <span className="font-medium text-slate-700">{user.roles.join(', ')}</span>
            </p>
          )}
          {isAdmin(user) && (
            <Link
              to="/admin"
              className="mt-6 inline-flex rounded-lg bg-indigo-600 px-3.5 py-2 text-sm font-semibold text-white shadow-sm hover:bg-indigo-700"
            >
              Open admin dashboard
            </Link>
          )}
        </section>

        <SearchProfileStatusCard />
      </main>
    </div>
  )
}
