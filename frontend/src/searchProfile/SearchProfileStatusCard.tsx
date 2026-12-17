import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import type { LoadState } from '../admin/loadState'
import Button from '../components/Button'
import { getSearchProfile } from '../services/searchProfile'
import { describeSearchProfileError } from './errors'

type ProfileStatus = 'enabled' | 'disabled' | 'notConfigured'

const STATUS_CONTENT: Record<ProfileStatus, { badge: string; badgeClass: string; message: string; action: string }> = {
  enabled: {
    badge: 'Enabled',
    badgeClass: 'bg-emerald-50 text-emerald-700 ring-emerald-200',
    message: 'Your search profile is active and will be used for job recommendations.',
    action: 'Edit profile',
  },
  disabled: {
    badge: 'Disabled',
    badgeClass: 'bg-amber-50 text-amber-800 ring-amber-200',
    message: 'Your search profile is paused and is excluded from job recommendations.',
    action: 'Edit profile',
  },
  notConfigured: {
    badge: 'Not configured',
    badgeClass: 'bg-slate-100 text-slate-700 ring-slate-200',
    message: 'Set up your search profile so JobPilot knows which jobs to look for.',
    action: 'Create profile',
  },
}

/** Lightweight Daily Digest card: shows only the profile status and a link to the Search Profile page. */
export default function SearchProfileStatusCard() {
  const [state, setState] = useState<LoadState<ProfileStatus>>({ status: 'loading' })
  const [reloadToken, setReloadToken] = useState(0)

  useEffect(() => {
    let active = true
    setState({ status: 'loading' })
    getSearchProfile()
      .then((profile) => {
        if (!active) return
        const status: ProfileStatus = profile === null ? 'notConfigured' : profile.isEnabled ? 'enabled' : 'disabled'
        setState({ status: 'success', data: status })
      })
      .catch((error: unknown) => {
        if (active)
          setState({ status: 'error', message: describeSearchProfileError(error, 'Search profile status is unavailable.') })
      })
    return () => {
      active = false
    }
  }, [reloadToken])

  return (
    <section
      aria-labelledby="search-profile-card-heading"
      className="rounded-2xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div className="flex flex-wrap items-center gap-3">
        <h2 id="search-profile-card-heading" className="text-lg font-semibold tracking-tight">
          Search profile
        </h2>
        {state.status === 'success' && (
          <span
            className={`rounded-full px-2.5 py-0.5 text-xs font-medium ring-1 ring-inset ${STATUS_CONTENT[state.data].badgeClass}`}
          >
            {STATUS_CONTENT[state.data].badge}
          </span>
        )}
      </div>

      {state.status === 'loading' && (
        <p role="status" className="mt-3 text-sm text-slate-500">
          Checking your search profile…
        </p>
      )}

      {state.status === 'error' && (
        <div className="mt-3 flex flex-wrap items-center gap-3">
          <p className="text-sm text-slate-600">{state.message}</p>
          <Button size="sm" onClick={() => setReloadToken((token) => token + 1)}>
            Retry
          </Button>
        </div>
      )}

      {state.status === 'success' && (
        <>
          <p className="mt-3 text-sm leading-6 text-slate-600">{STATUS_CONTENT[state.data].message}</p>
          <Link
            to="/search-profile"
            className={
              state.data === 'notConfigured'
                ? 'mt-4 inline-flex rounded-lg bg-indigo-600 px-3.5 py-2 text-sm font-semibold text-white shadow-sm hover:bg-indigo-700'
                : 'mt-4 inline-flex rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm font-medium text-slate-700 shadow-sm hover:bg-slate-50'
            }
          >
            {STATUS_CONTENT[state.data].action}
          </Link>
        </>
      )}
    </section>
  )
}
