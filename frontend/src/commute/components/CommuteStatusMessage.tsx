import { Link } from 'react-router-dom'
import type { CommuteOutcomeState } from '../../types/commute'
import { reasonMessages, stateMessage } from '../format'

const operationalError = new Set<CommuteOutcomeState>(['BudgetExceeded', 'Unavailable'])

/**
 * Explains a commute state without an estimate, with the server's reason codes
 * translated into plain English (raw codes are never shown).
 */
export default function CommuteStatusMessage({ state, reasons }: { state: CommuteOutcomeState; reasons?: readonly string[] | null }) {
  const details = reasonMessages(reasons)
  return (
    <div className={`text-sm ${operationalError.has(state) ? 'text-amber-900' : 'text-slate-700'}`}>
      <p>
        {stateMessage[state]}
        {state === 'OriginRequired' && (
          <>
            {' '}
            <Link to="/commute-settings" className="font-medium text-indigo-700 hover:text-indigo-900">
              Open commute settings
            </Link>
          </>
        )}
      </p>
      {details.length > 0 && (
        <ul aria-label="Why" className="mt-1.5 list-disc space-y-0.5 pl-5 text-xs leading-5 text-slate-600">
          {details.map((message) => (
            <li key={message}>{message}</li>
          ))}
        </ul>
      )}
    </div>
  )
}
