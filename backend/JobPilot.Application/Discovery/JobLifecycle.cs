using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public enum Availability { Unknown, Candidate, Active, Stale, Closed, Expired }

public sealed record Verification(JobSourceStatus Status, DateTimeOffset At, DateTimeOffset? Deadline);

public sealed class FreshnessOverride
{
    public int? DirectDays { get; set; }
    public int? SearchDays { get; set; }
}

public sealed class LifecycleOptions
{
    public int DirectDays { get; set; } = 7;
    public int SearchDays { get; set; } = 3;
    public Dictionary<string, FreshnessOverride> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsValid() => DirectDays > 0 && SearchDays > 0 &&
        Sources.All(x => !string.IsNullOrWhiteSpace(x.Key) && x.Value is not null &&
            x.Value.DirectDays is not <= 0 && x.Value.SearchDays is not <= 0);
}

public sealed class JobLifecycle(LifecycleOptions options)
{
    public static void Apply(JobSourceListing listing, Verification? evidence)
    {
        if (evidence is null || evidence.At <= listing.LastVerifiedAt ||
            evidence.Status is not (JobSourceStatus.Active or JobSourceStatus.Expired or JobSourceStatus.Closed)) return;

        var deadline = evidence.Deadline?.ToUniversalTime();
        // A positive verification can supersede a past deadline, but omission alone
        // must not remove a still applicable future deadline.
        if (deadline is null && listing.SourceExpiresAt > evidence.At)
            deadline = listing.SourceExpiresAt;
        listing.SourceExpiresAt = deadline;
        listing.LastVerifiedAt = evidence.At.ToUniversalTime();
        listing.SourceStatus = evidence.Status == JobSourceStatus.Active && deadline <= evidence.At
            ? JobSourceStatus.Expired : evidence.Status;
    }

    public Availability Evaluate(JobSourceListing listing, string sourceCode, DateTimeOffset now)
    {
        options.Sources.TryGetValue(sourceCode, out var policy);
        if (listing.LastVerifiedAt is { } verified)
        {
            if (listing.SourceStatus == JobSourceStatus.Closed) return Availability.Closed;
            if (listing.SourceStatus == JobSourceStatus.Expired) return Availability.Expired;
            if (listing.SourceExpiresAt <= now) return Availability.Expired;
            if (listing.SourceStatus == JobSourceStatus.Active)
                return (now - verified).TotalDays >= (policy?.DirectDays ?? options.DirectDays)
                    ? Availability.Stale : Availability.Active;
        }
        if (listing.SourceExpiresAt <= now) return Availability.Expired;
        if (listing.DiscoveryChannel == "serpapi_google_jobs" && listing.LastVerifiedAt is null &&
            listing.SourceStatus is JobSourceStatus.Unknown or JobSourceStatus.Active)
            return (now - listing.LastSeenAt).TotalDays >= (policy?.SearchDays ?? options.SearchDays)
                ? Availability.Stale : Availability.Candidate;
        return Availability.Unknown;
    }

    public static Availability Rollup(IEnumerable<Availability> listings)
    {
        var states = listings.ToHashSet();
        if (states.Contains(Availability.Active)) return Availability.Active;
        if (states.Contains(Availability.Candidate)) return Availability.Candidate;
        if (states.Contains(Availability.Stale)) return Availability.Stale;
        if (states.Count == 0 || states.Contains(Availability.Unknown)) return Availability.Unknown;
        return states.Contains(Availability.Expired) ? Availability.Expired : Availability.Closed;
    }

    public static JobStatus CachedStatus(Availability state) => state switch
    {
        Availability.Active => JobStatus.Active,
        Availability.Closed => JobStatus.Closed,
        Availability.Expired => JobStatus.Expired,
        _ => JobStatus.Unknown
    };
}
