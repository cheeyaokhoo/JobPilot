import { useEffect, useId, useLayoutEffect, useRef, useState, type FormEvent } from 'react'
import { useBlocker } from 'react-router-dom'
import Alert from '../components/Alert'
import AppHeader from '../components/AppHeader'
import Button from '../components/Button'
import Modal from '../components/Modal'
import ToggleSwitch from '../components/ToggleSwitch'
import { classifyStartError, settingsErrorMessage, startErrorMessage } from '../commute/errors'
import { DEFAULT_DEPARTURE, formatDepartureTime, reasonMessages, validationMessage } from '../commute/format'
import { ApiError } from '../services/api'
import { deleteCommuteSettings, getCommuteSettings, saveCommuteSettings, validateCommuteOrigin } from '../services/commute'
import type { CommuteSettings, CommuteSettingsInput, OriginKind, ValidationResult } from '../types/commute'

const DISCARD_PROMPT = 'You have unsaved commute settings. Leave this page and discard them?'
const TIME = /^([01]\d|2[0-3]):[0-5]\d$/

const DEFAULTS: CommuteSettingsInput = { address: '', kind: 'Address', departureTime: DEFAULT_DEPARTURE, transportMode: 'Driving', isEnabled: true }

const KIND_HINT: Record<OriginKind, string> = {
  Address: 'A numbered street address or a named residential building, with the city or state. For example: 12 Jalan Contoh 3, Petaling Jaya, Selangor.',
  Landmark: 'A named public place near you, such as a station or a mall, with the city or state. For example: KL Sentral, Kuala Lumpur.',
}

type Load = { status: 'loading' } | { status: 'error'; error: unknown } | { status: 'ready' }

interface Validation {
  /** The saved origin this result belongs to. */
  address: string
  kind: OriginKind
  result: ValidationResult
  reasons: string[] | null | undefined
}

type Notice = { tone: 'success' | 'error' | 'info'; message: string }

function toInput(settings: CommuteSettings | null): CommuteSettingsInput {
  if (!settings) return { ...DEFAULTS }
  const { address, kind, departureTime, transportMode, isEnabled } = settings
  return { address, kind, departureTime, transportMode, isEnabled }
}

function same(a: CommuteSettingsInput, b: CommuteSettingsInput): boolean {
  return a.address.trim() === b.address.trim() && a.kind === b.kind && a.departureTime === b.departureTime && a.isEnabled === b.isEnabled
}

function addressError(value: string): string | null {
  const trimmed = value.trim()
  if (trimmed.length < 4) return 'Enter a starting location of at least 4 characters.'
  if (trimmed.length > 300) return 'Use at most 300 characters.'
  if (/[\u0000-\u001f\u007f]/.test(trimmed) || trimmed.includes('://')) return 'Enter an address or place name, not a web link.'
  return null
}

/**
 * The signed-in user's commute settings: one private starting location (shown only
 * on this page), the fixed Driving mode and a morning departure time in Malaysia
 * time. Validation is a separate, explicit request for the saved location. Nothing
 * is kept in browser storage or the URL.
 */
