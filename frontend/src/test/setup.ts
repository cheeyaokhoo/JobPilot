import { cleanup } from '@testing-library/react'
import { afterEach, beforeEach } from 'vitest'
import { clearCsrfToken, setUnauthorizedHandler } from '../services/api'
import { installDialogPolyfill } from './dialogPolyfill'
import { takeUnexpectedFetches } from './fetchMock'

installDialogPolyfill()

beforeEach(() => {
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
