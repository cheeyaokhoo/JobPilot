import { useCallback, useEffect, useRef, useState } from 'react'
import { ApiError } from '../services/api'
import { cancelCompanyResearch, getCompany, getCompanyResearchRun, isCompanyId, startCompanyResearch } from '../services/companies'
import type { CompanyView, ResearchRun } from '../types/companies'
import { failureText, isRunning } from './format'

export const RESEARCH_POLL_INTERVAL_MS = 3000
export const MAX_RESEARCH_POLL_FAILURES = 3

export type CompanyLoad =
  | { status: 'loading'; previous: CompanyView | null }
  | { status: 'ready'; view: CompanyView }
  | { status: 'not-found' }
  | { status: 'error'; message: string; previous: CompanyView | null }

export interface ResearchNotice {
  tone: 'info' | 'warning' | 'error' | 'success'
  message: string
}

export interface CompanyResearch {
  load: CompanyLoad
  /** The run to show: the latest from the view, or a newer one from a POST or poll. */
  run: ResearchRun | null
  action: 'idle' | 'starting' | 'cancelling'
  /** Polling stopped after repeated failures; "Check again" reloads the view. */
  pollPaused: boolean
  notice: ResearchNotice | null
  /** Polite announcement for completion, failure and cancellation. */
  announcement: string
  start: () => void
  cancel: () => void
  reload: () => void
}

const problemTitle = (error: unknown) => (error instanceof ApiError ? error.problem?.title : undefined)

function loadError(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 0) return 'The company information could not be loaded because the server could not be reached.'
    if (error.status === 401) return 'Your session has ended. Sign in again to view this company.'
  }
  return 'The company information could not be loaded.'
}

function finishedAnnouncement(run: ResearchRun): string {
  if (run.state === 'Completed') return 'Company research finished.'
  if (run.state === 'Cancelled') return 'Company research was cancelled.'
  if (run.state === 'Failed') return `Company research failed because ${failureText(run.failure)}.`
  return 'Company research stopped.'
}

/**
 * Loads one company's shared view and observes its latest research run. Research
 * starts only through `start()`, called from a button: never on mount, navigation,
 * polling, focus or refresh. Leaving the page stops observing but never cancels
 * the shared investigation. Responses for another company, a later load or an
 * unmounted page are ignored.
 */
