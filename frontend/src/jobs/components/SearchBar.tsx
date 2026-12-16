import { useEffect, useState, type FormEvent } from 'react'
import { TEXT_MAX_LENGTH, validateCriteria } from '../query'

interface SearchBarProps {
  q: string
  location: string
  onSearch: (values: { q: string; location: string }) => void
}

const inputClass =
  'block w-full rounded-lg border border-slate-300 bg-white py-2.5 pr-3 pl-9 text-sm text-slate-900 shadow-sm outline-none transition-colors placeholder:text-slate-400 focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200 aria-invalid:border-red-400'

/**
 * Keyword and location inputs. Typing only edits a draft; the search runs when
 * the form is submitted with the button or Enter, so no request is sent per keystroke.
 */
export default function SearchBar({ q, location, onSearch }: SearchBarProps) {
  const [draft, setDraft] = useState({ q, location })
  const [error, setError] = useState<string | null>(null)

  // Follow the URL when it changes elsewhere (chip removal, reset, Back button).
  useEffect(() => {
    setDraft({ q, location })
    setError(null)
  }, [q, location])

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const errors = validateCriteria({ ...draft, company: '', minSalary: '', maxSalary: '', publishedFrom: '', publishedTo: '' })
    const message = errors.q ?? errors.location ?? null
    setError(message)
    if (message) return
    onSearch({ q: draft.q.trim(), location: draft.location.trim() })
  }

  return (
    <form role="search" aria-label="Jobs" onSubmit={handleSubmit} noValidate>
      <div className="flex flex-col gap-2 sm:flex-row">
        <div className="relative flex-[3]">
          <label htmlFor="job-search-q" className="sr-only">
            Job title, keyword or company
          </label>
          <SearchIcon />
          <input
            id="job-search-q"
            type="search"
            value={draft.q}
            maxLength={TEXT_MAX_LENGTH}
            placeholder="Job title, keyword or company"
            onChange={(event) => setDraft((current) => ({ ...current, q: event.target.value }))}
            aria-invalid={error && draft.q.length > TEXT_MAX_LENGTH ? true : undefined}
            className={inputClass}
            autoComplete="off"
          />
        </div>
        <div className="relative flex-[2]">
          <label htmlFor="job-search-location" className="sr-only">
            Location
          </label>
          <PinIcon />
          <input
            id="job-search-location"
            type="search"
            value={draft.location}
            maxLength={TEXT_MAX_LENGTH}
            placeholder="City, state or area"
            onChange={(event) => setDraft((current) => ({ ...current, location: event.target.value }))}
            aria-invalid={error && draft.location.length > TEXT_MAX_LENGTH ? true : undefined}
            className={inputClass}
            autoComplete="off"
          />
        </div>
        <button
          type="submit"
          className="inline-flex items-center justify-center rounded-lg bg-indigo-600 px-5 py-2.5 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-indigo-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
        >
          Search
        </button>
      </div>
      {error && (
        <p role="alert" className="mt-2 text-sm text-red-700">
          {error}
        </p>
      )}
    </form>
  )
}

function SearchIcon() {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 20 20"
      fill="currentColor"
      className="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400"
    >
      <path
        fillRule="evenodd"
        d="M9 3.5a5.5 5.5 0 1 0 3.36 9.86l3.64 3.64a.75.75 0 1 0 1.06-1.06l-3.64-3.64A5.5 5.5 0 0 0 9 3.5ZM5 9a4 4 0 1 1 8 0 4 4 0 0 1-8 0Z"
        clipRule="evenodd"
      />
    </svg>
  )
}

function PinIcon() {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 20 20"
      fill="currentColor"
      className="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400"
    >
      <path
        fillRule="evenodd"
        d="M10 2a6 6 0 0 0-6 6c0 4.2 5.1 9.4 5.4 9.7a.85.85 0 0 0 1.2 0C10.9 17.4 16 12.2 16 8a6 6 0 0 0-6-6Zm0 8.25a2.25 2.25 0 1 0 0-4.5 2.25 2.25 0 0 0 0 4.5Z"
        clipRule="evenodd"
      />
    </svg>
  )
}
