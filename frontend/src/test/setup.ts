import { cleanup } from '@testing-library/react'
import { afterEach, beforeEach } from 'vitest'
import { clearCsrfToken, setUnauthorizedHandler } from '../services/api'

beforeEach(() => {
  clearCsrfToken()
  setUnauthorizedHandler(null)
})

afterEach(() => {
  cleanup()
})
