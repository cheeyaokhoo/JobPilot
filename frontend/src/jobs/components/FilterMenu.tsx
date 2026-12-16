import { useEffect, useId, useRef, useState, type ReactNode } from 'react'

interface FilterMenuProps {
  label: string
  /** Number of selected values, shown on the button. */
  count?: number
  /** Short summary that replaces the label when something is selected (e.g. a salary range). */
  summary?: string
  disabled?: boolean
  children: (close: () => void) => ReactNode
  align?: 'left' | 'right'
}

/**
 * A button that toggles a small filter panel (disclosure pattern). Escape and a
 * click outside close it; Escape returns focus to the button.
 */
export default function FilterMenu({ label, count = 0, summary, disabled = false, children, align = 'left' }: FilterMenuProps) {
  const [open, setOpen] = useState(false)
  const panelId = useId()
  const rootRef = useRef<HTMLDivElement>(null)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const active = count > 0 || Boolean(summary)

  useEffect(() => {
    if (!open) return
    function onPointerDown(event: PointerEvent) {
      if (!rootRef.current?.contains(event.target as Node)) setOpen(false)
    }
    document.addEventListener('pointerdown', onPointerDown)
    return () => document.removeEventListener('pointerdown', onPointerDown)
  }, [open])

  const close = () => {
    setOpen(false)
    buttonRef.current?.focus()
  }

  return (
    <div
      ref={rootRef}
      className="relative"
      onKeyDown={(event) => {
        if (event.key === 'Escape' && open) {
          event.stopPropagation()
          close()
        }
      }}
    >
      <button
        ref={buttonRef}
        type="button"
        aria-expanded={open}
        aria-controls={panelId}
        disabled={disabled}
        onClick={() => setOpen((value) => !value)}
        className={`inline-flex items-center gap-1.5 rounded-full border px-3 py-1.5 text-sm font-medium shadow-sm transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 disabled:cursor-not-allowed disabled:opacity-50 ${
          active
            ? 'border-indigo-300 bg-indigo-50 text-indigo-700 hover:bg-indigo-100'
            : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50'
        }`}
      >
        <span>{summary ?? label}</span>
        {count > 0 && !summary && (
          <span className="rounded-full bg-indigo-600 px-1.5 text-xs leading-5 text-white" aria-label={`${count} selected`}>
            {count}
          </span>
        )}
        <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className={`h-4 w-4 transition-transform ${open ? 'rotate-180' : ''}`}>
          <path
            fillRule="evenodd"
            d="M5.23 7.21a.75.75 0 0 1 1.06.02L10 11.17l3.71-3.94a.75.75 0 1 1 1.08 1.04l-4.25 4.5a.75.75 0 0 1-1.08 0l-4.25-4.5a.75.75 0 0 1 .02-1.06Z"
            clipRule="evenodd"
          />
        </svg>
      </button>
      {open && (
        <div
          id={panelId}
          className={`absolute z-20 mt-2 w-72 max-w-[calc(100vw-2rem)] rounded-xl border border-slate-200 bg-white p-4 shadow-lg ${
            align === 'right' ? 'right-0' : 'left-0'
          }`}
        >
          {children(close)}
        </div>
      )}
    </div>
  )
}

interface CheckboxListProps<T extends string> {
  legend: string
  options: { value: T; label: string }[]
  selected: readonly T[]
  onToggle: (value: T, checked: boolean) => void
  hideLegend?: boolean
}

/** Vertical checkbox list used inside filter panels and the filter drawer. */
export function CheckboxList<T extends string>({ legend, options, selected, onToggle, hideLegend = false }: CheckboxListProps<T>) {
  return (
    <fieldset>
      <legend className={hideLegend ? 'sr-only' : 'text-sm font-medium text-slate-800'}>{legend}</legend>
      <div className={`${hideLegend ? '' : 'mt-2'} space-y-1`}>
        {options.map((option) => (
          <label
            key={option.value}
            className="flex cursor-pointer items-center gap-2.5 rounded-md px-1.5 py-1 text-sm text-slate-700 hover:bg-slate-50"
          >
            <input
              type="checkbox"
              className="h-4 w-4 rounded border-slate-300 accent-indigo-600"
              checked={selected.includes(option.value)}
              onChange={(event) => onToggle(option.value, event.target.checked)}
            />
            {option.label}
          </label>
        ))}
        {options.length === 0 && <p className="px-1.5 text-sm text-slate-500">No options available.</p>}
      </div>
    </fieldset>
  )
}
