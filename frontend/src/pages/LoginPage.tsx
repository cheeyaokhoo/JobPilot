import { useRef, useState, type FormEvent } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import type { AuthRedirectState } from '../auth/RouteGuards'
import { hasErrors, validateEmail, validateLoginPassword, type FieldErrors } from '../auth/validation'
import Alert from '../components/Alert'
import AuthLayout from '../components/AuthLayout'
import FormField from '../components/FormField'
import SubmitButton from '../components/SubmitButton'
import { ApiError } from '../services/api'

type LoginField = 'email' | 'password'

function loginErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 401) return 'Invalid email or password.'
    // Login is rate limited per IP (contract: 429, no body or Retry-After; window is configurable).
    if (error.status === 429) return 'Too many sign-in attempts. Please wait a few minutes before trying again.'
    if (error.isNetworkError) return 'Unable to reach JobPilot. Check your connection and try again.'
    if (error.isAntiforgeryFailure) return 'Your security token could not be verified. Refresh the page and try again.'
  }
  return 'Sign-in failed. Please try again.'
}

export default function LoginPage() {
  const { login, sessionExpired } = useAuth()
  const location = useLocation()
  const redirectState = (location.state as AuthRedirectState | null) ?? null

  const [email, setEmail] = useState(redirectState?.registeredEmail ?? '')
  const [password, setPassword] = useState('')
  const [fieldErrors, setFieldErrors] = useState<FieldErrors<LoginField>>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const inFlight = useRef(false)

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (inFlight.current) return

    const errors: FieldErrors<LoginField> = {
      email: validateEmail(email),
      password: validateLoginPassword(password),
    }
    setFieldErrors(errors)
    setFormError(null)
    if (hasErrors(errors)) return

    inFlight.current = true
    setSubmitting(true)
    try {
      await login(email.trim(), password)
      // On success the auth state changes and RedirectIfAuthenticated navigates
      // to the preserved destination; this component unmounts.
    } catch (error) {
      setFormError(loginErrorMessage(error))
      setPassword('')
      inFlight.current = false
      setSubmitting(false)
    }
  }

  return (
    <AuthLayout
      title="Sign in"
      subtitle="Use the email and password for your JobPilot account."
      footer={
        <>
          Have an invitation code?{' '}
          <Link to="/register" className="font-medium text-indigo-700 hover:text-indigo-800 hover:underline">
            Create an account
          </Link>
        </>
      }
    >
      <form noValidate onSubmit={handleSubmit} className="space-y-5" aria-label="Sign in">
        {redirectState?.registeredEmail && !formError && (
          <Alert tone="success">Your account has been created. Sign in to continue.</Alert>
        )}
        {sessionExpired && !formError && !redirectState?.registeredEmail && (
          <Alert tone="info">Your session has ended. Please sign in again.</Alert>
        )}
        {formError && <Alert tone="error">{formError}</Alert>}

        <FormField
          id="login-email"
          label="Email"
          type="email"
          name="email"
          autoComplete="email"
          inputMode="email"
          value={email}
          onChange={(event) => setEmail(event.target.value)}
          error={fieldErrors.email}
          disabled={submitting}
          required
        />
        <FormField
          id="login-password"
          label="Password"
          type="password"
          name="password"
          autoComplete="current-password"
          value={password}
          onChange={(event) => setPassword(event.target.value)}
          error={fieldErrors.password}
          disabled={submitting}
          required
        />

        <SubmitButton busy={submitting} busyLabel="Signing in…">
          Sign in
        </SubmitButton>
      </form>
    </AuthLayout>
  )
}
