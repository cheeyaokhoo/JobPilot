import { describe, expect, it } from 'vitest'
import { interviewInputFrom, toInterviewInput, validateInterview } from './components/InterviewDialog'
import { validateNotes } from './components/NotesEditor'
import { isoToLocalInput, localInputToOffsetIso } from './datetime'
import { parseMyJobsQuery, toMyJobsApiSearch, toMyJobsParams, withFilters, withView } from './query'
import { interview } from '../test/personalFixtures'

const parse = (search: string) => parseMyJobsQuery(new URLSearchParams(search))

describe('My Jobs URL state', () => {
  it('defaults to all jobs, recently updated, page 1 of 20, sending no query keys', () => {
    const query = parse('')
    expect(query).toEqual({ view: 'all', q: '', applicationStatus: '', interviewStatus: '', sort: 'updated', page: 1, pageSize: 20 })
    expect(toMyJobsParams(query).toString()).toBe('')
    expect(toMyJobsApiSearch(query)).toBe('')
  })

  it('uses each view’s natural sort and always sends it to the API', () => {
    expect(toMyJobsApiSearch(parse('view=saved'))).toBe('view=saved&sort=saved')
    expect(toMyJobsApiSearch(parse('view=ignored'))).toBe('view=ignored&sort=ignored')
    expect(toMyJobsApiSearch(parse('view=applications'))).toBe('view=applications&sort=statusChanged')
    expect(toMyJobsApiSearch(parse('view=interviews'))).toBe('view=interviews&sort=interview')
    // The page URL leaves the view default out.
    expect(toMyJobsParams(parse('view=saved')).toString()).toBe('view=saved')
  })

  it('restores filters, sort and paging from the URL', () => {
    const query = parse('view=applications&q=C%23&applicationStatus=Offered&interviewStatus=Scheduled&sort=applied&page=3&pageSize=50')
    expect(query).toMatchObject({ view: 'applications', q: 'C#', applicationStatus: 'Offered', interviewStatus: 'Scheduled', sort: 'applied', page: 3, pageSize: 50 })
    expect(toMyJobsApiSearch(query)).toBe(
      'view=applications&q=C%23&applicationStatus=Offered&interviewStatus=Scheduled&page=3&pageSize=50&sort=applied',
    )
  })

  it('ignores unknown or invalid values instead of sending a bad request', () => {
    const query = parse('view=kanban&applicationStatus=Hired&interviewStatus=Maybe&sort=random&page=0&pageSize=500&userId=x')
    expect(query).toEqual(parse(''))
  })

  it('resets to page 1 and clears view-specific filters when the view changes', () => {
    const query = parse('view=applications&q=data&applicationStatus=Offered&page=4')
    expect(withView(query, 'saved')).toMatchObject({ view: 'saved', q: 'data', applicationStatus: '', sort: 'saved', page: 1 })
    expect(withFilters(query, { applicationStatus: 'Rejected' }).page).toBe(1)
  })
})

describe('Interview time conversion', () => {
  it('sends a local wall-clock time with the browser’s own offset, not as UTC', () => {
    const iso = localInputToOffsetIso('2027-01-12T10:00')!
    expect(iso).toMatch(/^2027-01-12T10:00:00[+-]\d{2}:\d{2}$/)
    expect(new Date(iso).getTime()).toBe(new Date(2027, 0, 12, 10, 0).getTime())
    const minutes = -new Date(2027, 0, 12, 10, 0).getTimezoneOffset()
    const sign = minutes >= 0 ? '+' : '-'
    const hh = String(Math.trunc(Math.abs(minutes) / 60)).padStart(2, '0')
    const mm = String(Math.abs(minutes) % 60).padStart(2, '0')
    expect(iso.endsWith(`${sign}${hh}:${mm}`)).toBe(true)
  })

  it('shows an API instant in local time and converts it back to the same instant', () => {
    const local = isoToLocalInput('2027-01-12T02:00:00Z')
    expect(local).toMatch(/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/)
    expect(new Date(localInputToOffsetIso(local)!).toISOString()).toBe('2027-01-12T02:00:00.000Z')
  })

  it('rejects empty and malformed local values', () => {
    expect(localInputToOffsetIso('')).toBeNull()
    expect(localInputToOffsetIso('2027-02-30T10:00')).toBeNull()
    expect(localInputToOffsetIso('2027-01-12T10:60')).toBeNull()
    expect(localInputToOffsetIso('12/01/2027 10:00')).toBeNull()
  })

  it('validates interview drafts and turns blank optional text into null', () => {
    const draft = { scheduledAt: '2026-01-05T09:30', interviewType: 'Phone' as const, status: 'Completed' as const, location: '  ', notes: 'Line 1\nLine 2' }
    expect(validateInterview(draft)).toEqual({})
    const input = toInterviewInput(draft)
    expect(input).toMatchObject({ interviewType: 'Phone', status: 'Completed', locationOrMeetingLink: null, notes: 'Line 1\nLine 2' })
    expect(validateInterview({ ...draft, scheduledAt: '' }).scheduledAt).toBeTruthy()
    expect(validateInterview({ ...draft, location: 'x'.repeat(2001) }).location).toBeTruthy()
    expect(validateInterview({ ...draft, notes: 'x'.repeat(10001) }).notes).toBeTruthy()
  })

  it('keeps every other field when only the status of a round changes', () => {
    expect(interviewInputFrom(interview(), { status: 'Cancelled' })).toEqual({
      scheduledAt: '2027-01-12T02:00:00Z',
      interviewType: 'Video',
      locationOrMeetingLink: 'https://meet.example.test/abc',
      notes: 'Round 1\nBring portfolio',
      status: 'Cancelled',
    })
  })
})

describe('Note validation', () => {
  it('allows up to 10,000 characters and rejects more or a NUL character', () => {
    expect(validateNotes('x'.repeat(10000))).toBeNull()
    expect(validateNotes('x'.repeat(10001))).toMatch(/at most 10,000/)
    expect(validateNotes('a\0b')).toBeTruthy()
  })
})
