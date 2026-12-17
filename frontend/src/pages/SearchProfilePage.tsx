import { useCallback, useEffect, useLayoutEffect, useRef, useState, type FormEvent } from 'react'
import { formatDateTime } from '../admin/format'
import type { LoadState } from '../admin/loadState'
import { Link, useLocation } from 'react-router-dom'
import Alert from '../components/Alert'
import { digestReturnTarget } from '../digest/navigation'
import AppHeader from '../components/AppHeader'
import Button from '../components/Button'
import ToggleSwitch from '../components/ToggleSwitch'
import { describeSearchProfileError } from '../searchProfile/errors'
import { defaultForm, formToRequest, responseToForm, sameForm, type SearchProfileForm } from '../searchProfile/model'
import BackgroundSection from '../searchProfile/sections/BackgroundSection'
import JobPreferencesSection from '../searchProfile/sections/JobPreferencesSection'
import KeywordsSection from '../searchProfile/sections/KeywordsSection'
import LocationsSection from '../searchProfile/sections/LocationsSection'
import {
  firstErrorKey,
  focusTargetFor,
  mapServerErrors,
  validateForm,
  type FormErrors,
} from '../searchProfile/validation'
import { ApiError } from '../services/api'
import { getSearchProfile, saveSearchProfile } from '../services/searchProfile'
import type { SearchProfile } from '../types/api'

type Notice = { tone: 'success' | 'error' | 'info'; message: string }

interface Editor {
  /** Last saved values, or defaults when the profile does not exist yet. */
  initial: SearchProfileForm
  draft: SearchProfileForm
  updatedAt: string | null
}

const editorFor = (profile: SearchProfile | null): Editor => {
  const form = profile ? responseToForm(profile) : defaultForm()
  return { initial: form, draft: form, updatedAt: profile?.updatedAt ?? null }
}

