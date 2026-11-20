import { useEffect, useRef, useState, type FormEvent } from 'react'
import Alert from '../components/Alert'
import Button from '../components/Button'
import FormField from '../components/FormField'
import Modal from '../components/Modal'
import { ApiError } from '../services/api'
import { createInvitation } from '../services/invitations'
import type { CreatedInvitation } from '../types/api'
import { describeAdminError } from './adminErrors'
import { formatDateTime } from './format'

export const MIN_EXPIRY_DAYS = 1
export const MAX_EXPIRY_DAYS = 30

/** Returns undefined for "use backend default", a number for a valid value, or an error message. */
export function parseExpiryDays(raw: string): { value?: number; error?: string } {
  const text = raw.trim()
  if (!text) return {}
  if (!/^\d+$/.test(text)) return { error: `Enter a whole number of days from ${MIN_EXPIRY_DAYS} to ${MAX_EXPIRY_DAYS}.` }
  const value = Number(text)
  if (value < MIN_EXPIRY_DAYS || value > MAX_EXPIRY_DAYS) {
    return { error: `Expiry must be between ${MIN_EXPIRY_DAYS} and ${MAX_EXPIRY_DAYS} days.` }
  }
  return { value }
}

function describeCreateError(error: unknown): { field?: string; form?: string } {
  if (error instanceof ApiError) {
    if (error.status === 409) {
      return {
        form: 'User capacity has been reached. Revoke an unused invitation or wait for one to expire before generating another.',
      }
    }
    if (error.status === 400 && error.fieldErrors('expiryDays').length > 0) {
      return { field: `Expiry must be between ${MIN_EXPIRY_DAYS} and ${MAX_EXPIRY_DAYS} days.` }
    }
  }
  return { form: describeAdminError(error, 'The invitation could not be generated. Please try again.') }
}

type CopyState = 'idle' | 'copied' | 'failed'

interface GenerateInvitationDialogProps {
  onClose: () => void
  /** Called after a successful generation so the page can refresh. Never receives the code. */
  onGenerated: () => void
}

/**
 * Generates an invitation and shows its one-time code. The code lives only in
 * this component's state: it is never written to storage, never logged, and is
 * discarded when the dialog closes (the component unmounts).
 */
export default function GenerateInvitationDialog({ onClose, onGenerated }: GenerateInvitationDialogProps) {
  const [expiryDays, setExpiryDays] = useState('')
  const [fieldError, setFieldError] = useState<string | undefined>()
  const [formError, setFormError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const [created, setCreated] = useState<CreatedInvitation | null>(null)
  const [copyState, setCopyState] = useState<CopyState>('idle')
  const inFlight = useRef(false)
  const copyResetTimer = useRef<number | undefined>(undefined)

  useEffect(() => () => window.clearTimeout(copyResetTimer.current), [])

  function close() {
    // Explicitly drop the code before unmounting.
    setCreated(null)
    onClose()
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (inFlight.current) return

    const parsed = parseExpiryDays(expiryDays)
    setFieldError(parsed.error)
    setFormError(null)
    if (parsed.error) return

    inFlight.current = true
    setSubmitting(true)
    try {
      const result = await createInvitation(parsed.value)
      setCreated(result)
      onGenerated()
    } catch (error) {
      const failure = describeCreateError(error)
      setFieldError(failure.field)
      setFormError(failure.form ?? null)
    } finally {
      inFlight.current = false
      setSubmitting(false)
    }
  }

  async function handleCopy() {
    if (!created) return
    window.clearTimeout(copyResetTimer.current)
    try {
      if (!navigator.clipboard?.writeText) throw new Error('Clipboard unavailable')
      await navigator.clipboard.writeText(created.code)
      setCopyState('copied')
    } catch {
      setCopyState('failed')
    }
    copyResetTimer.current = window.setTimeout(() => setCopyState('idle'), 3000)
  }

  if (created) {
    return (
      <Modal title="Invitation generated" onClose={close}>
        <div className="space-y-4">
          <Alert tone="info">
            Copy this code now. For security it is shown only once and cannot be displayed again.
          </Alert>
          <div>
            <p className="text-sm font-medium text-slate-800" id="invitation-code-label">
              Invitation code
            </p>
            <code
              aria-labelledby="invitation-code-label"
              data-testid="invitation-code"
              className="mt-1.5 block rounded-lg border border-slate-300 bg-slate-50 px-3 py-2 font-mono text-sm break-all text-slate-900 select-all"
            >
              {created.code}
            </code>
          </div>
          <p className="text-sm text-slate-600">
            Invitation #{created.id} expires{' '}
            <time dateTime={created.expiresAt} className="font-medium text-slate-800">
              {formatDateTime(created.expiresAt)}
            </time>
            .
          </p>
          <p aria-live="polite" className="min-h-5 text-sm">
            {copyState === 'copied' && <span className="text-emerald-700">Code copied to clipboard.</span>}
            {copyState === 'failed' && (
              <span className="text-red-700">Copy failed. Select the code and copy it manually.</span>
            )}
          </p>
          <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button onClick={close}>Done</Button>
            <Button variant="primary" onClick={handleCopy}>
              {copyState === 'copied' ? 'Copied' : 'Copy code'}
            </Button>
          </div>
        </div>
      </Modal>
    )
  }

  return (
    <Modal title="Generate invitation" onClose={close} dismissible={!submitting}>
      <form noValidate onSubmit={handleSubmit} className="space-y-4" aria-label="Generate invitation">
        <p className="text-sm leading-6 text-slate-600">
          A single-use invitation code will be created. Each unused invitation reserves one user slot until it is
          redeemed, revoked or expires.
        </p>
        {formError && <Alert tone="error">{formError}</Alert>}
        <FormField
          id="invitation-expiry-days"
          label="Expiry (days, optional)"
          type="text"
          inputMode="numeric"
          autoComplete="off"
          placeholder="Default"
          value={expiryDays}
          onChange={(event) => setExpiryDays(event.target.value)}
          hint={`From ${MIN_EXPIRY_DAYS} to ${MAX_EXPIRY_DAYS} days. Leave blank to use the server default.`}
          error={fieldError}
          disabled={submitting}
        />
        <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
          <Button onClick={close} disabled={submitting}>
            Cancel
          </Button>
          <Button type="submit" variant="primary" disabled={submitting} aria-busy={submitting || undefined}>
            {submitting ? 'Generating…' : 'Generate'}
          </Button>
        </div>
      </form>
    </Modal>
  )
}
