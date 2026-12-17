import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, useLocation, useNavigate } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { currentUser, json, mockFetch, never, problem, type Handler } from '../test/fetchMock'
import type { JobDetail, JobFilterOptions, JobPage, JobSummary } from '../types/jobs'
import App from './App'

const JOB_ID = '11111111-1111-1111-1111-111111111111'
const OTHER_ID = '22222222-2222-2222-2222-222222222222'

const OPTIONS: JobFilterOptions = {
  sources: [
    { code: 'hiredly', name: 'Hiredly' },
    { code: 'ricebowl', name: 'Ricebowl' },
  ],
  employmentTypes: ['FullTime', 'PartTime', 'Contract', 'Internship', 'Temporary', 'Freelance', 'Unknown'],
  workArrangements: ['Unknown', 'OnSite', 'Hybrid', 'Remote'],
  availability: ['Unknown', 'Candidate', 'Active', 'Stale', 'Closed', 'Expired'],
  salaryCurrencies: ['MYR', 'USD', 'SGD'],
  salaryPeriods: ['Monthly', 'Annual', 'Hourly'],
  salaryQualities: ['NotDisclosed', 'Unknown', 'Suspicious', 'Reliable', 'Conflicting'],
  sorts: ['latest', 'recentlyDiscovered', 'recentlyVerified', 'salaryHighToLow', 'salaryLowToHigh', 'relevance'],
  defaultPageSize: 20,
  maxPageSize: 100,
}

function job(overrides: Partial<JobSummary> = {}): JobSummary {
  return {
    id: JOB_ID,
    title: 'C# Developer',
    companyName: 'Example Sdn Bhd',
    location: 'Kuala Lumpur',
    employmentType: 'FullTime',
    workArrangement: 'Hybrid',
    salary: {
      minimum: 4000,
      maximum: 5000,
      currency: 'MYR',
      period: 'Monthly',
      quality: 'Reliable',
      originalText: 'RM 4000 - 5000 monthly',
      reasons: [],
    },
    availability: 'Active',
    publishedAt: '2026-12-12T00:00:00Z',
    firstDiscoveredAt: '2026-12-13T00:00:00Z',
    lastVerifiedAt: '2026-12-14T00:00:00Z',
    sources: ['hiredly'],
    hasEligibleApplicationUrl: true,
    // Phase 4 contract default without a personal relationship.
    personal: { isSaved: false, isIgnored: false, applicationStatus: 'NotApplied', hasApplication: false },
    ...overrides,
  }
}

function page(items: JobSummary[], overrides: Partial<JobPage['pagination']> = {}): JobPage {
  return {
    items,
    pagination: {
      page: 1,
      pageSize: 20,
      totalItems: items.length,
      totalPages: items.length > 0 ? 1 : 0,
      hasNextPage: false,
      hasPreviousPage: false,
      ...overrides,
    },
  }
}

function detail(overrides: Partial<JobDetail> = {}): JobDetail {
  return {
    job: job(),
    description: 'Build APIs.\n<script>alert(1)</script>',
    listings: [
      { source: 'hiredly', availability: 'Active', expiresAt: '2026-12-31T00:00:00Z' },
      { source: 'ricebowl', availability: 'Candidate', expiresAt: null },
    ],
    application: {
      url: 'https://my.hiredly.com/jobs/example?ref=a&b=c',
      source: 'hiredly',
      category: 'RecognizedJobPlatform',
      availability: 'Active',
      verified: true,
    },
    ...overrides,
  }
}

const DEFAULT_LIST = 'GET /api/v1/jobs'
const OPTIONS_ROUTE = 'GET /api/v1/jobs/filter-options'
const DETAIL_ROUTE = `GET /api/v1/jobs/${JOB_ID}`

function routes(overrides: Record<string, Handler | Handler[]> = {}) {
  return mockFetch({
    'GET /api/v1/auth/me': () => json(200, currentUser),
    [OPTIONS_ROUTE]: () => json(200, OPTIONS),
    [DEFAULT_LIST]: () => json(200, page([job(), job({ id: OTHER_ID, title: 'Data Analyst', availability: 'Candidate' })])),
    ...overrides,
  })
}

let lastLocation = ''
function LocationProbe() {
  const location = useLocation()
  lastLocation = `${location.pathname}${location.search}`
  return null
}

