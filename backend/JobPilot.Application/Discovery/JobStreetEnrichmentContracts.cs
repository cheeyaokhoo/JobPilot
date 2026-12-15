using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public enum JobDetailFetchStatus
{
    Success,
    /// <summary>The target site or the fetch provider refused to serve the page (403/404/challenge).</summary>
    Blocked,
    RateLimited,
    NotFound,
    Failed
}

public sealed record JobDetailFetchResult(JobDetailFetchStatus Status, string? Markdown = null, string? PageTitle = null, string? Reason = null);

/// <summary>Fetches a rendered page and returns Markdown. Implementations must not log URLs with credentials.</summary>
public interface IJobDetailFetcher
{
    Task<JobDetailFetchResult> FetchAsync(string url, CancellationToken cancellationToken);
}

public sealed record JobDetailExtraction(
    string? Description,
    string? SalaryText,
    string? EmploymentType,
    string? WorkArrangement,
    string? Location,
    string? PostedText,
    DateTimeOffset? PublishedAt,
    string? Category);

/// <summary>Rule/template based extraction of detail fields from fetched Markdown (no AI inventing).</summary>
public interface IJobDetailContentExtractor
{
    JobDetailExtraction Extract(string markdown, string url, DateTimeOffset nowUtc);
}

public sealed record EnrichmentCandidate(
    Guid ListingId,
    Guid JobId,
    string Url,
    string? CurrentDescription);

public sealed record EnrichmentRunResult(
    string SourceCode,
    int Candidates,
    int Succeeded,
    int Failed,
    int Skipped,
    bool StoppedOnConsecutiveFailures,
    double SuccessRatePercent,
    DiscoveryRunStatus Status,
    string? ErrorSummary);

