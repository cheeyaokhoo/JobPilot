import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { StrictMode, type ReactNode } from 'react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { browserMapsKey } from './config'
import type { RoutePreviewCompletion, RoutePreviewOutcome } from '../../types/commute'
import {
  C_CANCEL,
  C_LATEST,
  C_RUN_A,
  C_SETTINGS,
  C_START,
  COMMUTE,
  VERSION_2,
  available,
  commuteSettings,
  completion,
  estimate,
  progress,
} from '../../test/commuteFixtures'
import { csrf, json, mockFetch, noContent, problem, type Handler } from '../../test/fetchMock'
import { JOB_A, JOB_B, deferred } from '../../test/personalFixtures'
import CommuteInformation from '../components/CommuteInformation'
import { CommuteScope } from '../CommuteScope'
import { apiRouteProvider, readPreviewCompletion } from './apiRouteProvider'
import { MARKER_LEAD_MS, ROUTE_DRAW_MS } from './CommuteRoutePreview'
import { decodePolyline, encodePolyline, type LatLng } from './geometry'
import { configuredRouteProvider, RoutePreviewProviderScope, unavailableRouteProvider, type RoutePreviewProvider } from './provider'

// Deterministic route fixture, starting location first. Drawn only on the fake Google map.
const ROUTE: LatLng[] = [
  { lat: 3.1336, lng: 101.6865 },
  { lat: 3.1371, lng: 101.6902 },
  { lat: 3.1455, lng: 101.6951 },
  { lat: 3.1502, lng: 101.7036 },
  { lat: 3.1577, lng: 101.7117 },
  { lat: 3.1589, lng: 101.7123 },
]
const ENCODED = encodePolyline(ROUTE)
const C_PREVIEW = `POST ${COMMUTE}/jobs/${JOB_A}/route-preview`
const PREVIEW_ESTIMATE = estimate({ seconds: 1800, meters: 15100, calculatedUtc: '2026-12-16T02:00:05Z' })

function previewItem(overrides: Partial<RoutePreviewOutcome> = {}): RoutePreviewOutcome {
  return { jobId: JOB_A, state: 'Available', precision: 'Exact', estimate: PREVIEW_ESTIMATE, reasons: null, encodedPolyline: ENCODED, ...overrides }
}

function previewDone(items: RoutePreviewOutcome[], run: Parameters<typeof completion>[1] = {}): RoutePreviewCompletion {
  return { ...completion([], run), items }
}

/** A preview POST that only settles when the request is aborted or `resolve` is called. */
function pendingPreview() {
  let resolve!: (response: Response) => void
  let aborted = false
  const handler: Handler = (init) =>
    new Promise<Response>((done, fail) => {
      resolve = done
      init.signal?.addEventListener('abort', () => {
        aborted = true
        fail(new DOMException('Aborted', 'AbortError'))
      })
    })
  return { handler, resolve: (response: Response) => resolve(response), wasAborted: () => aborted }
}

// --- Fake Google Maps ------------------------------------------------------------

interface FakeMaps {
  maps: number
  paths: number[][]
  lastPath: LatLng[]
  markerPositions: Array<{ title?: string; position: LatLng }>
  removed: number
  cleared: number
}

function installFakeGoogle(): FakeMaps {
  const state: FakeMaps = { maps: 0, paths: [], lastPath: [], markerPositions: [], removed: 0, cleared: 0 }
  class Overlay {
    constructor(readonly options: Record<string, unknown> = {}) {}
    setMap(value: unknown) {
      if (value === null) state.removed++
    }
    setVisible() {}
    setPosition(position: LatLng) {
      state.markerPositions.push({ title: this.options.title as string | undefined, position })
    }
  }
  class Polyline extends Overlay {
    setPath(path: LatLng[]) {
      state.paths.push([path.length])
      state.lastPath = path
    }
  }
  window.google = {
    maps: {
      Map: class {
        constructor() {
          state.maps++
        }
        fitBounds() {}
      },
      Polyline,
      Marker: Overlay,
      LatLngBounds: class {},
      SymbolPath: { CIRCLE: 0 },
      event: { clearInstanceListeners: () => state.cleared++ },
    } as never,
  }
  return state
}

function startMarker(fake: FakeMaps): LatLng | undefined {
  return [...fake.markerPositions].reverse().find((entry) => entry.title === 'Starting location')?.position
}

