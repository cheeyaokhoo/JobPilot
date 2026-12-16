using JobPilot.Application.Explorer;
using JobPilot.Domain.PersonalJobs;

namespace JobPilot.Application.PersonalJobs;

public sealed record PersonalState(bool IsSaved, bool IsIgnored, ApplicationStatus ApplicationStatus, bool HasApplication);
public sealed record ApplicationInfo(Guid Id, ApplicationStatus Status, DateTime AppliedAt, DateTime StatusChangedAt);
public sealed record HistoryEntry(Guid Id, ApplicationStatus PreviousStatus, ApplicationStatus NewStatus, DateTime ChangedAt);
public sealed record InterviewInfo(Guid Id, DateTime ScheduledAt, InterviewType InterviewType, string? LocationOrMeetingLink,
    string? Notes, InterviewStatus Status, DateTime CreatedAt, DateTime UpdatedAt)
{
    public static InterviewInfo From(JobInterview i) =>
        new(i.Id, i.ScheduledAt, i.InterviewType, i.LocationOrMeetingLink, i.Notes, i.Status, i.CreatedAt, i.UpdatedAt);
}

public record PersonalRow(JobItem Job, DateTime? SavedAt, DateTime? IgnoredAt, DateTime UpdatedAt,
    ApplicationInfo? Application, InterviewInfo[] Interviews);
public sealed record PersonalDetail(JobItem Job, DateTime? SavedAt, DateTime? IgnoredAt, DateTime UpdatedAt,
    ApplicationInfo? Application, InterviewInfo[] Interviews, string? PersonalNotes)
    : PersonalRow(Job, SavedAt, IgnoredAt, UpdatedAt, Application, Interviews);
public sealed record PersonalPage(PersonalRow[] Items, Pagination Pagination);
public sealed record PersonalSummary(int Saved, int Submitted, int Interviewing, int Offered, int UpcomingInterviews, int Ignored);
public sealed record PersonalQuery(string View, string? Keyword, ApplicationStatus? ApplicationStatus,
    InterviewStatus? InterviewStatus, bool? Saved, bool? Ignored, string Sort, int Page, int PageSize);
public sealed record InterviewInput(DateTime ScheduledAt, InterviewType Type, InterviewStatus Status, string? Location, string? Notes);
public enum Operation { Save, Unsave, Ignore, Restore, Notes, Apply, Status, CreateInterview, UpdateInterview }
public sealed record Edit(Operation Action, string? Notes = null, ApplicationStatus? Status = null,
    InterviewInput? Interview = null, Guid? InterviewId = null);
public enum Outcome { Success, Missing, ApplicationExists }
public sealed record EditResult(Outcome Outcome, InterviewInfo? Created = null);
