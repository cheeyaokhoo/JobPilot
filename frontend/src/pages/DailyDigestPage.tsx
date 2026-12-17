import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, useLocation, useNavigate, useNavigationType, useSearchParams } from 'react-router-dom'
import Alert from '../components/Alert'
import AppHeader from '../components/AppHeader'
import Button from '../components/Button'
import ToggleSwitch from '../components/ToggleSwitch'
import CommuteRunPanel from '../commute/components/CommuteRunPanel'
import { CommuteScope } from '../commute/CommuteScope'
import { useCompanyReturnScroll } from '../company/navigation'
import DigestCard from '../digest/components/DigestCard'
import DigestHistory from '../digest/components/DigestHistory'
import DigestJobPanel from '../digest/components/DigestJobPanel'
import DigestStatusPanel from '../digest/components/DigestStatusPanel'
import { digestReturnState } from '../digest/navigation'
import { formatDigestDate, formatMalaysiaTime, matchingModeLabel, visibleEntries, type DigestView } from '../digest/format'
import { useDigestToday } from '../digest/useDigestToday'
import { sourceNameLookup } from '../jobs/format'
import { useIsDesktop } from '../jobs/useIsDesktop'
import { useRequest } from '../jobs/useRequest'
import { unversionedKey, usePersonalJobs, versionedKey } from '../myJobs/PersonalJobsContext'
import type { MutationFeedback } from '../myJobs/useMutation'
import { ApiError } from '../services/api'
import { getDigest, isDigestId, saveDigestSettings } from '../services/digest'
import SearchProfileStatusCard from '../searchProfile/SearchProfileStatusCard'
import { getJobFilterOptions } from '../services/jobs'
import type { DigestDetail } from '../types/digest'
import type { JobFilterOptions } from '../types/jobs'

const loadDigest = (key: string) => getDigest(unversionedKey(key))

interface DigestLocation {
  digest: string | null
  view: DigestView
  job: string | null
  history: number
}

function readLocation(params: URLSearchParams): DigestLocation {
  const digest = params.get('digest')
  const history = Number(params.get('history'))
  return {
    digest: isDigestId(digest) ? digest : null,
    view: params.get('view') === 'all' ? 'all' : 'review',
    job: params.get('job') || null,
    history: Number.isInteger(history) && history > 1 ? history : 1,
  }
}

function toSearch(next: DigestLocation): string {
  const params = new URLSearchParams()
  if (next.digest) params.set('digest', next.digest)
  if (next.view === 'all') params.set('view', 'all')
  if (next.job) params.set('job', next.job)
  if (next.history > 1) params.set('history', String(next.history))
  const search = params.toString()
  return search ? `?${search}` : ''
}

function scrollWindowTo(top: number) {
  try {
    window.scrollTo({ top })
  } catch {
    // jsdom and very old browsers.
  }
}

/**
 * Daily Digest: today's published edition (or a previous one), ranked as published.
 * Reads only; the server prepares editions on its own weekday schedule. The URL holds
 * the edition, view, selected job and history page, so Back, Forward and reload work.
 */
