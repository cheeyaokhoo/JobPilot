using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery.DirectSources;

/// <summary>
/// Politeness limits for one direct source. One request at a time per domain, a randomized gap
/// between requests, a hard per-run request budget and a bounded number of transient retries.
/// </summary>
public sealed record CrawlPoliteness
{
    public const string DefaultUserAgent = "JobPilot/0.1 (personal job discovery; low-frequency)";

    public double MinimumDelaySeconds { get; init; } = 3;
    public double MaximumDelaySeconds { get; init; } = 6;
    public int MaxRequestsPerRun { get; init; } = 150;
    public int TimeoutSeconds { get; init; } = 30;
    public int MaxTransientRetries { get; init; } = 2;
    public string UserAgent { get; init; } = DefaultUserAgent;
}

/// <summary>
/// Per-run request accounting. Every HTTP request, including a retry, consumes one unit; when the
/// budget is used up the adapter stops fetching and the run ends with what it collected.
/// </summary>
public sealed class CrawlSession(string sourceCode, CrawlPoliteness politeness)
{
    public string SourceCode { get; } = sourceCode;
    public CrawlPoliteness Politeness { get; } = politeness;
    public int RequestsMade { get; private set; }
    public List<string> SitemapFailures { get; } = [];
    public int RequestBudget => Politeness.MaxRequestsPerRun;
    public bool IsExhausted => RequestsMade >= RequestBudget;

    /// <summary>Reserves one request. Throws <see cref="CrawlBudgetExhaustedException"/> when no budget is left.</summary>
    public void ReserveRequest()
    {
        if (IsExhausted) throw new CrawlBudgetExhaustedException(SourceCode, RequestBudget);
        RequestsMade++;
    }
}

/// <summary>Raised when the per-run request budget is used up. It ends fetching, not the run.</summary>
public sealed class CrawlBudgetExhaustedException(string sourceCode, int budget)
    : Exception($"The request budget of {budget} for '{sourceCode}' in this run is used up.");

/// <summary>A job page found by sitemap or list discovery, before its detail page is fetched.</summary>
public sealed record DirectSourceCandidate(string Url, string? ExternalJobId, DateTimeOffset? LastModified)
{
    public string? CardApplicationUrl { get; init; }
    public string? CanonicalUrl => JobListingNormalizer.CanonicalizeUrl(Url);
}

/// <summary>The outcome of fetching and extracting one detail page.</summary>
public sealed record DirectDetailResult
{
    public RawJobListing? Listing { get; init; }

    /// <summary>Required fields of the detail template that were present (hits) and evaluated (total).</summary>
    public int RequiredFieldHits { get; init; }
    public int RequiredFieldTotal { get; init; }

    /// <summary>True when the page no longer exists (HTTP 404/410); not a template failure.</summary>
    public bool Gone { get; init; }

    public string? FailureReason { get; init; }
}

/// <summary>
/// A source crawled directly from its own public pages. Discovery happens in two phases so the run
/// service can skip pages that were seen recently (incremental crawling) before spending requests on
/// their detail pages. Extraction is template-driven (<c>Discovery/Templates/*.json</c>).
/// </summary>
public interface IDirectJobSourceAdapter : IJobSourceAdapter
{
    CrawlPoliteness Politeness { get; }

    /// <summary>
    /// Other source codes that publish the same jobs under the same external id (Ricebowl and
    /// MauKerja share one job database). A new listing is attached to the Job of a listing with the
    /// same external id in one of these sources instead of creating a new Job.
    /// </summary>
    IReadOnlyCollection<string> SharedIdentitySourceCodes { get; }

    /// <summary>
    /// When true, an existing listing whose external id is the legacy "{id}-{slug}" form (written by
    /// the Google Jobs channel before the id format was known) is matched by the bare id and upgraded.
    /// </summary>
    bool MatchesLegacySlugExternalIds { get; }

    Task<IReadOnlyList<DirectSourceCandidate>> DiscoverCandidatesAsync(CrawlSession session, CancellationToken cancellationToken);
    Task<DirectDetailResult> FetchDetailAsync(CrawlSession session, DirectSourceCandidate candidate, CancellationToken cancellationToken);
}

/// <summary>Per-run settings of the direct-source run service.</summary>
public sealed record DirectSourceRunSettings
{
    /// <summary>A detail page whose listing was seen within this many days is not fetched again; only LastSeenAt is updated.</summary>
    public int RecentlySeenDays { get; init; } = 3;

    /// <summary>Required-field extraction rate below which the template is reported as possibly broken and nothing is written.</summary>
    public double MinimumTemplateHealthPercent { get; init; } = 80;

    /// <summary>The health rule is evaluated only after this many detail pages were extracted.</summary>
    public int MinimumPagesForHealthCheck { get; init; } = 3;
}

public sealed record DirectSourceRunResult(
    string SourceCode,
    DiscoveryRunStatus Status,
    int Candidates,
    int IncrementalSkipped,
    int DetailsFetched,
    int Created,
    int Updated,
    int Duplicates,
    int Skipped,
    int Errors,
    int Requests,
    double? TemplateHealthPercent,
    bool TemplateHealthFailed,
    string? ErrorSummary);

/// <summary>Counters of one persisted batch.</summary>
public sealed record DirectPersistResult(int Created, int Updated, int Duplicates, int Skipped, int Errors, string? ErrorSummary);

public interface IDirectSourceDiscoveryRepository
{
    Task<JobSource?> GetSourceAsync(string sourceCode, CancellationToken cancellationToken);
    Task<Guid> StartRunAsync(JobSource source, CancellationToken cancellationToken);

    /// <summary>
    /// Updates <c>LastSeenAt</c> of listings (and their Jobs) that match a candidate by external id or
    /// canonical URL and whose own detail page was fetched by a direct run at or after <paramref name="seenSince"/>. Returns the matched candidates.
    /// </summary>
    Task<IReadOnlySet<DirectSourceCandidate>> TouchRecentlySeenAsync(
        JobSource source, IReadOnlyList<DirectSourceCandidate> candidates, DateTimeOffset seenSince, CancellationToken cancellationToken);

    Task<DirectPersistResult> PersistAsync(
        JobSource source, IReadOnlyList<RawJobListing> listings, IReadOnlyCollection<string> sharedIdentitySourceCodes, bool matchLegacySlugIds, CancellationToken cancellationToken);

    Task CompleteRunAsync(Guid runId, DirectSourceRunResult result, CancellationToken cancellationToken);
}
