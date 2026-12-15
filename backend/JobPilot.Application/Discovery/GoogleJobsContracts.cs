using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

/// <summary>
/// One application option reported by Google Jobs (through SerpApi) for a single posting.
/// The link points at a real job source (JobStreet, Indeed, an agency site, ...).
/// </summary>
public sealed record GoogleJobApplicationLink
{
    public required string Url { get; init; }
    public string? ObservedUrl { get; init; }
    public bool FromSourceLink { get; init; }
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
    int? LastHourSearches,
    int? HourlyLimit = null);

public sealed record SearchBudget(int Limit, string Reason)
{
    public static SearchBudget Evaluate(SerpApiQuota? account, GoogleJobsRunSettings settings)
    {
        if (settings.QuotaStopThresholdPercent is <= 0 or > 100 || settings.MaxSearchesPerRun <= 0)
            return new(0, "Invalid SerpApi quota configuration.");
        if (account is null) return new(0, "SerpApi account quota unavailable.");
        if (account.SearchesPerMonth is not int monthly || monthly <= 0 ||
            account.PlanSearchesLeft is not int plan || plan < 0 || plan > monthly ||
            account.ThisMonthUsage is not int used || used != monthly - plan ||
            account.TotalSearchesLeft is not int total || total < 0 || total > monthly ||
            account.LastHourSearches < 0 || account.HourlyLimit <= 0 ||
            (account.HourlyLimit.HasValue && !account.LastHourSearches.HasValue))
            return new(0, "Invalid SerpApi account quota response.");

        var ceiling = (int)decimal.Floor(monthly * settings.QuotaStopThresholdPercent / 100m);
        if (used >= ceiling)
            return new(0, $"SerpApi monthly quota threshold reached ({plan} plan searches left).");
        var available = Math.Min(ceiling - used, total);
        if (account.HourlyLimit is int hourly)
            available = Math.Min(available, Math.Max(0, hourly - account.LastHourSearches!.Value));
        if (available == 0) return new(0, "SerpApi provider allowance exhausted.");
        return new(Math.Min(available, settings.MaxSearchesPerRun),
            available < settings.MaxSearchesPerRun ? "Effective quota budget reached." : "Configured search budget reached.");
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
    public SerpApiQuota? AccountSnapshot { get; internal init; }
    public int ConfiguredMonthlyQuota { get; init; } = 250;
    public decimal QuotaStopThresholdPercent { get; init; } = 80;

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

    /// <summary>Number of potentially billable attempts reserved in the most recent <see cref="DiscoverAsync"/> enumeration.</summary>
    int SearchesUsed { get; }
    string? BudgetStopReason => null;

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
