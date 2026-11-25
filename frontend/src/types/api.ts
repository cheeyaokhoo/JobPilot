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

// ---- Search Profile (authenticated User data) -------------------------------
// Mirrors docs/api/api-contract-guidelines.md (Search Profile). Enums are sent
// and received as their backend names. Requests never carry a UserId: the
// backend derives ownership from the authenticated principal.

export type SalaryPeriod = 'Monthly' | 'Annual'
export type HighestEducation = 'Secondary' | 'Diploma' | 'Bachelor' | 'Master' | 'Doctorate' | 'Other'
export type KeywordType = 'Include' | 'Exclude'
export type EmploymentType = 'FullTime' | 'PartTime' | 'Contract' | 'Internship' | 'Temporary' | 'Freelance'
export type WorkArrangement = 'OnSite' | 'Hybrid' | 'Remote'

export interface SearchKeyword {
  keyword: string
  type: KeywordType
}

export interface SearchLocation {
  countryCode: string
  state: string | null
  city: string | null
}

// GET /api/v1/search-profile -> 200 (404 with code SEARCH_PROFILE_NOT_FOUND when absent)
// PUT /api/v1/search-profile -> 201 (created) or 200 (replaced)
export interface SearchProfile {
  id: string
  isEnabled: boolean
  minimumSalary: number | null
  maximumSalary: number | null
  salaryCurrency: string
  salaryPeriod: SalaryPeriod
  highestEducation: HighestEducation | null
  fieldOfStudy: string | null
  yearsOfExperience: number | null
  createdAt: string
  updatedAt: string
  keywords: SearchKeyword[]
  locations: SearchLocation[]
  skills: string[]
  employmentTypes: EmploymentType[]
  workArrangements: WorkArrangement[]
}

// PUT /api/v1/search-profile body. Full replacement: omitted or empty
// collections clear that category (no restriction for future matching).
export interface SearchProfileRequest {
  isEnabled: boolean
  jobPreferences: {
    minimumSalary: number | null
    maximumSalary: number | null
    salaryCurrency: string
    salaryPeriod: SalaryPeriod
    employmentTypes: EmploymentType[]
    workArrangements: WorkArrangement[]
  }
  keywords: SearchKeyword[]
  locations: SearchLocation[]
  professionalBackground: {
    highestEducation: HighestEducation | null
    fieldOfStudy: string | null
    yearsOfExperience: number | null
    skills: string[]
  }
}
