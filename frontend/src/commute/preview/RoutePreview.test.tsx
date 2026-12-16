import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { C_LATEST, C_SETTINGS, C_START, available, commuteSettings, completion } from '../../test/commuteFixtures'
import { csrf, json, mockFetch, problem } from '../../test/fetchMock'
import { JOB_A } from '../../test/personalFixtures'
import CommuteInformation from '../components/CommuteInformation'
import { CommuteScope } from '../CommuteScope'
import { MARKER_LEAD_MS, ROUTE_DRAW_MS } from './CommuteRoutePreview'
import { RoutePreviewProviderScope, unavailableRouteProvider, type RoutePreviewProvider } from './provider'
import { SYNTHETIC_ROUTE_POINTS, syntheticRouteProvider } from './syntheticRoute'

// Manual animation frames: each test decides when frames run and at what time.
let frames: Array<FrameRequestCallback | null> = []
let now = 0
const cancelFrame = vi.fn((id: number) => {
  frames[id - 1] = null
})

function runFrame(at: number) {
  now = at
  const pending = frames
  frames = []
  act(() => {
    for (const callback of pending) callback?.(at)
  })
}

function routePoints(): number {
  const value = screen.getByTestId('route-line').getAttribute('points') ?? ''
  return value.trim() === '' ? 0 : value.trim().split(/\s+/).length
}

function markerPosition(testId: string): string {
  return screen.getByTestId(testId).getAttribute('transform') ?? ''
}

function firstRoutePoint(): string {
  const [x, y] = (screen.getByTestId('route-line').getAttribute('points') ?? '').trim().split(/\s+/)[0].split(',')
  return `translate(${x} ${y})`
}

async function openWithEstimate(provider: RoutePreviewProvider) {
  mockFetch({
    'GET /api/v1/security/csrf-token': csrf('token-1'),
    [C_SETTINGS]: () => json(200, commuteSettings()),
    [C_LATEST]: () => problem(404, { title: 'Not Found' }),
    [C_START]: () => json(200, completion([available(JOB_A)])),
  })
  render(
    <MemoryRouter>
      <CommuteScope>
        <RoutePreviewProviderScope provider={provider}>
          <CommuteInformation jobId={JOB_A} jobTitle="Backend Engineer" companyName="Acme Sdn Bhd" availability="Active" serverState="NotCalculated" />
        </RoutePreviewProviderScope>
      </CommuteScope>
    </MemoryRouter>,
  )
  fireEvent.click(screen.getByRole('button', { name: 'Calculate commute' }))
  await screen.findByText('28 min')
}

async function openPreview() {
  const button = screen.getByRole('button', { name: 'View commute route' })
  // A real click focuses the button; jsdom's synthetic click does not.
  button.focus()
  fireEvent.click(button)
  return within(await screen.findByRole('dialog', { name: 'Commute route preview' }))
}

beforeEach(() => {
  frames = []
  now = 0
  cancelFrame.mockClear()
  vi.stubGlobal('requestAnimationFrame', (callback: FrameRequestCallback) => frames.push(callback))
  vi.stubGlobal('cancelAnimationFrame', cancelFrame)
  vi.spyOn(performance, 'now').mockImplementation(() => now)
  vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'], shouldAdvanceTime: true })
})

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
  delete window.google
  document.head.querySelectorAll('script[src*="maps.googleapis.com"]').forEach((script) => script.remove())
})