export default function SearchProfilePage() {
  // Set only by Daily Digest links: a validated in-app way back.
  const digestReturn = digestReturnTarget(useLocation().state)
  const [load, setLoad] = useState<LoadState<null>>({ status: 'loading' })
  const [reloadToken, setReloadToken] = useState(0)
  const [editor, setEditor] = useState<Editor>(() => editorFor(null))
  const [errors, setErrors] = useState<FormErrors>({})
  const [saving, setSaving] = useState(false)
  const [notice, setNotice] = useState<Notice | null>(null)
  const noticeRef = useRef<HTMLDivElement>(null)
  const [focusKey, setFocusKey] = useState<string | null>(null)

  const isNew = editor.updatedAt === null
  const dirty = !sameForm(editor.initial, editor.draft)

  useEffect(() => {
    let active = true
    setLoad({ status: 'loading' })
    getSearchProfile()
      .then((profile) => {
        if (!active) return
        setEditor(editorFor(profile))
        setLoad({ status: 'success', data: null })
      })
      .catch((error: unknown) => {
        if (active)
          setLoad({ status: 'error', message: describeSearchProfileError(error, 'Your search profile could not be loaded.') })
      })
    return () => {
      active = false
    }
  }, [reloadToken])

  useEffect(() => {
    if (notice) noticeRef.current?.focus()
  }, [notice])

  useEffect(() => {
    if (!focusKey) return
    document.getElementById(focusTargetFor(focusKey))?.focus()
    setFocusKey(null)
  }, [focusKey])

  // Warn before closing or reloading the tab with unsaved changes.
  useLayoutEffect(() => {
    if (!dirty) return
    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault()
      event.returnValue = ''
    }
    window.addEventListener('beforeunload', handler)
    return () => window.removeEventListener('beforeunload', handler)
  }, [dirty])

  const update = useCallback((patch: Partial<SearchProfileForm>) => {
    setEditor((current) => ({ ...current, draft: { ...current.draft, ...patch } }))
  }, [])

  function showErrors(next: FormErrors, general: string[] = []) {
    setErrors(next)
    const count = Object.keys(next).length
    const summary =
      count > 0
        ? `Please fix ${count === 1 ? 'the highlighted field' : `the ${count} highlighted fields`} before saving.`
        : 'The profile could not be saved.'
    setNotice({ tone: 'error', message: [summary, ...general].join(' ') })
    const first = firstErrorKey(
      next,
      editor.draft.locations.map((location) => location.key),
    )
    if (first) setFocusKey(first)
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return
    const clientErrors = validateForm(editor.draft)
    if (Object.keys(clientErrors).length > 0) {
      showErrors(clientErrors)
      return
    }

    setSaving(true)
    setErrors({})
    setNotice(null)
    try {
      const saved = await saveSearchProfile(formToRequest(editor.draft))
      setEditor(editorFor(saved))
      setNotice({ tone: 'success', message: isNew ? 'Your search profile was created.' : 'Your search profile was saved.' })
    } catch (error) {
      if (error instanceof ApiError && error.status === 400 && !error.isAntiforgeryFailure && error.problem?.errors) {
        const { fields, general } = mapServerErrors(error.problem.errors)
        showErrors(fields, general)
      } else if (error instanceof ApiError && error.status === 409) {
        await reloadKeepingDraft()
      } else {
        setNotice({ tone: 'error', message: describeSearchProfileError(error, 'The profile could not be saved. Please try again.') })
      }
    } finally {
      setSaving(false)
    }
  }

  // After a conflict, refresh the saved baseline but keep the user's edits on screen.
  async function reloadKeepingDraft() {
    try {
      const latest = await getSearchProfile()
      setEditor((current) => ({ ...editorFor(latest), draft: current.draft }))
      setNotice({
        tone: 'error',
        message: 'Your profile was changed elsewhere. The latest saved version was loaded; review your changes and save again.',
      })
    } catch (error) {
      setNotice({ tone: 'error', message: describeSearchProfileError(error, 'The profile could not be saved. Please try again.') })
    }
  }

  function handleDiscard() {
    setEditor((current) => ({ ...current, draft: current.initial }))
    setErrors({})
    setNotice({ tone: 'info', message: 'Your unsaved changes were discarded.' })
  }

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />

      <main className="mx-auto max-w-3xl px-4 py-8 sm:px-6 sm:py-10">
        <div>
          {digestReturn && (
            <Link to={digestReturn} className="mb-3 inline-flex text-sm font-medium text-indigo-700 hover:text-indigo-900">
              <span aria-hidden="true">←&nbsp;</span>Back to Daily Digest
            </Link>
          )}
          <h1 className="text-2xl font-semibold tracking-tight">Search profile</h1>
          <p className="mt-2 text-sm leading-6 text-slate-600">
            Tell JobPilot what you are looking for. A job must satisfy every section you fill in; within a section, any
            one option is enough. Empty sections impose no restriction.
          </p>
        </div>

        {load.status === 'loading' && (
          <div
            role="status"
            className="mt-8 rounded-xl border border-slate-200 bg-white px-4 py-10 text-center text-sm text-slate-600"
          >
            Loading your search profile…
          </div>
        )}

        {load.status === 'error' && (
          <div className="mt-8 space-y-3">
            <Alert tone="error">{load.message}</Alert>
            <Button onClick={() => setReloadToken((token) => token + 1)}>Retry</Button>
          </div>
        )}

        {load.status === 'success' && (
          <form onSubmit={handleSubmit} noValidate className="mt-8 space-y-6 pb-28">
            {notice && (
              <div ref={noticeRef} tabIndex={-1} className="outline-none" data-testid="search-profile-notice">
                <Alert tone={notice.tone}>{notice.message}</Alert>
              </div>
            )}

            {isNew && (
              <Alert tone="info">You haven't set up a search profile yet. Fill in what matters to you and save.</Alert>
            )}

            <section
              aria-label="Profile status"
              className="flex flex-col gap-3 rounded-2xl border border-slate-200 bg-white p-5 shadow-sm sm:flex-row sm:items-center sm:justify-between sm:p-6"
            >
              <div>
                <ToggleSwitch
                  id="sp-isEnabled"
                  label="Use this profile for job recommendations"
                  checked={editor.draft.isEnabled}
                  onChange={(isEnabled) => update({ isEnabled })}
                />
                {!editor.draft.isEnabled && (
                  <p className="mt-2 text-sm text-amber-700">
                    Disabled: this profile is excluded from future job recommendations.
                  </p>
                )}
              </div>
              {editor.updatedAt && (
                <p className="text-xs text-slate-500">Last saved {formatDateTime(editor.updatedAt)}</p>
              )}
            </section>

            <JobPreferencesSection form={editor.draft} update={update} errors={errors} />
            <KeywordsSection form={editor.draft} update={update} errors={errors} />
            <LocationsSection form={editor.draft} update={update} errors={errors} />
            <BackgroundSection form={editor.draft} update={update} errors={errors} />

            <div className="fixed inset-x-0 bottom-0 z-10 border-t border-slate-200 bg-white/95 backdrop-blur">
              <div className="mx-auto flex max-w-3xl items-center justify-between gap-3 px-4 py-3 sm:px-6">
                <p className="text-sm text-slate-600" aria-live="polite">
                  {dirty ? 'You have unsaved changes.' : isNew ? 'Not saved yet.' : 'All changes saved.'}
                </p>
                <div className="flex shrink-0 gap-2">
                  <Button onClick={handleDiscard} disabled={!dirty || saving}>
                    Discard
                  </Button>
                  <Button type="submit" variant="primary" disabled={saving || (!dirty && !isNew)} aria-busy={saving || undefined}>
                    {saving ? 'Saving…' : isNew ? 'Create profile' : 'Save changes'}
                  </Button>
                </div>
              </div>
            </div>
          </form>
        )}
      </main>
    </div>
  )
}
