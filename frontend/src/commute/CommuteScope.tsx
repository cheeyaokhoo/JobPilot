import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { ApiError } from '../services/api'
import {
  cancelCommuteRun,
  getCommuteRun,
  getCommuteSettings,
  getLatestCommuteRun,
  startCommuteRun,
} from '../services/commute'
import type {
  CommuteCompletion,
  CommuteJobState,
  CommuteOutcome,
  CommuteOutcomeState,
  CommuteProgress,
  CommuteRunInput,
  CommuteSettings,
} from '../types/commute'
import { classifyStartError, type CommuteStartError } from './errors'
import { isActiveRun } from './format'

/** Interval between progress checks while the initiating POST waits. */
export const COMMUTE_POLL_INTERVAL_MS = 2000
/** Consecutive failed progress checks before polling pauses (the POST keeps waiting). */
export const MAX_COMMUTE_POLL_FAILURES = 3
/** After a lost connection, checks without finding the new run before giving up. */
export const MAX_UNADMITTED_CHECKS = 3

/** What the page may know about the settings: never the address. */
export interface CommuteSettingsSummary {
  isEnabled: boolean
  departureTime: string
  transportMode: CommuteSettings['transportMode']
  version: string
}

export type SettingsView = { status: 'unknown' } | { status: 'none' } | { status: 'error' } | { status: 'ready'; settings: CommuteSettingsSummary }

export interface CompletionSummary {
  total: number
  available: number
  noCommute: number
  failed: number
}

export type CommuteOperation =
  | { phase: 'idle' }
  /** Reading settings and the previous run before the paid request is sent. */
  | { phase: 'preparing'; mode: CommuteRunInput['mode']; jobId: string | null }
  /** The initiating POST is open; `run` is operational progress from separate GETs. */
  | {
      phase: 'waiting'
      mode: CommuteRunInput['mode']
      jobId: string | null
      run: CommuteProgress | null
      cancel: CancelState
      pollPaused: boolean
    }
  | { phase: 'finished'; mode: CommuteRunInput['mode']; jobId: string | null; run: CommuteProgress; summary: CompletionSummary }
  /** The POST connection was lost after the request was sent: the estimates cannot be delivered. */
  | { phase: 'disconnected'; mode: CommuteRunInput['mode']; jobId: string | null; run: CommuteProgress | null; cancel: CancelState }
  | { phase: 'failed'; mode: CommuteRunInput['mode']; jobId: string | null; error: Exclude<CommuteStartError, 'session'> }
  /** A run that was already active when the page opened (e.g. after a refresh). Its estimates are not recoverable. */
  | { phase: 'recovered'; run: CommuteProgress; cancel: CancelState }
  /** Settings changed or were removed: earlier estimates were discarded. */
  | { phase: 'invalidated' }

export type CancelState = 'none' | 'requesting' | 'requested' | 'finished' | 'failed'

export interface CommuteResult {
  outcome: CommuteOutcome
  /** Settings version that the request was made with. */
  version: string
}

interface CommuteScopeValue {
  settings: SettingsView
  operation: CommuteOperation
  /** Estimates and outcomes delivered by initiating POSTs in this view. Memory only. */
  results: ReadonlyMap<string, CommuteResult>
  busy: boolean
  /**
   * Reserves the page's single commute operation for a route preview, which the
   * server runs as a run of its own. Returns a release function, or null while
   * another calculation or preview is in progress.
   */
  claimPreview: () => (() => void) | null
  /** The server answered 503 PreviewDisabled: keep the preview off on this page. */
  previewDisabled: boolean
  markPreviewDisabled: () => void
  calculate: (input: CommuteRunInput) => void
  cancel: () => void
  resumePolling: () => void
  dismiss: () => void
}

const CommuteContext = createContext<CommuteScopeValue | null>(null)

