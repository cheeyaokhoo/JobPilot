using System.Data;
using System.Text.Json;
using JobPilot.Application.Digests;
using JobPilot.Application.Explorer;
using JobPilot.Application.Matching;
using JobPilot.Domain.Digests;
using JobPilot.Infrastructure.Matching;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Digests;

public sealed class DigestStore(JobPilotDbContext db, MatchingStore matching, MatchingWorker worker,
    IJobExplorer explorer, TimeProvider clock, DigestOptions options)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DigestTime Local => DigestTime.At(clock.GetUtcNow());

    public async Task<DigestSettings> Settings(string owner, CancellationToken ct) =>
        new(await db.DigestPreferences.AnyAsync(x => x.UserId == owner && x.Enabled, ct), options.SchedulerEnabled);

    internal async Task<DigestSettings> Set(string owner, bool enabled, CancellationToken ct)
    {
        var row = await db.DigestPreferences.FindAsync([owner], ct);
        if (row?.Enabled != enabled)
        {
            if (row == null) db.Add(row = new DigestPreference { UserId = owner });
            row.Enabled = enabled;
            row.Version = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
        }
        return new(enabled, options.SchedulerEnabled);
    }

    private static DigestSummary Summary(DailyDigest d) => new(d.Id, d.DigestDate, d.DiscoveryCutoffAt,
        d.GeneratedAt, d.PublishedAt, d.JobCount, d.NewJobCount, d.JobCount - d.NewJobCount, d.MatchingMode);

    public async Task<DigestPage> History(string owner, int page, int size, CancellationToken ct)
    {
        var all = db.DailyDigests.AsNoTracking().Where(x => x.UserId == owner);
        var total = await all.CountAsync(ct);
        var rows = await all.OrderByDescending(x => x.DigestDate).Skip((int)Math.Min(total, (long)(page - 1) * size))
            .Take(size).ToListAsync(ct);
        var pages = (total + size - 1) / size;
        return new(rows.Select(Summary).ToArray(), new(page, size, total, pages, page < pages, page > 1));
    }

    public async Task<DigestDetail?> Detail(string owner, Guid id, CancellationToken ct)
    {
        var row = await db.DailyDigests.AsNoTracking().Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.Id == id && x.UserId == owner, ct);
        if (row == null) return null;
        var jobs = await explorer.Summaries(owner, row.Items.Select(x => x.JobId).ToArray(), clock.GetUtcNow(), ct);
        return new(Summary(row), row.Items.OrderBy(x => x.Rank).Select(x => new DigestEntry(x.Rank,
            x.IsNew ? "NewlyDiscovered" : "AdditionalPick", JsonSerializer.Deserialize<Assessment>(x.SnapshotJson)!, jobs[x.JobId])).ToArray());
    }

    public async Task<DigestToday> Today(string owner, CancellationToken ct)
    {
        var local = Local;
        var settings = await Settings(owner, ct);
        var id = await db.DailyDigests.Where(x => x.UserId == owner && x.DigestDate == local.Date)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (id.HasValue && await Detail(owner, id.Value, ct) is { } detail)
            return new(local.Date, detail.Items.Length == 0 ? "Empty" : "Ready", settings, detail);
        var last = await Runs(owner, local.Date).OrderByDescending(x => x.StartedAt).FirstOrDefaultAsync(ct);
        var status = !settings.Enabled ? "Disabled" : local.Weekend ? "Weekend" :
            await matching.Profile(owner, ct, validate: true) == null ? "ProfileRequired" :
            !options.SchedulerEnabled ? "SchedulerDisabled" :
            last is { CompletedAt: null } ? "Preparing" :
            last?.Status is "Failed" or "Interrupted" or "Cancelled" ? "Failed" :
            local.Time >= new TimeOnly(18, 0) ? "MissedWindow" : "WaitingForSchedule";
        return new(local.Date, status, settings, null, status == "WaitingForSchedule"
            ? Math.Max(30, (int)Math.Ceiling((new TimeSpan(7, 45, 0) - local.Time.ToTimeSpan()).TotalSeconds))
            : null);
    }

    private IQueryable<DailyDigestRun> Runs(string owner, DateOnly date) =>
        db.DailyDigestRuns.Where(x => x.UserId == owner && x.DigestDate == date);

    private async Task<DigestPreference?> Eligible(string owner, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == owner, ct);
        if (user == null || user.LockoutEnabled && user.LockoutEnd > clock.GetUtcNow()) return null;
        return await db.DigestPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner && x.Enabled, ct);
    }

    internal async Task Process(string owner, string trigger, CancellationToken ct)
    {
        var local = Local;
        if (local.Weekend || await db.DailyDigests.AnyAsync(x => x.UserId == owner && x.DigestDate == local.Date, ct)) return;
        var runs = await Runs(owner, local.Date).OrderByDescending(x => x.StartedAt).ToListAsync(ct);
        var run = runs.FirstOrDefault(x => x.CompletedAt == null);
        if (run == null)
        {
            if (!local.CanBegin || runs.Count >= 2 || runs.Any(x => x.CompletedAt > Now.AddMinutes(-5))) return;
            var pref = await Eligible(owner, ct);
            if (pref == null || await matching.Profile(owner, ct, validate: true) is not { } profile) return;
            var start = clock.GetUtcNow();
            if (!DigestTime.At(start).CanBegin || DigestTime.At(start).Date != local.Date) return;
            run = new DailyDigestRun
            {
                UserId = owner, DigestDate = local.Date, StartedAt = start.UtcDateTime,
                Trigger = runs.Count == 0 ? trigger : "Retry", PreferenceVersion = pref.Version,
                ProfileFingerprint = Policy.Hash(profile)
            };
            db.Add(run);
            await db.SaveChangesAsync(ct);
            var picks = await matching.PrepareDigest(run, profile, worker, ct);
            run.PreparedJson = JsonSerializer.Serialize(picks);
            run.PreparedAt = Now;
            run.Status = "Prepared";
            await db.SaveChangesAsync(ct);
        }
        if (run.Status == "Prepared" && Local.CanPublish && Local.Date == run.DigestDate)
            await Publish(run, ct);
    }

    private async Task Publish(DailyDigestRun run, CancellationToken ct)
    {
        var picks = JsonSerializer.Deserialize<Pick[]>(run.PreparedJson!)!;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var pref = await Eligible(run.UserId, ct);
        var profile = await matching.Profile(run.UserId, ct, validate: true);
        if (pref?.Version != run.PreferenceVersion || profile == null || Policy.Hash(profile) != run.ProfileFingerprint)
        {
            run.Status = "Cancelled";
            run.FailureCode = pref?.Version != run.PreferenceVersion ? "SettingsChanged" : "ProfileChanged";
        }
        else
        {
            var selected = await matching.Revalidate(run.UserId, profile, picks, ct);
            var modes = selected.Select(x => x.Score.AnalysisMode).Distinct().ToArray();
            db.Add(new DailyDigest
            {
                UserId = run.UserId, DigestDate = run.DigestDate, DiscoveryCutoffAt = run.StartedAt,
                GeneratedAt = run.PreparedAt!.Value, PublishedAt = Now, JobCount = selected.Length,
                NewJobCount = selected.Count(x => x.IsNew),
                MatchingMode = modes.Length switch { 0 => "None", 1 => modes[0], _ => "Mixed" },
                Items = selected.Select((x, i) => new DailyDigestItem
                {
                    JobId = x.JobId, Rank = i + 1, IsNew = x.IsNew, SnapshotJson = JsonSerializer.Serialize(x.Score)
                }).ToList()
            });
            run.Status = "Published";
        }
        run.CompletedAt = Now;
        run.PreparedJson = null;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
