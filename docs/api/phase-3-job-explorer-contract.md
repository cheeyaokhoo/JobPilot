# Job Explorer integration guide for Claude

Use GET with credentials included and the existing JobPilot.Auth HTTP-only cookie for User or Admin. No profile required. GET needs no CSRF header. Continue obtaining /api/v1/security/csrf-token and sending X-XSRF-TOKEN on writes including login. See Development /openapi/v1.json. JSON keys are camelCase, enum strings use the existing PascalCase convention. All instants are UTC ISO 8601 with Z.

## GET /api/v1/jobs

Phase 4B adds includeIgnored=true to include the current owner's ignored jobs (default false). Other filters still apply. Each item and detail.job includes the [personal state](phase-4-personal-job-management-contract.md). No shared caching. Ignored jobs remain accessible by ID.

Each optional key occurs once. Invalid or unknown inputs return 400 ValidationProblemDetails with errors keyed by field. Omit unused keys. Values within each CSV filter are OR (1–20 names, each up to 64 characters, case insensitive). Combine categories with AND.

- q, company, location are trimmed literal substrings up to 200 characters. q matches a single phrase in title, company or description. Encode C# as C%23 and C++ as C%2B%2B. No wildcard syntax. Company and location also search normalized keys.
- source CSV uses platform codes including disabled historical sources. Matching any listing retains all attribution.
- employmentType CSV FullTime, PartTime, Contract, Internship, Temporary, Freelance, Unknown (null). workArrangement CSV Unknown, OnSite, Hybrid, Remote.
- availability CSV defaults Active,Candidate. Active means fresh verification, Candidate a fresh unverified lead. Stale means aged evidence, Unknown insufficient evidence, Expired a deadline or explicit expiry, Closed explicit closure. This order is global priority.
- publishedFrom and publishedTo inclusive UTC calendar dates YYYY-MM-DD on latest known listing publication. Either excludes missing dates.
- hasApplicationUrl true or false filters on selector eligibility.
- salaryQuality CSV Reliable, Suspicious, Conflicting, Unknown, NotDisclosed. minSalary and maxSalary inclusive 0–9999999999.99 with up to two decimals, min ≤ max. Numeric overlap requires Reliable and matching salaryCurrency (MYR default, USD, SGD) and salaryPeriod (Monthly default, Annual, Hourly). A missing bound only matches when a known endpoint lies inside the requested interval. includeUndisclosedSalary=true additionally admits NotDisclosed for numeric filtering only (default false). Currency and period scope numeric comparisons and salary sorting only. No conversions.
- sort defaults latest (publishedAt descending falling back to firstDiscoveredAt). recentlyDiscovered and recentlyVerified descend by corresponding timestamp, missing last. salaryHighToLow and salaryLowToHigh compare Reliable compatible minimum or maximum if minimum missing, others last. relevance ranks title then company then description. Ties and empty relevance use latest then ascending ID.
- page positive Int32 default 1, pageSize 1–100 default 20 (offer 20 and 50). Beyond last returns empty items, hasPreviousPage means page > 1. Zero results have zero pages.

GET /api/v1/jobs?q=C%23&availability=Active,Candidate&minSalary=4000

```json
{"items":[{"id":"11111111-1111-1111-1111-111111111111","title":"C# Developer","companyName":"Example","location":null,"employmentType":"FullTime","workArrangement":"Unknown","salary":{"minimum":4000,"maximum":5000,"currency":"MYR","period":"Monthly","quality":"Reliable","originalText":"RM 4000 - 5000 monthly","reasons":[]},"availability":"Active","publishedAt":null,"firstDiscoveredAt":"2026-12-13T00:00:00Z","lastVerifiedAt":"2026-12-14T00:00:00Z","sources":["hiredly"],"hasEligibleApplicationUrl":false,"personal":{"isSaved":false,"isIgnored":false,"applicationStatus":"NotApplied","hasApplication":false}}],"pagination":{"page":1,"pageSize":20,"totalItems":1,"totalPages":1,"hasNextPage":false,"hasPreviousPage":false}}
```

