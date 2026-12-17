import type { DigestDetail, DigestPage, DigestSettings, DigestToday } from '../types/digest'
import { ApiError, apiRequest } from './api'

// Routes from docs/api/phase-8-daily-digest-contract.md. Cookie session, current
// principal only, private and no-store: nothing here is cached or stored. GETs never
// schedule work; there is no start, cancel or regenerate command.
const BASE = '/api/v1/daily-digest'
const GUID = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i

export function isDigestId(value: unknown): value is string {
  return typeof value === 'string' && GUID.test(value)
}

export function getDigestSettings(): Promise<DigestSettings> {
  return apiRequest<DigestSettings>(`${BASE}/settings`)
}

/** PUT /settings (CSRF) with exactly `{ enabled }`. A 200 confirms the preference only. */
export function saveDigestSettings(enabled: boolean): Promise<DigestSettings> {
  return apiRequest<DigestSettings>(`${BASE}/settings`, { method: 'PUT', body: { enabled } })
}

export function getDigestToday(signal?: AbortSignal): Promise<DigestToday> {
  return apiRequest<DigestToday>(`${BASE}/today`, { signal })
}

export function getDigestHistory(page: number, pageSize: number): Promise<DigestPage> {
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
  return apiRequest<DigestPage>(`${BASE}/history?${query.toString()}`)
}

/** Owner-only detail. 404 for an invalid or foreign edition. */
export function getDigest(digestId: string): Promise<DigestDetail> {
  if (!isDigestId(digestId)) return Promise.reject(new ApiError(404, null))
  return apiRequest<DigestDetail>(`${BASE}/${encodeURIComponent(digestId)}`)
}
