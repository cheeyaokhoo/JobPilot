import { useState } from 'react'
import type { RoutePreviewResult } from './contract'
import AppHeader from '../../components/AppHeader'
import Button from '../../components/Button'
import CommuteRoutePreview from './CommuteRoutePreview'
import { SYNTHETIC_ESTIMATE, syntheticRouteProvider } from './syntheticRoute'

/**
 * Development-only demonstration of the route preview with synthetic data. The
 * route is registered only when import.meta.env.DEV is true, so production builds
 * do not contain it. No API, map SDK or provider request is made.
 */
export default function RoutePreviewDemoPage() {
  // The synthetic request is created by the button press, like the real one.
  const [request, setRequest] = useState<Promise<RoutePreviewResult> | null>(null)
  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <AppHeader />
      <main className="mx-auto max-w-3xl px-4 pt-6 pb-12 sm:px-6">
        <p className="inline-block rounded-md bg-amber-100 px-2 py-1 text-xs font-semibold text-amber-900">Development only</p>
        <h1 className="mt-2 text-2xl font-semibold tracking-tight">Route preview demonstration</h1>
        <p className="mt-1 text-sm text-slate-600">
          A synthetic route on an offline renderer, used to review the preview layout and animation. It is not a real commute estimate,
          and not Google Maps.
        </p>
        <div className="mt-5">
          <Button variant="primary" onClick={() => setRequest(syntheticRouteProvider().load('demo', new AbortController().signal))}>
            Open synthetic route preview
          </Button>
        </div>
      </main>
      {request && (
        <CommuteRoutePreview
          jobId="00000000-0000-4000-8000-000000000000"
          jobTitle="Sample job (synthetic)"
          companyName="Sample company"
          estimate={SYNTHETIC_ESTIMATE}
          precision="Exact"
          kind="synthetic"
          request={request}
          onClose={() => setRequest(null)}
        />
      )}
    </div>
  )
}
