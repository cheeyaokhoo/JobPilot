import { cleanup } from '@testing-library/react'
import { afterEach, beforeEach, vi } from 'vitest'
import { clearCsrfToken, setUnauthorizedHandler } from '../services/api'
import { installDialogPolyfill } from './dialogPolyfill'
import { takeUnexpectedFetches } from './fetchMock'

installDialogPolyfill()

beforeEach(() => {
  // Tests never use a developer's local route-preview configuration (frontend/.env.local):
  // a real browser key must not reach tests or Google. Tests that need values stub them.
  vi.stubEnv('VITE_GOOGLE_MAPS_BROWSER_KEY', '')
  vi.stubEnv('VITE_COMMUTE_ROUTE_PREVIEW_ENABLED', '')
  clearCsrfToken()
  setUnauthorizedHandler(null)
})

afterEach(() => {
  cleanup()
  // Fail the test if the code under test called any route the test did not declare.
  const unexpected = takeUnexpectedFetches()
  if (unexpected.length > 0) {
    throw new Error(`Unexpected fetch call(s) not declared by the test: ${unexpected.join(', ')}`)
  }
})
