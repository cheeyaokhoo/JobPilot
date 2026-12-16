import { useEffect, useState } from 'react'

export type RequestState<T> =
  | { status: 'idle' }
  | { status: 'loading'; previous: T | null }
  | { status: 'error'; error: unknown; previous: T | null }
  | { status: 'success'; data: T }

/**
 * Runs `load` whenever `key` changes (null = no request) and ignores responses
 * that arrive after the key has changed again. While a new key loads, the last
 * successful data is kept in `previous` so the screen does not blank out.
 * `retry` re-runs the current key.
 */
export function useRequest<T>(key: string | null, load: (key: string) => Promise<T>) {
  const [state, setState] = useState<RequestState<T>>({ status: 'idle' })
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    if (key === null) {
      setState({ status: 'idle' })
      return
    }
    let active = true
    setState((current) => ({ status: 'loading', previous: lastData(current) }))
    load(key).then(
      (data) => {
        if (active) setState({ status: 'success', data })
      },
      (error: unknown) => {
        if (active) setState((current) => ({ status: 'error', error, previous: lastData(current) }))
      },
    )
    return () => {
      active = false
    }
    // `load` is a stable module-level function at every call site, so it is not a dependency.
  }, [key, attempt])

  return { state, retry: () => setAttempt((value) => value + 1) }
}

function lastData<T>(state: RequestState<T>): T | null {
  if (state.status === 'success') return state.data
  if (state.status === 'loading' || state.status === 'error') return state.previous
  return null
}
