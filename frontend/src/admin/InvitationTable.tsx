import Button from '../components/Button'
import type { InvitationStatus, InvitationSummary } from '../types/api'
import { EMPTY_VALUE, formatDateTime, statusLabel } from './format'

const STATUS_STYLES: Record<InvitationStatus, string> = {
  unused: 'bg-emerald-50 text-emerald-800 ring-emerald-200',
  redeemed: 'bg-indigo-50 text-indigo-800 ring-indigo-200',
  expired: 'bg-slate-100 text-slate-700 ring-slate-300',
  revoked: 'bg-red-50 text-red-800 ring-red-200',
}

function StatusBadge({ status }: { status: string }) {
  const style = STATUS_STYLES[status as InvitationStatus] ?? STATUS_STYLES.expired
  return (
    <span className={`inline-flex rounded-full px-2 py-0.5 text-xs font-medium ring-1 ring-inset ${style}`}>
      {statusLabel(status)}
    </span>
  )
}

function DateCell({ value }: { value: string | null }) {
  if (!value) return <span className="text-slate-400">{EMPTY_VALUE}</span>
  return <time dateTime={value}>{formatDateTime(value)}</time>
}

function redeemedBy(invitation: InvitationSummary): string {
  if (invitation.redeemedByEmail) return invitation.redeemedByEmail
  return invitation.redeemedByUserId ? 'Unknown user' : EMPTY_VALUE
}

interface InvitationTableProps {
  invitations: InvitationSummary[]
  onRevoke: (invitation: InvitationSummary) => void
}

// Renders only the explicit safe metadata fields; invitation codes and
// verifiers are never part of the list contract and are never displayed.
export default function InvitationTable({ invitations, onRevoke }: InvitationTableProps) {
  return (
    <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white shadow-sm">
      <table className="min-w-full divide-y divide-slate-200 text-left text-sm">
        <caption className="sr-only">Invitations</caption>
        <thead className="bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-600">
          <tr>
            <th scope="col" className="px-4 py-3 whitespace-nowrap">Invitation ID</th>
            <th scope="col" className="px-4 py-3">Status</th>
            <th scope="col" className="px-4 py-3 whitespace-nowrap">Created At</th>
            <th scope="col" className="px-4 py-3 whitespace-nowrap">Expires At</th>
            <th scope="col" className="px-4 py-3 whitespace-nowrap">Redeemed At</th>
            <th scope="col" className="px-4 py-3 whitespace-nowrap">Redeemed By</th>
            <th scope="col" className="px-4 py-3 text-right">Actions</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100 text-slate-700">
          {invitations.map((invitation) => (
            <tr key={invitation.id} data-testid={`invitation-row-${invitation.id}`}>
              <td className="px-4 py-3 font-medium whitespace-nowrap text-slate-900">#{invitation.id}</td>
              <td className="px-4 py-3">
                <StatusBadge status={invitation.status} />
              </td>
              <td className="px-4 py-3 whitespace-nowrap">
                <DateCell value={invitation.createdAt} />
              </td>
              <td className="px-4 py-3 whitespace-nowrap">
                <DateCell value={invitation.expiresAt} />
              </td>
              <td className="px-4 py-3 whitespace-nowrap">
                <DateCell value={invitation.redeemedAt} />
              </td>
              <td className="max-w-[16rem] truncate px-4 py-3" title={invitation.redeemedByEmail ?? undefined}>
                {redeemedBy(invitation)}
              </td>
              <td className="px-4 py-3 text-right whitespace-nowrap">
                {invitation.status === 'unused' ? (
                  <Button
                    size="sm"
                    variant="secondary"
                    className="text-red-700"
                    onClick={() => onRevoke(invitation)}
                    aria-label={`Revoke invitation ${invitation.id}`}
                  >
                    Revoke
                  </Button>
                ) : (
                  <span className="text-slate-400" aria-label="No actions available">
                    {EMPTY_VALUE}
                  </span>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