Location, employmentType, publishedAt, lastVerifiedAt (latest across listings), both salary amounts, currency, period and originalText can be null. Display reasons as warning codes. Only Reliable supports numeric comparisons. Never fill missing values from other listings.

## GET /api/v1/jobs/{id}

Canonical dashed UUID, any state. Returns { job, description, listings, application } with job identical to one item above. description is nullable plain text. Render all text through React text interpolation, never innerHTML. listings is an array of { source, availability, expiresAt } with nullable UTC deadline. application is null or e.g.
```json
{"url":"https://my.hiredly.com/jobs/example","source":"hiredly","category":"RecognizedJobPlatform","availability":"Candidate","verified":false}
```
Open only this URL unchanged in a new tab with noopener noreferrer. Categories include RecognizedAts and EmployerCareer. Only Active or Candidate listings can qualify. verified describes vacancy evidence on that listing. Show Candidate as unverified. Neither structural eligibility nor verification guarantees reachability, ownership or success.

## GET /api/v1/jobs/filter-options

Returns sources (stored code/name pairs excluding the google_jobs discovery channel), employmentTypes, workArrangements, availability, salaryCurrencies, salaryPeriods, salaryQualities and sorts (stable string arrays above), defaultPageSize and maxPageSize. Detail and options accept no query keys. On 401 sign in again, allowing for an empty body from the Identity cookie handler. Expect Problem Details for 400 invalid inputs including malformed ID and 404 with code JOB_NOT_FOUND for absent detail.

### Additional sanitized examples

GET /api/v1/jobs/11111111-1111-1111-1111-111111111111

```json
{"job":{"id":"11111111-1111-1111-1111-111111111111","title":"C# Developer","companyName":"Example","location":null,"employmentType":"FullTime","workArrangement":"Unknown","salary":{"minimum":4000,"maximum":5000,"currency":"MYR","period":"Monthly","quality":"Reliable","originalText":"RM 4000 - 5000 monthly","reasons":[]},"availability":"Active","publishedAt":null,"firstDiscoveredAt":"2026-12-13T00:00:00Z","lastVerifiedAt":"2026-12-14T00:00:00Z","sources":["hiredly"],"hasEligibleApplicationUrl":false,"personal":{"isSaved":false,"isIgnored":false,"applicationStatus":"NotApplied","hasApplication":false}},"description":"Build APIs.","listings":[{"source":"hiredly","availability":"Active","expiresAt":null}],"application":null}
```

GET /api/v1/jobs/filter-options (example with one stored platform)

```json
{"sources":[{"code":"hiredly","name":"Hiredly"}],"employmentTypes":["FullTime","PartTime","Contract","Internship","Temporary","Freelance","Unknown"],"workArrangements":["Unknown","OnSite","Hybrid","Remote"],"availability":["Unknown","Candidate","Active","Stale","Closed","Expired"],"salaryCurrencies":["MYR","USD","SGD"],"salaryPeriods":["Monthly","Annual","Hourly"],"salaryQualities":["NotDisclosed","Unknown","Suspicious","Reliable","Conflicting"],"sorts":["latest","recentlyDiscovered","recentlyVerified","salaryHighToLow","salaryLowToHigh","relevance"],"defaultPageSize":20,"maxPageSize":100}
```

GET /api/v1/jobs?page=0 returns 400 with an errors entry such as `{"page":["Expected 1 to 2147483647."]}`. Use exact query key casing. Reject control characters. A salary warning code can be StructuredTextConflict, MixedCurrency, ConflictingPeriod, CrossSourceConflict, AmbiguousSalary, MissingCurrency, UnsupportedCurrency, MissingPeriod, InvalidRange, InvalidAmount, MultipleNumbers, PossibleSupplement, LegacyEvidenceIncomplete or SuspiciousMonthlyAmount.
