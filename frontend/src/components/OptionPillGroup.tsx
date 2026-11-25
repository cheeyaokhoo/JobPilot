interface OptionPillGroupProps<T extends string> {
  id: string
  legend: string
  hint?: string
  options: { value: T; label: string }[]
  selected: T[]
  onChange: (selected: T[]) => void
  error?: string
}

/** Multi-select checkbox group rendered as pills. Selection order follows the option order. */
export default function OptionPillGroup<T extends string>({
  id,
  legend,
  hint,
  options,
  selected,
  onChange,
  error,
}: OptionPillGroupProps<T>) {
  const hintId = `${id}-hint`
  const errorId = `${id}-error`
  const describedBy = [hint ? hintId : null, error ? errorId : null].filter(Boolean).join(' ') || undefined

  function toggle(value: T, checked: boolean) {
    const next = new Set(selected)
    if (checked) next.add(value)
    else next.delete(value)
    onChange(options.map((option) => option.value).filter((option) => next.has(option)))
  }

  return (
    <fieldset id={id} tabIndex={-1} aria-describedby={describedBy} className="outline-none">
      <legend className="text-sm font-medium text-slate-800">{legend}</legend>
      <div className="mt-2 flex flex-wrap gap-2">
        {options.map((option) => (
          <label
            key={option.value}
            className="cursor-pointer rounded-full border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-700 shadow-sm transition-colors hover:bg-slate-50 has-checked:border-indigo-500 has-checked:bg-indigo-50 has-checked:text-indigo-700 has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-indigo-600"
          >
            <input
              type="checkbox"
              className="sr-only"
              checked={selected.includes(option.value)}
              onChange={(event) => toggle(option.value, event.target.checked)}
            />
            {option.label}
          </label>
        ))}
      </div>
      {hint && (
        <p id={hintId} className="mt-1.5 text-xs leading-5 text-slate-500">
          {hint}
        </p>
      )}
      {error && (
        <p id={errorId} className="mt-1.5 text-sm text-red-700">
          {error}
        </p>
      )}
    </fieldset>
  )
}
