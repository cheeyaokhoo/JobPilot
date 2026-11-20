// Shapes mirror docs/api/phase-2-authentication-frontend-contract.md and the
// Development OpenAPI document (/openapi/v1.json). Do not add fields that the
// backend contract does not define.

export interface ProblemDetails {
  type?: string | null
  title?: string | null
  status?: number | null
  detail?: string | null
  instance?: string | null
  [extension: string]: unknown
}

export interface ValidationProblemDetails extends ProblemDetails {
  errors?: Record<string, string[]>
}

// GET /api/v1/security/csrf-token -> 200
export interface CsrfTokenResponse {
  requestToken: string
}

// POST /api/v1/auth/login (204 on success, 401 on invalid credentials)
export interface LoginRequest {
  email: string
  password: string
}

// POST /api/v1/auth/register (201 on success). Roles are server-assigned.
export interface RegisterRequest {
  email: string
  password: string
  invitationCode: string
}

export interface RegisterResponse {
  email: string
}

// GET /api/v1/auth/me -> 200, 401 when anonymous
export interface CurrentUser {
  id: string
  email: string
  roles: string[]
}

// ---- Admin invitations (Admin role required) --------------------------------

export type InvitationStatus = 'unused' | 'redeemed' | 'expired' | 'revoked'

// GET /api/v1/invitations/capacity -> 200
export interface InvitationCapacity {
  maxUsers: number
  activeUsers: number
  reservedInvitations: number
  remainingSlots: number
}

// Item of GET /api/v1/invitations. Never contains the plaintext code or its verifier.
export interface InvitationSummary {
  id: number
  status: InvitationStatus
  createdAt: string
  expiresAt: string
  redeemedAt: string | null
  createdByUserId: string
  redeemedByUserId: string | null
  redeemedByEmail: string | null
  revokedAt: string | null
}

// Shared pagination envelope (docs/api/api-contract-guidelines.md).
export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
}

// POST /api/v1/invitations. Omit expiryDays to use the backend default.
export interface CreateInvitationRequest {
  expiryDays?: number
}

// POST /api/v1/invitations -> 201. The code is returned only in this response.
export interface CreatedInvitation {
  id: number
  code: string
  expiresAt: string
}
