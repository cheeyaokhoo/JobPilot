using JobPilot.Application.Discovery.Scheduling;
using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery.DirectSources;

/// <summary>
/// Runs one direct source once: discover candidates (sitemap or list pages), skip detail pages seen
/// within <see cref="DirectSourceRunSettings.RecentlySeenDays"/> (only LastSeenAt is updated), fetch
/// the remaining detail pages within the request budget, check template health and persist through
/// the shared Phase 2F pipeline (normalization, source identity, deduplication, status recalculation).
/// </summary>
public sealed class DirectSourceDiscoveryService(IDirectSourceDiscoveryRepository repository, DirectSourceRunSettings settings, TimeProvider? clock = null, DiscoveryExecution? execution = null)
{
    private readonly DiscoveryExecution _execution = execution ?? new();

    public async Task<DirectSourceRunResult> RunAsync(IDirectJobSourceAdapter adapter, bool ignoreSourceEnabledFlag = false, CancellationToken cancellationToken = default)
    {
        using var lease = _execution.TryEnter(adapter.SourceCode, cancellationToken);
        if (lease is null || !await _execution.CanStartAsync(adapter.SourceCode, repository as IDiscoveryRunGuard, cancellationToken))
            return Empty(adapter.SourceCode, DiscoveryRunStatus.Skipped, DiscoveryExecution.Busy);
        return await RunCoreAsync(adapter, ignoreSourceEnabledFlag, cancellationToken);
    }