interface PollSession {
  token: number
  runId: string | null
  previousId: string | null
  failures: number
  unadmitted: number
  timer: number | undefined
  stopped: boolean
  waitingForVisibility: boolean
  disconnected: boolean
}

function summarize(completion: CommuteCompletion): CompletionSummary {
  let available = 0
  let noCommute = 0
  let failed = 0
  for (const item of completion.items) {
    if (item.state === 'Available' && item.estimate) available++
    else if (item.state === 'Remote' || item.state === 'AreaOnly') noCommute++
    else failed++
  }
  return { total: completion.items.length, available, noCommute, failed }
}

function toSummary(settings: CommuteSettings): CommuteSettingsSummary {
  // The origin is deliberately dropped: only the settings page shows it.
  return {
    isEnabled: settings.isEnabled,
    departureTime: settings.departureTime,
    transportMode: settings.transportMode,
    version: settings.version,
  }
}

interface CommuteScopeProps {
  children: ReactNode
  /** Read the settings summary on mount (for the Recommendations summary line). */
  loadSettings?: boolean
  /** Check for a run that was already active when the page opened. */
  recover?: boolean
}

/**
 * Page-scoped commute state. Estimates arrive only in the body of the initiating
 * POST and are kept in this component's memory: never in browser storage, the URL
 * or a shared cache. Everything is discarded when the page unmounts (navigation,
 * sign-out or another account), and when the settings version changes. Late
 * responses for a superseded operation are ignored. Nothing is retried.
 */
