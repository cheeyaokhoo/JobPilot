import { useCallback, useEffect, useRef, useState } from 'react'
import { ApiError } from '../services/api'
import { getDigestToday } from '../services/digest'
import type { DigestStatus, DigestToday } from '../types/digest'
import { POLL_INTERVAL_MS } from './format'

export const MAX_TODAY_POLL_FAILURES = 3

export type TodayLoad =
  | { status: 'loading' }
  | { status: 'ready'; today: DigestToday; refreshing: boolean }
  | { status: 'error'; message: string; previous: DigestToday | null }

export interface TodayState {
  load: TodayLoad
  /** Polling stopped after repeated failures; `reload` resumes it. */
  pollPaused: boolean
  reload: () => void
}

function message(error: unknown): string {
  if (error instanceof ApiError && error.status === 0) return 'Today’s Digest could not be loaded because the server could not be reached.'
  return 'Today’s Digest could not be loaded.'
}

/**
 * Reads GET /daily-digest/today (never schedules work) and observes it while the
 * server provides a Waiting hint or reports Preparing (every 10 s). Requests never overlap, pause while the tab is hidden, stop
 * after three failures, and responses from an earlier key or an unmounted page
 * (sign-out and account changes remount the page) are ignored. `key` changes, such
 * as a personal-job change, re-read without blanking the current Digest.
 */
export function useDigestToday(key: string): TodayState {
  const [load, setLoad] = useState<TodayLoad>({ status: 'loading' })
  const [pollPaused, setPollPaused] = useState(false)
  const token = useRef(0)
  const timer = useRef<number | undefined>(undefined)
  const inFlight = useRef(false)
  const rerun = useRef(false)
  const failures = useRef(0)
  const waitingForVisibility = useRef(false)
  const current = useRef<DigestToday | null>(null)

  const clear = () => {
    window.clearTimeout(timer.current)
    timer.current = undefined
  }

  const fetchToday = useCallback(function run(mine: number) {
    if (mine !== token.current) return
    if (inFlight.current) {
      rerun.current = true
      return
    }
    clear()
    inFlight.current = true
    setLoad((state) => (state.status === 'ready' ? { ...state, refreshing: true } : state))
    getDigestToday().then(
      (today) => {
        if (mine !== token.current) return
        inFlight.current = false
        failures.current = 0
        current.current = today
        setLoad({ status: 'ready', today, refreshing: false })
        if (rerun.current) {
          rerun.current = false
          run(mine)
          return
        }
        schedule(mine, today.status, run)
      },
      (error: unknown) => {
        if (mine !== token.current) return
        inFlight.current = false
        failures.current++
        setLoad({ status: 'error', message: message(error), previous: current.current })
        if (rerun.current) {
          rerun.current = false
          run(mine)
          return
        }
        const status = current.current?.status
        if (failures.current >= MAX_TODAY_POLL_FAILURES) setPollPaused(true)
        else if (status) schedule(mine, status, run)
      },
    )
  }, [])

  function schedule(mine: number, status: string, run: (mine: number) => void) {
    clear()
    const hint = current.current?.nextCheckSeconds
    const interval = status === 'WaitingForSchedule' && hint && Number.isFinite(hint)
      ? Math.min(86400, Math.max(30, hint)) * 1000
      : POLL_INTERVAL_MS[status as DigestStatus]
    if (!interval) return
    timer.current = window.setTimeout(() => {
      if (mine !== token.current) return
      if (document.hidden) {
        waitingForVisibility.current = true
        return
      }
      run(mine)
    }, interval)
  }

  // Each key starts a new observation; the previous one's late responses are ignored.
  useEffect(() => {
    const mine = ++token.current
    waitingForVisibility.current = false
    inFlight.current = false
    rerun.current = false
    failures.current = 0
    setPollPaused(false)
    fetchToday(mine)
    return () => {
      token.current++
      clear()
    }
  }, [key, fetchToday])

  useEffect(() => {
    function onVisible() {
      if (!document.hidden && waitingForVisibility.current) {
        waitingForVisibility.current = false
        fetchToday(token.current)
      }
    }
    document.addEventListener('visibilitychange', onVisible)
    return () => document.removeEventListener('visibilitychange', onVisible)
  }, [fetchToday])

  const reload = useCallback(() => {
    failures.current = 0
    setPollPaused(false)
    fetchToday(token.current)
  }, [fetchToday])

  return { load, pollPaused, reload }
}
