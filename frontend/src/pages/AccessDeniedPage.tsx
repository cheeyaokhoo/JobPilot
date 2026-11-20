import { Link } from 'react-router-dom'
import AppHeader from '../components/AppHeader'

export default function AccessDeniedPage() {
  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />
      <main className="mx-auto max-w-6xl px-4 py-10 sm:px-6">
        <section className="rounded-2xl border border-slate-200 bg-white p-6 shadow-sm sm:p-8">
          <h1 className="text-2xl font-semibold tracking-tight">Access denied</h1>
          <p className="mt-3 max-w-xl leading-7 text-slate-600">
            You don't have permission to view this page. It is available to administrators only.
          </p>
          <Link to="/" className="mt-6 inline-flex text-sm font-medium text-indigo-700 hover:underline">
            Back to home
          </Link>
        </section>
      </main>
    </div>
  )
}
