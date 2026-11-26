import { useState, type KeyboardEvent } from 'react'

type ChipTone = 'neutral' | 'include' | 'exclude'

const chipToneClasses: Record<ChipTone, string> = {
  neutral: 'border-slate-200 bg-slate-100 text-slate-800',
  include: 'border-indigo-200 bg-indigo-50 text-indigo-800',
  exclude: 'border-red-200 bg-red-50 text-red-800',
}

interface ChipInputProps {
  id: string
  label: string
  hint?: string
  placeholder?: string
  values: string[]
  onChange: (values: string[]) => void
  maxLength: number
  tone?: ChipTone
  /** Error from form or server validation for the whole list. */
  error?: string
  /** Extra check for a new value (e.g. a keyword already in the other list). Returns a message to reject it. */
  checkConflict?: (value: string) => string | null
}

/**
 * Free-text list input: Enter, comma or the Add button adds a chip; Backspace in
 * an empty input removes the last one. Values are trimmed and kept
 * case-insensitively unique, matching the backend rules.
 */
export default function ChipInput({
  id,
  label,
  hint,
  placeholder,
  values,
  onChange,
  maxLength,
  tone = 'neutral',
  error,
  checkConflict,
}: ChipInputProps) {
  const [text, setText] = useState('')
  const [entryError, setEntryError] = useState<string | null>(null)
  const [announcement, setAnnouncement] = useState('')

  const shownError = entryError ?? error
  const hintId = `${id}-hint`
  const errorId = `${id}-error`
  const describedBy = [hint ? hintId : null, shownError ? errorId : null].filter(Boolean).join(' ') || undefined

  /** Returns why a value cannot be added to `current`, or null when it can. */
  function rejection(value: string, current: string[]): string | null {
    if (value.length > maxLength) return `Each entry can be at most ${maxLength} characters.`
    if (current.some((existing) => existing.toLowerCase() === value.toLowerCase())) return `"${value}" is already in this list.`
    return checkConflict?.(value) ?? null
  }

  /**
   * Adds every comma-separated entry in `raw` (typed or pasted). Entries that are
   * rejected stay in the input with the first error; `rest` is kept after them.
   */
  function addEntries(raw: string, rest = '') {
    const accepted: string[] = []
    const rejected: string[] = []
    let firstError: string | null = null
    for (const part of raw.split(',')) {
      const value = part.trim()
      if (value === '') continue
      const error = rejection(value, [...values, ...accepted])
      if (error) {
        rejected.push(value)
        firstError ??= error
      } else {
        accepted.push(value)
      }
    }
    if (accepted.length > 0) {
      onChange([...values, ...accepted])
      setAnnouncement(`Added ${accepted.join(', ')}.`)
    }
    setText([...rejected, rest].filter((part) => part !== '').join(', '))
    setEntryError(firstError)
  }

  function add() {
    addEntries(text)
  }

  function handleTextChange(next: string) {
    if (next.includes(',')) {
      // A comma completes the entries before it (covers paste and input methods without key events).
      const lastComma = next.lastIndexOf(',')
      addEntries(next.slice(0, lastComma), next.slice(lastComma + 1).trimStart())
      return
    }
    setText(next)
    if (entryError) setEntryError(null)
  }

  function remove(index: number) {
    const value = values[index]
    onChange(values.filter((_, i) => i !== index))
    setAnnouncement(`Removed ${value}.`)
  }

  function handleKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === 'Enter' || event.key === ',') {
      event.preventDefault()
      add()
    } else if (event.key === 'Backspace' && text === '' && values.length > 0) {
      remove(values.length - 1)
    }
  }

  return (
    <div>
      <label htmlFor={id} className="block text-sm font-medium text-slate-800">
        {label}
      </label>
      {values.length > 0 && (
        <ul aria-label={label} className="mt-2 flex flex-wrap gap-2">
          {values.map((value, index) => (
            <li
              key={value}
              className={`inline-flex items-center gap-1 rounded-full border py-1 pl-3 pr-1 text-sm ${chipToneClasses[tone]}`}
            >
              <span className="break-all">{value}</span>
              <button
                type="button"
                onClick={() => remove(index)}
                aria-label={`Remove ${value}`}
                className="inline-flex h-5 w-5 items-center justify-center rounded-full text-current opacity-70 hover:bg-white/70 hover:opacity-100 focus-visible:outline-2 focus-visible:outline-indigo-600"
              >
                <span aria-hidden="true">×</span>
              </button>
            </li>
          ))}
        </ul>
      )}
      <div className="mt-2 flex gap-2">
        <input
          id={id}
          type="text"
          value={text}
          placeholder={placeholder}
          aria-invalid={shownError ? true : undefined}
          aria-describedby={describedBy}
          onChange={(event) => handleTextChange(event.target.value)}
          onKeyDown={handleKeyDown}
          onBlur={() => {
            if (text.trim() !== '') add()
          }}
          className={`block w-full min-w-0 rounded-lg border bg-white px-3 py-2 text-sm text-slate-900 shadow-sm outline-none transition-colors placeholder:text-slate-400 focus:ring-2 ${
            shownError
              ? 'border-red-400 focus:border-red-500 focus:ring-red-200'
              : 'border-slate-300 focus:border-indigo-500 focus:ring-indigo-200'
          }`}
        />
        <button
          type="button"
          onClick={add}
          className="shrink-0 rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-medium text-slate-700 shadow-sm hover:bg-slate-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
        >
          Add
        </button>
      </div>
      {hint && (
        <p id={hintId} className="mt-1.5 text-xs leading-5 text-slate-500">
          {hint}
        </p>
      )}
      {shownError && (
        <p id={errorId} className="mt-1.5 text-sm text-red-700">
          {shownError}
        </p>
      )}
      <span role="status" aria-live="polite" className="sr-only">
        {announcement}
      </span>
    </div>
  )
}
