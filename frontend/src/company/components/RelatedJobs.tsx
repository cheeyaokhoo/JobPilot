import { Link, useLocation, useSearchParams } from 'react-router-dom'
import Button from '../../components/Button'
import { formatRelative } from '../../jobs/format'
import { AvailabilityBadge } from '../../jobs/components/Badges'
import { useRequest } from '../../jobs/useRequest'
import { ApplicationStatusBadge, SavedBadge } from '../../myJobs/components/StatusBadges'
import { usePersonalJobs, unversionedKey, versionedKey } from '../../myJobs/PersonalJobsContext'
import { getCompanyJobs } from '../../services/companies'
import type { JobPage } from '../../types/jobs'

export const RELATED_PAGE_SIZE = 10
export const RELATED_PAGE_KEY = 'jobsPage'

function loadRelated(key: string): Promise<JobPage> {
  const [companyId, page] = unversionedKey(key).split(':')
  return getCompanyJobs(companyId!, Number(page), RELATED_PAGE_SIZE)
}

/**
 * Open and unverified jobs the backend links to this company, latest first. A plain
 * GET with server pagination: it never starts matching, commutes or research. The
 * page number lives in the URL so a refresh keeps it.
 */
export default function RelatedJobs({ companyId, companyName }: { companyId: string; companyName: string }) {
  const [params, setParams] = useSearchParams()
  const location = useLocation()
  const raw = Number(params.get(RELATED_PAGE_KEY) ?? '1')
  const page = Number.isInteger(raw) && raw > 0 ? raw : 1
  const { version } = usePersonalJobs()
  const { state, retry } = useRequest<JobPage>(versionedKey(`${companyId}:${page}`, version), loadRelated)
  const data = state.status === 'success' ? state.data : state.status !== 'idle' ? state.previous : null

  function goTo(next: number) {
    const updated = new URLSearchParams(params)
    if (next <= 1) updated.delete(RELATED_PAGE_KEY)
    else updated.set(RELATED_PAGE_KEY, String(next))
    // Replace, and keep the return destination, so Back still leaves the company page.
    setParams(updated, { replace: true, state: location.state })
    document.getElementById('related-heading')?.scrollIntoView?.({ block: 'start' })
  }

  return (
    <section aria-labelledby="related-heading" className="rounded-2xl border border-slate-200 bg-slate-50/60 p-4 sm:p-5">
      <h2 id="related-heading" className="text-sm font-semibold text-slate-900">
        Open jobs at {companyName}
      </h2>
      <p className="mt-0.5 text-xs text-slate-500">Open and unverified listings linked to this company, newest first. Jobs you ignored are not shown.</p>

      {state.status === 'error' && !data && (
        <div className="mt-3 flex flex-wrap items-center gap-2 text-sm text-red-700">
          <p role="alert">The related jobs could not be loaded.</p>
          <Button size="sm" onClick={retry}>
            Try again
          </Button>
        </div>
      )}
      {!data && state.status === 'loading' && (
        <p role="status" className="mt-3 text-sm text-slate-500">
          Loading jobs…
        </p>
      )}
      {data && data.items.length === 0 && <p className="mt-3 text-sm text-slate-600">There are no open jobs for this company right now.</p>}
      {data && data.items.length > 0 && (
        <ul className="mt-3 divide-y divide-slate-200 overflow-hidden rounded-xl border border-slate-200 bg-white" aria-busy={state.status === 'loading'}>
          {data.items.map((job) => (
            <li key={job.id} className="p-3">
              <div className="flex flex-wrap items-start justify-between gap-2">
                <div className="min-w-0">
                  <Link to={`/jobs?job=${encodeURIComponent(job.id)}`} className="text-sm font-medium break-words text-slate-900 hover:text-indigo-700 hover:underline">
                    {job.title}
                  </Link>
                  <p className="text-xs text-slate-500">
                    {job.location ?? 'Location not stated'} ·{' '}
                    {job.publishedAt ? `Published ${formatRelative(job.publishedAt)}` : `Found ${formatRelative(job.firstDiscoveredAt)}`}
                  </p>
                </div>
                <div className="flex flex-wrap items-center gap-1.5">
                  <AvailabilityBadge availability={job.availability} />
                  {job.personal?.isSaved && <SavedBadge />}
                  {job.personal?.hasApplication && <ApplicationStatusBadge status={job.personal.applicationStatus} />}
                </div>
              </div>
            </li>
          ))}
        </ul>
      )}
      {data && data.pagination.totalPages > 1 && (
        <nav aria-label="Related jobs pages" className="mt-3 flex flex-wrap items-center justify-between gap-2 text-xs text-slate-600">
          <span>
            Page {data.pagination.page} of {data.pagination.totalPages} · {data.pagination.totalItems} jobs
          </span>
          <span className="flex gap-2">
            <Button size="sm" onClick={() => goTo(page - 1)} disabled={!data.pagination.hasPreviousPage || state.status === 'loading'}>
              Previous
            </Button>
            <Button size="sm" onClick={() => goTo(page + 1)} disabled={!data.pagination.hasNextPage || state.status === 'loading'}>
              Next
            </Button>
          </span>
        </nav>
      )}
    </section>
  )
}