export default function DailyDigestPage() {
  const { version } = usePersonalJobs()
  const [params, setParams] = useSearchParams()
  const location = useLocation()
  const navigate = useNavigate()
  const isDesktop = useIsDesktop()
  const navigationType = useNavigationType()
  const here = readLocation(params)

  const today = useDigestToday(String(version))
  const historical = useRequest<DigestDetail>(here.digest ? versionedKey(here.digest, version) : null, loadDigest)
  const options = useRequest<JobFilterOptions>('options', getJobFilterOptions)
  const sourceName = useMemo(() => sourceNameLookup(options.state.status === 'success' ? options.state.data : null), [options.state])

  const todayData = today.load.status === 'ready' ? today.load.today : today.load.status === 'error' ? today.load.previous : null
  const historicalData =
    historical.state.status === 'success'
      ? historical.state.data
      : historical.state.status === 'loading' || historical.state.status === 'error'
        ? historical.state.previous?.digest.id === here.digest
          ? historical.state.previous
          : null
        : null
  const report: DigestDetail | null = here.digest ? historicalData : (todayData?.report ?? null)
  const visible = useMemo(() => (report ? visibleEntries(report.items, here.view) : []), [report, here.view])
  const selected = report && here.job ? (report.items.find((item) => item.job.id === here.job) ?? null) : null
  const selectedId = selected ? selected.job.id : null

  useCompanyReturnScroll(report !== null)

  // Settings: one PUT at a time; the next GET shows the result.
  const [saving, setSaving] = useState(false)
  const savingRef = useRef(false)
  const mounted = useRef(true)
  const [settingsError, setSettingsError] = useState<string | null>(null)
  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
    }
  }, [])

  async function saveSettings(enabled: boolean) {
    if (savingRef.current) return
    savingRef.current = true
    setSaving(true)
    setSettingsError(null)
    try {
      await saveDigestSettings(enabled)
      if (mounted.current) today.reload()
    } catch (error) {
      if (mounted.current) {
        setSettingsError(
          error instanceof ApiError && error.status === 0
            ? 'Your Daily Digest setting could not be saved because the server could not be reached.'
            : 'Your Daily Digest setting could not be saved. Please try again.',
        )
      }
    } finally {
      savingRef.current = false
      if (mounted.current) setSaving(false)
    }
  }

  function go(next: Partial<DigestLocation>, options: { replace?: boolean } = {}) {
    setParams(new URLSearchParams(toSearch({ ...here, ...next })), options)
  }

  // Opening another edition (or today) from a link starts at the top; Back and Forward do not.
  const shownDigest = useRef(here.digest)
  useEffect(() => {
    if (shownDigest.current === here.digest) return
    shownDigest.current = here.digest
    if (navigationType !== 'POP') scrollWindowTo(0)
  }, [here.digest, navigationType])

  // Mobile: opening a job shows only the detail; Back returns to the list where it was.
  const origin = useRef<{ key: string; top: number; detailKey?: string } | null>(null)
  useEffect(() => {
    if (isDesktop) return
    const entry = origin.current
    if (here.job) {
      if (entry && !entry.detailKey) entry.detailKey = location.key
      scrollWindowTo(0)
    } else if (entry?.key === location.key) {
      const frame = requestAnimationFrame(() => scrollWindowTo(entry.top))
      return () => cancelAnimationFrame(frame)
    }
  }, [here.job, isDesktop, location.key])

  function closeDetails() {
    if (!isDesktop && origin.current?.detailKey === location.key) {
      navigate(-1)
      return
    }
    origin.current = null
    go({ job: null })
  }

  // After a job leaves To Review (ignored or applied), select the next one still shown.
  const shownBefore = useRef<{ key: string; ids: string[] }>({ key: '', ids: [] })
  useEffect(() => {
    if (!report) return
    const key = `${report.digest.id}|${here.view}`
    const ids = visible.map((item) => item.job.id)
    const before = shownBefore.current.key === key ? shownBefore.current.ids : null
    shownBefore.current = { key, ids }
    if (!before || here.view !== 'review' || !here.job || ids.includes(here.job)) return
    const index = before.indexOf(here.job)
    if (index < 0) return
    const next =
      before.slice(index + 1).find((id) => ids.includes(id)) ??
      before
        .slice(0, index)
        .reverse()
        .find((id) => ids.includes(id)) ??
      null
    go({ job: next }, { replace: true })
    // Only a changed list moves the selection.
  }, [visible])

  const [announcement, setAnnouncement] = useState<MutationFeedback | null>(null)
  useEffect(() => {
    if (!announcement) return
    const timer = window.setTimeout(() => setAnnouncement(null), announcement.tone === 'success' ? 4500 : 15000)
    return () => window.clearTimeout(timer)
  }, [announcement])

  const historicalMissing =
    here.digest !== null && historical.state.status === 'error' && historical.state.error instanceof ApiError && historical.state.error.status === 404
  const isHistorical = here.digest !== null && (todayData?.report?.digest.id ?? null) !== here.digest
  const settings = todayData?.settings ?? null
  const showSettings = settings !== null && !(todayData?.status === 'Disabled' && !todayData.report)
  const headerDate = report ? report.digest.digestDate : (todayData?.date ?? null)
  const publishedAt = report ? formatMalaysiaTime(report.digest.publishedAt) : null
  const hideOnMobile = selectedId ? 'hidden lg:block' : ''
  const linkToDigest = (digestId: string) => ({
    search: toSearch({ ...here, digest: todayData?.report?.digest.id === digestId ? null : digestId, job: null }),
  })

  return (
    <CommuteScope loadSettings recover>
      <div className="min-h-screen bg-slate-50 text-slate-900">
        <AppHeader />

        <main className="mx-auto max-w-7xl px-4 pt-6 pb-12 sm:px-6">
          <div className={hideOnMobile}>
            <div className="flex flex-wrap items-start justify-between gap-4">
              <div className="min-w-0">
                <h1 className="text-2xl font-semibold tracking-tight">Daily Digest</h1>
                {headerDate && (
                  <p className="mt-1 text-sm font-medium text-slate-700" data-testid="digest-date">
                    {formatDigestDate(headerDate)}
                    {publishedAt && <span className="font-normal text-slate-500"> · published {publishedAt} Malaysia time</span>}
                  </p>
                )}
                <p className="mt-1 max-w-3xl text-sm text-slate-600">
                  Up to 20 jobs each weekday, chosen and ranked against your{' '}
                  <Link to="/search-profile" state={digestReturnState(location)} className="font-medium text-indigo-700 hover:text-indigo-900">
                    Search Profile
                  </Link>
                  . Only you can see your Digest.
                </p>
              </div>
              {showSettings && settings && (
                <div className="w-full rounded-xl border border-slate-200 bg-white px-4 py-3 shadow-sm sm:w-auto" data-testid="digest-settings">
                  <ToggleSwitch
                    id="digest-enabled"
                    label="Daily Digest"
                    checked={settings.enabled}
                    disabled={saving}
                    onChange={(value) => void saveSettings(value)}
                  />
                  <p className="mt-1 text-xs text-slate-500">Weekdays · 08:00 Malaysia time · up to 20 jobs</p>
                  {!settings.enabled && <p className="mt-1 text-xs text-slate-500">Off. Previous Digests stay available.</p>}
                </div>
              )}
            </div>
            {settingsError && (
              <div className="mt-3">
                <Alert tone="error">{settingsError}</Alert>
              </div>
            )}

            {today.load.status === 'error' && (
              <div className="mt-4 flex flex-wrap items-center gap-3">
                <div className="min-w-0 flex-1">
                  <Alert tone="error">{today.load.message}</Alert>
                </div>
                <Button onClick={today.reload}>Try again</Button>
              </div>
            )}
            {today.pollPaused && today.load.status !== 'error' && (
              <p className="mt-3 text-sm text-red-700">Automatic checking stopped after repeated errors. Use Try again to check now.</p>
            )}

            {isHistorical && (
              <div className="mt-4 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-indigo-200 bg-indigo-50 px-4 py-3" data-testid="digest-historical">
                <p className="text-sm text-indigo-900">
                  <span className="font-semibold">Previous Digest.</span> Ranking, scores and reasons are as published. Availability and
                  your tracking are current.
                </p>
                <Link
                  to={{ search: toSearch({ ...here, digest: null, job: null }) }}
                  className="rounded-lg border border-indigo-300 bg-white px-3 py-1.5 text-sm font-medium text-indigo-700 hover:bg-indigo-100"
                >
                  Back to today
                </Link>
              </div>
            )}
          </div>

          <div className="mt-5">
            {here.digest ? (
              historicalMissing ? (
                <div className="space-y-3 rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
                  <h2 className="text-base font-semibold text-slate-900">This Digest is not available</h2>
                  <p className="text-sm text-slate-600">It may belong to another account or the link may be wrong.</p>
                  <Link to={{ search: '' }} className="text-sm font-medium text-indigo-700 hover:text-indigo-900">
                    Back to today
                  </Link>
                </div>
              ) : historical.state.status === 'error' && !historicalData ? (
                <div className="space-y-2">
                  <Alert tone="error">This Digest could not be loaded.</Alert>
                  <Button onClick={historical.retry}>Try again</Button>
                </div>
              ) : null
            ) : (
              todayData &&
              !todayData.report && (
                <div className={hideOnMobile}>
                  <DigestStatusPanel today={todayData} saving={saving} onEnable={() => void saveSettings(true)} />
                </div>
              )
            )}

            {!report && ((here.digest && !historicalMissing && historical.state.status !== 'error') || (!here.digest && today.load.status === 'loading')) && (
              <div role="status" aria-label="Loading Daily Digest" className="space-y-3">
                <div className="h-20 animate-pulse rounded-2xl bg-white" />
                <div className="h-36 animate-pulse rounded-xl border border-slate-200 bg-white" />
              </div>
            )}

            {report && (
              <>
                <div className={hideOnMobile}>
                  <DigestSummary report={report} />
                  {report.items.length > 0 && (
                    <div className="mt-3">
                      <CommuteRunPanel
                        request={{ mode: 'Digest', digestId: report.digest.id }}
                        description="Calculates the morning driving time for the open jobs in this Digest, in Digest order (up to 20). Rankings do not change."
                        resultsHint="Estimates are shown on the Digest cards and job details."
                      />
                    </div>
                  )}
                </div>

                {report.items.length === 0 ? (
                  <div className={`mt-5 rounded-2xl border border-slate-200 bg-white p-5 shadow-sm ${hideOnMobile}`} data-testid="digest-empty">
                    <h2 className="text-base font-semibold text-slate-900">No jobs in this Digest</h2>
                    <p className="mt-1 text-sm leading-6 text-slate-600">
                      No new or additional jobs matched your Search Profile for this day. Nothing went wrong; the next Digest is prepared
                      on the next weekday.
                    </p>
                  </div>
                ) : (
                  <div className="mt-5 grid grid-cols-[minmax(0,1fr)] items-start gap-6 lg:grid-cols-[minmax(0,26rem)_minmax(0,1fr)] xl:grid-cols-[minmax(0,30rem)_minmax(0,1fr)]">
                    <section aria-labelledby="digest-list-heading" className={hideOnMobile}>
                      <h2 id="digest-list-heading" className="sr-only">
                        Digest jobs
                      </h2>
                      <div role="group" aria-label="Digest view" className="inline-flex rounded-lg border border-slate-300 bg-white p-0.5 shadow-sm">
                        {(
                          [
                            ['review', `To review (${report.remaining})`],
                            ['all', `All jobs (${report.items.length})`],
                          ] as const
                        ).map(([value, label]) => (
                          <button
                            key={value}
                            type="button"
                            aria-pressed={here.view === value}
                            onClick={() => go({ view: value })}
                            className={`rounded-md px-3 py-1.5 text-sm font-medium focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600 ${
                              here.view === value ? 'bg-indigo-600 text-white' : 'text-slate-700 hover:bg-slate-100'
                            }`}
                          >
                            {label}
                          </button>
                        ))}
                      </div>
                      <p className="mt-2 text-xs text-slate-500">
                        {here.view === 'review'
                          ? 'Jobs you have not ignored or marked as applied, in Digest order. Saved jobs stay here.'
                          : 'Every job in this Digest at its original rank, with its current tracking.'}
                      </p>

                      {visible.length === 0 ? (
                        <div className="mt-3 rounded-xl border border-dashed border-slate-300 bg-white px-4 py-6 text-center" data-testid="digest-all-reviewed">
                          <p className="text-sm font-medium text-slate-700">You have reviewed every job in this Digest.</p>
                          <button
                            type="button"
                            onClick={() => go({ view: 'all' })}
                            className="mt-2 text-sm font-medium text-indigo-700 hover:text-indigo-900"
                          >
                            Show all jobs
                          </button>
                        </div>
                      ) : (
                        <ul className="mt-3 space-y-3">
                          {visible.map((entry) => (
                            <DigestCard
                              key={entry.job.id}
                              entry={entry}
                              to={{ search: toSearch({ ...here, job: entry.job.id }) }}
                              selected={entry.job.id === selectedId}
                              replace={isDesktop}
                              onSelect={() => {
                                if (!isDesktop) origin.current = { key: location.key, top: window.scrollY }
                              }}
                            />
                          ))}
                        </ul>
                      )}
                    </section>

                    <aside
                      aria-label="Digest job details"
                      className={`rounded-2xl border border-slate-200 bg-white p-5 shadow-sm sm:p-6 lg:sticky lg:top-4 lg:max-h-[calc(100dvh-2rem)] lg:overflow-y-auto ${
                        selectedId ? '' : 'hidden lg:block'
                      }`}
                    >
                      {selected ? (
                        <DigestJobPanel
                          key={selected.job.id}
                          entry={selected}
                          digestId={report.digest.id}
                          digestDate={report.digest.digestDate}
                          publishedAt={report.digest.publishedAt}
                          sourceName={sourceName}
                          onBack={closeDetails}
                          onFeedback={setAnnouncement}
                        />
                      ) : (
                        <div className="flex min-h-64 flex-col items-center justify-center text-center">
                          <p className="text-sm font-medium text-slate-700">Select a job to see its details</p>
                          <p className="mt-1 max-w-xs text-sm text-slate-500">
                            You will see the current listing and apply link, your tracking, and the match details from this Digest.
                          </p>
                        </div>
                      )}
                    </aside>
                  </div>
                )}
              </>
            )}
          </div>

          {announcement && (
            <div className="pointer-events-none fixed inset-x-4 bottom-4 z-40 mx-auto max-w-md rounded-lg shadow-lg wrap-anywhere" aria-atomic="true">
              <Alert tone={announcement.tone}>
                {announcement.message}
                {announcement.details.length > 0 && <span className="block">{announcement.details.join(' ')}</span>}
              </Alert>
            </div>
          )}

          <div className={`mt-8 grid items-start gap-6 lg:grid-cols-2 ${hideOnMobile}`}>
            <DigestHistory
              page={here.history}
              currentId={report?.digest.id ?? null}
              linkTo={linkToDigest}
              onPage={(page) => go({ history: page })}
            />
            <SearchProfileStatusCard />
          </div>
        </main>
      </div>
    </CommuteScope>
  )
}