// --- Animation frames ------------------------------------------------------------

let frames: Array<FrameRequestCallback | null> = []
let now = 0
function runFrame(at: number) {
  now = at
  const pending = frames
  frames = []
  act(() => {
    for (const callback of pending) callback?.(at)
  })
}
function reducedMotion(enabled: boolean) {
  vi.stubGlobal('matchMedia', (query: string) => ({ matches: enabled && query.includes('reduce'), media: query, addEventListener() {}, removeEventListener() {} }))
}

// --- Rendering -------------------------------------------------------------------

function routes(extra: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/security/csrf-token': csrf('token-1'),
    [C_SETTINGS]: () => json(200, commuteSettings()),
    [C_LATEST]: () => problem(404, { title: 'Not Found' }),
    [C_START]: () => json(200, completion([available(JOB_A)])),
    ...extra,
  })
}

function tree(provider: RoutePreviewProvider | null): ReactNode {
  const info = <CommuteInformation jobId={JOB_A} jobTitle="Backend Engineer" companyName="Acme Sdn Bhd" availability="Active" serverState="NotCalculated" />
  return (
    <MemoryRouter>
      <CommuteScope>{provider ? <RoutePreviewProviderScope provider={provider}>{info}</RoutePreviewProviderScope> : info}</CommuteScope>
    </MemoryRouter>
  )
}

async function renderWithEstimate(options: { provider?: RoutePreviewProvider | null; strict?: boolean } = {}) {
  const content = tree(options.provider === undefined ? apiRouteProvider : options.provider)
  const view = render(options.strict ? <StrictMode>{content}</StrictMode> : content)
  fireEvent.click(screen.getByRole('button', { name: 'Calculate commute' }))
  await screen.findByText('28 min')
  return view
}

function viewRoute() {
  const button = screen.getByRole('button', { name: 'View commute route' })
  button.focus()
  fireEvent.click(button)
}

async function openDialog() {
  viewRoute()
  return within(await screen.findByRole('dialog', { name: 'Commute route preview' }))
}

beforeEach(() => {
  frames = []
  now = 0
  vi.stubGlobal('requestAnimationFrame', (callback: FrameRequestCallback) => frames.push(callback))
  vi.stubGlobal('cancelAnimationFrame', (id: number) => {
    frames[id - 1] = null
  })
  vi.spyOn(performance, 'now').mockImplementation(() => now)
  reducedMotion(true)
})

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
  vi.unstubAllEnvs()
  delete window.google
  document.head.querySelectorAll('script[src*="maps.googleapis.com"]').forEach((script) => script.remove())
})

// --- Tests -----------------------------------------------------------------------

describe('Route preview response parsing', () => {
  it('decodes Google precision-5 polylines, starting point first', () => {
    expect(decodePolyline('_p~iF~ps|U_ulLnnqC_mqNvxq`@')).toEqual([
      { lat: 38.5, lng: -120.2 },
      { lat: 40.7, lng: -120.95 },
      { lat: 43.252, lng: -126.453 },
    ])
    expect(() => decodePolyline('_p~iF~ps|U_ulL')).toThrow()
  })

  it('extracts the route and estimate of the matching job only', () => {
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem()]))).toEqual({
      kind: 'route',
      encodedPolyline: ENCODED,
      estimate: PREVIEW_ESTIMATE,
      precision: 'Exact',
    })
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem({ jobId: JOB_A.toUpperCase() })])).kind).toBe('route')
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem({ jobId: JOB_B })]))).toEqual({ kind: 'invalid-response' })
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem(), previewItem()]))).toEqual({ kind: 'invalid-response' })
    expect(readPreviewCompletion(JOB_A, null)).toEqual({ kind: 'invalid-response' })
    expect(readPreviewCompletion(JOB_A, { run: progress() } as never)).toEqual({ kind: 'invalid-response' })
  })

  it('keeps a valid estimate when the geometry is missing or rejected, and never invents a route', () => {
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem({ encodedPolyline: null })]))).toEqual({
      kind: 'no-geometry',
      estimate: PREVIEW_ESTIMATE,
      precision: 'Exact',
    })
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem({ state: 'InvalidGeometry', encodedPolyline: undefined })])).kind).toBe('no-geometry')
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem({ state: 'InvalidGeometry', estimate: null })]))).toEqual({
      kind: 'outcome',
      state: 'InvalidGeometry',
      reasons: [],
    })
  })

  it('rejects measurements that break the contract', () => {
    for (const bad of [
      previewItem({ estimate: null }),
      previewItem({ estimate: estimate({ seconds: 0 }) }),
      previewItem({ estimate: estimate({ attribution: 'Other' as never }) }),
      previewItem({ precision: 'AreaOnly' }),
    ]) {
      expect(readPreviewCompletion(JOB_A, previewDone([bad]))).toEqual({ kind: 'invalid-response' })
    }
  })

  it('reports non-route outcomes and empty terminal runs without geometry', () => {
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem({ state: 'BudgetExceeded', estimate: null, reasons: ['BudgetExceeded'] })]))).toEqual({
      kind: 'outcome',
      state: 'BudgetExceeded',
      reasons: ['BudgetExceeded'],
    })
    // A polyline on a non-Available outcome is ignored.
    expect(readPreviewCompletion(JOB_A, previewDone([previewItem({ state: 'Stale', estimate: null })])).kind).toBe('outcome')
    expect(readPreviewCompletion(JOB_A, previewDone([], { status: 'Cancelled' }))).toEqual({ kind: 'run', status: 'Cancelled' })
    expect(readPreviewCompletion(JOB_A, previewDone([], { status: 'Interrupted' }))).toEqual({ kind: 'run', status: 'Interrupted' })
    expect(readPreviewCompletion(JOB_A, previewDone([], { status: 'Succeeded' }))).toEqual({ kind: 'invalid-response' })
  })
})

