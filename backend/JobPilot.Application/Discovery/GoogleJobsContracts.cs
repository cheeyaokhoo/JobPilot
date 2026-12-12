using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

/// <summary>
/// One application option reported by Google Jobs (through SerpApi) for a single posting.
/// The link points at a real job source (JobStreet, Indeed, an agency site, ...).
/// </summary>
public sealed record GoogleJobApplicationLink
{
    public required string Url { get; init; }
    public string? Title { get; init; }
    public required string SourceCode { get; init; }
    public string? ExternalJobId { get; init; }
}

/// <summary>
/// A single Google Jobs result as returned by SerpApi (engine=google_jobs). One record can
/// carry several application links that all describe the same underlying job.
/// </summary>
public sealed record RawGoogleJob
{
    public required string Title { get; init; }
    public required string CompanyName { get; init; }
    public string? Location { get; init; }
    public string? Description { get; init; }
    public string? SalaryText { get; init; }
    public string? EmploymentType { get; init; }
    public string? WorkArrangement { get; init; }
    public string? PostedText { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
    public string? Via { get; init; }
    public string? SourceLink { get; init; }
    public string? GoogleJobId { get; init; }
    public string? ShareLink { get; init; }
    public required IReadOnlyList<GoogleJobApplicationLink> ApplicationLinks { get; init; }
}

/// <summary>Account usage reported by the SerpApi Account API (not billed).</summary>
public sealed record SerpApiQuota(
    string? PlanName,
    int? SearchesPerMonth,
    int? PlanSearchesLeft,
    int? TotalSearchesLeft,
    int? ThisMonthUsage,
    int? LastHourSearches)
{
    /// <summary>True when the automatic run must stop because the configured share of the monthly quota is used.</summary>
    public bool IsBelowStopThreshold(int configuredMonthlyQuota, double stopThresholdPercent)
    {
        var quota = SearchesPerMonth is > 0 ? SearchesPerMonth.Value : configuredMonthlyQuota;
        if (quota <= 0) return false;
        var remaining = TotalSearchesLeft ?? PlanSearchesLeft;
        if (remaining is null) return false;
        var minimumRemaining = quota * (1 - (stopThresholdPercent / 100d));
        return remaining.Value < minimumRemaining;
    }
}

/// <summary>Settings for one Google Jobs discovery run, resolved from configuration by the host.</summary>
public sealed record GoogleJobsRunSettings
{
    public required IReadOnlyList<string> Keywords { get; init; }
    public required string Location { get; init; }
    public string Gl { get; init; } = "my";
    public string Hl { get; init; } = "en";
    public int MaxSearchesPerRun { get; init; } = 4;
    public int PagesPerKeyword { get; init; } = 1;
    public int ConfiguredMonthlyQuota { get; init; } = 250;
    public double QuotaStopThresholdPercent { get; init; } = 80;

    /// <summary>Aggregator/repost domains whose application links never become a JobSourceListing.</summary>
    public IReadOnlyList<string> ExcludedApplicationDomains { get; init; } = [];
}

public sealed record GoogleJobsChannelResult(
    string ChannelCode,
    int JobsDiscovered,
    int JobsCreated,
    int JobsUpdated,
    int DuplicatesDetected,
    int JobsSkipped,
    int Errors,
    string? ErrorSummary,
    DiscoveryRunStatus Status,
    int SearchesUsed,
    SerpApiQuota? Quota)
{
    /// <summary>Application links dropped by the excluded-domain filter in this run.</summary>
    public int ExcludedLinks { get; init; }
}

/// <summary>
/// Discovery channel adapter. Unlike <see cref="IJobSourceAdapter"/>, one run produces postings
/// that map to several real <see cref="JobSource"/> rows through their application links.
/// </summary>
public interface IGoogleJobsSourceAdapter
{
    string ChannelCode { get; }
    bool IsOperational { get; }
    string? UnavailableReason { get; }

    /// <summary>Number of billable searches issued in the most recent <see cref="DiscoverAsync"/> enumeration.</summary>
    int SearchesUsed { get; }

    Task<SerpApiQuota> GetQuotaAsync(CancellationToken cancellationToken);
    IAsyncEnumerable<RawGoogleJob> DiscoverAsync(GoogleJobsRunSettings settings, CancellationToken cancellationToken);
}

public interface IGoogleJobsDiscoveryRepository
{
    Task<JobSource?> GetChannelSourceAsync(string channelCode, CancellationToken cancellationToken);
    Task<GoogleJobsChannelResult> RunChannelAsync(JobSource channelSource, IGoogleJobsSourceAdapter adapter, GoogleJobsRunSettings settings, CancellationToken cancellationToken);
    Task<GoogleJobsChannelResult> RecordSkippedChannelRunAsync(JobSource channelSource, string reason, CancellationToken cancellationToken);
}

/// <summary>Raised when a source blocks further requests. The message is already sanitized.</summary>
public sealed class SourceBlockedException(string message) : Exception(message);
