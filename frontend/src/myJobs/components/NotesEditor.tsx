import { useId, useLayoutEffect, useState } from 'react'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import * as api from '../../services/myJobs'
import { usePersonalMutation } from '../useMutation'

export const NOTES_MAX_LENGTH = 10000

/** Validation mirroring the backend: at most 10,000 UTF-16 units and no NUL characters. */
export function validateNotes(value: string): string | null {
  if (value.length > NOTES_MAX_LENGTH)
    return `Notes can be at most ${NOTES_MAX_LENGTH.toLocaleString('en-MY')} characters. Remove ${(value.length - NOTES_MAX_LENGTH).toLocaleString('en-MY')}.`
  if (value.includes('\0')) return 'Notes contain an unsupported character.'
  return null
}

interface NotesEditorProps {
  jobId: string
  /** Server-confirmed notes (null when there are none). */
  notes: string | null
  /** Reports unsaved edits so the page can warn before they are lost. */
  onDirtyChange: (dirty: boolean) => void
}

/**
 * Private plain-text notes. Kept only in component state and sent to the API;
 * never stored in the browser, logged, or rendered as HTML.
 */
export default function NotesEditor({ jobId, notes, onDirtyChange }: NotesEditorProps) {
  const id = useId()
  const saved = notes ?? ''
  const [editing, setEditing] = useState(false)
  const [draft, setDraft] = useState(saved)
  const { run, pending, feedback, clearFeedback } = usePersonalMutation()
  const dirty = editing && draft !== saved
  const error = editing ? validateNotes(draft) : null

  // Layout effects: the navigation and unload guards change in the same commit as the
  // editor, so "Notes saved." is never on screen while a reload would still warn.
  useLayoutEffect(() => onDirtyChange(dirty), [dirty, onDirtyChange])
  useLayoutEffect(() => () => onDirtyChange(false), [onDirtyChange])

  // Warn before closing or reloading the tab with unsaved notes.
  useLayoutEffect(() => {
    if (!dirty) return
    const warn = (event: BeforeUnloadEvent) => {
      event.preventDefault()
      event.returnValue = ''
    }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [dirty])

  function start() {
    clearFeedback()
    setDraft(saved)
    setEditing(true)
  }

  async function save() {
    if (error || pending) return
    // Whitespace-only notes are stored as "no notes"; send an explicit null for them.
    const value = draft.trim() === '' ? null : draft
    const result = await run('notes', () => api.replaceNotes(jobId, value), value === null ? 'Notes cleared.' : 'Notes saved.')
    if (result.ok) setEditing(false)
  }

  return (
    <section aria-labelledby={`${id}-heading`} className="rounded-xl border border-slate-200 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 id={`${id}-heading`} className="text-sm font-semibold text-slate-900">
          Personal notes
        </h3>
        {!editing && (
          <Button size="sm" onClick={start}>
            {saved ? 'Edit notes' : 'Add notes'}
          </Button>
        )}
      </div>
      <p className="mt-1 text-xs text-slate-500">Only you can see these notes.</p>

      {editing ? (
        <form
          className="mt-3 space-y-2"
          onSubmit={(event) => {
            event.preventDefault()
            void save()
          }}
        >
          <label htmlFor={id} className="sr-only">
            Personal notes
          </label>
          <textarea
            id={id}
            value={draft}
            onChange={(event) => setDraft(event.target.value)}
            rows={8}
            disabled={pending !== null}
            aria-invalid={error ? true : undefined}
            aria-describedby={`${id}-count${error ? ` ${id}-error` : ''}`}
            className={`block w-full resize-y rounded-lg border bg-white px-3 py-2 text-sm leading-6 text-slate-900 shadow-sm outline-none focus:ring-2 ${
              error ? 'border-red-400 focus:ring-red-200' : 'border-slate-300 focus:border-indigo-500 focus:ring-indigo-200'
            }`}
            autoFocus
          />
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p id={`${id}-count`} className={`text-xs ${draft.length > NOTES_MAX_LENGTH ? 'text-red-700' : 'text-slate-500'}`}>
              {draft.length.toLocaleString('en-MY')} / {NOTES_MAX_LENGTH.toLocaleString('en-MY')} characters
            </p>
            <div className="flex gap-2">
              <Button size="sm" onClick={() => setDraft('')} disabled={pending !== null || draft === ''}>
                Clear
              </Button>
              <Button size="sm" onClick={() => setEditing(false)} disabled={pending !== null}>
                Cancel
              </Button>
              <Button size="sm" type="submit" variant="primary" disabled={pending !== null || Boolean(error) || !dirty}>
                {pending ? 'Saving…' : 'Save notes'}
              </Button>
            </div>
          </div>
          {error && (
            <p id={`${id}-error`} className="text-sm text-red-700">
              {error}
            </p>
          )}
        </form>
      ) : saved ? (
        // Untrusted plain text: React escapes it; line breaks are kept by CSS.
        <div className="mt-3 text-sm leading-6 break-words whitespace-pre-wrap text-slate-800">{saved}</div>
      ) : (
        <p className="mt-3 text-sm text-slate-500">No notes yet.</p>
      )}

      {feedback && (
        <div className="mt-3">
          <Alert tone={feedback.tone}>
            {feedback.message}
            {feedback.details.length > 0 && <span className="block">{feedback.details.join(' ')}</span>}
          </Alert>
        </div>
      )}
    </section>
  )
}