/** The server's own counts for this edition, with a plain progress bar of reviewed jobs. */
function DigestSummary({ report }: { report: DigestDetail }) {
  const { digest, reviewed, remaining } = report
  const total = reviewed + remaining
  const stats: [string, number][] = [
    ['Jobs', digest.jobCount],
    ['Newly discovered', digest.newJobCount],
    ['Additional picks', digest.additionalCount],
    ['Reviewed', reviewed],
    ['To review', remaining],
  ]
  return (
    <section aria-labelledby="digest-summary-heading" className="rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-5" data-testid="digest-summary">
      <h2 id="digest-summary-heading" className="sr-only">
        Digest summary
      </h2>
      <dl className="grid grid-cols-2 gap-3 sm:grid-cols-5">
        {stats.map(([label, value]) => (
          <div key={label}>
            <dt className="text-xs font-medium text-slate-500">{label}</dt>
            <dd className="text-xl font-semibold text-slate-900 tabular-nums">{value}</dd>
          </div>
        ))}
      </dl>
      {total > 0 && (
        <div className="mt-4">
          <div
            role="progressbar"
            aria-label="Jobs reviewed"
            aria-valuemin={0}
            aria-valuemax={total}
            aria-valuenow={reviewed}
            aria-valuetext={`${reviewed} of ${total} reviewed`}
            className="h-2 overflow-hidden rounded-full bg-slate-100"
          >
            <div className="h-full rounded-full bg-indigo-500 motion-safe:transition-[width]" style={{ width: `${(reviewed / total) * 100}%` }} />
          </div>
          <p className="mt-1.5 text-xs text-slate-500">
            {reviewed} of {total} reviewed · {matchingModeLabel[digest.matchingMode] ?? 'Matching'}
          </p>
        </div>
      )}
    </section>
  )
}