describe('Commute route preview', () => {
  it('stays disabled with the application default provider and requests nothing', async () => {
    await openWithEstimate(unavailableRouteProvider)
    expect((screen.getByRole('button', { name: 'View commute route' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('opens only on request, loads the map lazily and requests the route once', async () => {
    const provider = syntheticRouteProvider()
    await openWithEstimate(provider)
    expect(provider.calls).toEqual([])
    expect(screen.queryByTestId('synthetic-route-map')).toBeNull()

    const dialog = await openPreview()
    expect(dialog.getByText('Backend Engineer')).toBeTruthy()
    expect(dialog.getByText(/Acme Sdn Bhd/)).toBeTruthy()
    expect(await dialog.findByTestId('synthetic-route-map')).toBeTruthy()
    expect(dialog.getByText(/Synthetic demonstration\./)).toBeTruthy()
    expect(dialog.getByText('Synthetic demonstration · not a real map or route')).toBeTruthy()
    expect(provider.calls).toEqual([JOB_A])
    // The information panel uses the delivered estimate, with neutral labels for both ends.
    expect(dialog.getByText('28 min')).toBeTruthy()
    expect(dialog.getByText('14.2 km')).toBeTruthy()
    expect(dialog.getByText('Starting location')).toBeTruthy()
    expect(dialog.getByText('Workplace', { selector: 'span' })).toBeTruthy()
    expect(dialog.getByText(/\(Malaysia time\)/)).toBeTruthy()
    expect(dialog.getByText('Confirmed workplace')).toBeTruthy()
  })

  it('draws progressively along the route from the starting location, then completes once', async () => {
    await openWithEstimate(syntheticRouteProvider())
    const dialog = await openPreview()
    await dialog.findByTestId('synthetic-route-map')
    await waitFor(() => expect(screen.getByTestId('start-marker').getAttribute('data-visible')).toBe('true'))
    expect(screen.getByTestId('end-marker').getAttribute('data-visible')).toBe('true')
    expect(routePoints()).toBe(1)
    expect(firstRoutePoint()).toBe(markerPosition('start-marker'))

    await act(() => vi.advanceTimersByTimeAsync(MARKER_LEAD_MS))
    runFrame(0)
    const counts: number[] = []
    for (const at of [ROUTE_DRAW_MS * 0.1, ROUTE_DRAW_MS * 0.3, ROUTE_DRAW_MS * 0.6]) {
      runFrame(at)
      counts.push(routePoints())
      // The line always starts at the starting location and has a moving front.
      expect(firstRoutePoint()).toBe(markerPosition('start-marker'))
      expect(screen.getByTestId('route-head').getAttribute('data-visible')).toBe('true')
    }
    expect(counts[0]).toBeGreaterThan(1)
    expect(counts[1]).toBeGreaterThanOrEqual(counts[0])
    expect(counts[2]).toBeGreaterThan(counts[1])
    expect(counts[2]).toBeLessThan(SYNTHETIC_ROUTE_POINTS.length + 1)
    expect((dialog.getByRole('button', { name: 'Replay animation' }) as HTMLButtonElement).disabled).toBe(true)

    runFrame(ROUTE_DRAW_MS)
    expect(routePoints()).toBe(SYNTHETIC_ROUTE_POINTS.length)
    expect(screen.getByTestId('route-head').getAttribute('data-visible')).toBe('false')
    // The line ends at the workplace.
    const last = (screen.getByTestId('route-line').getAttribute('points') ?? '').trim().split(/\s+/).pop()!.split(',')
    expect(`translate(${last[0]} ${last[1]})`).toBe(markerPosition('end-marker'))
    // No looping.
    expect(frames).toHaveLength(0)
    expect((dialog.getByRole('button', { name: 'Replay animation' }) as HTMLButtonElement).disabled).toBe(false)
  })

  it('replays on the same map without another route request', async () => {
    const provider = syntheticRouteProvider()
    await openWithEstimate(provider)
    const dialog = await openPreview()
    const map = await dialog.findByTestId('synthetic-route-map')
    await act(() => vi.advanceTimersByTimeAsync(MARKER_LEAD_MS))
    runFrame(0)
    runFrame(ROUTE_DRAW_MS)
    expect(routePoints()).toBe(SYNTHETIC_ROUTE_POINTS.length)

    fireEvent.click(dialog.getByRole('button', { name: 'Replay animation' }))
    expect(routePoints()).toBe(1)
    await act(() => vi.advanceTimersByTimeAsync(MARKER_LEAD_MS))
    runFrame(ROUTE_DRAW_MS)
    runFrame(ROUTE_DRAW_MS * 2)
    expect(routePoints()).toBe(SYNTHETIC_ROUTE_POINTS.length)
    expect(provider.calls).toHaveLength(1)
    expect(dialog.getByTestId('synthetic-route-map')).toBe(map)
  })

  it('shows the completed route at once when reduced motion is preferred', async () => {
    vi.stubGlobal('matchMedia', (query: string) => ({ matches: query.includes('reduce'), media: query, addEventListener() {}, removeEventListener() {} }))
    await openWithEstimate(syntheticRouteProvider())
    const dialog = await openPreview()
    await dialog.findByTestId('synthetic-route-map')
    await waitFor(() => expect(routePoints()).toBe(SYNTHETIC_ROUTE_POINTS.length))
    expect(frames).toHaveLength(0)
    expect(screen.getByTestId('route-head').getAttribute('data-visible')).toBe('false')
  })

  it.each([
    ['malformed geometry', syntheticRouteProvider('_p~iF~ps|U_ulL'), 'The route shape could not be shown. The commute details are still shown.'],
    ['missing geometry', syntheticRouteProvider(''), 'The route shape could not be shown. The commute details are still shown.'],
    [
      'a failed request',
      { available: true, kind: 'synthetic', load: () => Promise.reject(new Error('x')) } satisfies RoutePreviewProvider,
      'The route could not be loaded. The commute details are still shown.',
    ],
  ])('keeps the details when the route has %s', async (_case, provider, message) => {
    await openWithEstimate(provider)
    const dialog = await openPreview()
    expect(await dialog.findByText(message)).toBeTruthy()
    expect(dialog.queryByTestId('synthetic-route-map')).toBeNull()
    expect(dialog.getByText('28 min')).toBeTruthy()
  })

  it('closes with Close or Escape, stops the animation and restores focus', async () => {
    await openWithEstimate(syntheticRouteProvider())
    let dialog = await openPreview()
    await dialog.findByTestId('synthetic-route-map')
    await act(() => vi.advanceTimersByTimeAsync(MARKER_LEAD_MS))
    runFrame(0)
    runFrame(ROUTE_DRAW_MS * 0.2)
    expect(frames.length).toBe(1)
    fireEvent.click(dialog.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(cancelFrame).toHaveBeenCalled()
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'View commute route' }))
    expect(screen.queryByTestId('route-line')).toBeNull()

    dialog = await openPreview()
    await dialog.findByTestId('synthetic-route-map')
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' })
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
  })
})

describe('Google Maps renderer', () => {
  const googleProvider = (): RoutePreviewProvider & { calls: string[] } => ({ ...syntheticRouteProvider(), kind: 'google' })

  it('without a browser key shows the details, loads no script and makes no map request', async () => {
    await openWithEstimate(googleProvider())
    const dialog = await openPreview()
    expect(await dialog.findByText('The map could not be loaded. The commute details are still shown.')).toBeTruthy()
    expect(document.querySelector('script[src*="maps.googleapis.com"]')).toBeNull()
    expect(dialog.getByText('28 min')).toBeTruthy()
    expect(dialog.queryByText(/Synthetic/)).toBeNull()
    expect(dialog.getByText('Google Maps')).toBeTruthy()
  })

  it('creates one map per preview, animates the polyline and removes overlays on close', async () => {
    const created = { maps: 0 }
    const paths: number[] = []
    const removed: unknown[] = []
    const cleared: unknown[] = []
    class Overlay {
      setMap(value: unknown) {
        if (value === null) removed.push(this)
      }
      setPosition() {}
      setVisible() {}
    }
    class Polyline extends Overlay {
      setPath(path: unknown[]) {
        paths.push(path.length)
      }
    }
    window.google = {
      maps: {
        Map: class {
          constructor() {
            created.maps++
          }
          fitBounds() {}
        },
        Polyline,
        Marker: Overlay,
        LatLngBounds: class {},
        SymbolPath: { CIRCLE: 0 },
        event: { clearInstanceListeners: (instance: unknown) => cleared.push(instance) },
      } as never,
    }
    await openWithEstimate(googleProvider())
    const dialog = await openPreview()
    await dialog.findByRole('region', { name: /Map of the morning driving route/ })
    await waitFor(() => expect(paths.length).toBeGreaterThan(0))
    await act(() => vi.advanceTimersByTimeAsync(MARKER_LEAD_MS))
    runFrame(0)
    runFrame(ROUTE_DRAW_MS / 2)
    runFrame(ROUTE_DRAW_MS)
    expect(paths[paths.length - 1]).toBe(SYNTHETIC_ROUTE_POINTS.length)
    fireEvent.click(dialog.getByRole('button', { name: 'Replay animation' }))
    expect(created.maps).toBe(1)

    fireEvent.click(dialog.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    // One route line and three markers removed, and their listeners cleared.
    expect(removed).toHaveLength(4)
    expect(cleared.length).toBeGreaterThanOrEqual(4)
    expect(document.querySelector('script[src*="maps.googleapis.com"]')).toBeNull()
  })
})
