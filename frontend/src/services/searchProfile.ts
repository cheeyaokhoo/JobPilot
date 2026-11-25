import type { SearchProfile, SearchProfileRequest } from '../types/api'
import { ApiError, apiRequest } from './api'

const SEARCH_PROFILE_PATH = '/api/v1/search-profile'

/** Returns the current user's Search Profile, or null when none has been created (404). */
export async function getSearchProfile(): Promise<SearchProfile | null> {
  try {
    return await apiRequest<SearchProfile>(SEARCH_PROFILE_PATH)
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null
    throw error
  }
}

/** Creates or fully replaces the current user's Search Profile. */
export function saveSearchProfile(request: SearchProfileRequest): Promise<SearchProfile> {
  return apiRequest<SearchProfile>(SEARCH_PROFILE_PATH, { method: 'PUT', body: request })
}
