# Phase 2G.2A — SerpApi quota protection

## Audit

The former strict remaining-allowance comparison admitted 50 of 250 at 80%. A run with 51 remaining could start four requests. Missing counters could pass, configured MonthlyQuota substituted for missing account data, and total credits took precedence over plan remaining. Successful pages alone advanced the counter. Retries, failed attempts and 429 responses were invisible. Smoke continued after account failure. The old PowerShell probe searched before checking the account. Scheduled Google execution checked configuration but missed the documented database source switch.

## Account contract and budget

The saved probe-output/serpapi/round-01/account-quota.json reports searches_per_month 250, plan_searches_left 249, this_month_usage 1, total_searches_left 249, last_hour_searches 0 and account_rate_limit_per_hour 250. This single example does not establish add-on credit, rollover or unlimited-plan semantics.

SearchBudget requires a positive provider monthly limit, plan remaining in range, monthly usage equal to limit minus plan remaining, and total remaining in range. Lower total remaining independently caps attempts. Higher total credits cannot enlarge the monthly allowance. Totals above the monthly limit are unsupported. When an hourly limit is supplied, require positive limit and nonnegative last-hour usage and cap by the remaining hourly allowance. Hourly usage alone cannot establish monthly usage. Legacy MonthlyQuota is ignored. Invalid, null or duplicate counters, unsupported shapes, account errors and timeouts cannot authorize searches. Diagnostic account requests are separate.

Use decimal floor of searches_per_month × QuotaStopThresholdPercent / 100. The percentage must be positive and at most 100. Default 80 gives a ceiling of 200 and a reserve of 50 for 250. At or above the ceiling, skip. Otherwise take the minimum of positive MaxSearchesPerRun (default four), ceiling minus usage, total remaining and any hourly headroom. No assumption of a fresh month.

## Requests and reporting

The service passes its preflight snapshot only to that run. Standalone adapter enumeration checks the account itself. Before each application-level HTTP search attempt reserve one unit, including keywords, pagination and transient retries. Never refund a timeout. Never follow redirects. HTTP 429, HTTP 402 and recognized provider quota errors stop the run. No raw error payload, credential-bearing request URL or authorization header is needed in a diagnostic. SerpApi client logging is removed.

DiscoveryRun.RequestCount and SearchesUsed count attempted searches, independent of actual billing. Account checks and reporting refreshes cost no local search units. Job counters retain their original meanings. Blocked preflight is Skipped with zero attempts. Ordinary budget completion is Succeeded with a reason in ErrorSummary and no added error. Early natural completion need not have a reason. Provider failure is Failed or PartialFailure if jobs were already created or updated. Cancellation during enumeration persists Cancelled with the reserved count and propagates. Cancellation before run creation propagates without creating a search run.

## Entry points and concurrency

- --google-jobs-run is explicit manual discovery. It uses GoogleJobsDiscoveryService without scheduler enable switches. It checks fresh Running rows under the source lease.
- --discovery-run-all and the hosted scheduler share DiscoveryRunAllService, the running-row guard, scheduler source switch, GoogleJobs.Enabled, JobSource.IsEnabled and the same service. The scheduler remains off by default.
- --google-jobs-smoke uses standalone preflight and at most one attempt, without persistence. tools/probe/Invoke-SerpApiProbe.ps1 delegates to it using application credentials. It no longer exports raw fixtures or accepts OutputDir or UserSecretsId.
- --serpapi-account reads account information only.

[Phase 2G.2B](phase-2g-2b-scheduler-reliability.md) coordinates persisted runs and standalone smoke before account verification. Smoke does not require a database. The lease is local to the application host. Delayed account reporting, separate CLI processes and external consumers can still produce overlapping snapshots.

## Offline verification

SerpApiBudgetTests uses synthetic Account API responses, a fake HTTP handler and disposable SQLite. With 250 monthly, 80%, four attempts, two pages per keyword and sufficient work, remaining values 100, 55, 54, 53, 52, 51, 50, 49 and 0 produce 4, 4, 4, 3, 2, 1, 0, 0 and 0 attempts. A 429 after one persisted page leaves that job intact and records two attempts. Additional cases cover account validation, fractional thresholds, retries, cancellation, source switches, smoke and redaction. No live billing or cross-process guarantees are inferred.
