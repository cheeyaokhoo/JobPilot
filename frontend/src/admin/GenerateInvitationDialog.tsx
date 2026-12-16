import { useEffect, useLayoutEffect, useRef, useState, type FormEvent } from 'react'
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

export const UNCERTAIN_OUTCOME_MESSAGE =
  'We could not confirm whether the invitation was created. Before trying again, check the invitation list for a new ' +
  'unused invitation. If one appears and you do not have its code, revoke it.'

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

interface CreateFailure {
  field?: string
  form?: string
  /** True when the server may have created the invitation even though no response arrived. */
  uncertain?: boolean
}

function describeCreateError(error: unknown): CreateFailure {
  if (error instanceof ApiError) {
    if (error.status === 409) {
      return {
        form: 'User capacity has been reached. Revoke an unused invitation or wait for one to expire before generating another.',
      }
    }
    if (error.status === 400 && error.fieldErrors('expiryDays').length > 0) {
      return { field: `Expiry must be between ${MIN_EXPIRY_DAYS} and ${MAX_EXPIRY_DAYS} days.` }
    }
    // A lost response or a server/gateway failure may happen after the invitation
    // was committed. Do not retry automatically; ask the Admin to check first.
    if (error.isNetworkError || error.status >= 500) {
      return { form: UNCERTAIN_OUTCOME_MESSAGE, uncertain: true }
    }
  }
  return { form: describeAdminError(error, 'The invitation could not be generated. Please try again.') }
}

type CopyState = 'idle' | 'copied' | 'failed'

interface GenerateInvitationDialogProps {
  onClose: () => void
  /** Called after a successful generation so the page can refresh. Never receives the code. */
  onGenerated: () => void
  /** Called when the outcome is uncertain so the page can refresh its invitation list. */
  onOutcomeUncertain?: () => void
}

/**
 * Generates an invitation and shows its one-time code.
 *
 * Code lifecycle: the plaintext code returned by POST /api/v1/invitations is kept
 * only in this component's state. It is shown in a result view that can be closed
 * only with an explicit Done (no Escape, no backdrop click), it is never written
 * to storage, logged, or passed to other components, and it is dropped on Done or
 * when this component unmounts (for example when the Admin navigates away).
 */
export default function GenerateInvitationDialog({
  onClose,
  onGenerated,
  onOutcomeUncertain,
}: GenerateInvitationDialogProps) {
  const [expiryDays, setExpiryDays] = useState('')
  const [fieldError, setFieldError] = useState<string | undefined>()
  const [formError, setFormError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const [created, setCreated] = useState<CreatedInvitation | null>(null)
  const [copyState, setCopyState] = useState<CopyState>('idle')
  const inFlight = useRef(false)
  const copyResetTimer = useRef<number | undefined>(undefined)
  const copyButtonRef = useRef<HTMLButtonElement>(null)
  const codeRef = useRef<HTMLElement>(null)

  useEffect(() => () => window.clearTimeout(copyResetTimer.current), [])

  // While the one-time code is on screen, ask the browser to confirm a reload or
  // tab close so the code is not lost by accident.
  const showingCode = created !== null
  useLayoutEffect(() => {
    if (!showingCode) return
    function onBeforeUnload(event: BeforeUnloadEvent) {
      event.preventDefault()
      event.returnValue = ''
    }
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [showingCode])

  function cancel() {
    onClose()
  }

  function done() {
    // Drop the code from state before the dialog unmounts.
    window.clearTimeout(copyResetTimer.current)
    setCreated(null)
    setCopyState('idle')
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
      if (failure.uncertain) onOutcomeUncertain?.()
    } finally {
      inFlight.current = false
      setSubmitting(false)
    }
  }

  function selectCode() {
    const code = codeRef.current
    const selection = window.getSelection()
    if (!code || !selection) return
    selection.selectAllChildren(code)
  }

  async function handleCopy() {
    if (!created) return
    window.clearTimeout(copyResetTimer.current)
    try {
      if (!navigator.clipboard?.writeText) throw new Error('Clipboard unavailable')
      await navigator.clipboard.writeText(created.code)
      setCopyState('copied')
      copyResetTimer.current = window.setTimeout(() => setCopyState('idle'), 3000)
    } catch {
      // Never report success when the browser refused; select the code instead
      // so it can be copied with the keyboard or context menu.
      setCopyState('failed')
      selectCode()
    }
  }

  if (created) {
    return (
      <Modal
        key="result"
        title="Invitation generated"
        onClose={done}
        dismissible={false}
        initialFocusRef={copyButtonRef}
        description="Copy or save this code before closing. For security it is shown only once and cannot be displayed again."
      >
        <div className="space-y-4">
          <div>
            <p className="text-sm font-medium text-slate-800" id="invitation-code-label">
              Invitation code
            </p>
            <code
              ref={codeRef}
              tabIndex={0}
              role="textbox"
              aria-readonly="true"
              aria-labelledby="invitation-code-label"
              data-testid="invitation-code"
              onFocus={selectCode}
              className="mt-1.5 block rounded-lg border border-slate-300 bg-slate-50 px-3 py-2 font-mono text-sm break-all text-slate-900 select-all focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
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
          <p role="status" className="min-h-5 text-sm">
            {copyState === 'copied' && <span className="text-emerald-700">Code copied to clipboard.</span>}
            {copyState === 'failed' && (
              <span className="text-red-700">
                Copy failed. The code is selected: press Ctrl+C (or ⌘C) to copy it manually.
              </span>
            )}
          </p>
          <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button onClick={done}>Done</Button>
            <Button ref={copyButtonRef} variant="primary" onClick={handleCopy}>
              {copyState === 'copied' ? 'Copied' : 'Copy code'}
            </Button>
          </div>
        </div>
      </Modal>
    )
  }

  return (
    <Modal key="form" title="Generate invitation" onClose={cancel} dismissible={!submitting}>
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
          <Button onClick={cancel} disabled={submitting}>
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