export function CommuteScope({ children, loadSettings = false, recover = false }: CommuteScopeProps) {
  const [settings, setSettings] = useState<SettingsView>({ status: 'unknown' })
  const [operation, setOperation] = useState<CommuteOperation>({ phase: 'idle' })
  const [results, setResults] = useState<ReadonlyMap<string, CommuteResult>>(() => new Map())
  const [busy, setBusy] = useState(false)
  const [previewDisabled, setPreviewDisabled] = useState(false)

  // Every operation, poll and settings read carries the token current when it began;
  // invalidation bumps it so their responses are dropped.
  const token = useRef(0)
  const busyRef = useRef(false)
  const abort = useRef<AbortController | null>(null)
  const poll = useRef<PollSession | null>(null)
  const version = useRef<string | null>(null)
  const resultCount = useRef(0)
  const mounted = useRef(true)

  const stopPolling = useCallback(() => {
    const session = poll.current
    if (session) {
      session.stopped = true
      window.clearTimeout(session.timer)
    }
    poll.current = null
  }, [])

  const setBusyState = useCallback((value: boolean) => {
    busyRef.current = value
    if (mounted.current) setBusy(value)
  }, [])

  /** Drops every estimate and in-flight response. Used on settings changes and unmount. */
  const invalidate = useCallback(
    (next: CommuteOperation | null) => {
      token.current++
      abort.current?.abort()
      abort.current = null
      stopPolling()
      version.current = null
      resultCount.current = 0
      if (!mounted.current) return
      busyRef.current = false
      setBusy(false)
      setResults(new Map())
      if (next) setOperation(next)
    },
    [stopPolling],
  )

  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
      invalidate(null)
    }
  }, [invalidate])

  const pollOnce = useCallback(
    async (session: PollSession) => {
      if (session.stopped || session.token !== token.current) return
      if (document.hidden) {
        session.waitingForVisibility = true
        return
      }
      const schedule = () => {
        if (!session.stopped) session.timer = window.setTimeout(() => void pollOnce(session), COMMUTE_POLL_INTERVAL_MS)
      }
      try {
        const run = session.runId ? await getCommuteRun(session.runId) : await getLatestCommuteRun()
        if (session.stopped || session.token !== token.current) return
        session.failures = 0
        if (!session.runId) {
          if (run.id === session.previousId) {
            // The previous latest run can be returned before the new one is admitted.
            session.unadmitted++
            if (session.disconnected && session.unadmitted >= MAX_UNADMITTED_CHECKS) {
              session.stopped = true
              setOperation((current) =>
                current.phase === 'disconnected' ? { phase: 'failed', mode: current.mode, jobId: current.jobId, error: 'network' } : current,
              )
              return
            }
            schedule()
            return
          }
          session.runId = run.id
        }
        setOperation((current) => {
          if (current.phase === 'waiting') return { ...current, run, pollPaused: false }
          if (current.phase === 'disconnected') return { ...current, run }
          if (current.phase === 'recovered') return { ...current, run }
          return current
        })
        // A terminal poll is not the result: the POST body is. Stop polling and keep waiting for it.
        if (isActiveRun(run)) schedule()
        else session.stopped = true
      } catch (error) {
        if (session.stopped || session.token !== token.current) return
        if (error instanceof ApiError && error.status === 401) {
          session.stopped = true
          return
        }
        if (!session.runId && error instanceof ApiError && error.status === 404) {
          // No run recorded yet for this user.
          session.unadmitted++
          if (session.disconnected && session.unadmitted >= MAX_UNADMITTED_CHECKS) {
            session.stopped = true
            setOperation((current) =>
              current.phase === 'disconnected' ? { phase: 'failed', mode: current.mode, jobId: current.jobId, error: 'network' } : current,
            )
            return
          }
          schedule()
          return
        }
        session.failures++
        if (session.failures < MAX_COMMUTE_POLL_FAILURES) schedule()
        else if (session.disconnected) {
          // Neither the result nor the progress can be reached: stop, without resending anything.
          session.stopped = true
          setOperation((current) =>
            current.phase === 'disconnected' ? { phase: 'failed', mode: current.mode, jobId: current.jobId, error: 'network' } : current,
          )
        } else setOperation((current) => (current.phase === 'waiting' ? { ...current, pollPaused: true } : current))
      }
    },
    [],
  )

  const beginPolling = useCallback(
    (runId: string | null, previousId: string | null) => {
      stopPolling()
      const session: PollSession = {
        token: token.current,
        runId,
        previousId,
        failures: 0,
        unadmitted: 0,
        timer: undefined,
        stopped: false,
        waitingForVisibility: false,
        disconnected: false,
      }
      poll.current = session
      session.timer = window.setTimeout(() => void pollOnce(session), COMMUTE_POLL_INTERVAL_MS)
      return session
    },
    [pollOnce, stopPolling],
  )

  const calculate = useCallback(
    async (input: CommuteRunInput) => {
      if (busyRef.current) return
      setBusyState(true)
      const mine = token.current
      // A one-job Digest run is shown like a single-job calculation.
      const jobId = input.mode === 'Single' ? input.jobId : input.mode === 'Digest' ? (input.jobId ?? null) : null
      const mode: CommuteRunInput['mode'] = input.mode === 'Digest' && jobId ? 'Single' : input.mode
      const fail = (error: Exclude<CommuteStartError, 'session'>) => {
        if (mine !== token.current) return
        setOperation({ phase: 'failed', mode, jobId, error })
        setBusyState(false)
      }
      setOperation({ phase: 'preparing', mode, jobId })

      // The settings version identifies the estimates; the address is not kept.
      let current: CommuteSettings
      try {
        current = await getCommuteSettings()
      } catch (error) {
        if (mine !== token.current) return
        if (error instanceof ApiError && error.status === 404) {
          setSettings({ status: 'none' })
          return fail('origin-required')
        }
        const kind = classifyStartError(error)
        if (kind === 'session') return setBusyState(false)
        return fail(kind === 'invalid' ? 'unknown' : kind)
      }
      if (mine !== token.current) return
      const summary = toSummary(current)
      setSettings({ status: 'ready', settings: summary })
      if (!summary.isEnabled) return fail('origin-required')
      if (version.current !== null && version.current !== summary.version) {
        // Settings changed elsewhere since the shown estimates were calculated.
        setResults(new Map())
        resultCount.current = 0
      }
      version.current = summary.version

      let previousId: string | null = null
      try {
        previousId = (await getLatestCommuteRun()).id
      } catch {
        // 404 (no runs yet) or a failed read: the first run seen with another id is ours.
      }
      if (mine !== token.current) return

      const controller = new AbortController()
      abort.current = controller
      setOperation({ phase: 'waiting', mode, jobId, run: null, cancel: 'none', pollPaused: false })
      const session = beginPolling(null, previousId)

      try {
        const completion = await startCommuteRun(input, controller.signal)
        if (mine !== token.current || controller.signal.aborted) return
        stopPolling()
        abort.current = null
        if (completion.items.length > 0) {
          setResults((previous) => {
            const next = new Map(previous)
            for (const item of completion.items) next.set(item.jobId, { outcome: item, version: summary.version })
            resultCount.current = next.size
            return next
          })
        }
        setOperation({ phase: 'finished', mode, jobId, run: completion.run, summary: summarize(completion) })
        setBusyState(false)
      } catch (error) {
        if (mine !== token.current || controller.signal.aborted) return
        abort.current = null
        const kind = classifyStartError(error)
        if (kind === 'session') {
          stopPolling()
          return setBusyState(false)
        }
        if (kind === 'network') {
          // The request may have been admitted: the worker can still finish and use budget,
          // but its estimates are lost. Keep polling to show the real outcome; never resend.
          session.disconnected = true
          setOperation((latest) => ({
            phase: 'disconnected',
            mode,
            jobId,
            run: latest.phase === 'waiting' ? latest.run : null,
            cancel: latest.phase === 'waiting' ? latest.cancel : 'none',
          }))
          if (!session.stopped && (session.waitingForVisibility || session.failures >= MAX_COMMUTE_POLL_FAILURES)) {
            session.failures = 0
            session.waitingForVisibility = false
            void pollOnce(session)
          }
          setBusyState(false)
          return
        }
        stopPolling()
        fail(kind)
      }
    },
    [beginPolling, pollOnce, setBusyState, stopPolling],
  )

  const cancel = useCallback(async () => {
    // Only a run identified by progress polling can be cancelled; before that the button is disabled.
    const runId = poll.current?.runId ?? null
    if (!runId) return
    const mine = token.current
    const setCancel = (value: CancelState) =>
      setOperation((current) =>
        current.phase === 'waiting' || current.phase === 'disconnected' || current.phase === 'recovered' ? { ...current, cancel: value } : current,
      )
    setCancel('requesting')
    try {
      await cancelCommuteRun(runId)
      if (mine === token.current) setCancel('requested')
    } catch (error) {
      if (mine !== token.current) return
      if (error instanceof ApiError && (error.status === 409 || error.status === 404)) setCancel('finished')
      else if (!(error instanceof ApiError && error.status === 401)) setCancel('failed')
    }
  }, [])

  const resumePolling = useCallback(() => {
    const session = poll.current
    if (!session || session.stopped) return
    session.failures = 0
    setOperation((current) => (current.phase === 'waiting' ? { ...current, pollPaused: false } : current))
    void pollOnce(session)
  }, [pollOnce])

  const dismiss = useCallback(() => {
    setOperation((current) => (current.phase === 'finished' || current.phase === 'failed' || current.phase === 'invalidated' ? { phase: 'idle' } : current))
  }, [])

  // Settings summary for the Recommendations page, and a run already active on arrival.
  useEffect(() => {
    const mine = token.current
    if (loadSettings) {
      getCommuteSettings().then(
        (value) => {
          if (mine !== token.current) return
          setSettings({ status: 'ready', settings: toSummary(value) })
        },
        (error) => {
          if (mine !== token.current) return
          if (error instanceof ApiError && error.status === 404) setSettings({ status: 'none' })
          else if (!(error instanceof ApiError && error.status === 401)) setSettings({ status: 'error' })
        },
      )
    }
    if (recover) {
      getLatestCommuteRun().then(
        (run) => {
          if (mine !== token.current || busyRef.current || !isActiveRun(run)) return
          setOperation({ phase: 'recovered', run, cancel: 'none' })
          beginPolling(run.id, null)
        },
        () => {
          // 404 means no runs yet; other failures only hide the recovery notice.
        },
      )
    }
  }, [loadSettings, recover, beginPolling])

  // When the tab becomes visible again: resume a paused poll, and drop estimates whose
  // settings were changed or deleted in another tab.
  useEffect(() => {
    const onVisibility = () => {
      if (document.hidden) return
      const session = poll.current
      if (session && session.waitingForVisibility && !session.stopped) {
        session.waitingForVisibility = false
        void pollOnce(session)
      }
      const known = version.current
      if (known === null || (resultCount.current === 0 && !busyRef.current)) return
      const mine = token.current
      getCommuteSettings().then(
        (value) => {
          if (mine !== token.current) return
          setSettings({ status: 'ready', settings: toSummary(value) })
          if (!value.isEnabled || value.version !== known) invalidate({ phase: 'invalidated' })
        },
        (error) => {
          if (mine !== token.current) return
          if (error instanceof ApiError && error.status === 404) {
            setSettings({ status: 'none' })
            invalidate({ phase: 'invalidated' })
          }
        },
      )
    }
    document.addEventListener('visibilitychange', onVisibility)
    return () => document.removeEventListener('visibilitychange', onVisibility)
  }, [invalidate, pollOnce])

  const claimPreview = useCallback(() => {
    if (busyRef.current) return null
    setBusyState(true)
    let released = false
    const claimed = token.current
    return () => {
      if (released) return
      released = true
      // An invalidation since the claim already reset the page's busy state.
      if (claimed === token.current) setBusyState(false)
    }
  }, [setBusyState])
  const markPreviewDisabled = useCallback(() => setPreviewDisabled(true), [])

  const value = useMemo<CommuteScopeValue>(
    () => ({
      settings,
      operation,
      results,
      busy,
      claimPreview,
      previewDisabled,
      markPreviewDisabled,
      calculate: (input) => void calculate(input),
      cancel: () => void cancel(),
      resumePolling,
      dismiss,
    }),
    [settings, operation, results, busy, claimPreview, previewDisabled, markPreviewDisabled, calculate, cancel, resumePolling, dismiss],
  )

  return <CommuteContext.Provider value={value}>{children}</CommuteContext.Provider>
}

