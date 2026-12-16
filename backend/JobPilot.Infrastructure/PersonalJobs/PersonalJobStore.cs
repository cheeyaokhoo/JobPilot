using System.Data;
using JobPilot.Application.Explorer;
using JobPilot.Application.PersonalJobs;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.PersonalJobs;

public sealed class PersonalJobStore(JobPilotDbContext db, IJobExplorer explorer, TimeProvider clock)
{
    private IQueryable<UserJob> Owned(string owner) => db.UserJobs.Where(u => u.UserId == owner);

    private IQueryable<JobApplication> Applications(string owner, Guid jobId) =>
        Owned(owner).Where(u => u.JobId == jobId && u.Application != null).Select(u => u.Application!);

    public async Task<HistoryEntry[]?> History(string owner, Guid id, CancellationToken ct)
    {
        var apps = Applications(owner, id);
        if (!await apps.AnyAsync(ct)) return null;
        return await apps.SelectMany(a => a.History).OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .Select(h => new HistoryEntry(h.Id, h.PreviousStatus, h.NewStatus, h.ChangedAt)).ToArrayAsync(ct);
    }

    public async Task<InterviewInfo[]?> Interviews(string owner, Guid id, CancellationToken ct)
    {
        var apps = Applications(owner, id);
        if (!await apps.AnyAsync(ct)) return null;
        return await apps.AsNoTracking().SelectMany(a => a.Interviews).OrderBy(i => i.ScheduledAt).ThenBy(i => i.Id)
            .Select(i => InterviewInfo.From(i)).ToArrayAsync(ct);
    }

    private Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> Snapshot(CancellationToken ct) =>
        db.Database.BeginTransactionAsync(db.Database.IsSqlite() ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead, ct);

    public async Task<PersonalSummary> Summary(string owner, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var snapshot = await Snapshot(ct);
        var rows = Owned(owner);
        var apps = rows.Where(u => u.Application != null).Select(u => u.Application!);
        return new(await rows.CountAsync(u => u.IsSaved, ct),
            await apps.CountAsync(a => a.Status != ApplicationStatus.NotApplied, ct),
            await apps.CountAsync(a => a.Status == ApplicationStatus.Interviewing, ct),
            await apps.CountAsync(a => a.Status == ApplicationStatus.Offered, ct),
            await apps.SelectMany(a => a.Interviews).CountAsync(i => i.Status == InterviewStatus.Scheduled && i.ScheduledAt >= now, ct),
            await rows.CountAsync(u => u.IsIgnored, ct));
    }

    private static PersonalRow Row(UserJob u, JobItem item) => new(item, u.SavedAt, u.IgnoredAt, u.UpdatedAt,
        u.Application is { } a ? new(a.Id, a.Status, a.AppliedAt, a.StatusChangedAt) : null,
        u.Application?.Interviews.OrderBy(i => i.ScheduledAt).ThenBy(i => i.Id).Select(InterviewInfo.From).ToArray() ?? []);

    private IQueryable<UserJob> WithRounds(string owner) =>
        Owned(owner).AsNoTracking().Include(u => u.Application!).ThenInclude(a => a.Interviews);

    public async Task<PersonalDetail?> Detail(string owner, Guid id, CancellationToken ct)
    {
        await using var snapshot = await Snapshot(ct);
        var u = await WithRounds(owner).SingleOrDefaultAsync(x => x.JobId == id, ct);
        if (u == null) return null;
        var jobs = await explorer.Summaries(owner, [id], clock.GetUtcNow(), ct);
        var row = Row(u, jobs[id]);
        return new(row.Job, row.SavedAt, row.IgnoredAt, row.UpdatedAt, row.Application, row.Interviews, u.PersonalNotes);
    }

