using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public sealed record RawJobListing
{
    public required string Title { get; init; }
    public required string CompanyName { get; init; }
    public string? ExternalJobId { get; init; }
    public string? Url { get; init; }
    public string? Location { get; init; }
    public string? DescriptionHtml { get; init; }
    public string? SalaryText { get; init; }
    public string? EmploymentType { get; init; }
    public string? WorkArrangement { get; init; }
    public string? ExperienceLevel { get; init; }
    public string? Category { get; init; }
    public string? SourceStatus { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
}

public sealed record NormalizedJobListing
{
    public required string OriginalTitle { get; init; }
    public required string Title { get; init; }
    public required string NormalizedTitle { get; init; }
    public required string OriginalCompanyName { get; init; }
    public required string CompanyName { get; init; }
    public required string NormalizedCompanyName { get; init; }
    public string? Location { get; init; }
    public string? NormalizedLocation { get; init; }
    public string? Description { get; init; }
    public string? NormalizedDescription { get; init; }
    public JobEmploymentType? EmploymentType { get; init; }
    public JobWorkArrangement? WorkArrangement { get; init; }
    public decimal? SalaryMin { get; init; }
    public decimal? SalaryMax { get; init; }
    public string? SalaryCurrency { get; init; }
    public JobSalaryPeriod? SalaryPeriod { get; init; }
    public string? ExperienceLevel { get; init; }
    public string? Category { get; init; }
}

public sealed record JobDiscoverySourceResult(
    string SourceCode,
    int Discovered,
    int Created,
    int Updated,
    int DuplicatesDetected,
    int Skipped,
    int Errors,
    string? ErrorSummary,
    DiscoveryRunStatus Status);

public sealed record GlobalJobDiscoverySummary(DateTimeOffset StartedAt, DateTimeOffset CompletedAt, IReadOnlyList<JobDiscoverySourceResult> Sources);

public interface IJobSourceAdapter
{
    string SourceCode { get; }
    bool IsOperational { get; }
    string? UnavailableReason { get; }
    IAsyncEnumerable<RawJobListing> DiscoverAsync(CancellationToken cancellationToken);
}

public interface IJobDiscoveryRepository
{
    Task<IReadOnlyList<JobSource>> GetEnabledSourcesAsync(CancellationToken cancellationToken);
    Task<JobDiscoverySourceResult> RunSourceAsync(JobSource source, IJobSourceAdapter adapter, CancellationToken cancellationToken);
}
