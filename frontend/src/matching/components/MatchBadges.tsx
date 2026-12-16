import type { AnalysisMode, MatchGrade } from '../../types/matching'
import { gradeLabel, gradeTone, modeLabel } from '../format'

export function GradeBadge({ grade }: { grade: MatchGrade }) {
  return (
    <span className={`inline-flex items-center rounded-full border px-2 py-0.5 text-xs font-semibold ${gradeTone[grade]}`}>
      {gradeLabel[grade]}
    </span>
  )
}

/** Analysis mode is always spelled out; the icon is decorative. */
export function ModeBadge({ mode }: { mode: AnalysisMode }) {
  const hybrid = mode === 'Hybrid'
  return (
    <span
      className={`inline-flex items-center gap-1 rounded-full border px-2 py-0.5 text-xs font-medium ${
        hybrid ? 'border-violet-200 bg-violet-50 text-violet-800' : 'border-slate-200 bg-white text-slate-700'
      }`}
    >
      <svg aria-hidden="true" viewBox="0 0 20 20" fill="currentColor" className="h-3.5 w-3.5 opacity-80">
        {hybrid ? (
          <path d="M10 2l1.6 4.4L16 8l-4.4 1.6L10 14l-1.6-4.4L4 8l4.4-1.6L10 2Zm5 9l.8 2.2L18 14l-2.2.8L15 17l-.8-2.2L12 14l2.2-.8L15 11Z" />
        ) : (
          <path d="M4 4.75A.75.75 0 0 1 4.75 4h10.5a.75.75 0 0 1 0 1.5H4.75A.75.75 0 0 1 4 4.75Zm0 5A.75.75 0 0 1 4.75 9h10.5a.75.75 0 0 1 0 1.5H4.75A.75.75 0 0 1 4 9.75Zm0 5a.75.75 0 0 1 .75-.75h6.5a.75.75 0 0 1 0 1.5h-6.5a.75.75 0 0 1-.75-.75Z" />
        )}
      </svg>
      {modeLabel[mode]}
    </span>
  )
}

/**
 * Accessible 0–100 indicator. The number is always shown as text next to the
 * bar, so the bar itself is never the only carrier of the value.
 */
export function ScoreMeter({ value, label, valueText }: { value: number; label: string; valueText: string }) {
  const clamped = Math.max(0, Math.min(100, value))
  return (
    <div
      role="meter"
      aria-label={label}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={Math.round(clamped)}
      aria-valuetext={valueText}
      className="h-2 w-full overflow-hidden rounded-full bg-slate-100"
    >
      <div className="h-full rounded-full bg-indigo-500" style={{ width: `${clamped}%` }} />
    </div>
  )
}