describe('Route preview availability', () => {
  it('is off without configuration, and a browser key alone never enables it', () => {
    expect(configuredRouteProvider()).toBe(unavailableRouteProvider)
    vi.stubEnv('VITE_GOOGLE_MAPS_BROWSER_KEY', 'test-browser-key')
    expect(configuredRouteProvider()).toBe(unavailableRouteProvider)
    vi.stubEnv('VITE_COMMUTE_ROUTE_PREVIEW_ENABLED', 'true')
    expect(configuredRouteProvider()).toBe(apiRouteProvider)
    vi.stubEnv('VITE_GOOGLE_MAPS_BROWSER_KEY', '  test-browser-key  ')
    expect(browserMapsKey()).toBe('test-browser-key')
    vi.stubEnv('VITE_GOOGLE_MAPS_BROWSER_KEY', 'test browser-key')
    expect(browserMapsKey()).toBe('test browser-key')
    vi.stubEnv('VITE_GOOGLE_MAPS_BROWSER_KEY', '   ')
    expect(configuredRouteProvider()).toBe(unavailableRouteProvider)
    vi.stubEnv('VITE_GOOGLE_MAPS_BROWSER_KEY', '')
    expect(configuredRouteProvider()).toBe(unavailableRouteProvider)
  })

  it('keeps "View commute route" disabled and sends nothing with the default configuration', async () => {
    const api = routes()
    await renderWithEstimate({ provider: null })
    expect((screen.getByRole('button', { name: 'View commute route' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('Route maps are not available yet.')).toBeTruthy()
    expect(api.calls.some((call) => call.path.endsWith('/route-preview'))).toBe(false)
  })

  it('uses the configured endpoint when the flag and key are set', async () => {
    vi.stubEnv('VITE_GOOGLE_MAPS_BROWSER_KEY', 'test-browser-key')
    vi.stubEnv('VITE_COMMUTE_ROUTE_PREVIEW_ENABLED', 'true')
    installFakeGoogle()
    const api = routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate({ provider: null })
    const dialog = await openDialog()
    expect(await dialog.findByRole('region', { name: /Map of the morning driving route/ })).toBeTruthy()
    expect(api.callsTo('POST', `${COMMUTE}/jobs/${JOB_A}/route-preview`)).toHaveLength(1)
  })
})

describe('Real route preview', () => {
  it('sends one authenticated, bodyless POST only when asked, and draws the returned route on one Google map', async () => {
    const fake = installFakeGoogle()
    const api = routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate()
    expect(api.calls.some((call) => call.path.endsWith('/route-preview'))).toBe(false)
    expect(fake.maps).toBe(0)

    const dialog = await openDialog()
    await dialog.findByRole('region', { name: /Map of the morning driving route/ })
    await waitFor(() => expect(fake.lastPath).toHaveLength(ROUTE.length))
    const calls = api.callsTo('POST', `${COMMUTE}/jobs/${JOB_A}/route-preview`)
    expect(calls).toHaveLength(1)
    expect(calls[0].body).toBeUndefined()
    expect(calls[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    expect(calls[0].headers['Content-Type']).toBeUndefined()
    expect(calls[0].credentials).toBe('include')
    expect(api.fn.mock.calls.find(([url]) => String(url).includes('route-preview'))![0]).not.toContain('?')
    expect(fake.maps).toBe(1)
    // The real geometry, origin first and workplace last.
    expect(fake.lastPath[0]).toEqual(ROUTE[0])
    expect(fake.lastPath[ROUTE.length - 1]).toEqual(ROUTE[ROUTE.length - 1])
    expect(startMarker(fake)).toEqual(ROUTE[0])
    // The preview's own estimate replaces the page estimate inside the dialog, with attribution.
    expect(dialog.getByText('30 min')).toBeTruthy()
    expect(dialog.getByText('15.1 km')).toBeTruthy()
    expect(dialog.getByText(/Estimate and route from/)).toBeTruthy()
    expect(dialog.getByText('Google Maps')).toBeTruthy()
    expect(dialog.queryByText(/Synthetic/)).toBeNull()
  })

  it('animates from the starting location, then replays on the same map without another request', async () => {
    reducedMotion(false)
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    const fake = installFakeGoogle()
    const api = routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate()
    const dialog = await openDialog()
    await waitFor(() => expect(fake.paths.length).toBeGreaterThan(0))
    expect(fake.lastPath).toEqual([ROUTE[0]])

    await act(() => vi.advanceTimersByTimeAsync(MARKER_LEAD_MS))
    runFrame(0)
    runFrame(ROUTE_DRAW_MS * 0.4)
    const partial = fake.lastPath.length
    expect(partial).toBeGreaterThan(1)
    expect(partial).toBeLessThanOrEqual(ROUTE.length)
    expect(fake.lastPath[0]).toEqual(ROUTE[0])
    runFrame(ROUTE_DRAW_MS)
    expect(fake.lastPath).toEqual(ROUTE)
    expect(frames).toHaveLength(0)

    fireEvent.click(dialog.getByRole('button', { name: 'Replay animation' }))
    expect(fake.lastPath).toEqual([ROUTE[0]])
    await act(() => vi.advanceTimersByTimeAsync(MARKER_LEAD_MS))
    runFrame(ROUTE_DRAW_MS)
    runFrame(ROUTE_DRAW_MS * 2)
    expect(fake.lastPath).toEqual(ROUTE)
    expect(fake.maps).toBe(1)
    expect(api.calls.filter((call) => call.path.endsWith('/route-preview'))).toHaveLength(1)
  })

  it('shows the full route at once with reduced motion', async () => {
    const fake = installFakeGoogle()
    routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate()
    await openDialog()
    await waitFor(() => expect(fake.lastPath).toEqual(ROUTE))
    expect(frames).toHaveLength(0)
  })

  it('creates exactly one map and sends one request under React Strict Mode', async () => {
    const fake = installFakeGoogle()
    const api = routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate({ strict: true })
    const dialog = await openDialog()
    await dialog.findByRole('region', { name: /Map of the morning driving route/ })
    await waitFor(() => expect(fake.lastPath).toEqual(ROUTE))
    expect(fake.maps).toBe(1)
    expect(api.calls.filter((call) => call.path.endsWith('/route-preview'))).toHaveLength(1)
  })

  it('prevents a second request while one preview is open or pending', async () => {
    installFakeGoogle()
    const post = deferred()
    const api = routes({ [C_PREVIEW]: () => post.promise })
    await renderWithEstimate()
    viewRoute()
    viewRoute()
    await screen.findByRole('dialog', { name: 'Commute route preview' })
    expect((screen.getByRole('button', { name: 'View commute route', hidden: true }) as HTMLButtonElement).disabled).toBe(true)
    // The page's single commute operation is reserved while the preview runs.
    expect((screen.getByRole('button', { name: 'Recalculate commute', hidden: true }) as HTMLButtonElement).disabled).toBe(true)
    expect(api.calls.filter((call) => call.path.endsWith('/route-preview'))).toHaveLength(1)
    await act(async () => post.resolve(json(200, previewDone([previewItem()]))))
    await waitFor(() => expect((screen.getByRole('button', { name: 'Recalculate commute', hidden: true }) as HTMLButtonElement).disabled).toBe(false))
  })

  it('returns to the route button after a pointer click without prior focus', async () => {
    installFakeGoogle()
    routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate()
    const trigger = screen.getByRole('button', { name: 'View commute route' })
    fireEvent.click(trigger)
    const dialog = within(await screen.findByRole('dialog', { name: 'Commute route preview' }))
    fireEvent.click(dialog.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(document.activeElement === trigger).toBe(true))
  })

  it('removes overlays, keeps the map count and restores focus when closed', async () => {
    const fake = installFakeGoogle()
    routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate()
    const dialog = await openDialog()
    await waitFor(() => expect(fake.lastPath).toEqual(ROUTE))
    fireEvent.click(dialog.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(fake.removed).toBe(4)
    expect(fake.cleared).toBeGreaterThanOrEqual(5)
    expect(fake.maps).toBe(1)
    await waitFor(() => expect(document.activeElement).toBe(screen.getByRole('button', { name: 'View commute route' })))
    // The page estimate is unchanged; the preview's own values went with the dialog.
    expect(screen.getByText('28 min')).toBeTruthy()
    expect(screen.queryByText('30 min')).toBeNull()
  })

  it('keeps nothing in browser storage or the URL', async () => {
    installFakeGoogle()
    routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate()
    await openDialog()
    await screen.findByText('30 min')
    expect(localStorage.length).toBe(0)
    expect(sessionStorage.length).toBe(0)
    expect(document.cookie).not.toContain(ENCODED)
    expect(window.location.href).not.toContain(ENCODED)
    expect(document.body.innerHTML).not.toContain(ENCODED)
  })
})

describe('Route preview failures', () => {
  it('keeps the valid estimate and draws nothing when the geometry is invalid', async () => {
    const fake = installFakeGoogle()
    routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem({ state: 'InvalidGeometry', encodedPolyline: undefined })])) })
    await renderWithEstimate()
    const dialog = await openDialog()
    expect(await dialog.findByText('The route shape could not be shown. The commute details are still shown.')).toBeTruthy()
    expect(dialog.getByText('30 min')).toBeTruthy()
    expect(dialog.getByText(/Estimate from/)).toBeTruthy()
    expect(fake.maps).toBe(0)
    expect((dialog.getByRole('button', { name: 'Replay animation' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('does not draw a polyline that cannot be decoded', async () => {
    const fake = installFakeGoogle()
    routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem({ encodedPolyline: '_p~iF~ps|U_ulL' })])) })
    await renderWithEstimate()
    const dialog = await openDialog()
    expect(await dialog.findByText('The route shape could not be shown. The commute details are still shown.')).toBeTruthy()
    expect(dialog.getByText('30 min')).toBeTruthy()
    expect(fake.maps).toBe(0)
  })

  it('shows the map failure without a browser key and loads no script', async () => {
    routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])) })
    await renderWithEstimate()
    const dialog = await openDialog()
    expect(await dialog.findByText('The map could not be loaded. The commute details are still shown.')).toBeTruthy()
    expect(document.querySelector('script[src*="maps.googleapis.com"]')).toBeNull()
    expect(dialog.getByText('30 min')).toBeTruthy()
  })

  it.each([
    ['503 PreviewDisabled', () => problem(503, { title: 'PreviewDisabled' }), 'Route maps are turned off on the server. The commute details are still shown.'],
    ['409 MorningRequired', () => problem(409, { title: 'MorningRequired' }), 'Route maps are only available for a morning departure before 12:00. Change the time in Commute settings.'],
    ['409 OriginRequired', () => problem(409, { title: 'OriginRequired' }), 'Set and enable your starting location in Commute settings to view the route.'],
    ['409 Busy', () => problem(409, { title: 'Busy or settings changed' }), 'Another commute calculation is running, or your commute settings just changed. Wait for it to finish, then try again.'],
    ['409 No eligible jobs', () => problem(409, { title: 'No eligible jobs' }), 'A route can only be shown for an open or unverified listing.'],
    ['503 Commute unavailable', () => problem(503, { title: 'Commute unavailable' }), 'Route maps are currently unavailable. The commute details are still shown.'],
    ['a lost connection', () => Promise.reject(new TypeError('network')), /The connection to the server was lost before the route arrived/],
    ['BudgetExceeded', () => json(200, previewDone([previewItem({ state: 'BudgetExceeded', estimate: null, encodedPolyline: null, reasons: ['BudgetExceeded'] })])), 'The daily route-preview limit has been reached. The commute details are still shown.'],
    ['InvalidOrigin', () => json(200, previewDone([previewItem({ state: 'InvalidOrigin', estimate: null, encodedPolyline: null })])), 'Your starting location could not be confirmed for a route. Check it in Commute settings.'],
    ['Unconfirmed', () => json(200, previewDone([previewItem({ state: 'Unconfirmed', precision: 'Unknown', estimate: null, encodedPolyline: null, reasons: ['InsufficientWorkplaceEvidence'] })])), 'The actual workplace could not be confirmed, so no route can be shown.'],
    ['AreaOnly', () => json(200, previewDone([previewItem({ state: 'AreaOnly', precision: 'AreaOnly', estimate: null, encodedPolyline: null })])), 'The workplace location is too broad to show a route.'],
    ['Remote', () => json(200, previewDone([previewItem({ state: 'Remote', precision: 'Remote', estimate: null, encodedPolyline: null })])), 'Remote position — there is no commute route.'],
    ['Unavailable', () => json(200, previewDone([previewItem({ state: 'Unavailable', estimate: null, encodedPolyline: null, reasons: ['ProviderUnavailable'] })])), 'Route maps are currently unavailable. The commute details are still shown.'],
    ['a cancelled run', () => json(200, previewDone([], { status: 'Cancelled' })), 'The route preview was cancelled. No route was produced.'],
    ['an interrupted run', () => json(200, previewDone([], { status: 'Interrupted' })), 'The route preview was interrupted on the server. Nothing is resent automatically.'],
    ['another job in the response', () => json(200, previewDone([previewItem({ jobId: JOB_B })])), 'The route could not be loaded. The commute details are still shown.'],
  ] as Array<[string, Handler, string | RegExp]>)('explains %s, keeps the page estimate and draws nothing', async (_case, handler, message) => {
    const fake = installFakeGoogle()
    const api = routes({ [C_PREVIEW]: handler })
    await renderWithEstimate()
    const dialog = await openDialog()
    expect(await dialog.findByText(message)).toBeTruthy()
    expect(dialog.getByText('28 min')).toBeTruthy()
    expect(fake.maps).toBe(0)
    expect(api.calls.filter((call) => call.path.endsWith('/route-preview'))).toHaveLength(1)
  })

  it('translates outcome reasons and never shows codes', async () => {
    installFakeGoogle()
    routes({
      [C_PREVIEW]: () => json(200, previewDone([previewItem({ state: 'Unconfirmed', precision: 'Unknown', estimate: null, encodedPolyline: null, reasons: ['InsufficientWorkplaceEvidence'] })])),
    })
    await renderWithEstimate()
    const dialog = await openDialog()
    await dialog.findByText('The actual workplace could not be confirmed, so no route can be shown.')
    expect(dialog.queryByText('InsufficientWorkplaceEvidence')).toBeNull()
    expect(dialog.getAllByRole('listitem').length).toBeGreaterThan(0)
  })

  it('turns the preview off on the page after PreviewDisabled and does not retry', async () => {
    installFakeGoogle()
    const api = routes({ [C_PREVIEW]: () => problem(503, { title: 'PreviewDisabled' }) })
    await renderWithEstimate()
    const dialog = await openDialog()
    await dialog.findByText('Route maps are turned off on the server. The commute details are still shown.')
    fireEvent.click(dialog.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect((screen.getByRole('button', { name: 'View commute route' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('Route maps are turned off on the server.')).toBeTruthy()
    expect(api.calls.filter((call) => call.path.endsWith('/route-preview'))).toHaveLength(1)
  })
})

describe('Route preview lifecycle', () => {
  function admittedRun() {
    let admitted = false
    const latest: Handler = () => (admitted ? json(200, progress({ status: 'Running', total: 1, processed: 0 })) : problem(404, { title: 'Not Found' }))
    return { latest, admit: () => (admitted = true) }
  }

  it('closing a pending preview stops waiting and asks the server to cancel the admitted run', async () => {
    installFakeGoogle()
    const run = admittedRun()
    const preview = pendingPreview()
    const api = routes({
      [C_LATEST]: run.latest,
      [C_PREVIEW]: (init) => {
        run.admit()
        return preview.handler(init)
      },
      [C_CANCEL]: () => new Response(null, { status: 202 }),
    })
    await renderWithEstimate()
    const dialog = await openDialog()
    expect(dialog.getByText('Loading the route…')).toBeTruthy()
    fireEvent.click(dialog.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(api.callsTo('POST', `${COMMUTE}/runs/${C_RUN_A}/cancel`)).toHaveLength(1))
    expect(preview.wasAborted()).toBe(true)
    expect(api.callsTo('POST', `${COMMUTE}/runs/${C_RUN_A}/cancel`)[0].headers['X-XSRF-TOKEN']).toBe('token-1')
    expect(api.calls.filter((call) => call.path.endsWith('/route-preview'))).toHaveLength(1)
    // Free for the next explicit action; nothing was resent.
    expect((screen.getByRole('button', { name: 'View commute route' }) as HTMLButtonElement).disabled).toBe(false)
  })

  it('does not cancel an older run when the preview was never admitted', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
    installFakeGoogle()
    const preview = pendingPreview()
    const old = progress({ id: 'c0c0c0c0-c0c0-4c0c-8c0c-c0c0c0c0c0c0', status: 'Succeeded', completedAt: '2026-12-16T00:00:00Z' })
    const api = routes({ [C_LATEST]: () => json(200, old), [C_PREVIEW]: preview.handler })
    await renderWithEstimate()
    const dialog = await openDialog()
    fireEvent.click(dialog.getByRole('button', { name: 'Close' }))
    await act(() => vi.advanceTimersByTimeAsync(2000))
    expect(api.calls.some((call) => call.path.endsWith('/cancel'))).toBe(false)
  })

  it('leaving the page (sign-out or account switch) abandons the pending preview and requests cancellation', async () => {
    installFakeGoogle()
    const run = admittedRun()
    const preview = pendingPreview()
    const api = routes({
      [C_LATEST]: run.latest,
      [C_PREVIEW]: (init) => {
        run.admit()
        return preview.handler(init)
      },
      [C_CANCEL]: () => new Response(null, { status: 202 }),
    })
    const view = await renderWithEstimate()
    await openDialog()
    view.unmount()
    await waitFor(() => expect(api.callsTo('POST', `${COMMUTE}/runs/${C_RUN_A}/cancel`)).toHaveLength(1))
    expect(preview.wasAborted()).toBe(true)
  })

  it('closes and ignores an obsolete preview after the settings change', async () => {
    const fake = installFakeGoogle()
    const post = deferred()
    routes({
      [C_SETTINGS]: [() => json(200, commuteSettings()), () => json(200, commuteSettings({ version: VERSION_2 }))],
      [C_PREVIEW]: () => post.promise,
    })
    await renderWithEstimate()
    await openDialog()
    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(screen.queryByText('28 min')).toBeNull()
    await act(async () => post.resolve(json(200, previewDone([previewItem()]))))
    expect(screen.queryByText('30 min')).toBeNull()
    expect(fake.maps).toBe(0)
  })

  it('closes the preview when a recalculation replaces the estimate', async () => {
    const fake = installFakeGoogle()
    routes({
      [C_PREVIEW]: () => json(200, previewDone([previewItem()])),
      [C_START]: [() => json(200, completion([available(JOB_A)])), () => json(200, completion([available(JOB_A, { estimate: estimate({ seconds: 2400 }) })]))],
    })
    await renderWithEstimate()
    await openDialog()
    await waitFor(() => expect(fake.maps).toBe(1))
    // The dialog is modal; the page behind it is driven directly here to simulate another tab's action.
    fireEvent.click(screen.getByRole('button', { name: 'Recalculate commute', hidden: true }))
    expect(await screen.findByText('40 min')).toBeTruthy()
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(fake.removed).toBe(4)
  })

  it('removes nothing from the server and sends no DELETE when the preview closes', async () => {
    installFakeGoogle()
    const api = routes({ [C_PREVIEW]: () => json(200, previewDone([previewItem()])), [`DELETE ${COMMUTE}/settings`]: () => noContent() })
    await renderWithEstimate()
    const dialog = await openDialog()
    await dialog.findByText('30 min')
    fireEvent.click(dialog.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(api.calls.some((call) => call.method === 'DELETE' || call.path.endsWith('/cancel'))).toBe(false)
  })
})
