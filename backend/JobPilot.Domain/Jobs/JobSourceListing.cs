namespace JobPilot.Domain.Jobs;

public sealed class JobSourceListing
{
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public Guid JobSourceId { get; set; }
    public string? ExternalJobId { get; set; }
    public string OriginalUrl { get; set; } = "";
    public string? CanonicalUrl { get; set; }
    public required string OriginalTitle { get; set; }
    public required string OriginalCompanyName { get; set; }
    public string? OriginalLocation { get; set; }
    public string? OriginalDescription { get; set; }
    public DateTimeOffset? SourcePublishedAt { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset? LastUpdatedAt { get; set; }
    public DateTimeOffset? LastVerifiedAt { get; set; }
    public DateTimeOffset? SourceExpiresAt { get; set; }
    public JobSourceStatus SourceStatus { get; set; } = JobSourceStatus.Unknown;
    public required string ContentHash { get; set; }

    // Discovery provenance. A listing can be discovered through an aggregator (for example
    // SerpApi Google Jobs) while still belonging to its real source (JobStreet, Indeed, ...).
    public string? DiscoveryChannel { get; set; }
    public string? DiscoveryChannelJobId { get; set; }

    // Raw values kept next to the normalized ones. The normalizer parses these, but the
    // original source text is retained for display and for later re-normalization.
    public string? SourcePostedText { get; set; }
    public string? OriginalSalaryText { get; set; }
    public string? WorkplaceEvidenceJson { get; set; }
    public string? SalaryEvidenceJson { get; set; }
    public string? ApplicationUrlsJson { get; set; }

    // Detail enrichment state. DetailEnrichedAt gates the re-check interval; the hash lets a
    // later enrichment run detect that the fetched detail content changed.
    public DateTimeOffset? DetailEnrichedAt { get; set; }
    public string? DetailContentHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum JobSourceStatus { Unknown, Active, Expired, Closed, Unavailable }
