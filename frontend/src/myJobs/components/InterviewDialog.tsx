import { useId, useState } from 'react'
import Alert from '../../components/Alert'
import Button from '../../components/Button'
import Modal from '../../components/Modal'
import {
  INTERVIEW_STATUSES,
  INTERVIEW_TYPES,
  type Interview,
  type InterviewInput,
  type InterviewStatus,
  type InterviewType,
} from '../../types/myJobs'
import { isoToLocalInput, localInputToOffsetIso, localTimeZoneName } from '../datetime'
import { interviewStatusLabel, interviewTypeLabel } from '../format'
import type { MutationFeedback } from '../useMutation'

export const LOCATION_MAX_LENGTH = 2000
export const INTERVIEW_NOTES_MAX_LENGTH = 10000

interface Draft {
  scheduledAt: string
  interviewType: InterviewType
  status: InterviewStatus
  location: string
  notes: string
}

type DraftErrors = Partial<Record<'scheduledAt' | 'location' | 'notes', string>>

export function validateInterview(draft: Draft): DraftErrors {
  const errors: DraftErrors = {}
  if (!draft.scheduledAt) errors.scheduledAt = 'Enter the date and time.'
  else if (!localInputToOffsetIso(draft.scheduledAt)) errors.scheduledAt = 'Enter a valid date and time.'
  if (draft.location.length > LOCATION_MAX_LENGTH) errors.location = `Use at most ${LOCATION_MAX_LENGTH.toLocaleString('en-MY')} characters.`
  else if (draft.location.includes('\0')) errors.location = 'Remove unsupported characters.'
  if (draft.notes.length > INTERVIEW_NOTES_MAX_LENGTH) errors.notes = `Use at most ${INTERVIEW_NOTES_MAX_LENGTH.toLocaleString('en-MY')} characters.`
  else if (draft.notes.includes('\0')) errors.notes = 'Remove unsupported characters.'
  return errors
}

/** Builds the replacement body. Blank optional text becomes null, as the backend stores it. */
export function toInterviewInput(draft: Draft): InterviewInput {
  const optional = (value: string) => (value.trim() === '' ? null : value)
  return {
    scheduledAt: localInputToOffsetIso(draft.scheduledAt)!,
    interviewType: draft.interviewType,
    locationOrMeetingLink: optional(draft.location),
    notes: optional(draft.notes),
    status: draft.status,
  }
}

/** Full replacement body for an existing round with some fields changed (e.g. its status). */
export function interviewInputFrom(interview: Interview, patch: Partial<InterviewInput> = {}): InterviewInput {
  return {
    scheduledAt: interview.scheduledAt,
    interviewType: interview.interviewType,
    locationOrMeetingLink: interview.locationOrMeetingLink,
    notes: interview.notes,
    status: interview.status,
    ...patch,
  }
}

interface InterviewDialogProps {
  /** Round being edited, or null to add one. */
  interview: Interview | null
  pending: boolean
  feedback: MutationFeedback | null
  onSubmit: (input: InterviewInput) => void
  onClose: () => void
}