function renderAt(path: string) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <App />
      <LocationProbe />
    </MemoryRouter>,
  )
}

const results = () => screen.getByRole('region', { name: /jobs?$/i })
const searchInput = () => screen.getByRole('searchbox', { name: 'Job title, keyword or company' })

beforeEach(() => {
  vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
})

describe('Job Explorer navigation and list', () => {
  it('is reachable from the main navigation and loads the default list without query keys', async () => {
    const api = routes({ 'GET /api/v1/search-profile': () => problem(404, { code: 'SEARCH_PROFILE_NOT_FOUND' }) })
    renderAt('/search-profile')
    fireEvent.click(await screen.findByRole('link', { name: 'Job Explorer' }))

    expect(await screen.findByRole('heading', { name: 'Job Explorer', level: 1 })).toBeTruthy()
    expect(await screen.findByRole('heading', { name: '2 jobs' })).toBeTruthy()
    expect(screen.getByText('C# Developer')).toBeTruthy()
    expect(screen.getAllByText('MYR 4,000 – 5,000 / month')).toHaveLength(2)
    expect(within(results()).getByText('Unverified')).toBeTruthy()

    const listCalls = api.callsTo('GET', '/api/v1/jobs')
    expect(listCalls).toHaveLength(1)
    expect(listCalls[0].credentials).toBe('include')
    // Read-only requests never ask for or send a CSRF token.
    expect(api.callsTo('GET', '/api/v1/security/csrf-token')).toHaveLength(0)
    expect(listCalls[0].headers['X-XSRF-TOKEN']).toBeUndefined()
  })

  it('does not use the search profile', async () => {
    const api = routes()
    renderAt('/jobs')
    await screen.findByText('C# Developer')
    expect(api.callsTo('GET', '/api/v1/search-profile')).toHaveLength(0)
  })

  it('shows an empty state and clears filters', async () => {
    routes({
      'GET /api/v1/jobs?source=ricebowl': () => json(200, page([])),
    })
    renderAt('/jobs?source=ricebowl')
    expect(await screen.findByText('No jobs match your search')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Clear all filters' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs'))
    expect(await screen.findByText('C# Developer')).toBeTruthy()
  })

  it('offers the last page when the requested page is beyond it', async () => {
    routes({
      'GET /api/v1/jobs?page=9': () => json(200, page([], { page: 9, totalItems: 25, totalPages: 2, hasPreviousPage: true })),
      'GET /api/v1/jobs?page=2': () => json(200, page([job()], { page: 2, totalItems: 25, totalPages: 2, hasPreviousPage: true })),
    })
    renderAt('/jobs?page=9')
    fireEvent.click(await screen.findByRole('button', { name: 'Go to page 2' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?page=2'))
  })
})

describe('Job Explorer search', () => {
  it('sends the search only on submit, with technical characters encoded', async () => {
    const api = routes({
      'GET /api/v1/jobs?q=C%23&location=Kuala+Lumpur': () => json(200, page([job()])),
      'GET /api/v1/jobs?q=C%2B%2B&location=Kuala+Lumpur': () => json(200, page([])),
    })
    renderAt('/jobs')
    await screen.findByText('Data Analyst')

    fireEvent.change(searchInput(), { target: { value: 'C#' } })
    fireEvent.change(screen.getByRole('searchbox', { name: 'Location' }), { target: { value: ' Kuala Lumpur ' } })
    expect(api.calls.filter((call) => call.path.startsWith('/api/v1/jobs?'))).toHaveLength(0)

    fireEvent.submit(screen.getByRole('search', { name: 'Jobs' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?q=C%23&location=Kuala+Lumpur'))
    expect(await screen.findByText('1 job')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Remove filter: “C#”' })).toBeTruthy()

    fireEvent.change(searchInput(), { target: { value: 'C++' } })
    fireEvent.click(screen.getByRole('button', { name: 'Search' }))
    expect(await screen.findByText('No jobs match your search')).toBeTruthy()
  })

  it('returns to page 1 when the search changes', async () => {
    routes({
      'GET /api/v1/jobs?page=3': () => json(200, page([job()], { page: 3, totalItems: 41, totalPages: 3, hasPreviousPage: true })),
      'GET /api/v1/jobs?q=.NET': () => json(200, page([job()])),
    })
    renderAt('/jobs?page=3')
    await screen.findByText('C# Developer')
    fireEvent.change(searchInput(), { target: { value: '.NET' } })
    fireEvent.submit(screen.getByRole('search', { name: 'Jobs' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?q=.NET'))
  })
})

describe('Job Explorer filters', () => {
  it('applies quick filters with OR inside a category and removes them individually', async () => {
    routes({
      'GET /api/v1/jobs?employmentType=FullTime': () => json(200, page([job()])),
      'GET /api/v1/jobs?employmentType=FullTime%2CContract': () => json(200, page([job()])),
      'GET /api/v1/jobs?employmentType=FullTime%2CContract&source=ricebowl': () => json(200, page([])),
      'GET /api/v1/jobs?employmentType=Contract&source=ricebowl': () => json(200, page([])),
    })
    renderAt('/jobs')
    await screen.findByText('Data Analyst')

    fireEvent.click(screen.getByRole('button', { name: 'Job type' }))
    const panel = screen.getByRole('group', { name: 'Job type' })
    fireEvent.click(within(panel).getByRole('checkbox', { name: 'Full-time' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?employmentType=FullTime'))
    fireEvent.click(within(screen.getByRole('group', { name: 'Job type' })).getByRole('checkbox', { name: 'Contract' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?employmentType=FullTime%2CContract'))

    fireEvent.click(screen.getByRole('button', { name: /^Source/ }))
    fireEvent.click(within(screen.getByRole('group', { name: 'Source' })).getByRole('checkbox', { name: 'Ricebowl' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?employmentType=FullTime%2CContract&source=ricebowl'))

    fireEvent.click(screen.getByRole('button', { name: 'Remove filter: Full-time' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?employmentType=Contract&source=ricebowl'))

    fireEvent.click(screen.getByRole('button', { name: 'Clear all' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs'))
  })

  it('validates the salary range before sending it', async () => {
    const api = routes({
      'GET /api/v1/jobs?minSalary=4000&maxSalary=6000&includeUndisclosedSalary=true': () => json(200, page([job()])),
    })
    renderAt('/jobs')
    await screen.findByText('Data Analyst')

    fireEvent.click(screen.getByRole('button', { name: 'Salary' }))
    fireEvent.change(screen.getByRole('textbox', { name: 'Minimum' }), { target: { value: '6000' } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Maximum' }), { target: { value: '4000' } })
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }))
    expect(await screen.findByText(/Maximum must be at least the minimum/)).toBeTruthy()
    expect(api.calls.filter((call) => call.path.includes('minSalary'))).toHaveLength(0)

    fireEvent.change(screen.getByRole('textbox', { name: 'Minimum' }), { target: { value: '4000' } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Maximum' }), { target: { value: '6000' } })
    fireEvent.click(screen.getByRole('checkbox', { name: /Include jobs with undisclosed salary/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?minSalary=4000&maxSalary=6000&includeUndisclosedSalary=true'))
    expect(await screen.findByRole('button', { name: 'Remove filter: MYR 4,000 – 6,000 / month (incl. undisclosed)' })).toBeTruthy()
  })

  it('applies advanced filters from the drawer together', async () => {
    const api = routes({
      'GET /api/v1/jobs?company=Acme&availability=Active%2CStale&publishedFrom=2026-12-01&hasApplicationUrl=true&salaryQuality=Reliable':
        () => json(200, page([job()])),
    })
    renderAt('/jobs')
    await screen.findByText('Data Analyst')

    fireEvent.click(screen.getByRole('button', { name: 'All filters' }))
    const drawer = screen.getByRole('dialog', { name: 'All filters' })
    fireEvent.change(within(drawer).getByRole('textbox', { name: 'Company name contains' }), { target: { value: ' Acme ' } })
    const availability = within(drawer).getByRole('group', { name: 'Availability' })
    fireEvent.click(within(availability).getByRole('checkbox', { name: /^Unverified/ }))
    fireEvent.click(within(availability).getByRole('checkbox', { name: /^Stale/ }))
    fireEvent.change(within(drawer).getByLabelText('From'), { target: { value: '2026-12-01' } })
    fireEvent.change(within(drawer).getByRole('combobox', { name: 'Application link' }), { target: { value: 'true' } })
    fireEvent.click(within(drawer).getByRole('checkbox', { name: 'Reliable' }))
    // Nothing is sent until the draft is applied.
    expect(api.calls.filter((call) => call.path.includes('company='))).toHaveLength(0)

    fireEvent.click(within(drawer).getByRole('button', { name: 'Show results' }))
    await waitFor(() =>
      expect(lastLocation).toBe(
        '/jobs?company=Acme&availability=Active%2CStale&publishedFrom=2026-12-01&hasApplicationUrl=true&salaryQuality=Reliable',
      ),
    )
    expect(screen.queryByRole('dialog', { name: 'All filters' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Remove filter: Status: Stale' })).toBeTruthy()
  })

  it('changes sort and page size from page 1', async () => {
    routes({
      'GET /api/v1/jobs?sort=salaryHighToLow&page=2': () => json(200, page([job()], { page: 2, totalItems: 30, totalPages: 2, hasPreviousPage: true })),
      'GET /api/v1/jobs?sort=salaryHighToLow': () => json(200, page([job()])),
      'GET /api/v1/jobs?sort=salaryHighToLow&pageSize=50': () => json(200, page([job()], { pageSize: 50 })),
    })
    renderAt('/jobs?sort=salaryHighToLow&page=2')
    await screen.findByText('C# Developer')
    expect(screen.getByText(/Ranked by reliable MYR monthly salaries/)).toBeTruthy()
    fireEvent.change(screen.getByRole('combobox', { name: 'Jobs per page' }), { target: { value: '50' } })
    await waitFor(() => expect(lastLocation).toBe('/jobs?sort=salaryHighToLow&pageSize=50'))
  })

  it('paginates', async () => {
    routes({
      [DEFAULT_LIST]: () => json(200, page([job()], { totalItems: 45, totalPages: 3, hasNextPage: true })),
      'GET /api/v1/jobs?page=2': () => json(200, page([job({ id: OTHER_ID, title: 'Page Two Job' })], { page: 2, totalItems: 45, totalPages: 3, hasNextPage: true, hasPreviousPage: true })),
    })
    renderAt('/jobs')
    await screen.findByText('Showing 1–1')
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Page Two Job')).toBeTruthy()
    expect(lastLocation).toBe('/jobs?page=2')
    expect(screen.getByRole('button', { name: 'Page 2' }).getAttribute('aria-current')).toBe('page')
  })
})

describe('Job Explorer details', () => {
  it('restores mobile scroll again after browser Back and Forward', async () => {
    function HistoryControls() {
      const navigate = useNavigate()
      return <><button onClick={() => navigate(-1)}>Browser back</button><button onClick={() => navigate(1)}>Forward</button></>
    }
    routes({ [DETAIL_ROUTE]: () => json(200, detail()) })
    vi.spyOn(window, 'scrollY', 'get').mockReturnValue(1748)
    render(<MemoryRouter initialEntries={['/jobs']}><App /><HistoryControls /></MemoryRouter>)
    fireEvent.click(await screen.findByRole('link', { name: /C# Developer/ }))
    await screen.findByText('Back to results')
    fireEvent.click(screen.getByText('Browser back'))
    await waitFor(() => expect(window.scrollTo).toHaveBeenLastCalledWith({ top: 1748 }))
    fireEvent.click(screen.getByText('Forward'))
    await waitFor(() => expect(window.scrollTo).toHaveBeenLastCalledWith({ top: 0 }))
    fireEvent.click(await screen.findByText('Back to results'))
    await waitFor(() => expect(window.scrollTo).toHaveBeenLastCalledWith({ top: 1748 }))
  })

  it.each(['filter-options', '.', '..', 'not-a-guid'])('rejects invalid detail path %s', async (id) => {
    routes()
    renderAt('/jobs?job=' + id)
    expect(await screen.findByText('This job link is not valid.')).toBeTruthy()
    expect(await screen.findByText('Data Analyst')).toBeTruthy()
  })

  it('ignores late list and detail responses after a change', async () => {
    let finishList!: (response: Response) => void
    let finishDetail!: (response: Response) => void
    const api = routes({
      [DEFAULT_LIST]: () => new Promise<Response>((resolve) => { finishList = resolve }),
      [DETAIL_ROUTE]: () => new Promise<Response>((resolve) => { finishDetail = resolve }),
      'GET /api/v1/jobs?q=new': () => json(200, page([job({ id: OTHER_ID, title: 'New job' })])),
      [`GET /api/v1/jobs/${OTHER_ID}`]: () => json(200, detail({ job: job({ id: OTHER_ID, title: 'New job' }) })),
    })
    renderAt('/jobs?job=' + JOB_ID)
    await waitFor(() => expect(finishDetail).toBeTypeOf('function'))
    fireEvent.change(searchInput(), { target: { value: 'new' } })
    fireEvent.submit(screen.getByRole('search', { name: 'Jobs' }))
    fireEvent.click(await screen.findByRole('link', { name: /New job/ }))
    const panel = within(screen.getByRole('complementary'))
    await panel.findByRole('heading', { name: 'New job' })
    await act(async () => {
      finishDetail(json(200, detail()))
      finishList(json(200, page([job()])))
    })
    expect(panel.getByRole('heading', { name: 'New job' })).toBeTruthy()
    expect(screen.getByRole('link', { name: /New job/ })).toBeTruthy()
    expect(api.callsTo('GET', '/api/v1/jobs')).toHaveLength(1)
  })

  it.each(['Unknown', 'Stale', 'Expired', 'Closed'] as const)('renders %s without an application', async (availability) => {
    routes({ [DETAIL_ROUTE]: () => json(200, detail({ job: job({ availability, hasEligibleApplicationUrl: false }), application: null })) })
    renderAt('/jobs?job=' + JOB_ID)
    const panel = within(await screen.findByRole('complementary'))
    expect(await panel.findByText(availability)).toBeTruthy()
    // No apply link, and no link that leaves JobPilot (the only links are in-app, e.g. to My Jobs).
    expect(panel.queryByRole('link', { name: /^Apply on/ })).toBeNull()
    for (const link of panel.queryAllByRole('link')) {
      expect(link.getAttribute('href')).toMatch(/^\/(?!\/)/)
      expect(link.getAttribute('target')).toBeNull()
    }
  })

  it.each(['Reliable', 'Suspicious', 'Conflicting', 'Unknown', 'NotDisclosed'] as const)('labels %s salary and unverified applications', async (quality) => {
    const salary = { ...job().salary, quality }
    if (quality === 'NotDisclosed' || quality === 'Unknown' || quality === 'Conflicting') {
      salary.minimum = salary.maximum = salary.originalText = null
    }
    routes({ [DETAIL_ROUTE]: () => json(200, detail({
      job: job({ salary, availability: 'Candidate' }),
      application: { ...detail().application!, availability: 'Candidate', verified: false },
    })) })
    renderAt('/jobs?job=' + JOB_ID)
    const panel = within(await screen.findByRole('complementary'))
    expect(await panel.findByText(/Unverified listing/)).toBeTruthy()
    expect(panel.getByText(quality === 'Unknown' ? 'Unclear' : quality === 'NotDisclosed' ? 'Not disclosed' : quality)).toBeTruthy()
  })

  it('opens details beside the list and keeps the search in the URL', async () => {
    routes({
      'GET /api/v1/jobs?q=C%23': () => json(200, page([job()])),
      [DETAIL_ROUTE]: () => json(200, detail()),
    })
    renderAt('/jobs?q=C%23')
    fireEvent.click(await screen.findByRole('link', { name: /C# Developer/ }))
    await waitFor(() => expect(lastLocation).toBe(`/jobs?q=C%23&job=${JOB_ID}`))

    const panel = screen.getByRole('complementary', { name: 'Job details' })
    expect(await within(panel).findByRole('heading', { name: 'C# Developer', level: 2 })).toBeTruthy()
    // Untrusted description text is rendered as text, never as markup.
    expect(within(panel).getByText(/<script>alert\(1\)<\/script>/)).toBeTruthy()
    expect(document.querySelector('script')).toBeNull()

    const apply = within(panel).getByRole('link', { name: /Apply on Hiredly/ })
    expect(apply.getAttribute('href')).toBe('https://my.hiredly.com/jobs/example?ref=a&b=c')
    expect(apply.getAttribute('target')).toBe('_blank')
    expect(apply.getAttribute('rel')).toBe('noopener noreferrer')
    expect(within(panel).getByText(/Job platform · Verified listing/)).toBeTruthy()
    expect(within(panel).getByText('Ricebowl')).toBeTruthy()
    expect(screen.getByRole('link', { name: /C# Developer/ }).getAttribute('aria-current')).toBe('true')

    fireEvent.click(within(panel).getByRole('button', { name: 'Back to results' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs?q=C%23'))
  })

  it('loads a job from a direct link and explains a missing application link and salary warnings', async () => {
    routes({
      [DETAIL_ROUTE]: () =>
        json(
          200,
          detail({
            application: null,
            job: job({
              availability: 'Candidate',
              salary: {
                minimum: 120,
                maximum: null,
                currency: 'MYR',
                period: 'Monthly',
                quality: 'Suspicious',
                originalText: 'RM120 monthly',
                reasons: ['SuspiciousMonthlyAmount'],
              },
            }),
          }),
        ),
    })
    renderAt(`/jobs?job=${JOB_ID}`)
    const panel = await screen.findByRole('complementary', { name: 'Job details' })
    expect(await within(panel).findByText(/No eligible application link/)).toBeTruthy()
    expect(within(panel).getByText('Unusual monthly amount')).toBeTruthy()
    expect(within(panel).getByText('A fresh lead that has not been verified yet.')).toBeTruthy()
  })

  it('reports a job that no longer exists', async () => {
    routes({ [DETAIL_ROUTE]: () => problem(404, { title: 'Job not found.', code: 'JOB_NOT_FOUND' }) })
    renderAt(`/jobs?job=${JOB_ID}`)
    expect(await screen.findByText(/This job is no longer in JobPilot/)).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull()
  })

  it('shows a loading state while details load', async () => {
    routes({ [DETAIL_ROUTE]: never })
    renderAt(`/jobs?job=${JOB_ID}`)
    expect(await screen.findByRole('status', { name: 'Loading job details' })).toBeTruthy()
  })
})

describe('Job Explorer errors', () => {
  it('shows validation errors from the API with a reset action', async () => {
    routes({
      'GET /api/v1/jobs?employmentType=Seasonal': () =>
        problem(400, { title: 'One or more validation errors occurred.', errors: { employmentType: ['Select supported options.'] } }),
    })
    renderAt('/jobs?employmentType=Seasonal')
    expect(await screen.findByText(/Some search filters are not supported/)).toBeTruthy()
    expect(screen.getByText('employmentType: Select supported options.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Reset filters' }))
    await waitFor(() => expect(lastLocation).toBe('/jobs'))
    expect(await screen.findByText('C# Developer')).toBeTruthy()
  })

  it('retries after a network failure or server error', async () => {
    routes({
      [DEFAULT_LIST]: [
        () => Promise.reject(new TypeError('Failed to fetch')),
        () => problem(500, { title: 'Server error' }),
        () => json(200, page([job()])),
      ],
    })
    renderAt('/jobs')
    expect(await screen.findByText(/Unable to reach JobPilot/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByText(/The server had a problem/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByText('C# Developer')).toBeTruthy()
  })

  it('returns to sign-in when the session has ended', async () => {
    // The Identity cookie handler may answer 401 with an empty body.
    routes({ 'GET /api/v1/jobs?q=C%23': () => new Response(null, { status: 401 }) })
    renderAt('/jobs?q=C%23')
    expect(await screen.findByRole('heading', { name: /sign in/i })).toBeTruthy()
    expect(lastLocation).toBe('/login')
  })

  it('keeps browsing when filter options fail and lets the user retry', async () => {
    routes({
      [OPTIONS_ROUTE]: [() => problem(403, { title: 'Forbidden' }), () => json(200, OPTIONS)],
    })
    renderAt('/jobs')
    expect(await screen.findByText('C# Developer')).toBeTruthy()
    expect(screen.getByText(/Your account does not have access to job listings/)).toBeTruthy()
    expect((screen.getByRole('button', { name: 'All filters' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }))
    await waitFor(() => expect((screen.getByRole('button', { name: 'All filters' }) as HTMLButtonElement).disabled).toBe(false))
  })
})
