export default function LoadingScreen({ label = 'Checking your session…' }: { label?: string }) {
  return (
    <main className="flex min-h-screen items-center justify-center bg-slate-50 px-4">
      <div role="status" aria-live="polite" className="flex items-center gap-3 text-sm text-slate-600">
        <span
          aria-hidden="true"
          className="h-5 w-5 animate-spin rounded-full border-2 border-slate-300 border-t-indigo-600"
        />
        {label}
      </div>
    </main>
  )
}
