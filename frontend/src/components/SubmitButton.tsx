import type { ReactNode } from 'react'

interface SubmitButtonProps {
  busy: boolean
  busyLabel: string
  children: ReactNode
}

export default function SubmitButton({ busy, busyLabel, children }: SubmitButtonProps) {
  return (
    <button
      type="submit"
      disabled={busy}
      aria-busy={busy || undefined}
      className="flex w-full items-center justify-center rounded-lg bg-indigo-600 px-4 py-2.5 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-indigo-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 disabled:cursor-not-allowed disabled:bg-indigo-400"
    >
      {busy ? busyLabel : children}
    </button>
  )
}
