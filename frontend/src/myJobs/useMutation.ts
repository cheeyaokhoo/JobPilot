import { useCallback, useEffect, useRef, useState } from 'react'
import { ApiError } from '../services/api'
import { describePersonalError, errorDetails } from './errors'
import { usePersonalJobs } from './PersonalJobsContext'

export type MutationResult<T> = { ok: true; value: T } | { ok: false; skipped: boolean; error: unknown }

export interface MutationFeedback {
  tone: 'success' | 'error'
  message: string
  details: string[]
}

/**
 * Runs one personal-job change at a time. While a change is pending further
 * calls are ignored, so double clicks cannot send duplicates. On success (and
 * after a network failure, where the outcome is unknown) every personal view
 * is told to refetch, so the screen shows the server-confirmed state.
 */
export function usePersonalMutation() {
  const { notifyChanged } = usePersonalJobs()
  const [pending, setPending] = useState<string | null>(null)
  const [feedback, setFeedback] = useState<MutationFeedback | null>(null)
  const busy = useRef(false)
  const mounted = useRef(true)

  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
    }
  }, [])

  const run = useCallback(
    async <T,>(name: string, action: () => Promise<T>, success: string): Promise<MutationResult<T>> => {
      if (busy.current) return { ok: false, skipped: true, error: null }
      busy.current = true
      setPending(name)
      setFeedback(null)
      try {
        const value = await action()
        notifyChanged()
        if (mounted.current) setFeedback({ tone: 'success', message: success, details: [] })
        return { ok: true, value }
      } catch (error) {
        if (error instanceof ApiError && (error.isNetworkError || error.status === 404 || error.status === 409)) notifyChanged()
        const view = describePersonalError(error)
        if (mounted.current) setFeedback({ tone: 'error', message: view.message, details: errorDetails(view) })
        return { ok: false, skipped: false, error }
      } finally {
        busy.current = false
        if (mounted.current) setPending(null)
      }
    },
    [notifyChanged],
  )

  return { run, pending, feedback, clearFeedback: () => setFeedback(null) }
}
