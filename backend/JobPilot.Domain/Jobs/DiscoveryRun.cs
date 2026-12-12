namespace JobPilot.Domain.Jobs;

public sealed class DiscoveryRun
{
    public Guid Id { get; set; }
    public Guid JobSourceId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DiscoveryRunStatus Status { get; set; } = DiscoveryRunStatus.Running;
    public int JobsDiscovered { get; set; }
    public int JobsCreated { get; set; }
    public int JobsUpdated { get; set; }
    public int DuplicatesDetected { get; set; }
    public int JobsSkipped { get; set; }
    public int ErrorCount { get; set; }
    public string? ErrorSummary { get; set; }

    // Phase 2G counters (null for runs that predate them or do not apply).
    /// <summary>HTTP requests (direct crawlers, retries included) or billable searches (Google Jobs channel).</summary>
    public int? RequestCount { get; set; }
    /// <summary>Candidates whose detail page was not fetched because the listing was seen recently; only LastSeenAt was updated.</summary>
    public int? IncrementalSkipCount { get; set; }
    /// <summary>Application links dropped by the aggregator/excluded-domain filter (Google Jobs channel).</summary>
    public int? ExcludedLinkCount { get; set; }
}

public enum DiscoveryRunStatus { Running, Succeeded, PartialFailure, Failed, Skipped, Cancelled }
