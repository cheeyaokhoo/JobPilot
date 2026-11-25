import { useCallback, useEffect, useRef, useState } from 'react'
import CapacitySummary from '../admin/CapacitySummary'
import GenerateInvitationDialog from '../admin/GenerateInvitationDialog'
import InvitationTable from '../admin/InvitationTable'
import RevokeInvitationDialog, { type RevokeOutcome } from '../admin/RevokeInvitationDialog'
import { describeAdminError } from '../admin/adminErrors'
import type { LoadState } from '../admin/loadState'
import Alert from '../components/Alert'
import AppHeader from '../components/AppHeader'
import Button from '../components/Button'
import { INVITATIONS_PAGE_SIZE, getInvitationCapacity, listInvitations } from '../services/invitations'
import type { InvitationCapacity, InvitationSummary, PagedResult } from '../types/api'

type Notice = { tone: 'success' | 'error'; message: string }

export default function AdminDashboardPage() {
  const [refreshToken, setRefreshToken] = useState(0)
  const [page, setPage] = useState(1)
  const [capacity, setCapacity] = useState<LoadState<InvitationCapacity>>({ status: 'loading' })
  const [invitations, setInvitations] = useState<LoadState<PagedResult<InvitationSummary>>>({ status: 'loading' })
  const [generateOpen, setGenerateOpen] = useState(false)
  const [revokeTarget, setRevokeTarget] = useState<InvitationSummary | null>(null)
  const [notice, setNotice] = useState<Notice | null>(null)

  const noticeRef = useRef<HTMLDivElement>(null)

  const refresh = useCallback(() => setRefreshToken((token) => token + 1), [])

  // After a revoke dialog closes, its trigger button may disappear when the row
  // refreshes. Move focus to the outcome message so it is announced and focus
  // never falls back to the document body.
  useEffect(() => {
    if (notice) noticeRef.current?.focus()
  }, [notice])

  useEffect(() => {
    let active = true
    // Keep showing current figures during a background refresh.
    setCapacity((current) => (current.status === 'success' ? current : { status: 'loading' }))
    getInvitationCapacity()
      .then((data) => active && setCapacity({ status: 'success', data }))
      .catch((error: unknown) => {
        if (active) setCapacity({ status: 'error', message: describeAdminError(error, 'Capacity could not be loaded.') })
      })
    return () => {
      active = false
    }
  }, [refreshToken])

  useEffect(() => {
    let active = true
    setInvitations((current) => (current.status === 'success' && current.data.page === page ? current : { status: 'loading' }))
    listInvitations(page, INVITATIONS_PAGE_SIZE)
      .then((data) => {
        if (!active) return
        const lastPage = Math.max(1, Math.ceil(data.totalCount / INVITATIONS_PAGE_SIZE))
        if (data.items.length === 0 && page > lastPage) {
          setPage(lastPage)
          return
        }
        setInvitations({ status: 'success', data })
      })
      .catch((error: unknown) => {
        if (active)
          setInvitations({ status: 'error', message: describeAdminError(error, 'Invitations could not be loaded.') })
      })
    return () => {
      active = false
    }
  }, [page, refreshToken])

  const handleGenerated = useCallback(() => {
    setNotice(null)
    setPage(1) // New invitations appear first.
    refresh()
  }, [refresh])

  function handleRevokeFinished(outcome: RevokeOutcome) {
    const id = revokeTarget?.id
    setRevokeTarget(null)
    setNotice(
      outcome === 'revoked'
        ? { tone: 'success', message: `Invitation #${id} was revoked.` }
        : {
            tone: 'error',
            message: `Invitation #${id} can no longer be revoked. It may already have expired, been redeemed, or been revoked.`,
          },
    )
    refresh()
  }

  const totalPages =
    invitations.status === 'success' ? Math.max(1, Math.ceil(invitations.data.totalCount / INVITATIONS_PAGE_SIZE)) : 1

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />

      <main className="mx-auto max-w-6xl space-y-10 px-4 py-8 sm:px-6 sm:py-10">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight">Admin dashboard</h1>
          <p className="mt-2 text-sm leading-6 text-slate-600">
            Manage invitation codes and monitor available user capacity.
          </p>
        </div>

        {notice && (
          <div ref={noticeRef} tabIndex={-1} className="outline-none" data-testid="dashboard-notice">
            <Alert tone={notice.tone}>{notice.message}</Alert>
          </div>
        )}

        <CapacitySummary state={capacity} onRetry={refresh} />

        <section aria-labelledby="invitations-heading" className="space-y-4">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <h2 id="invitations-heading" className="text-lg font-semibold tracking-tight">
              Invitations
            </h2>
            <Button variant="primary" onClick={() => setGenerateOpen(true)}>
              Generate invitation
            </Button>
          </div>

          {invitations.status === 'loading' && (
            <div
              role="status"
              className="rounded-xl border border-slate-200 bg-white px-4 py-10 text-center text-sm text-slate-600"
            >
              Loading invitations…
            </div>
          )}

          {invitations.status === 'error' && (
            <div className="space-y-3">
              <Alert tone="error">{invitations.message}</Alert>
              <Button onClick={refresh}>Retry</Button>
            </div>
          )}

          {invitations.status === 'success' && invitations.data.totalCount === 0 && (
            <div className="rounded-xl border border-dashed border-slate-300 bg-white px-4 py-10 text-center">
              <p className="font-medium text-slate-800">No invitations yet</p>
              <p className="mt-1 text-sm text-slate-600">Generate an invitation to let a new user register.</p>
            </div>
          )}

          {invitations.status === 'success' && invitations.data.totalCount > 0 && (
            <>
              <InvitationTable invitations={invitations.data.items} onRevoke={setRevokeTarget} />
              <nav
                aria-label="Invitation pages"
                className="flex flex-col items-center justify-between gap-3 text-sm text-slate-600 sm:flex-row"
              >
                <p>
                  Page {invitations.data.page} of {totalPages} · {invitations.data.totalCount}{' '}
                  {invitations.data.totalCount === 1 ? 'invitation' : 'invitations'}
                </p>
                <div className="flex gap-2">
                  <Button onClick={() => setPage((current) => current - 1)} disabled={page <= 1}>
                    Previous
                  </Button>
                  <Button onClick={() => setPage((current) => current + 1)} disabled={page >= totalPages}>
                    Next
                  </Button>
                </div>
              </nav>
            </>
          )}
        </section>
      </main>

      {generateOpen && (
        <GenerateInvitationDialog
          onClose={() => setGenerateOpen(false)}
          onGenerated={handleGenerated}
          onOutcomeUncertain={refresh}
        />
      )}
      {revokeTarget && (
        <RevokeInvitationDialog
          invitation={revokeTarget}
          onCancel={() => setRevokeTarget(null)}
          onFinished={handleRevokeFinished}
        />
      )}
    </div>
  )
}
