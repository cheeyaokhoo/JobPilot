import { useRequest } from '../../jobs/useRequest'
import { getCommuteJobState } from '../../services/commute'
import type { Availability } from '../../types/jobs'
import type { CommuteJobStateResponse } from '../../types/commute'
import CommuteInformation from './CommuteInformation'

const loadState = (jobId: string) => getCommuteJobState(jobId)

/**
 * My Jobs records do not carry a commute state, so it is read from
 * GET /commute/jobs/{id} (operational only, never an estimate). Single-job only.
 */
export default function MyJobCommute(props: { jobId: string; jobTitle: string; companyName: string; availability: Availability }) {
  const { state } = useRequest<CommuteJobStateResponse>(props.jobId, loadState)
  const serverState = state.status === 'success' ? state.data.state : state.status === 'error' ? 'Unavailable' : undefined
  if (state.status === 'loading' || state.status === 'idle') {
    return <div role="status" aria-label="Loading commute" className="h-20 animate-pulse rounded-xl bg-slate-100" />
  }
  return <CommuteInformation {...props} serverState={serverState} />
}
