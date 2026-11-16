export interface ProblemDetails {
  type?: string | null
  title?: string | null
  status?: number | null
  detail?: string | null
  instance?: string | null
  [extension: string]: unknown
}

export interface CsrfTokenResponse {
  requestToken: string
}
