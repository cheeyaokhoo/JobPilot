using JobPilot.Domain.Jobs;

namespace JobPilot.Domain.PersonalJobs;

public enum ApplicationStatus { NotApplied, Applied, Screening, Interviewing, Offered, Accepted, Rejected, Withdrawn, Declined }
public enum InterviewType { Unknown, Phone, Video, OnSite, Other }
public enum InterviewStatus { Scheduled, Completed, Cancelled }

public sealed class UserJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string UserId { get; set; }
    public Guid JobId { get; set; }
    public Job Job { get; set; } = null!;
    public bool IsSaved { get; private set; }
    public DateTime? SavedAt { get; private set; }
    public bool IsIgnored { get; private set; }
    public DateTime? IgnoredAt { get; private set; }
    public string? PersonalNotes { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public JobApplication? Application { get; private set; }

    public bool Save(bool value, DateTime now)
    {
        if (IsSaved == value) return false;
        if (value) Ignore(false, now);
        IsSaved = value;
        SavedAt = value ? now : null;
        return true;
    }

    public bool Ignore(bool value, DateTime now)
    {
        if (value && Application != null) throw new InvalidOperationException("Application exists.");
        if (IsIgnored == value) return false;
        if (value) Save(false, now);
        IsIgnored = value;
        IgnoredAt = value ? now : null;
        return true;
    }

    public bool Apply(DateTime now)
    {
        if (Application != null) return false;
        Ignore(false, now);
        Application = new() { UserJobId = Id, CreatedAt = now, AppliedAt = now };
        return Application.Change(ApplicationStatus.Applied, now);
    }
}

public sealed class JobApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserJobId { get; set; }
    public ApplicationStatus Status { get; private set; }
    public DateTime AppliedAt { get; set; }
    public DateTime StatusChangedAt { get; private set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; private set; }
    public List<JobApplicationStatusHistory> History { get; } = [];
    public List<JobInterview> Interviews { get; } = [];

    public bool Change(ApplicationStatus status, DateTime now)
    {
        if (status == Status) return false;
        // PostgreSQL stores microseconds. Keep successive events strictly ordered even on a fixed clock.
        if (now <= StatusChangedAt.AddTicks(9)) now = StatusChangedAt.AddTicks(10);
        History.Add(new() { JobApplicationId = Id, PreviousStatus = Status, NewStatus = status, ChangedAt = now });
        Status = status;
        UpdatedAt = StatusChangedAt = now;
        return true;
    }
}

public sealed class JobApplicationStatusHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobApplicationId { get; set; }
    public ApplicationStatus PreviousStatus { get; set; }
    public ApplicationStatus NewStatus { get; set; }
    public DateTime ChangedAt { get; set; }
}

public sealed class JobInterview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobApplicationId { get; set; }
    public DateTime ScheduledAt { get; set; }
    public InterviewType InterviewType { get; set; }
    public string? LocationOrMeetingLink { get; set; }
    public string? Notes { get; set; }
    public InterviewStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