export default function CommuteSettingsPage() {
  const [load, setLoad] = useState<Load>({ status: 'loading' })
  const [reloadToken, setReloadToken] = useState(0)
  const [saved, setSaved] = useState<CommuteSettings | null>(null)
  const [draft, setDraft] = useState<CommuteSettingsInput>({ ...DEFAULTS })
  const [fieldErrors, setFieldErrors] = useState<{ address?: string; departureTime?: string }>({})
  const [saving, setSaving] = useState(false)
  const [notice, setNotice] = useState<Notice | null>(null)
  const [validation, setValidation] = useState<Validation | null>(null)
  const [validating, setValidating] = useState(false)
  const [validationError, setValidationError] = useState<string | null>(null)
  // A check was shown, then the location changed: it must be saved and validated again.
  const [checkOutdated, setCheckOutdated] = useState(false)
  const [confirmDelete, setConfirmDelete] = useState(false)
  const [deleting, setDeleting] = useState(false)
  const [deleteError, setDeleteError] = useState<string | null>(null)
  const noticeRef = useRef<HTMLDivElement>(null)
  const mounted = useRef(true)
  const validateAbort = useRef<AbortController | null>(null)
  const ids = { address: useId(), time: useId(), kind: useId() }

  const isNew = saved === null
  const initial = toInput(saved)
  const dirty = !same(initial, draft)
  const originChanged = draft.address.trim() !== initial.address.trim() || draft.kind !== initial.kind

  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
      validateAbort.current?.abort()
    }
  }, [])

  useEffect(() => {
    let active = true
    setLoad({ status: 'loading' })
    getCommuteSettings()
      .then((value) => {
        if (!active) return
        setSaved(value)
        setDraft(toInput(value))
        setLoad({ status: 'ready' })
      })
      .catch((error: unknown) => {
        if (!active) return
        if (error instanceof ApiError && error.status === 404) {
          setSaved(null)
          setDraft({ ...DEFAULTS })
          setLoad({ status: 'ready' })
        } else if (!(error instanceof ApiError && error.status === 401)) setLoad({ status: 'error', error })
      })
    return () => {
      active = false
    }
  }, [reloadToken])

  useEffect(() => {
    if (notice) noticeRef.current?.focus()
  }, [notice])

  // Warn before closing or reloading the tab, and before leaving in the app, with unsaved changes.
  useLayoutEffect(() => {
    if (!dirty) return
    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault()
      event.returnValue = ''
    }
    window.addEventListener('beforeunload', handler)
    return () => window.removeEventListener('beforeunload', handler)
  }, [dirty])
  useBlocker(({ currentLocation, nextLocation }) => {
    if (!dirty || nextLocation.pathname === '/login' || nextLocation.pathname === currentLocation.pathname) return false
    return !window.confirm(DISCARD_PROMPT)
  })

  function cancelCheck() {
    validateAbort.current?.abort()
    validateAbort.current = null
    setValidating(false)
  }

  function update(patch: Partial<CommuteSettingsInput>) {
    setDraft((current) => ({ ...current, ...patch }))
    if ('address' in patch || 'kind' in patch) {
      // A changed location is no longer the one that was validated.
      if (validating || validation || validationError) setCheckOutdated(true)
      cancelCheck()
      setNotice(null)
      setValidation(null)
      setValidationError(null)
    }
    if ('address' in patch) setFieldErrors((current) => ({ ...current, address: undefined }))
    if ('departureTime' in patch) setFieldErrors((current) => ({ ...current, departureTime: undefined }))
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return
    const errors = {
      address: addressError(draft.address) ?? undefined,
      departureTime: TIME.test(draft.departureTime) ? undefined : 'Enter a time as hours and minutes, for example 08:00.',
    }
    setFieldErrors(errors)
    if (errors.address || errors.departureTime) {
      setNotice({ tone: 'error', message: 'Please fix the highlighted fields before saving.' })
      document.getElementById(errors.address ? ids.address : ids.time)?.focus()
      return
    }
    setSaving(true)
    setNotice(null)
    const previous = saved
    try {
      const next = await saveCommuteSettings({ ...draft, address: draft.address.trim(), transportMode: 'Driving' })
      if (!mounted.current) return
      setSaved(next)
      setDraft(toInput(next))
      // A validation stays meaningful only while the saved location is unchanged.
      setValidation((current) => (current && current.address === next.address && current.kind === next.kind ? current : null))
      setNotice({
        tone: 'success',
        message: previous
          ? 'Commute settings saved. Earlier commute estimates no longer apply; calculate again to see new ones.'
          : 'Commute settings saved.',
      })
    } catch (error) {
      if (!mounted.current) return
      if (error instanceof ApiError && error.status === 401) return
      if (error instanceof ApiError && error.status === 400) setFieldErrors({ address: settingsErrorMessage(error, 'save') })
      setNotice({ tone: 'error', message: settingsErrorMessage(error, 'save') })
    } finally {
      if (mounted.current) setSaving(false)
    }
  }

  async function handleValidate() {
    if (validating || !saved || dirty) return
    const origin = { address: saved.address, kind: saved.kind }
    setValidating(true)
    setValidation(null)
    setValidationError(null)
    setCheckOutdated(false)
    const controller = new AbortController()
    validateAbort.current = controller
    try {
      const completion = await validateCommuteOrigin(controller.signal)
      if (!mounted.current || controller.signal.aborted) return
      if (completion.validation) setValidation({ ...origin, result: completion.validation, reasons: completion.reasons })
      else setValidationError(startErrorMessage.unknown.replace('commute calculation', 'location validation'))
    } catch (error) {
      if (!mounted.current || controller.signal.aborted) return
      const kind = classifyStartError(error)
      if (kind === 'session') return
      setValidationError(
        kind === 'origin-required'
          ? 'Turn on commute analysis and save your starting location before validating it.'
          : kind === 'busy'
            ? 'A commute calculation is running, or your settings just changed. Try again when it has finished.'
            : kind === 'network'
              ? 'The connection was lost before the validation result arrived. It is not repeated automatically.'
              : startErrorMessage[kind],
      )
    } finally {
      if (validateAbort.current === controller) {
        validateAbort.current = null
        if (mounted.current) setValidating(false)
      }
    }
  }

  async function handleDelete() {
    if (deleting) return
    setDeleting(true)
    setDeleteError(null)
    try {
      await deleteCommuteSettings()
      if (!mounted.current) return
      cancelCheck()
      setSaved(null)
      setDraft({ ...DEFAULTS })
      setValidation(null)
      setValidationError(null)
      setCheckOutdated(false)
      setFieldErrors({})
      setConfirmDelete(false)
      setNotice({ tone: 'success', message: 'Commute settings deleted. Your starting location and commute results were removed.' })
    } catch (error) {
      if (!mounted.current) return
      if (error instanceof ApiError && error.status === 401) return
      setDeleteError(settingsErrorMessage(error, 'delete'))
    } finally {
      if (mounted.current) setDeleting(false)
    }
  }

  const shownValidation = validation && saved && !originChanged && validation.address === saved.address && validation.kind === saved.kind ? validation : null
  const validateBlocked = !saved
    ? 'Not saved yet. Save your starting location, then validate it.'
    : dirty
      ? checkOutdated
        ? 'You changed the starting location, so the earlier check no longer applies. Save it, then validate again.'
        : 'You have unsaved changes. Save them before validating.'
      : !saved.isEnabled
        ? 'Turn on commute analysis and save to validate.'
        : null
  const idleCheck = checkOutdated ? 'Saved. The earlier check was for a different location, so validate it again.' : 'Saved, not validated yet.'

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />
      <main className="mx-auto max-w-3xl px-4 pt-6 pb-12 sm:px-6">
        <h1 className="text-2xl font-semibold tracking-tight">Commute settings</h1>
        <p className="mt-1 text-sm text-slate-600">
          Used to estimate your morning drive from your starting location to a job's workplace. Commutes are only calculated when you ask
          for them.
        </p>

        {load.status === 'loading' && (
          <div role="status" aria-label="Loading commute settings" className="mt-8 animate-pulse space-y-4">
            <div className="h-24 rounded-2xl bg-white" />
            <div className="h-48 rounded-2xl bg-white" />
          </div>
        )}

        {load.status === 'error' && (
          <div className="mt-8 space-y-3">
            <Alert tone="error">{settingsErrorMessage(load.error, 'load')}</Alert>
            <Button onClick={() => setReloadToken((token) => token + 1)}>Retry</Button>
          </div>
        )}

        {load.status === 'ready' && (
          <form onSubmit={handleSubmit} noValidate className="mt-6 space-y-5">
            {notice && (
              <div ref={noticeRef} tabIndex={-1} className="outline-none">
                <Alert tone={notice.tone}>{notice.message}</Alert>
              </div>
            )}
            {isNew && <Alert tone="info">You have not set up commute settings yet. Add a starting location and save.</Alert>}

            <section aria-label="Commute analysis" className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
              <ToggleSwitch id="commute-enabled" label="Use commute analysis" checked={draft.isEnabled} onChange={(isEnabled) => update({ isEnabled })} />
              <p className="mt-2 text-sm text-slate-600">
                {draft.isEnabled
                  ? 'You can calculate commutes from Recommendations, Jobs and My jobs.'
                  : 'Turned off: commutes cannot be calculated. Your starting location is kept until you delete it.'}
              </p>
            </section>

            <section aria-labelledby="origin-heading" className="space-y-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
              <h2 id="origin-heading" className="text-base font-semibold text-slate-900">
                Starting location
              </h2>
              <fieldset>
                <legend id={ids.kind} className="text-sm font-medium text-slate-800">
                  Type of location
                </legend>
                <div className="mt-2 flex flex-wrap gap-2">
                  {(['Address', 'Landmark'] as const).map((kind) => (
                    <label
                      key={kind}
                      className="cursor-pointer rounded-full border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-700 shadow-sm hover:bg-slate-50 has-checked:border-indigo-500 has-checked:bg-indigo-50 has-checked:text-indigo-700 has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-indigo-600"
                    >
                      <input
                        type="radio"
                        name="origin-kind"
                        value={kind}
                        checked={draft.kind === kind}
                        disabled={saving || deleting}
                        onChange={() => update({ kind, address: '' })}
                        className="sr-only"
                      />
                      {kind === 'Address' ? 'Residential address' : 'Nearby public landmark'}
                    </label>
                  ))}
                </div>
              </fieldset>
              <div>
                <label htmlFor={ids.address} className="block text-sm font-medium text-slate-800">
                  {draft.kind === 'Address' ? 'Address' : 'Landmark'}
                </label>
                <input
                  id={ids.address}
                  type="text"
                  value={draft.address}
                  maxLength={300}
                  disabled={saving || deleting}
                  placeholder={draft.kind === 'Address' ? 'Enter your residential address' : 'Enter a public landmark and city'}
                  autoComplete="off"
                  spellCheck={false}
                  onChange={(event) => update({ address: event.target.value })}
                  aria-invalid={fieldErrors.address ? true : undefined}
                  aria-describedby={`${ids.address}-hint${fieldErrors.address ? ` ${ids.address}-error` : ''}`}
                  className={`mt-1.5 block w-full rounded-lg border bg-white px-3 py-2 text-sm text-slate-900 shadow-sm outline-none focus:ring-2 ${
                    fieldErrors.address ? 'border-red-400 focus:border-red-500 focus:ring-red-200' : 'border-slate-300 focus:border-indigo-500 focus:ring-indigo-200'
                  }`}
                />
                <p id={`${ids.address}-hint`} className="mt-1.5 text-xs leading-5 text-slate-500">
                  {KIND_HINT[draft.kind]}
                </p>
                {fieldErrors.address && (
                  <p id={`${ids.address}-error`} className="mt-1.5 text-sm text-red-700">
                    {fieldErrors.address}
                  </p>
                )}
              </div>

              <div className="rounded-xl border border-slate-200 bg-slate-50 p-4" aria-labelledby="validation-heading" role="group">
                <h3 id="validation-heading" className="text-sm font-semibold text-slate-900">
                  Location check
                </h3>
                <div aria-live="polite" className="mt-1.5 text-sm">
                  {validating ? (
                    <p role="status" className="text-slate-700">
                      Checking your saved starting location…
                    </p>
                  ) : shownValidation ? (
                    <ValidationStatus validation={shownValidation} />
                  ) : validationError ? (
                    <p className="text-red-700">{validationError}</p>
                  ) : (
                    <p className="text-slate-600">{validateBlocked ?? idleCheck}</p>
                  )}
                </div>
                <div className="mt-3 flex flex-wrap items-center gap-3">
                  <Button size="sm" onClick={() => void handleValidate()} disabled={validating || validateBlocked !== null}>
                    {validating ? 'Checking…' : 'Validate location'}
                  </Button>
                  <span className="text-xs text-slate-500">
                    Checks the saved location once with Google Maps and counts towards your daily limit.
                  </span>
                </div>
              </div>
            </section>

            <section aria-labelledby="journey-heading" className="space-y-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
              <h2 id="journey-heading" className="text-base font-semibold text-slate-900">
                Morning journey
              </h2>
              <div>
                <p className="text-sm font-medium text-slate-800">Transport mode</p>
                <p className="mt-1 text-sm text-slate-700">Driving</p>
                <p className="text-xs text-slate-500">Driving is the only supported mode.</p>
              </div>
              <div>
                <label htmlFor={ids.time} className="block text-sm font-medium text-slate-800">
                  Morning departure time
                </label>
                <input
                  id={ids.time}
                  type="time"
                  step={60}
                  value={draft.departureTime}
                  onChange={(event) => update({ departureTime: event.target.value })}
                  aria-invalid={fieldErrors.departureTime ? true : undefined}
                  aria-describedby={`${ids.time}-hint${fieldErrors.departureTime ? ` ${ids.time}-error` : ''}`}
                  className="mt-1.5 block w-40 rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
                />
                <p id={`${ids.time}-hint`} className="mt-1.5 text-xs leading-5 text-slate-500">
                  Malaysia time (UTC+8), from your starting location to the workplace. Estimates use the next weekday at this time, with
                  predicted traffic. The default is {formatDepartureTime(DEFAULT_DEPARTURE)}.
                </p>
                {/^\d{2}:\d{2}$/.test(draft.departureTime) && draft.departureTime >= '12:00' && (
                  <p className="mt-1 text-xs leading-5 text-amber-800">Route maps are only available for a departure before 12:00.</p>
                )}
                {fieldErrors.departureTime && (
                  <p id={`${ids.time}-error`} className="mt-1.5 text-sm text-red-700">
                    {fieldErrors.departureTime}
                  </p>
                )}
              </div>
            </section>

            <section aria-labelledby="privacy-heading" className="rounded-2xl border border-slate-200 bg-white p-5 text-sm leading-6 text-slate-600 shadow-sm">
              <h2 id="privacy-heading" className="text-base font-semibold text-slate-900">
                Privacy and temporary results
              </h2>
              <ul className="mt-2 list-disc space-y-1 pl-5">
                <li>Your starting location is stored encrypted on the server and is shown only on this page.</li>
                <li>Validating it or calculating a commute sends it to Google Maps.</li>
                <li>
                  Commute estimates are temporary. They are shown only on the page where you calculate them, are never saved in your browser,
                  and disappear when you leave or reload that page.
                </li>
                <li>Saving new settings or deleting them makes earlier estimates obsolete.</li>
              </ul>
            </section>

            <div className="flex flex-col-reverse gap-3 border-t border-slate-200 pt-4 sm:flex-row sm:items-center sm:justify-between">
              <div>
                {!isNew && (
                  <Button variant="danger" onClick={() => setConfirmDelete(true)} disabled={saving || deleting}>
                    Delete settings
                  </Button>
                )}
              </div>
              <div className="flex flex-wrap items-center gap-3">
                <p className="text-sm text-slate-600" aria-live="polite">
                  {dirty ? 'You have unsaved changes.' : isNew ? 'Not saved yet.' : 'All changes saved.'}
                </p>
                <Button onClick={() => setDraft(initial)} disabled={!dirty || saving}>
                  Discard
                </Button>
                <Button type="submit" variant="primary" disabled={saving || (!dirty && !isNew)} aria-busy={saving || undefined}>
                  {saving ? 'Saving…' : 'Save changes'}
                </Button>
              </div>
            </div>
          </form>
        )}
      </main>

      {confirmDelete && (
        <Modal
          title="Delete commute settings?"
          onClose={() => setConfirmDelete(false)}
          dismissible={!deleting}
          description="This removes your starting location, departure time and commute results. You can set them up again later."
          footer={
            <div className="flex justify-end gap-2">
              <Button onClick={() => setConfirmDelete(false)} disabled={deleting}>
                Cancel
              </Button>
              <Button variant="danger" onClick={() => void handleDelete()} disabled={deleting}>
                {deleting ? 'Deleting…' : 'Delete settings'}
              </Button>
            </div>
          }
        >
          {deleteError ? <Alert tone="error">{deleteError}</Alert> : null}
        </Modal>
      )}
    </div>
  )
}

