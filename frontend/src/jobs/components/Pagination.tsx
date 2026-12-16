import type { JobPagination } from '../../types/jobs'

/** Page numbers to show: first, last, current ±1, with null for gaps. */
export function pageWindow(page: number, totalPages: number): (number | null)[] {
  const pages = new Set([1, totalPages, page - 1, page, page + 1])
  const sorted = [...pages].filter((value) => value >= 1 && value <= totalPages).sort((a, b) => a - b)
  const result: (number | null)[] = []
  sorted.forEach((value, index) => {
    if (index > 0 && value - sorted[index - 1] > 1) result.push(null)
    result.push(value)
  })
  return result
}

interface PaginationProps {
  pagination: JobPagination
  onPage: (page: number) => void
  disabled?: boolean
}

export default function Pagination({ pagination, onPage, disabled = false }: PaginationProps) {
  const { page, totalPages, hasNextPage, hasPreviousPage } = pagination
  if (totalPages <= 1 && !hasPreviousPage) return null

  const button =
    'inline-flex h-9 min-w-9 items-center justify-center rounded-lg border px-3 text-sm font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 disabled:cursor-not-allowed disabled:opacity-50'

  return (
    <nav aria-label="Pagination" className="flex items-center justify-between gap-2">
      <button
        type="button"
        className={`${button} border-slate-300 bg-white text-slate-700 hover:bg-slate-50`}
        onClick={() => onPage(Math.min(page - 1, Math.max(totalPages, 1)))}
        disabled={disabled || !hasPreviousPage}
      >
        Previous
      </button>
      <ul className="hidden items-center gap-1 sm:flex">
        {pageWindow(Math.min(page, totalPages), totalPages).map((value, index) =>
          value === null ? (
            <li key={`gap-${index}`} aria-hidden="true" className="px-1 text-sm text-slate-400">
              …
            </li>
          ) : (
            <li key={value}>
              <button
                type="button"
                className={`${button} ${
                  value === page
                    ? 'border-indigo-600 bg-indigo-600 text-white'
                    : 'border-transparent text-slate-700 hover:bg-slate-100'
                }`}
                aria-current={value === page ? 'page' : undefined}
                aria-label={`Page ${value}`}
                onClick={() => onPage(value)}
                disabled={disabled}
              >
                {value}
              </button>
            </li>
          ),
        )}
      </ul>
      <p className="text-sm text-slate-600 sm:hidden">
        Page {page} of {Math.max(totalPages, 1)}
      </p>
      <button
        type="button"
        className={`${button} border-slate-300 bg-white text-slate-700 hover:bg-slate-50`}
        onClick={() => onPage(page + 1)}
        disabled={disabled || !hasNextPage}
      >
        Next
      </button>
    </nav>
  )
}
