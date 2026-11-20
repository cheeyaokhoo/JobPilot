import type {
  CreateInvitationRequest,
  CreatedInvitation,
  InvitationCapacity,
  InvitationSummary,
  PagedResult,
} from '../types/api'
import { apiRequest } from './api'

// All calls go through the shared API client: credentials, CSRF and 401
// handling are applied there. The backend enforces the Admin role.

export const INVITATIONS_PAGE_SIZE = 25

export function getInvitationCapacity(): Promise<InvitationCapacity> {
  return apiRequest<InvitationCapacity>('/api/v1/invitations/capacity')
}

export function listInvitations(page: number, pageSize = INVITATIONS_PAGE_SIZE): Promise<PagedResult<InvitationSummary>> {
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
  return apiRequest<PagedResult<InvitationSummary>>(`/api/v1/invitations?${query.toString()}`)
}

export function createInvitation(expiryDays?: number): Promise<CreatedInvitation> {
  const body: CreateInvitationRequest = expiryDays === undefined ? {} : { expiryDays }
  return apiRequest<CreatedInvitation>('/api/v1/invitations', { method: 'POST', body })
}

export function revokeInvitation(id: number): Promise<void> {
  return apiRequest(`/api/v1/invitations/${encodeURIComponent(String(id))}`, { method: 'DELETE' })
}