function ValidationStatus({ validation }: { validation: Validation }) {
  const details = reasonMessages(validation.reasons)
  const valid = validation.result === 'Valid'
  return (
    <div className={valid ? 'text-emerald-800' : validation.result === 'Unconfirmed' ? 'text-amber-900' : 'text-red-700'}>
      <p className="font-medium">
        {valid && (
          <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="mr-1 inline h-4 w-4 align-[-3px]">
            <path fillRule="evenodd" d="M16.7 5.3a1 1 0 0 1 0 1.4l-8 8a1 1 0 0 1-1.4 0l-4-4a1 1 0 1 1 1.4-1.4L8 12.6l7.3-7.3a1 1 0 0 1 1.4 0Z" clipRule="evenodd" />
          </svg>
        )}
        {validationMessage[validation.result]}
      </p>
      {validation.result === 'Unconfirmed' && (
        <p className="mt-1 text-slate-700">
          Add more detail, such as the street number, building name, city or state, or choose a nearby public landmark, then save and
          validate again.
        </p>
      )}
      {details.length > 0 && (
        <ul aria-label="Why" className="mt-1 list-disc space-y-0.5 pl-5 text-xs leading-5 text-slate-700">
          {details.map((message) => (
            <li key={message}>{message}</li>
          ))}
        </ul>
      )}
    </div>
  )
}