    private async Task<DirectSourceRunResult> RunCoreAsync(IDirectJobSourceAdapter adapter, bool ignoreSourceEnabledFlag, CancellationToken cancellationToken)
    {
        var source = await repository.GetSourceAsync(adapter.SourceCode, cancellationToken);
        if (source is null)
            return Empty(adapter.SourceCode, DiscoveryRunStatus.Failed, $"The '{adapter.SourceCode}' JobSource row is missing; apply the latest migrations.");
        if (!source.IsEnabled && !ignoreSourceEnabledFlag)
            return Empty(adapter.SourceCode, DiscoveryRunStatus.Skipped, "The source is disabled (JobSource.IsEnabled = false).");

        var runId = await repository.StartRunAsync(source, cancellationToken);
        var session = new CrawlSession(adapter.SourceCode, adapter.Politeness);
        var tracker = new RunTracker(adapter.SourceCode);
        try
        {
            if (!adapter.IsOperational)
            {
                tracker.Status = DiscoveryRunStatus.Skipped;
                tracker.AddError(adapter.UnavailableReason ?? "The adapter is not operational.", countAsError: false);
                return await FinishAsync(runId, tracker, session, cancellationToken);
            }

            await CrawlAsync(adapter, source, session, tracker, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            tracker.Status = DiscoveryRunStatus.Cancelled;
            tracker.AddError("The run was cancelled.", countAsError: false);
            await FinishAsync(runId, tracker, session, CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            tracker.Status = DiscoveryRunStatus.Failed;
            tracker.AddError(exception.Message);
        }

        return await FinishAsync(runId, tracker, session, CancellationToken.None);
    }

    private async Task CrawlAsync(IDirectJobSourceAdapter adapter, JobSource source, CrawlSession session, RunTracker tracker, CancellationToken cancellationToken)
    {
        IReadOnlyList<DirectSourceCandidate> discovered;
        try
        {
            discovered = await adapter.DiscoverCandidatesAsync(session, cancellationToken);
        }
        catch (SourceBlockedException exception)
        {
            tracker.Status = DiscoveryRunStatus.Failed;
            tracker.AddError("Source blocked during discovery: " + exception.Message);
            return;
        }

        finally
        {
            foreach (var failure in session.SitemapFailures) tracker.AddError(failure);
        }

        var candidates = discovered
            .Where(candidate => candidate.CanonicalUrl is not null)
            .DistinctBy(candidate => candidate.CanonicalUrl, StringComparer.Ordinal)
            .ToList();
        tracker.Candidates = candidates.Count;

        var touched = await repository.TouchRecentlySeenAsync(
            source, candidates, (clock ?? TimeProvider.System).GetUtcNow().AddDays(-settings.RecentlySeenDays), cancellationToken);
        tracker.IncrementalSkipped = touched.Count;

        var listings = new List<RawJobListing>();
        var blocked = false;
        foreach (var candidate in candidates.Where(candidate => !touched.Contains(candidate)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (session.IsExhausted) break;
            DirectDetailResult detail;
            try
            {
                detail = await adapter.FetchDetailAsync(session, candidate, cancellationToken);
            }
            catch (CrawlBudgetExhaustedException)
            {
                break;
            }
            catch (SourceBlockedException exception)
            {
                blocked = true;
                tracker.AddError("Source blocked: " + exception.Message);
                break;
            }

            if (detail.Gone)
            {
                tracker.Skipped++;
                continue;
            }

            tracker.DetailsFetched++;
            tracker.RequiredHits += detail.RequiredFieldHits;
            tracker.RequiredTotal += detail.RequiredFieldTotal;
            if (detail.Listing is not null) listings.Add(detail.Listing);
            else
            {
                tracker.Skipped++;
                if (detail.FailureReason is not null) tracker.AddError(detail.FailureReason, countAsError: false);
            }

            if (tracker.DetailsFetched >= settings.MinimumPagesForHealthCheck && tracker.HealthPercent < settings.MinimumTemplateHealthPercent)
                break;
        }

        // Health is judged over every extracted detail page of this run; the early stop above only
        // saves requests once enough pages show the template no longer fits the markup.
        if (tracker.DetailsFetched > 0 && tracker.HealthPercent is { } health && health < settings.MinimumTemplateHealthPercent)
        {
            tracker.TemplateHealthFailed = true;
            tracker.Status = DiscoveryRunStatus.Failed;
            tracker.AddError($"Template may be broken: required-field extraction {health:0.#}% is below {settings.MinimumTemplateHealthPercent:0.#}%; no listings were written.");
            return;
        }

        if (listings.Count > 0)
        {
            var persisted = await repository.PersistAsync(source, listings, adapter.SharedIdentitySourceCodes, adapter.MatchesLegacySlugExternalIds, cancellationToken);
            tracker.Created += persisted.Created;
            tracker.Updated += persisted.Updated;
            tracker.Duplicates += persisted.Duplicates;
            tracker.Skipped += persisted.Skipped;
            tracker.Errors += persisted.Errors;
            if (persisted.ErrorSummary is not null) tracker.AddError(persisted.ErrorSummary, countAsError: false);
        }

        tracker.Status = blocked ? DiscoveryRunStatus.Failed
            : tracker.Errors == 0 ? DiscoveryRunStatus.Succeeded
            : session.SitemapFailures.Count > 0 || tracker.Created + tracker.Updated > 0 ? DiscoveryRunStatus.PartialFailure
            : DiscoveryRunStatus.Failed;
        if (session.IsExhausted) tracker.AddError($"Request budget of {session.RequestBudget} reached; remaining candidates wait for the next run.", countAsError: false);
    }

    private async Task<DirectSourceRunResult> FinishAsync(Guid runId, RunTracker tracker, CrawlSession session, CancellationToken cancellationToken)
    {
        var result = tracker.ToResult(session.RequestsMade);
        await repository.CompleteRunAsync(runId, result, cancellationToken);
        return result;
    }

    private static DirectSourceRunResult Empty(string code, DiscoveryRunStatus status, string reason) =>
        new(code, status, 0, 0, 0, 0, 0, 0, 0, status == DiscoveryRunStatus.Failed ? 1 : 0, 0, null, false, reason);

    private sealed class RunTracker(string sourceCode)
    {
        private readonly List<string> _messages = [];
        public DiscoveryRunStatus Status { get; set; } = DiscoveryRunStatus.Running;
        public int Candidates { get; set; }
        public int IncrementalSkipped { get; set; }
        public int DetailsFetched { get; set; }
        public int Created { get; set; }
        public int Updated { get; set; }
        public int Duplicates { get; set; }
        public int Skipped { get; set; }
        public int Errors { get; set; }
        public int RequiredHits { get; set; }
        public int RequiredTotal { get; set; }
        public bool TemplateHealthFailed { get; set; }
        public double? HealthPercent => RequiredTotal == 0 ? null : 100d * RequiredHits / RequiredTotal;

        public void AddError(string message, bool countAsError = true)
        {
            if (countAsError) Errors++;
            if (_messages.Count < 20 && !_messages.Contains(message)) _messages.Add(message);
        }

        public DirectSourceRunResult ToResult(int requests)
        {
            var summary = _messages.Count == 0 ? null : string.Join("; ", _messages);
            if (summary is { Length: > 1900 }) summary = summary[..1900];
            return new(sourceCode, Status == DiscoveryRunStatus.Running ? DiscoveryRunStatus.Failed : Status, Candidates, IncrementalSkipped,
                DetailsFetched, Created, Updated, Duplicates, Skipped, Errors, requests, HealthPercent, TemplateHealthFailed, summary);
        }
    }
}