/** The page's commute scope, or null where commute is not offered. */
export function useCommuteScope(): CommuteScopeValue | null {
  return useContext(CommuteContext)
}

export interface JobCommuteView {
  state: CommuteOutcomeState
  /** The outcome delivered to this view, when there is one. */
  outcome: CommuteOutcome | null
  /** A single-job calculation for this job is in progress here. */
  calculating: boolean
}

/** What to show for one job: an outcome delivered here wins over the server's operational state. */
export function jobCommuteView(scope: CommuteScopeValue, jobId: string, serverState: CommuteJobState | undefined): JobCommuteView {
  const op = scope.operation
  const calculating = (op.phase === 'preparing' || op.phase === 'waiting') && op.mode === 'Single' && op.jobId === jobId
  const result = scope.results.get(jobId)
  if (result) {
    const outcome = result.outcome
    // Available without usable measurements is never shown as an estimate.
    const state = outcome.state === 'Available' && !(outcome.estimate && outcome.estimate.seconds > 0 && outcome.estimate.meters > 0) ? 'Unavailable' : outcome.state
    return { state, outcome, calculating }
  }
  // Available only exists on the initiating POST; anything else from a GET is operational.
  const state: CommuteOutcomeState = serverState && serverState !== ('Available' as string) ? serverState : 'NotCalculated'
  return { state, outcome: null, calculating }
}
