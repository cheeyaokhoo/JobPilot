import { useRef, useState } from 'react'
import Alert from '../components/Alert'
import Button from '../components/Button'
import Modal from '../components/Modal'
import { ApiError } from '../services/api'
import { revokeInvitation } from '../services/invitations'
import type { InvitationSummary } from '../types/api'
import { describeAdminError } from './adminErrors'
import { formatDateTime } from './format'

export type RevokeOutcome = 'revoked' | 'unavailable'

interface RevokeInvitationDialogProps {
  invitation: InvitationSummary
  onCancel: () => void
  /** 'revoked' on 204; 'unavailable' on 404 (already expired, revoked or redeemed). */
  onFinished: (outcome: RevokeOutcome) => void
}

export default function RevokeInvitationDialog({ invitation, onCancel, onFinished }: RevokeInvitationDialogProps) {
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const inFlight = useRef(false)

  async function handleConfirm() {
    if (inFlight.current) return
    inFlight.current = true
    setSubmitting(true)
    setError(null)
    try {
      await revokeInvitation(invitation.id)
      onFinished('revoked')
    } catch (failure) {
      if (failure instanceof ApiError && failure.status === 404) {
        onFinished('unavailable')
        return
      }
      setError(describeAdminError(failure, 'The invitation could not be revoked. Please try again.'))
      inFlight.current = false
      setSubmitting(false)
    }
  }

  return (
    <Modal title={`Revoke invitation #${invitation.id}?`} onClose={onCancel} dismissible={!submitting}>
      <div className="space-y-4">
        <p className="text-sm leading-6 text-slate-600">
          The invitation code will stop working immediately and its reserved user slot will be released. This cannot
          be undone.
        </p>
        <p className="text-sm text-slate-600">
          Expires{' '}
          <time dateTime={invitation.expiresAt} className="font-medium text-slate-800">
            {formatDateTime(invitation.expiresAt)}
          </time>
        </p>
        {error && <Alert tone="error">{error}</Alert>}
        <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
          <Button onClick={onCancel} disabled={submitting}>
            Cancel
          </Button>
          <Button variant="danger" onClick={handleConfirm} disabled={submitting} aria-busy={submitting || undefined}>
            {submitting ? 'Revoking…' : 'Revoke invitation'}
          </Button>
        </div>
      </div>
    </Modal>
  )
}
