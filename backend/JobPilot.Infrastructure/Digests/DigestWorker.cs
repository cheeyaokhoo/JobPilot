using JobPilot.Application.Digests;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobPilot.Infrastructure.Digests;

public sealed class DigestWorker(IServiceScopeFactory scopes, TimeProvider clock, DigestOptions options,
    ILogger<DigestWorker> log) : BackgroundService
{
    private readonly SemaphoreSlim settings = new(1);
    private readonly SemaphoreSlim execution = new(1);
    private readonly SemaphoreSlim wake = new(0, 1);

    public async Task<DigestSettings> Set(DigestStore store, string owner, bool enabled, CancellationToken ct)
    {
        await settings.WaitAsync(ct);
        try
        {
            var result = await store.Set(owner, enabled, ct);
            if (enabled && options.SchedulerEnabled && DigestTime.At(clock.GetUtcNow()).CanBegin && wake.CurrentCount == 0)
                wake.Release();
            return result;
        }
        finally { settings.Release(); }
    }

    public static Task<int> Recover(JobPilotDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var today = DigestTime.At(now).Date;
        return db.DailyDigestRuns.Where(x => x.CompletedAt == null && (x.Status == "Preparing" || x.DigestDate != today))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Interrupted")
                .SetProperty(x => x.PreparedJson, (string?)null).SetProperty(x => x.CompletedAt, now.UtcDateTime)
                .SetProperty(x => x.FailureCode, "Restart"), ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!options.SchedulerEnabled) return;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            if (!(await db.Database.GetAppliedMigrationsAsync(stop)).Any(x => x.EndsWith("_AddDailyDigest", StringComparison.Ordinal)))
            {
                log.LogWarning("Daily Digest requires the AddDailyDigest migration");
                return;
            }
            await Recover(db, clock.GetUtcNow(), stop);
        }
        var trigger = "Startup";
        while (!stop.IsCancellationRequested)
        {
            try { await Tick(trigger, stop); }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                log.LogWarning("Digest scheduling failed ({Kind})", e.GetType().Name);
            }
            using var signal = CancellationTokenSource.CreateLinkedTokenSource(stop);
            var timer = Task.Delay(TimeSpan.FromSeconds(30), clock, signal.Token);
            var changed = wake.WaitAsync(signal.Token);
            trigger = await Task.WhenAny(timer, changed) == changed ? "Settings" : "Schedule";
            await signal.CancelAsync();
        }
    }

    public async Task Tick(string trigger, CancellationToken stop)
    {
        if (!options.SchedulerEnabled || !await execution.WaitAsync(0, stop)) return;
        try
        {
            var now = clock.GetUtcNow();
            var local = DigestTime.At(now);
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            await db.DailyDigestRuns.Where(x => x.CompletedAt == null && x.DigestDate < local.Date)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CompletedAt, now.UtcDateTime)
                    .SetProperty(x => x.Status, "Interrupted").SetProperty(x => x.PreparedJson, (string?)null), stop);
            if (local.Weekend || !local.CanBegin && !local.CanPublish) return;
            var prepared = db.DailyDigestRuns.Where(x => x.CompletedAt == null && x.DigestDate == local.Date).Select(x => x.UserId);
            var owners = await prepared.ToListAsync(stop);
            if (local.CanBegin)
            {
                var published = db.DailyDigests.Where(x => x.DigestDate == local.Date).Select(x => x.UserId);
                owners.AddRange(await db.DigestPreferences.Where(x => x.Enabled && !published.Contains(x.UserId))
                    .OrderBy(x => x.UserId).Select(x => x.UserId).ToListAsync(stop));
            }
            if (owners.Count == 0) return;
            foreach (var owner in owners.Distinct())
            {
                stop.ThrowIfCancellationRequested();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromMinutes(3));
                try
                {
                    await using var work = scopes.CreateAsyncScope();
                    await work.ServiceProvider.GetRequiredService<DigestStore>().Process(owner, trigger, timeout.Token);
                }
                catch (Exception ex)
                {
                    var at = clock.GetUtcNow().UtcDateTime;
                    var reason = stop.IsCancellationRequested ? "Shutdown" : timeout.IsCancellationRequested ? "Timeout" : "GenerationFailed";
                    log.LogWarning("Digest stopped ({Reason}, {Kind})", reason, ex.GetType().Name);
                    await db.DailyDigestRuns.Where(x => x.UserId == owner && x.CompletedAt == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.CompletedAt, at).SetProperty(x => x.Status, "Failed")
                            .SetProperty(x => x.FailureCode, reason).SetProperty(x => x.PreparedJson, (string?)null));
                }
            }
        }
        finally { execution.Release(); }
    }
}