export function useCompanyResearch(companyId: string | undefined): CompanyResearch {
  const [load, setLoad] = useState<CompanyLoad>({ status: 'loading', previous: null })
  const [run, setRun] = useState<ResearchRun | null>(null)
  const [action, setAction] = useState<CompanyResearch['action']>('idle')
  const [pollPaused, setPollPaused] = useState(false)
  const [notice, setNotice] = useState<ResearchNotice | null>(null)
  const [announcement, setAnnouncement] = useState('')

  // Bumped for every new company and on unmount; stale responses compare against it.
  const token = useRef(0)
  const timer = useRef<number | undefined>(undefined)
  const polling = useRef<{ runId: string; failures: number; waitingForVisibility: boolean } | null>(null)
  const busy = useRef(false)
  const current = useRef<CompanyView | null>(null)

  const stopPolling = useCallback(() => {
    window.clearTimeout(timer.current)
    timer.current = undefined
    polling.current = null
  }, [])

  const reloadView = useCallback(
    (mine: number) => {
      setLoad((state) => ({ status: 'loading', previous: state.status === 'ready' ? state.view : state.status === 'loading' ? state.previous : null }))
      getCompany(companyId!).then(
        (view) => {
          if (mine !== token.current) return
          current.current = view
          setLoad({ status: 'ready', view })
          setRun(view.latestRun)
          if (view.latestRun && isRunning(view.latestRun)) observe(mine, view.latestRun.id)
          else stopPolling()
        },
        (error: unknown) => {
          if (mine !== token.current) return
          if (error instanceof ApiError && error.status === 404) {
            current.current = null
            setLoad({ status: 'not-found' })
          } else {
            setLoad({ status: 'error', message: loadError(error), previous: current.current })
          }
        },
      )
    },
    // observe is defined below and only reads refs and the current company.
    [companyId, stopPolling],
  )

  function observe(mine: number, runId: string) {
    if (polling.current?.runId === runId) return
    stopPolling()
    polling.current = { runId, failures: 0, waitingForVisibility: false }
    setPollPaused(false)
    schedule(mine)
  }

  function schedule(mine: number) {
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => void pollOnce(mine), RESEARCH_POLL_INTERVAL_MS)
  }

  async function pollOnce(mine: number) {
    const session = polling.current
    if (!session || mine !== token.current) return
    if (document.hidden) {
      session.waitingForVisibility = true
      return
    }
    try {
      const latest = await getCompanyResearchRun(companyId!, session.runId)
      if (mine !== token.current || polling.current !== session) return
      session.failures = 0
      setRun(latest)
      if (isRunning(latest)) {
        schedule(mine)
      } else {
        stopPolling()
        setAnnouncement(finishedAnnouncement(latest))
        reloadView(mine)
      }
    } catch (error) {
      if (mine !== token.current || polling.current !== session) return
      if (error instanceof ApiError && error.status === 404) {
        stopPolling()
        reloadView(mine)
        return
      }
      session.failures++
      if (session.failures >= MAX_RESEARCH_POLL_FAILURES) {
        stopPolling()
        setPollPaused(true)
      } else {
        schedule(mine)
      }
    }
  }

  // Load on mount and whenever the company changes. A GET only: never research.
  useEffect(() => {
    const mine = ++token.current
    current.current = null
    busy.current = false
    stopPolling()
    setRun(null)
    setAction('idle')
    setNotice(null)
    setPollPaused(false)
    setAnnouncement('')
    if (!isCompanyId(companyId)) {
      setLoad({ status: 'not-found' })
      return
    }
    reloadView(mine)
    return () => {
      token.current++
      stopPolling()
    }
  }, [companyId, reloadView, stopPolling])

  // Polling pauses while the tab is hidden and resumes, without overlap, when it is shown.
  useEffect(() => {
    function onVisible() {
      const session = polling.current
      if (!document.hidden && session?.waitingForVisibility) {
        session.waitingForVisibility = false
        void pollOnce(token.current)
      }
    }
    document.addEventListener('visibilitychange', onVisible)
    return () => document.removeEventListener('visibilitychange', onVisible)
  }, [companyId])

  const start = useCallback(() => {
    const mine = token.current
    if (busy.current || !isCompanyId(companyId) || isRunning(run)) return
    busy.current = true
    setAction('starting')
    setNotice(null)
    startCompanyResearch(companyId).then(
      (started) => {
        if (mine !== token.current) return
        busy.current = false
        setAction('idle')
        if (isRunning(started)) {
          setRun(started)
          observe(mine, started.id)
        } else {
          // 200: the current report is still fresh. Show the server's view.
          setNotice({ tone: 'info', message: 'The current report is still up to date, so no new research was started.' })
          reloadView(mine)
        }
      },
      (error: unknown) => {
        if (mine !== token.current) return
        busy.current = false
        setAction('idle')
        const title = problemTitle(error)
        const status = error instanceof ApiError ? error.status : -1
        if (status === 429 && title === 'Capacity') {
          setNotice({ tone: 'warning', message: 'The research service is busy with other companies. Try again later; nothing is retried automatically.' })
        } else if (status === 429) {
          setNotice({ tone: 'warning', message: 'Research for this company failed recently, so it cannot be started again yet.' })
          reloadView(mine)
        } else if (status === 409) {
          setNotice({ tone: 'warning', message: 'Company research is currently unavailable.' })
          reloadView(mine)
        } else if (status === 404) {
          current.current = null
          setLoad({ status: 'not-found' })
        } else if (status === 401) {
          setNotice({ tone: 'error', message: 'Your session has ended. Sign in again to research this company.' })
        } else if (status === 400) {
          setNotice({ tone: 'error', message: 'The research request was not accepted. Reload the page and try again.' })
        } else if (status === 0) {
          // The request may have reached the server: show its status, never resend.
          setNotice({ tone: 'error', message: 'The connection was lost. The research may or may not have started; its current status is shown. Nothing is resent automatically.' })
          reloadView(mine)
        } else {
          setNotice({ tone: 'error', message: 'Research could not be started.' })
        }
      },
    )
  }, [companyId, run, reloadView])

  const cancel = useCallback(() => {
    const mine = token.current
    if (busy.current || !isCompanyId(companyId) || !run || !run.canCancel || !isRunning(run)) return
    busy.current = true
    setAction('cancelling')
    setNotice(null)
    cancelCompanyResearch(companyId, run.id).then(
      (cancelled) => {
        if (mine !== token.current) return
        busy.current = false
        setAction('idle')
        setRun(cancelled)
        if (!isRunning(cancelled)) {
          stopPolling()
          setAnnouncement(finishedAnnouncement(cancelled))
          reloadView(mine)
        }
      },
      (error: unknown) => {
        if (mine !== token.current) return
        busy.current = false
        setAction('idle')
        const status = error instanceof ApiError ? error.status : -1
        if (status === 409) setNotice({ tone: 'info', message: 'The research had already finished, so there was nothing to cancel.' })
        else if (status === 404) setNotice({ tone: 'error', message: 'This research can only be cancelled by the person who started it.' })
        else if (status === 0) setNotice({ tone: 'error', message: 'The connection was lost, so cancellation may not have been requested.' })
        else setNotice({ tone: 'error', message: 'Cancellation could not be requested.' })
        reloadView(mine)
      },
    )
  }, [companyId, run, reloadView, stopPolling])

  const reload = useCallback(() => {
    setPollPaused(false)
    setNotice(null)
    polling.current = null
    reloadView(token.current)
  }, [reloadView])

  return { load, run, action, pollPaused, notice, announcement, start, cancel, reload }
}
