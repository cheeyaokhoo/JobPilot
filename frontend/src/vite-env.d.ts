/// <reference types="vite/client" />

interface ImportMetaEnv {
  readonly VITE_API_BASE_URL: string
  /**
   * Optional browser-restricted Google Maps JavaScript API key for the route preview.
   * Never the backend GoogleMaps:ApiKey. Leave empty to keep live maps off.
   */
  readonly VITE_GOOGLE_MAPS_BROWSER_KEY?: string
  /**
   * Set to "true" only after confirming the backend has GoogleMaps:Enabled and
   * GoogleMaps:PreviewEnabled on. With the browser key, this offers "View commute
   * route". A key alone never enables the preview.
   */
  readonly VITE_COMMUTE_ROUTE_PREVIEW_ENABLED?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
