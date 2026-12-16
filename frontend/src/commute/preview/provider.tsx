import { createContext, useContext, type ReactNode } from 'react'
import { apiRouteProvider } from './apiRouteProvider'
import { routePreviewConfigured } from './config'
import { RoutePreviewRequestError, type RoutePreviewProvider } from './contract'

export { RoutePreviewRequestError, type RoutePreviewProvider, type RoutePreviewResult } from './contract'

/** No endpoint is called and the preview stays disabled. */
export const unavailableRouteProvider: RoutePreviewProvider = {
  available: false,
  kind: 'google',
  load: () => Promise.reject(new RoutePreviewRequestError('unavailable')),
}

/** The application default: the backend endpoint, only when explicitly configured. */
export function configuredRouteProvider(): RoutePreviewProvider {
  return routePreviewConfigured() ? apiRouteProvider : unavailableRouteProvider
}

const RoutePreviewContext = createContext<RoutePreviewProvider | null>(null)

export function RoutePreviewProviderScope({ provider, children }: { provider: RoutePreviewProvider; children: ReactNode }) {
  return <RoutePreviewContext.Provider value={provider}>{children}</RoutePreviewContext.Provider>
}

export function useRoutePreviewProvider(): RoutePreviewProvider {
  return useContext(RoutePreviewContext) ?? configuredRouteProvider()
}
