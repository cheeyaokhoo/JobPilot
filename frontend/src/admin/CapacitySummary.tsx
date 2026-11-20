import Alert from '../components/Alert'
import Button from '../components/Button'
import type { InvitationCapacity } from '../types/api'
import type { LoadState } from './loadState'

const STATS: { key: keyof InvitationCapacity; label: string; description: string }[] = [
  { key: 'maxUsers', label: 'Maximum Users', description: 'Configured user limit' },
  { key: 'activeUsers', label: 'Active Users', description: 'Registered User accounts' },
  { key: 'reservedInvitations', label: 'Reserved Invitations', description: 'Unused, unexpired invitations' },
  { key: 'remainingSlots', label: 'Remaining Slots', description: 'Available for new invitations' },
]

interface CapacitySummaryProps {
  state: LoadState<InvitationCapacity>
  onRetry: () => void
}

export default function CapacitySummary({ state, onRetry }: CapacitySummaryProps) {
  return (
    <section aria-labelledby="capacity-heading">
      <h2 id="capacity-heading" className="text-lg font-semibold tracking-tight">
        Invitation capacity
      </h2>

      {state.status === 'error' ? (
        <div className="mt-4 space-y-3">
          <Alert tone="error">{state.message}</Alert>
          <Button onClick={onRetry}>Retry</Button>
        </div>
      ) : (
        <>
          {state.status === 'loading' && (
            <p role="status" className="sr-only">
              Loading capacity…
            </p>
          )}
          <dl className="mt-4 grid grid-cols-2 gap-3 sm:gap-4 lg:grid-cols-4" aria-busy={state.status === 'loading'}>
            {STATS.map((stat) => {
              const value = state.status === 'success' ? state.data[stat.key] : null
              const highlight = stat.key === 'remainingSlots' && value !== null && value <= 0
              return (
                <div key={stat.key} className="rounded-xl border border-slate-200 bg-white p-4 shadow-sm sm:p-5">
                  <dt className="text-sm font-medium text-slate-600">{stat.label}</dt>
                  <dd className="mt-2">
                    {value === null ? (
                      <span aria-hidden="true" className="block h-8 w-12 animate-pulse rounded bg-slate-100" />
                    ) : (
                      <span
                        data-testid={`capacity-${stat.key}`}
                        className={`text-3xl font-semibold tracking-tight ${highlight ? 'text-red-700' : 'text-slate-900'}`}
                      >
                        {value}
                      </span>
                    )}
                    <span className="mt-1 block text-xs text-slate-500">{stat.description}</span>
                  </dd>
                </div>
              )
            })}
          </dl>
        </>
      )}
    </section>
  )
}
