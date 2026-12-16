import { useCallback, useEffect, useRef, useState } from 'react'
import { ApiError } from '../services/api'
import { cancelMatchingRun, getLatestRun, getRun, startMatchingRun } from '../services/matching'
import type { MatchingRun } from '../types/matching'
import { classifyRunError, type RunRequestOutcome } from './errors'
import { isActive } from './format'

/** Interval between progress checks while a run is queued or running. */
export const POLL_INTERVAL_MS = 2500
/** Consecutive failed checks before polling pauses and asks the user. */
export const MAX_POLL_FAILURES = 3

export type RunView =
  | { status: 'loading' }
  | { status: 'none' }
  | { status: 'error'; error: unknown }
  | { status: 'ready'; run: MatchingRun }

export interface RunNotice {
  tone: 'success' | 'error' | 'info'
  outcome: RunRequestOutcome | 'started' | 'cancel-requested'
  /** For cooldown: when the last run was requested, from the server. */
  lastRequestedAt: string | null
}

/**
 * The signed-in user's latest matching run. While it is queued or running the
 * run is polled every POLL_INTERVAL_MS, one request at a time, and not while
 * the tab is hidden. Polling stops at a terminal state, on unmount (leaving the
 * page never cancels the run) and on 401. Generate and Cancel are never retried
 * automatically. `completions` increases when a watched run finishes, so the
 * recommendations can be reloaded.
 */
export function useMatchingRun() {
  const [view, setView] = useState<RunView>({ status: 'loading' })
  const [pending, setPending] = useState<'start' | 'cancel' | null>(null)
  const [notice, setNotice] = useState<RunNotice | null>(null)
  const [cancelRequestedFor, setCancelRequestedFor] = useState<string | null>(null)
  const [pollPaused, setPollPaused] = useState(false)
  const [pollAttempt, setPollAttempt] = useState(0)
  const [completions, setCompletions] = useState(0)
  const busy = useRef(false)
  const mounted = useRef(true)
  // Responses from an older load (e.g. a slow "latest" after a new run started) are ignored.
  const generation = useRef(0)
  const watched = useRef<{ id: string; active: boolean } | null>(null)

  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
    }
  }, [])

  const apply = useCallback((run: MatchingRun) => {
    const previous = watched.current
    if (previous && previous.id === run.id && previous.active && !isActive(run)) {
      setCompletions((value) => value + 1)
      setCancelRequestedFor(null)
      // "Requested" and "cancellation requested" notices are out of date once the run has finished.
      setNotice((current) => (current?.outcome === 'started' || current?.outcome === 'cancel-requested' ? null : current))
    }
    watched.current = { id: run.id, active: isActive(run) }
    setView({ status: 'ready', run })
  }, [])

  const loadLatest = useCallback(async () => {
    const mine = ++generation.current
    try {
      const run = await getLatestRun()
      if (mounted.current && mine === generation.current) apply(run)
    } catch (error) {
      if (!mounted.current || mine !== generation.current) return
      if (error instanceof ApiError && error.status === 404) setView({ status: 'none' })
      else setView({ status: 'error', error })
    }
  }, [apply])

  useEffect(() => {
    void loadLatest()
  }, [loadLatest])

  const current = view.status === 'ready' ? view.run : null
  const activeId = current && isActive(current) ? current.id : null

  useEffect(() => {
    if (!activeId) return
    let stopped = false
    let timer: number | undefined
    let waitingForVisibility = false
    let failures = 0

    const schedule = () => {
      if (!stopped) timer = window.setTimeout(check, POLL_INTERVAL_MS)
    }
    const check = async () => {
      if (stopped) return
      if (document.hidden) {
        waitingForVisibility = true
        return
      }
      try {
        const next = await getRun(activeId)
        // A response for a run that is no longer the one shown (a newer run started) is dropped.
        if (stopped || !mounted.current || watched.current?.id !== activeId) return
        failures = 0
        apply(next)
        if (isActive(next)) schedule()
      } catch (error) {
        if (stopped || !mounted.current) return
        if (error instanceof ApiError && error.status === 401) return
        if (error instanceof ApiError && error.status === 404) {
          void loadLatest()
          return
        }
        failures++
        if (failures >= MAX_POLL_FAILURES) setPollPaused(true)
        else schedule()
      }
    }
    const onVisibility = () => {
      if (!document.hidden && waitingForVisibility) {
        waitingForVisibility = false
        void check()
      }
    }
    setPollPaused(false)
    document.addEventListener('visibilitychange', onVisibility)
    schedule()
    return () => {
      stopped = true
      window.clearTimeout(timer)
      document.removeEventListener('visibilitychange', onVisibility)
    }
  }, [activeId, pollAttempt, apply, loadLatest])

  const start = useCallback(async () => {
    if (busy.current) return
    busy.current = true
    setPending('start')
    setNotice(null)
    const lastRequestedAt = current?.requestedAt ?? null
    try {
      const run = await startMatchingRun()
      if (!mounted.current) return
      generation.current++
      apply(run)
      setNotice({ tone: 'success', outcome: 'started', lastRequestedAt: null })
    } catch (error) {
      if (!mounted.current) return
      const outcome = classifyRunError(error)
      if (outcome === 'session') return
      if (outcome === 'already-active' || outcome === 'unknown-outcome' || outcome === 'cooldown') void loadLatest()
      setNotice({ tone: outcome === 'already-active' ? 'info' : 'error', outcome, lastRequestedAt })
    } finally {
      busy.current = false
      if (mounted.current) setPending(null)
    }
  }, [apply, current?.requestedAt, loadLatest])

  const cancel = useCallback(async () => {
    if (busy.current || !activeId) return
    busy.current = true
    setPending('cancel')
    setNotice(null)
    try {
      await cancelMatchingRun(activeId)
      if (!mounted.current) return
      // 202 only means cancellation was requested; the run reports Cancelled when it stops.
      setCancelRequestedFor(activeId)
      setNotice({ tone: 'info', outcome: 'cancel-requested', lastRequestedAt: null })
    } catch (error) {
      if (!mounted.current) return
      const outcome = classifyRunError(error)
      if (outcome === 'session') return
      void loadLatest()
      setNotice({ tone: outcome === 'finished' ? 'info' : 'error', outcome, lastRequestedAt: null })
    } finally {
      busy.current = false
      if (mounted.current) setPending(null)
    }
  }, [activeId, loadLatest])

  return {
    view,
    run: current,
    pending,
    notice,
    clearNotice: () => setNotice(null),
    cancelRequested: activeId !== null && cancelRequestedFor === activeId,
    pollPaused,
    resumePolling: () => {
      setPollPaused(false)
      setPollAttempt((value) => value + 1)
    },
    reload: loadLatest,
    start,
    cancel,
    completions,
  }
}
