import { useEffect, useRef } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router-dom'
import AppHeader from '../components/AppHeader'
import Button from '../components/Button'
import RelatedJobs from '../company/components/RelatedJobs'
import ResearchPanel from '../company/components/ResearchPanel'
import ResearchReport from '../company/components/ResearchReport'
import { initials, statusLabel } from '../company/format'
import type { CompanyReturn } from '../company/navigation'
import { useCompanyResearch } from '../company/useCompanyResearch'
import type { CompanyView } from '../types/companies'

function readReturn(state: unknown): CompanyReturn | null {
  const value = (state as { companyReturn?: CompanyReturn } | null)?.companyReturn
  if (!value || typeof value.pathname !== 'string' || typeof value.search !== 'string' || typeof value.label !== 'string') return null
  // Only JobPilot's own job pages are offered as a return destination.
  if (!/^\/(daily-digest|jobs|recommendations|my-jobs)(\/|$)/.test(value.pathname)) return null
  return value
}

const statusClasses: Record<string, string> = {
  Available: 'border-slate-200 bg-slate-50 text-slate-700',
  LimitedInformation: 'border-slate-200 bg-slate-100 text-slate-700',
  Stale: 'border-amber-200 bg-amber-50 text-amber-900',
  Researching: 'border-indigo-200 bg-indigo-50 text-indigo-800',
  Failed: 'border-slate-300 bg-white text-slate-700',
  NotResearched: 'border-slate-200 bg-white text-slate-600',
}

/**
 * Shared Company Intelligence for one company (Phase 7C). Reads only: research starts
 * from the Research button alone. Opened from job details; Back returns to the exact
 * job view, and a direct visit falls back to Job Explorer.
 */
export default function CompanyPage() {
  const { companyId } = useParams()
  const location = useLocation()
  const navigate = useNavigate()
  const back = readReturn(location.state)
  const research = useCompanyResearch(companyId)
  const { load } = research
  const view = load.status === 'ready' ? load.view : load.status === 'loading' || load.status === 'error' ? load.previous : null
  const headingRef = useRef<HTMLHeadingElement>(null)
  const focusedFor = useRef<string | null>(null)

  // Move focus to the company name once per company, so keyboard and screen-reader users start there.
  useEffect(() => {
    if (view && focusedFor.current !== view.id) {
      focusedFor.current = view.id
      headingRef.current?.focus()
    }
  }, [view])

  // The tab title names the company only while this page is shown; leaving or signing out restores it.
  useEffect(() => {
    const previous = document.title
    return () => {
      document.title = previous
    }
  }, [])
  useEffect(() => {
    document.title = view ? `${view.name} · Company · JobPilot` : 'Company · JobPilot'
  }, [view])

  const backTo = back ? `${back.pathname}${back.search}` : '/jobs'
  const backLabel = back?.label ?? 'Back to jobs'

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />
      <main className="mx-auto max-w-4xl px-4 pt-6 pb-12 sm:px-6">
        <nav aria-label="Breadcrumb" className="mb-4">
          {back ? (
            // Going Back keeps the list's history entry, so its filters, page, selection and scroll stay.
            <Link
              to={backTo}
              onClick={(event) => {
                // The return state exists only on an entry pushed from a job page, so the previous entry is that page.
                event.preventDefault()
                navigate(-1)
              }}
              className="text-sm font-medium text-indigo-700 hover:text-indigo-900 hover:underline"
            >
              ← {backLabel}
            </Link>
          ) : (
            <Link to={backTo} className="text-sm font-medium text-indigo-700 hover:text-indigo-900 hover:underline">
              ← {backLabel}
            </Link>
          )}
        </nav>

        <p aria-live="polite" className="sr-only">
          {research.announcement}
        </p>

        {load.status === 'not-found' && (
          <section className="rounded-2xl border border-slate-200 bg-white p-6 text-sm text-slate-700 shadow-sm">
            <h1 className="text-lg font-semibold text-slate-900">Company not found</h1>
            <p className="mt-2">This company page does not exist or is no longer available.</p>
            <p className="mt-3">
              <Link to="/jobs" className="font-medium text-indigo-700 hover:underline">
                Browse jobs
              </Link>
            </p>
          </section>
        )}

        {!view && load.status === 'loading' && (
          <p role="status" className="text-sm text-slate-500">
            Loading company…
          </p>
        )}

        {!view && load.status === 'error' && (
          <div role="alert" className="flex flex-wrap items-center gap-3 rounded-xl border border-red-200 bg-red-50 p-4 text-sm text-red-800">
            <p>{load.message}</p>
            <Button size="sm" onClick={research.reload}>
              Try again
            </Button>
          </div>
        )}

        {view && (
          <div className="space-y-5">
            <CompanyHeader view={view} headingRef={headingRef} />
            {load.status === 'error' && (
              <div role="alert" className="flex flex-wrap items-center gap-3 rounded-xl border border-red-200 bg-red-50 p-3 text-sm text-red-800">
                <p>{load.message} The information below may be out of date.</p>
                <Button size="sm" onClick={research.reload}>
                  Try again
                </Button>
              </div>
            )}
            <ResearchPanel
              view={view}
              run={research.run}
              action={research.action}
              pollPaused={research.pollPaused}
              notice={research.notice}
              onStart={research.start}
              onCancel={research.cancel}
              onCheckAgain={research.reload}
            />
            {view.report ? (
              <ResearchReport view={view} />
            ) : (
              <p className="rounded-2xl border border-dashed border-slate-300 bg-white p-5 text-sm leading-6 text-slate-600">
                {view.status === 'Researching'
                  ? 'The report will appear here when the research finishes.'
                  : 'There is no research report for this company yet. Company information appears here only after research has been run.'}
              </p>
            )}
            <RelatedJobs companyId={view.id} companyName={view.name} />
          </div>
        )}
      </main>
    </div>
  )
}

function CompanyHeader({ view, headingRef }: { view: CompanyView; headingRef: React.RefObject<HTMLHeadingElement | null> }) {
  return (
    <header className="flex items-start gap-4 rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-6">
      <div
        aria-hidden="true"
        className="flex h-12 w-12 shrink-0 items-center justify-center rounded-xl bg-slate-100 text-base font-semibold text-slate-600 sm:h-14 sm:w-14 sm:text-lg"
      >
        {initials(view.name)}
      </div>
      <div className="min-w-0 space-y-1.5">
        <p className="text-xs font-medium tracking-wide text-slate-500 uppercase">Company intelligence</p>
        <h1 ref={headingRef} tabIndex={-1} className="text-xl font-semibold leading-tight tracking-tight break-words text-slate-900 outline-none sm:text-2xl">
          {view.name}
        </h1>
        <p>
          <span className={`inline-flex rounded-md border px-2 py-0.5 text-xs font-medium ${statusClasses[view.status] ?? 'border-slate-200 bg-white text-slate-600'}`}>
            {statusLabel[view.status] ?? 'Status unknown'}
          </span>
        </p>
        <p className="text-xs text-slate-500">
          Shown as the employer name on job listings.{' '}
          {view.identityStatus === 'Associated' && 'Listings are linked by employer details. Legal identity has not been independently verified. '}
          {view.identityStatus === 'Unresolved' && 'This listing is shown separately because its employer identity is unconfirmed. '}
          Research covers only permitted public sources and is shared by all JobPilot users.
        </p>
      </div>
    </header>
  )
}
