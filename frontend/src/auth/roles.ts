import type { CurrentUser } from '../types/api'

export const ADMIN_ROLE = 'Admin'

/**
 * UI-only role check based on GET /api/v1/auth/me. It decides what to show;
 * the backend remains the security boundary for every Admin API call.
 */
export function hasRole(user: CurrentUser | null | undefined, role: string): boolean {
  return user?.roles.includes(role) ?? false
}

export function isAdmin(user: CurrentUser | null | undefined): boolean {
  return hasRole(user, ADMIN_ROLE)
}
