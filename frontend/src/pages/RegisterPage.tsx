import { useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import type { AuthRedirectState } from '../auth/RouteGuards'
import {
  EMAIL_MAX_LENGTH,
  PASSWORD_MAX_LENGTH,
  PASSWORD_REQUIREMENTS_HINT,
  hasErrors,
  validateEmail,
  validateInvitationCode,
  validateNewPassword,
  validatePasswordConfirmation,
  type FieldErrors,
} from '../auth/validation'
import Alert from '../components/Alert'
import AuthLayout from '../components/AuthLayout'
import FormField from '../components/FormField'
import SubmitButton from '../components/SubmitButton'
import { ApiError } from '../services/api'
import { register } from '../services/auth'

type RegisterField = 'email' | 'password' | 'confirmPassword' | 'invitationCode'

interface SubmitFailure {
  fieldErrors: FieldErrors<RegisterField>
  formError: string | null
}

// Maps the documented 400/500 responses of POST /api/v1/auth/register to UI feedback.
function describeRegisterError(error: unknown): SubmitFailure {
  if (error instanceof ApiError) {
    if (error.isNetworkError) {
      return { fieldErrors: {}, formError: 'Unable to reach JobPilot. Check your connection and try again.' }
    }
    if (error.isAntiforgeryFailure) {
      return { fieldErrors: {}, formError: 'Your security token could not be verified. Refresh the page and try again.' }
    }
    if (error.status === 400) {
      if (error.fieldErrors('invitationCode').length > 0) {
        return {
          fieldErrors: {
            invitationCode: 'This invitation code is invalid, expired, revoked, or has already been used.',
          },
          formError: null,
        }
      }
      if (error.fieldErrors('account').length > 0) {
        // The backend deliberately does not distinguish duplicate emails from
        // other account validation failures.
        return {
          fieldErrors: {},
          formError:
            'We could not create an account with these details. The email may already be registered, or the password may not meet the requirements.',
        }
      }
      return { fieldErrors: {}, formError: 'Check the details you entered and try again.' }
    }
  }
  return { fieldErrors: {}, formError: 'Registration could not be completed. Please try again later.' }
}

export default function RegisterPage() {
  const navigate = useNavigate()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [invitationCode, setInvitationCode] = useState('')
  const [fieldErrors, setFieldErrors] = useState<FieldErrors<RegisterField>>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const inFlight = useRef(false)

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (inFlight.current) return

    const errors: FieldErrors<RegisterField> = {
      email: validateEmail(email),
      password: validateNewPassword(password),
      confirmPassword: validatePasswordConfirmation(password, confirmPassword),
      invitationCode: validateInvitationCode(invitationCode),
    }
    setFieldErrors(errors)
    setFormError(null)
    if (hasErrors(errors)) return

    inFlight.current = true
    setSubmitting(true)
    try {
      const result = await register({ email: email.trim(), password, invitationCode: invitationCode.trim() })
      // Registration does not sign the user in; continue to the login page.
      const state: AuthRedirectState = { registeredEmail: result?.email ?? email.trim() }
      navigate('/login', { replace: true, state })
    } catch (error) {
      const failure = describeRegisterError(error)
      setFieldErrors(failure.fieldErrors)
      setFormError(failure.formError)
      inFlight.current = false
      setSubmitting(false)
    }
  }

  return (
    <AuthLayout
      title="Create your account"
      subtitle="JobPilot is invitation-only. Enter the invitation code you received."
      footer={
        <>
          Already have an account?{' '}
          <Link to="/login" className="font-medium text-indigo-700 hover:text-indigo-800 hover:underline">
            Sign in
          </Link>
        </>
      }
    >
      <form noValidate onSubmit={handleSubmit} className="space-y-5" aria-label="Create account">
        {formError && <Alert tone="error">{formError}</Alert>}

        <FormField
          id="register-email"
          label="Email"
          type="email"
          name="email"
          autoComplete="email"
          inputMode="email"
          maxLength={EMAIL_MAX_LENGTH}
          value={email}
          onChange={(event) => setEmail(event.target.value)}
          error={fieldErrors.email}
          disabled={submitting}
          required
        />
        <FormField
          id="register-password"
          label="Password"
          type="password"
          name="password"
          autoComplete="new-password"
          maxLength={PASSWORD_MAX_LENGTH}
          value={password}
          onChange={(event) => setPassword(event.target.value)}
          hint={PASSWORD_REQUIREMENTS_HINT}
          error={fieldErrors.password}
          disabled={submitting}
          required
        />
        <FormField
          id="register-confirm-password"
          label="Confirm password"
          type="password"
          name="confirmPassword"
          autoComplete="new-password"
          maxLength={PASSWORD_MAX_LENGTH}
          value={confirmPassword}
          onChange={(event) => setConfirmPassword(event.target.value)}
          error={fieldErrors.confirmPassword}
          disabled={submitting}
          required
        />
        <FormField
          id="register-invitation-code"
          label="Invitation code"
          type="text"
          name="invitationCode"
          autoComplete="off"
          autoCapitalize="none"
          spellCheck={false}
          value={invitationCode}
          onChange={(event) => setInvitationCode(event.target.value)}
          error={fieldErrors.invitationCode}
          disabled={submitting}
          required
        />

        <SubmitButton busy={submitting} busyLabel="Creating account…">
          Create account
        </SubmitButton>
      </form>
    </AuthLayout>
  )
}