export default function InterviewDialog({ interview, pending, feedback, onSubmit, onClose }: InterviewDialogProps) {
  const id = useId()
  const [draft, setDraft] = useState<Draft>(() => ({
    scheduledAt: interview ? isoToLocalInput(interview.scheduledAt) : '',
    interviewType: interview?.interviewType ?? 'Video',
    status: interview?.status ?? 'Scheduled',
    location: interview?.locationOrMeetingLink ?? '',
    notes: interview?.notes ?? '',
  }))
  const [submitted, setSubmitted] = useState(false)
  const errors = validateInterview(draft)
  const shown = submitted ? errors : {}
  const update = (patch: Partial<Draft>) => setDraft((current) => ({ ...current, ...patch }))

  function submit() {
    setSubmitted(true)
    if (Object.keys(errors).length > 0 || pending) return
    onSubmit(toInterviewInput(draft))
  }

  const formId = `${id}-form`
  return (
    <Modal
      title={interview ? 'Edit interview' : 'Add interview'}
      onClose={onClose}
      dismissible={!pending}
      placement="side"
      description="Record a round, including past ones. Changing an interview never changes your application status."
      footer={
        <div className="flex justify-end gap-2">
          <Button onClick={onClose} disabled={pending}>
            Cancel
          </Button>
          <Button type="submit" form={formId} variant="primary" disabled={pending}>
            {pending ? 'Saving…' : interview ? 'Save changes' : 'Add interview'}
          </Button>
        </div>
      }
    >
      <form
        id={formId}
        noValidate
        className="space-y-4"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        <div>
          <label htmlFor={`${id}-when`} className="block text-sm font-medium text-slate-800">
            Date and time
          </label>
          <input
            id={`${id}-when`}
            type="datetime-local"
            value={draft.scheduledAt}
            onChange={(event) => update({ scheduledAt: event.target.value })}
            aria-invalid={shown.scheduledAt ? true : undefined}
            aria-describedby={`${id}-when-hint${shown.scheduledAt ? ` ${id}-when-error` : ''}`}
            className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
          />
          <p id={`${id}-when-hint`} className="mt-1 text-xs text-slate-500">
            In your time zone ({localTimeZoneName()}).
          </p>
          {shown.scheduledAt && (
            <p id={`${id}-when-error`} className="mt-1 text-sm text-red-700">
              {shown.scheduledAt}
            </p>
          )}
        </div>

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Select
            id={`${id}-type`}
            label="Interview type"
            value={draft.interviewType}
            options={INTERVIEW_TYPES.map((value) => [value, interviewTypeLabel[value]])}
            onChange={(value) => update({ interviewType: value as InterviewType })}
          />
          <Select
            id={`${id}-status`}
            label="Status"
            value={draft.status}
            options={INTERVIEW_STATUSES.map((value) => [value, interviewStatusLabel[value]])}
            onChange={(value) => update({ status: value as InterviewStatus })}
          />
        </div>

        <TextArea
          id={`${id}-location`}
          label="Location or meeting details"
          hint="Address, meeting link or dial-in. Stored as text; JobPilot never opens it."
          value={draft.location}
          max={LOCATION_MAX_LENGTH}
          rows={2}
          error={shown.location}
          onChange={(value) => update({ location: value })}
        />
        <TextArea
          id={`${id}-notes`}
          label="Interview notes"
          value={draft.notes}
          max={INTERVIEW_NOTES_MAX_LENGTH}
          rows={5}
          error={shown.notes}
          onChange={(value) => update({ notes: value })}
        />

        {feedback?.tone === 'error' && (
          <Alert tone="error">
            {feedback.message}
            {feedback.details.length > 0 && <span className="block">{feedback.details.join(' ')}</span>}
          </Alert>
        )}
      </form>
    </Modal>
  )
}

function Select({
  id,
  label,
  value,
  options,
  onChange,
}: {
  id: string
  label: string
  value: string
  options: [string, string][]
  onChange: (value: string) => void
}) {
  return (
    <div>
      <label htmlFor={id} className="block text-sm font-medium text-slate-800">
        {label}
      </label>
      <select
        id={id}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm shadow-sm outline-none focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200"
      >
        {options.map(([option, text]) => (
          <option key={option} value={option}>
            {text}
          </option>
        ))}
      </select>
    </div>
  )
}

function TextArea({
  id,
  label,
  hint,
  value,
  max,
  rows,
  error,
  onChange,
}: {
  id: string
  label: string
  hint?: string
  value: string
  max: number
  rows: number
  error?: string
  onChange: (value: string) => void
}) {
  return (
    <div>
      <label htmlFor={id} className="block text-sm font-medium text-slate-800">
        {label} <span className="font-normal text-slate-500">(optional)</span>
      </label>
      {hint && (
        <p id={`${id}-hint`} className="mt-0.5 text-xs text-slate-500">
          {hint}
        </p>
      )}
      <textarea
        id={id}
        value={value}
        rows={rows}
        onChange={(event) => onChange(event.target.value)}
        aria-invalid={error ? true : undefined}
        aria-describedby={[hint ? `${id}-hint` : '', `${id}-count`, error ? `${id}-error` : ''].filter(Boolean).join(' ')}
        className={`mt-1.5 block w-full resize-y rounded-lg border bg-white px-3 py-2 text-sm leading-6 shadow-sm outline-none focus:ring-2 ${
          error ? 'border-red-400 focus:ring-red-200' : 'border-slate-300 focus:border-indigo-500 focus:ring-indigo-200'
        }`}
      />
      <p id={`${id}-count`} className={`mt-1 text-xs ${value.length > max ? 'text-red-700' : 'text-slate-500'}`}>
        {value.length.toLocaleString('en-MY')} / {max.toLocaleString('en-MY')}
      </p>
      {error && (
        <p id={`${id}-error`} className="mt-1 text-sm text-red-700">
          {error}
        </p>
      )}
    </div>
  )
}
