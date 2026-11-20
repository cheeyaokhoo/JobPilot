// Client-side checks give fast feedback only; the backend remains authoritative.

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/
// Limits enforced by POST /api/v1/auth/register in the backend.
export const EMAIL_MAX_LENGTH = 256
export const PASSWORD_MAX_LENGTH = 128
// Mirrors the ASP.NET Core Identity default PasswordOptions, which the backend
// currently uses unchanged (no override in Infrastructure/DependencyInjection.cs).
export const PASSWORD_MIN_LENGTH = 6
export const PASSWORD_REQUIREMENTS_HINT =
  'At least 6 characters, including an uppercase letter, a lowercase letter, a number, and a symbol.'

export type FieldErrors<T extends string> = Partial<Record<T, string>>

export function validateEmail(value: string): string | undefined {
  const email = value.trim()
  if (!email) return 'Email is required.'
  if (email.length > EMAIL_MAX_LENGTH || !EMAIL_PATTERN.test(email)) return 'Enter a valid email address.'
  return undefined
}

export function validateLoginPassword(value: string): string | undefined {
  return value ? undefined : 'Password is required.'
}

export function validateNewPassword(value: string): string | undefined {
  if (!value) return 'Password is required.'
  if (value.length > PASSWORD_MAX_LENGTH) return `Password must be ${PASSWORD_MAX_LENGTH} characters or fewer.`
  if (
    value.length < PASSWORD_MIN_LENGTH ||
    !/[A-Z]/.test(value) ||
    !/[a-z]/.test(value) ||
    !/[0-9]/.test(value) ||
    !/[^A-Za-z0-9]/.test(value)
  ) {
    return `Password does not meet the requirements. ${PASSWORD_REQUIREMENTS_HINT}`
  }
  return undefined
}

export function validatePasswordConfirmation(password: string, confirmation: string): string | undefined {
  if (!confirmation) return 'Confirm your password.'
  return confirmation === password ? undefined : 'Passwords do not match.'
}

export function validateInvitationCode(value: string): string | undefined {
  return value.trim() ? undefined : 'Invitation code is required.'
}

export function hasErrors<T extends string>(errors: FieldErrors<T>): boolean {
  return Object.values(errors).some(Boolean)
}
