import type { ActiveFilter, JobQuery } from '../query'

interface ActiveFiltersProps {
  filters: ActiveFilter[]
  query: JobQuery
  onChange: (next: JobQuery) => void
  onClearAll: () => void
}

/** Removable chips for every applied search term and filter. */
export default function ActiveFilters({ filters, query, onChange, onClearAll }: ActiveFiltersProps) {
  if (filters.length === 0) return null
  return (
    <div className="flex flex-wrap items-center gap-2">
      <h2 className="sr-only">Active filters</h2>
      <ul className="contents">
        {filters.map((filter) => (
          <li key={filter.key}>
            <button
              type="button"
              onClick={() => onChange(filter.remove(query))}
              className="group inline-flex max-w-full items-center gap-1 rounded-full bg-slate-800 py-1 pr-1.5 pl-3 text-xs font-medium text-white transition-colors hover:bg-slate-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
              aria-label={`Remove filter: ${filter.label}`}
            >
              <span className="truncate">{filter.label}</span>
              <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4 shrink-0 opacity-70 group-hover:opacity-100">
                <path d="M6.28 5.22a.75.75 0 0 0-1.06 1.06L8.94 10l-3.72 3.72a.75.75 0 1 0 1.06 1.06L10 11.06l3.72 3.72a.75.75 0 1 0 1.06-1.06L11.06 10l3.72-3.72a.75.75 0 0 0-1.06-1.06L10 8.94 6.28 5.22Z" />
              </svg>
            </button>
          </li>
        ))}
      </ul>
      <button
        type="button"
        onClick={onClearAll}
        className="rounded-md px-2 py-1 text-xs font-semibold text-indigo-700 hover:bg-indigo-50"
      >
        Clear all
      </button>
    </div>
  )
}