public interface IJobStreetEnrichmentStore
{
    Task<JobSource?> GetSourceAsync(string sourceCode, CancellationToken cancellationToken);
    Task<IReadOnlyList<EnrichmentCandidate>> GetCandidatesAsync(string sourceCode, int maximum, int minimumDescriptionLength, DateTimeOffset notEnrichedSince, CancellationToken cancellationToken);
    Task<Guid> StartRunAsync(Guid jobSourceId, CancellationToken cancellationToken);
    Task ApplyAsync(EnrichmentCandidate candidate, JobDetailExtraction extraction, string contentHash, DateTimeOffset nowUtc, CancellationToken cancellationToken);
    Task MarkAttemptAsync(Guid listingId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
    Task FinishRunAsync(Guid runId, int discovered, int updated, int errors, string? errorSummary, DiscoveryRunStatus status, CancellationToken cancellationToken);
}

/// <summary>Injectable delay so tests do not wait for the 3-6 second politeness gap.</summary>
public interface IAsyncDelay
{
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}

public sealed record JobStreetEnrichmentSettings
{
    public bool Enabled { get; init; }
    public int MaxPerRun { get; init; } = 30;
    public int MinimumDescriptionLength { get; init; } = 300;
    public int RecheckDays { get; init; } = 7;
    public int MinimumDelaySeconds { get; init; } = 3;
    public int MaximumDelaySeconds { get; init; } = 6;
    public int MaxConsecutiveFailures { get; init; } = 3;
    public double MinimumSuccessRatePercent { get; init; } = 70;
}

/// <summary>
/// Polite JobStreet detail enrichment through the DeepSeek Fetch API. DeepSeek performs the
/// outbound page request; this service enforces sequential requests, the configured gap, the
/// per-run cap and the stop-after-consecutive-failures rule.
/// </summary>
public sealed class JobStreetEnrichmentService(
    IJobStreetEnrichmentStore store,
    IJobDetailFetcher fetcher,
    IJobDetailContentExtractor extractor,
    IAsyncDelay delay,
    JobStreetEnrichmentSettings settings, DiscoveryExecution? execution = null, Scheduling.IDiscoveryRunGuard? guard = null)
{
    public const string SourceCode = "jobstreet";
    private readonly DiscoveryExecution _execution = execution ?? new();

    public async Task<EnrichmentRunResult> RunAsync(CancellationToken cancellationToken = default)
    {
        using var lease = _execution.TryEnter(SourceCode, cancellationToken);
        if (lease is null || !await _execution.CanStartAsync(SourceCode, guard, cancellationToken))
            return new(SourceCode, 0, 0, 0, 0, false, 0, DiscoveryRunStatus.Skipped, DiscoveryExecution.Busy);
        Guid? activeRun = null;
        int discovered = 0, succeeded = 0, failed = 0;
        try
        {
            if (!settings.Enabled)
                return new(SourceCode, 0, 0, 0, 0, false, 0, DiscoveryRunStatus.Skipped, "DeepSeek Fetch enrichment is disabled by configuration.");

            var source = await store.GetSourceAsync(SourceCode, cancellationToken);
            if (source is null)
                return new(SourceCode, 0, 0, 0, 0, false, 0, DiscoveryRunStatus.Skipped, "The 'jobstreet' JobSource row is missing.");

            var now = DateTimeOffset.UtcNow;
            var candidates = await store.GetCandidatesAsync(SourceCode, settings.MaxPerRun, settings.MinimumDescriptionLength, now.AddDays(-settings.RecheckDays), cancellationToken);
            var runId = await store.StartRunAsync(source.Id, cancellationToken);
            activeRun = runId;
            discovered = candidates.Count;
            if (candidates.Count == 0)
            {
                await store.FinishRunAsync(runId, 0, 0, 0, null, DiscoveryRunStatus.Succeeded, cancellationToken);
                return new(SourceCode, 0, 0, 0, 0, false, 0, DiscoveryRunStatus.Succeeded, null);
            }

            var skipped = 0;
            var consecutiveFailures = 0;
            var stoppedOnConsecutiveFailures = false;
            var failureNotes = new List<string>();

            for (var index = 0; index < candidates.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var candidate = candidates[index];
                if (index > 0)
                {
                    var min = Math.Max(0, settings.MinimumDelaySeconds);
                    var max = Math.Max(min, settings.MaximumDelaySeconds);
                    var seconds = min == max ? min : Random.Shared.Next(min, max + 1);
                    if (seconds > 0)
                        await delay.DelayAsync(TimeSpan.FromSeconds(seconds), cancellationToken);
                }

                JobDetailFetchResult fetched;
                try
                {
                    fetched = await fetcher.FetchAsync(candidate.Url, cancellationToken);
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    fetched = new JobDetailFetchResult(JobDetailFetchStatus.Failed, Reason: exception.Message);
                }

                if (fetched.Status == JobDetailFetchStatus.Success && !string.IsNullOrWhiteSpace(fetched.Markdown))
                {
                    var extraction = extractor.Extract(fetched.Markdown!, candidate.Url, DateTimeOffset.UtcNow);
                    var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes(fetched.Markdown!))).ToLowerInvariant();
                    await store.ApplyAsync(candidate, extraction, hash, DateTimeOffset.UtcNow, cancellationToken);
                    succeeded++;
                    consecutiveFailures = 0;
                }
                else
                {
                    failed++;
                    consecutiveFailures++;
                    await store.MarkAttemptAsync(candidate.ListingId, DateTimeOffset.UtcNow, cancellationToken);
                    failureNotes.Add($"{fetched.Status}: {fetched.Reason ?? "no usable content"}");
                    if (consecutiveFailures >= settings.MaxConsecutiveFailures)
                    {
                        stoppedOnConsecutiveFailures = true;
                        break;
                    }
                }

                skipped += 0;
            }

            var successRate = succeeded + failed == 0 ? 0 : succeeded * 100d / (succeeded + failed);
            var summary = failureNotes.Count == 0 ? null : string.Join("; ", failureNotes.Distinct().Take(5));
            if (stoppedOnConsecutiveFailures)
                summary = Append(summary, $"Stopped after {settings.MaxConsecutiveFailures} consecutive failed fetches.");
            if (successRate < settings.MinimumSuccessRatePercent && succeeded + failed > 0)
                summary = Append(summary, $"Success rate {successRate:0.#}% is below the configured {settings.MinimumSuccessRatePercent:0.#}% threshold; keep enrichment disabled until the fetches succeed.");

            var status = succeeded == 0 ? DiscoveryRunStatus.Failed
                : failed == 0 ? DiscoveryRunStatus.Succeeded
                : DiscoveryRunStatus.PartialFailure;
            summary = Sanitize(summary);

            await store.FinishRunAsync(runId, candidates.Count, succeeded, failed, summary, status, CancellationToken.None);
            return new(SourceCode, candidates.Count, succeeded, failed, skipped, stoppedOnConsecutiveFailures, successRate, status, summary);
        }
        catch (Exception error) when (activeRun.HasValue)
        {
            var cancelled = error is OperationCanceledException && cancellationToken.IsCancellationRequested;
            await store.FinishRunAsync(activeRun.Value, discovered, succeeded, cancelled ? failed : failed + 1,
                cancelled ? "Run cancelled." : "Enrichment failed.", cancelled ? DiscoveryRunStatus.Cancelled : DiscoveryRunStatus.Failed,
                CancellationToken.None);
            throw;
        }
    }

    private static string? Append(string? existing, string value) => string.IsNullOrWhiteSpace(existing) ? value : existing + "; " + value;

    private static string? Sanitize(string? value)
    {
        if (value is null) return null;
        var sanitized = System.Text.RegularExpressions.Regex.Replace(value, @"api_key=[^&;,\s]+", "api_key=[REDACTED]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return sanitized.Length <= 1900 ? sanitized : sanitized[..1900];
    }
}
