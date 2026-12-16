// Frontend configuration for the route preview. Kept apart from the map loader so
// that checking availability never pulls the Google Maps code into a page.
//
// The backend has no capability endpoint, so the preview is offered only when the
// operator has confirmed both of these in frontend/.env.local:
//   VITE_COMMUTE_ROUTE_PREVIEW_ENABLED=true  (backend GoogleMaps:Enabled and PreviewEnabled are on)
//   VITE_GOOGLE_MAPS_BROWSER_KEY=...         (a separate, browser-restricted Maps JavaScript key)
// A browser key alone never enables the preview. If the server still answers
// 503 PreviewDisabled, the page turns the preview off for the rest of its life.

export function browserMapsKey(): string {
  return (import.meta.env.VITE_GOOGLE_MAPS_BROWSER_KEY ?? '').trim()
}

export function routePreviewFlag(): boolean {
  return (import.meta.env.VITE_COMMUTE_ROUTE_PREVIEW_ENABLED ?? '').trim().toLowerCase() === 'true'
}

/** True only when the preview is switched on for this frontend and a browser key is configured. */
export function routePreviewConfigured(): boolean {
  return routePreviewFlag() && browserMapsKey() !== ''
}
