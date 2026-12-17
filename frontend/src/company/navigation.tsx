import { useEffect, useRef } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { isCompanyId } from '../services/companies'

/**
 * Where a company page was opened from, kept in the history entry's state (never in
 * the URL or storage). The company page uses it to go Back to the exact job view.
 */
export interface CompanyReturn {
  pathname: string
  search: string
  label: string
}

export function returnLabel(pathname: string): string {
  if (pathname.startsWith('/daily-digest')) return 'Back to Daily Digest'
  if (pathname.startsWith('/recommendations')) return 'Back to recommendations'
  if (pathname.startsWith('/my-jobs')) return 'Back to My Jobs'
  return 'Back to jobs'
}

// Scroll positions of job pages left for a company page, by history entry key. Memory only.
const scrollPositions = new Map<string, number>()

export function rememberScroll(key: string) {
  scrollPositions.set(key, window.scrollY)
}

/**
 * Restores the scroll position of a job page when the user comes Back from a company
 * page. Call with `ready` once the list has rendered; restores at most once per entry.
 */
export function useCompanyReturnScroll(ready: boolean) {
  const { key } = useLocation()
  const done = useRef<string | null>(null)
  useEffect(() => {
    if (!ready || done.current === key) return
    const top = scrollPositions.get(key)
    if (top === undefined) return
    done.current = key
    scrollPositions.delete(key)
    const frame = requestAnimationFrame(() => {
      if (typeof window.scrollTo === 'function') window.scrollTo({ top })
    })
    return () => cancelAnimationFrame(frame)
  }, [ready, key])
}

interface CompanyLinkProps {
  companyId: string | null | undefined
  companyName: string
  /** UTC time of the current shared report, when the job DTO provides it. */
  reportAt?: string | null
}

/**
 * Company name in job details, plus "View company intelligence" when the backend
 * linked the job to a company. Without a valid company ID it is plain text: IDs are
 * never inferred from employer names and nothing is requested here.
 */
export function CompanyLink({ companyId, companyName, reportAt }: CompanyLinkProps) {
  const location = useLocation()
  if (!isCompanyId(companyId)) return <p className="font-medium">{companyName}</p>
  const to = `/companies/${companyId}`
  const state: { companyReturn: CompanyReturn } = {
    companyReturn: { pathname: location.pathname, search: location.search, label: returnLabel(location.pathname) },
  }
  const remember = () => rememberScroll(location.key)
  return (
    <div className="space-y-0.5">
      <Link to={to} state={state} onClick={remember} className="font-medium break-words text-slate-900 underline decoration-slate-300 underline-offset-2 hover:text-indigo-700 hover:decoration-indigo-400">
        {companyName}
      </Link>
      <p>
        <Link
          to={to}
          state={state}
          onClick={remember}
          className="text-xs font-medium text-indigo-700 hover:text-indigo-900 hover:underline"
          aria-label={`View company intelligence for ${companyName}`}
        >
          View company intelligence{reportAt ? ' · report available' : ''}
        </Link>
      </p>
    </div>
  )
}

/** Compact, non-interactive hint for job cards (cards are links themselves). */
export function CompanyReportHint({ reportAt }: { reportAt?: string | null }) {
  if (!reportAt) return null
  return <span className="text-xs text-slate-500">Company report available</span>
}
