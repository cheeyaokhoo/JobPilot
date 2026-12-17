using JobPilot.Application.Commute;
using JobPilot.Application.Explorer;
using JobPilot.Application.Matching;
using JobPilot.Application.PersonalJobs;
using JobPilot.Domain.PersonalJobs;
using System.Text.Json.Serialization;

namespace JobPilot.Application.Digests;

public sealed class DigestOptions
{
    public bool SchedulerEnabled { get; set; }
}

public readonly record struct DigestTime(DateOnly Date, TimeOnly Time)
{
    public static DigestTime At(DateTimeOffset utc)
    {
        var local = TimeZoneInfo.ConvertTime(utc, CommutePolicy.Malaysia);
        return new(DateOnly.FromDateTime(local.DateTime), TimeOnly.FromDateTime(local.DateTime));
    }

    public bool Weekend => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    public bool CanBegin => !Weekend && Time >= new TimeOnly(7, 45) && Time < new TimeOnly(18, 0);
    public bool CanPublish => !Weekend && Time >= new TimeOnly(8, 0);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DigestInput([property: JsonRequired] bool Enabled);
public sealed record DigestSettings(bool Enabled, bool SchedulerEnabled);
public sealed record DigestSummary(Guid Id, DateOnly DigestDate, DateTime DiscoveryCutoffAt, DateTime GeneratedAt,
    DateTime PublishedAt, int JobCount, int NewJobCount, int AdditionalCount, string MatchingMode);
public sealed record DigestEntry(int Rank, string SelectionReason, Assessment Snapshot, JobItem Job)
{
    public bool Reviewed => IsReviewed(Job.Personal);
    public static bool IsReviewed(PersonalState state) => state.IsIgnored ||
        state.HasApplication && state.ApplicationStatus != ApplicationStatus.NotApplied;
}
public sealed record DigestDetail(DigestSummary Digest, DigestEntry[] Items)
{
    public int Reviewed => Items.Count(x => x.Reviewed);
    public int Remaining => Items.Length - Reviewed;
}
public sealed record DigestPage(DigestSummary[] Items, Pagination Pagination);
public sealed record DigestToday(DateOnly Date, string Status, DigestSettings Settings, DigestDetail? Report, int? NextCheckSeconds = null);