    public async Task<PersonalPage> List(string owner, PersonalQuery q, CancellationToken ct)
    {
        await using var snapshot = await Snapshot(ct);
        var rows = WithRounds(owner);
        rows = q.View switch
        {
            "saved" => rows.Where(u => u.IsSaved),
            "ignored" => rows.Where(u => u.IsIgnored),
            "applications" => rows.Where(u => u.Application != null),
            "interviews" => rows.Where(u => u.Application != null && u.Application.Interviews.Any()),
            _ => rows
        };
        if (q.Saved is bool saved) rows = rows.Where(u => u.IsSaved == saved);
        if (q.Ignored is bool ignored) rows = rows.Where(u => u.IsIgnored == ignored);
        if (q.ApplicationStatus is { } status)
            rows = rows.Where(u => u.Application != null && u.Application.Status == status);
        if (q.InterviewStatus is { } round)
            rows = rows.Where(u => u.Application != null && u.Application.Interviews.Any(i => i.Status == round));
        if (!string.IsNullOrWhiteSpace(q.Keyword))
        {
            var term = q.Keyword.Trim().ToLowerInvariant();
            rows = rows.Where(u => u.Job.Title.ToLower().Contains(term) || u.Job.CompanyName.ToLower().Contains(term)
                || u.Job.Description != null && u.Job.Description.ToLower().Contains(term));
        }
        var total = await rows.CountAsync(ct);
        var pages = (int)Math.Ceiling((double)total / q.PageSize);
        var meta = new Pagination(q.Page, q.PageSize, total, pages, q.Page < pages, q.Page > 1);
        if (q.Page > pages) return new([], meta);
        var ordered = q.Sort switch
        {
            "saved" => rows.OrderByDescending(u => u.SavedAt.HasValue).ThenByDescending(u => u.SavedAt),
            "ignored" => rows.OrderByDescending(u => u.IgnoredAt.HasValue).ThenByDescending(u => u.IgnoredAt),
            "applied" => rows.OrderByDescending(u => u.Application != null).ThenByDescending(u => u.Application!.AppliedAt),
            "statusChanged" => rows.OrderByDescending(u => u.Application != null).ThenByDescending(u => u.Application!.StatusChangedAt),
            "interview" => rows.OrderBy(u => !u.Application!.Interviews.Any(i => q.InterviewStatus == null || i.Status == q.InterviewStatus))
                .ThenBy(u => u.Application!.Interviews.Where(i => q.InterviewStatus == null || i.Status == q.InterviewStatus)
                    .Min(i => (DateTime?)i.ScheduledAt)),
            _ => rows.OrderByDescending(u => u.UpdatedAt)
        };
        var page = await ordered.ThenBy(u => u.JobId).Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToArrayAsync(ct);
        var items = await explorer.Summaries(owner, page.Select(u => u.JobId).ToArray(), clock.GetUtcNow(), ct);
        return new(page.Select(u => Row(u, items[u.JobId])).ToArray(), meta);
    }

    // SQLite starts an immediate write transaction. PostgreSQL locks a stable owner row
    // before testing for an absent (owner, job) pair, including the first ever save.
    public async Task<EditResult> Write(string owner, Guid id, Edit edit, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {owner} FOR UPDATE", ct);
        var userJob = await Owned(owner).Include(u => u.Application).SingleOrDefaultAsync(u => u.JobId == id, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (userJob == null)
        {
            if (!await db.Jobs.AnyAsync(j => j.Id == id, ct)) return new(Outcome.Missing);
            if (edit.Action is Operation.Unsave or Operation.Restore) return new(Outcome.Success);
            if (edit.Action is Operation.Status or Operation.CreateInterview or Operation.UpdateInterview) return new(Outcome.Missing);
            userJob = new() { UserId = owner, JobId = id, CreatedAt = now, UpdatedAt = now };
            db.UserJobs.Add(userJob);
        }

        var app = userJob.Application;
        InterviewInfo? created = null;
        bool changed;
        switch (edit.Action)
        {
            case Operation.Save:
            case Operation.Unsave:
                changed = userJob.Save(edit.Action == Operation.Save, now);
                break;
            case Operation.Ignore:
            case Operation.Restore:
                if (edit.Action == Operation.Ignore && app != null) return new(Outcome.ApplicationExists);
                changed = userJob.Ignore(edit.Action == Operation.Ignore, now);
                break;
            case Operation.Notes:
                changed = userJob.PersonalNotes != edit.Notes;
                userJob.PersonalNotes = edit.Notes;
                break;
            case Operation.Apply:
                changed = userJob.Apply(now);
                break;
            case Operation.Status:
                if (app == null) return new(Outcome.Missing);
                changed = app.Change(edit.Status!.Value, now);
                break;
            case Operation.CreateInterview:
            case Operation.UpdateInterview:
                if (app == null) return new(Outcome.Missing);
                var input = edit.Interview!;
                var interview = edit.Action == Operation.CreateInterview
                    ? new JobInterview { JobApplicationId = app.Id, CreatedAt = now }
                    : await db.JobInterviews.SingleOrDefaultAsync(i => i.JobApplicationId == app.Id && i.Id == edit.InterviewId, ct);
                if (interview == null) return new(Outcome.Missing);
                interview.ScheduledAt = input.ScheduledAt;
                interview.LocationOrMeetingLink = input.Location;
                interview.InterviewType = input.Type;
                interview.Notes = input.Notes;
                interview.Status = input.Status;
                if (edit.Action == Operation.CreateInterview) db.JobInterviews.Add(interview);
                changed = db.Entry(interview).State is EntityState.Added or EntityState.Modified;
                if (changed) interview.UpdatedAt = now;
                if (edit.Action == Operation.CreateInterview) created = InterviewInfo.From(interview);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(edit));
        }
        if (changed) userJob.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(Outcome.Success, created);
    }
}
