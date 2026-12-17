import type { ReactNode } from 'react'
import { Link, useLocation } from 'react-router-dom'
import Button from '../../components/Button'
import type { DigestToday } from '../../types/digest'
import { digestReturnState } from '../navigation'

/** What the Daily Digest does, in the user's words. Shown before it is turned on. */
export const ONBOARDING_POINTS = [
  'Up to 20 jobs each weekday, ranked against your Search Profile.',
  'Prepared once each weekday from 08:00 Malaysia time. There is no Digest on Saturdays or Sundays.',
  'Newly discovered jobs come first; additional picks are earlier jobs that still match well.',
  'Jobs recommended to you in a Digest during the last 30 days are not repeated.',
  'Commute times are never calculated automatically. You choose when to calculate them.',
]

const SCHEDULE_NOTE = 'Prepared on weekdays from 08:00 Malaysia time.'

interface DigestStatusPanelProps {
  today: DigestToday
  saving: boolean
  onEnable: () => void
}

/**
 * Today's status when there is no published edition. Every message follows the server's
 * status; none claims work is running unless the server says Preparing.
 */
export default function DigestStatusPanel({ today, saving, onEnable }: DigestStatusPanelProps) {
  const location = useLocation()
  const profileLink = (
    <Link
      to="/search-profile"
      state={digestReturnState(location)}
      className="inline-flex rounded-lg bg-indigo-600 px-3.5 py-2 text-sm font-semibold text-white shadow-sm hover:bg-indigo-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-indigo-600"
    >
      Open Search Profile
    </Link>
  )

  switch (today.status) {
    case 'Disabled':
      return (
        <Panel title="Get a short list of jobs every weekday" testId="digest-onboarding">
          <ul className="mt-3 list-disc space-y-1.5 pl-5 text-sm leading-6 text-slate-700">
            {ONBOARDING_POINTS.map((point) => (
              <li key={point}>{point}</li>
            ))}
          </ul>
          <p className="mt-3 text-sm text-slate-600">
            The Digest uses your{' '}
            <Link to="/search-profile" state={digestReturnState(location)} className="font-medium text-indigo-700 hover:text-indigo-900">
              Search Profile
            </Link>
            . You can turn it off at any time; earlier Digests stay available.
          </p>
          <div className="mt-4">
            <Button variant="primary" onClick={onEnable} disabled={saving}>
              {saving ? 'Turning on…' : 'Turn on Daily Digest'}
            </Button>
          </div>
        </Panel>
      )
    case 'ProfileRequired':
      return (
        <Panel title="Your Search Profile is needed" tone="amber">
          <p className="mt-2 text-sm leading-6 text-slate-700">
            The Daily Digest is on, but it needs an enabled Search Profile with at least one role, skill or keyword. Update your
            profile and the next weekday Digest will use it.
          </p>
          <div className="mt-4">{profileLink}</div>
        </Panel>
      )
    case 'SchedulerDisabled':
      return (
        <Panel title="Digest preparation is paused" tone="amber">
          <p className="mt-2 text-sm leading-6 text-slate-700">
            Your Daily Digest is on, but scheduled preparation is currently switched off for this JobPilot server. No new Digest is
            prepared until it is switched back on. Your setting is kept, and earlier Digests remain available below.
          </p>
        </Panel>
      )
    case 'WaitingForSchedule':
      return (
        <Panel title="Today’s Digest has not been prepared yet">
          <p className="mt-2 text-sm leading-6 text-slate-700">{SCHEDULE_NOTE} Reload this page later to see it.</p>
        </Panel>
      )
    case 'Preparing':
      return (
        <Panel title="Today’s Digest is being prepared">
          <p role="status" className="mt-2 text-sm leading-6 text-slate-700">
            JobPilot is selecting and matching today’s jobs. This page checks again automatically and shows the Digest when it is
            published.
          </p>
        </Panel>
      )
    case 'Failed':
      return (
        <Panel title="Today’s Digest could not be prepared" tone="amber">
          <p className="mt-2 text-sm leading-6 text-slate-700">
            Something went wrong while preparing today’s Digest, and it is not retried from this page. Earlier Digests remain
            available below, and the next one is prepared on the next weekday.
          </p>
        </Panel>
      )
    case 'Weekend':
      return (
        <Panel title="No Digest on weekends">
          <p className="mt-2 text-sm leading-6 text-slate-700">
            The Daily Digest is prepared on weekdays only. Your next one is prepared on the next weekday from 08:00 Malaysia time.
          </p>
        </Panel>
      )
    case 'MissedWindow':
      return (
        <Panel title="No Digest today">
          <p className="mt-2 text-sm leading-6 text-slate-700">
            Today’s Digest was not prepared in time, so there is none for today. The next one is prepared on the next weekday from
            08:00 Malaysia time.
          </p>
        </Panel>
      )
    default:
      return (
        <Panel title="Today’s Digest is not available">
          <p className="mt-2 text-sm leading-6 text-slate-700">Reload this page later to check again.</p>
        </Panel>
      )
  }
}

function Panel({ title, tone = 'slate', testId, children }: { title: string; tone?: 'slate' | 'amber'; testId?: string; children: ReactNode }) {
  return (
    <section
      aria-labelledby="digest-status-heading"
      data-testid={testId ?? 'digest-status'}
      className={`rounded-2xl border p-5 shadow-sm sm:p-6 ${tone === 'amber' ? 'border-amber-200 bg-amber-50/60' : 'border-slate-200 bg-white'}`}
    >
      <h2 id="digest-status-heading" className="text-base font-semibold text-slate-900">
        {title}
      </h2>
      {children}
    </section>
  )
}
