import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from 'react'
import { Outlet } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'

interface PersonalJobsContextValue {
  /** Increases after every confirmed personal-job change. Part of every personal request key. */
  version: number
  /** Call after a mutation succeeds (or may have succeeded) so every view refetches server state. */
  notifyChanged: () => void
}

const PersonalJobsContext = createContext<PersonalJobsContextValue | null>(null)

function PersonalJobsProvider({ children }: { children: ReactNode }) {
  const [version, setVersion] = useState(0)
  const notifyChanged = useCallback(() => setVersion((value) => value + 1), [])
  const value = useMemo(() => ({ version, notifyChanged }), [version, notifyChanged])
  return <PersonalJobsContext.Provider value={value}>{children}</PersonalJobsContext.Provider>
}

/**
 * Layout route for signed-in pages. The provider is keyed by the current user,
 * so signing out and in as someone else discards every personal response and
 * pending refresh from the previous account. Nothing personal is persisted.
 */
export function PersonalJobsScope() {
  const { user } = useAuth()
  return (
    <PersonalJobsProvider key={user?.id ?? 'anonymous'}>
      <Outlet />
    </PersonalJobsProvider>
  )
}

export function usePersonalJobs(): PersonalJobsContextValue {
  const context = useContext(PersonalJobsContext)
  if (!context) throw new Error('usePersonalJobs must be used within PersonalJobsScope')
  return context
}

/** Request keys carry the data version so a change refetches; loaders strip it again. */
export function versionedKey(key: string, version: number): string {
  return `${version}|${key}`
}

export function unversionedKey(key: string): string {
  return key.slice(key.indexOf('|') + 1)
}
