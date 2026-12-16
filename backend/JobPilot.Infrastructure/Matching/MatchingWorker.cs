using System.Collections.Concurrent;
using System.Threading.Channels;
using JobPilot.Application.Matching;
using JobPilot.Domain.Matching;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobPilot.Infrastructure.Matching;

public sealed record Admission(RunInfo? Run, string? Error);

public sealed class MatchingWorker(IServiceScopeFactory scopes, MatchingOptions options, TimeProvider clock,
    ILogger<MatchingWorker> log) : BackgroundService
{
    private readonly SemaphoreSlim admission = new(1);
    private readonly Channel<Guid> queue = Channel.CreateBounded<Guid>(options.Capacity);
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> active = new();

    public override async Task StartAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        if ((await db.Database.GetAppliedMigrationsAsync(ct)).Any(x => x.EndsWith("_AddPersonalMatching", StringComparison.Ordinal)))
            await Recover(db, clock.GetUtcNow().UtcDateTime, ct);
        await base.StartAsync(ct);
    }

    public static Task<int> Recover(JobPilotDbContext db, DateTime now, CancellationToken ct) =>
        db.MatchingRuns.Where(x => x.CompletedAt == null).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status, RunState.Interrupted).SetProperty(x => x.CompletedAt, now)
            .SetProperty(x => x.ErrorSummary, "Restart"), ct);

    public async Task<Admission> Enqueue(string owner, CancellationToken ct)
    {
        await admission.WaitAsync(ct);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            var last = await db.MatchingRuns.Where(x => x.UserId == owner)
                .OrderByDescending(x => x.RequestedAt).FirstOrDefaultAsync(ct);
            var now = clock.GetUtcNow().UtcDateTime;
            if (last != null && last.CompletedAt == null) return new(null, "AlreadyActive");
            if (last != null && last.RequestedAt.AddMinutes(options.CooldownMinutes) > now) return new(null, "Cooldown");
            if (active.Count >= options.Capacity) return new(null, "QueueFull");
            var profile = await scope.ServiceProvider.GetRequiredService<MatchingStore>().Profile(owner, ct);
            if (profile == null) return new(null, "ProfileRequired");
            var run = new MatchingRun
            {
                UserId = owner,
                RequestedAt = now,
                ProfileFingerprint = Policy.Hash(profile),
                AlgorithmVersion = options.Version
            };
            db.MatchingRuns.Add(run);
            ct.ThrowIfCancellationRequested();
            await db.SaveChangesAsync(CancellationToken.None);
            active[run.Id] = new CancellationTokenSource();
            await queue.Writer.WriteAsync(run.Id);
            return new(RunInfo.From(run), null);
        }
        finally { admission.Release(); }
    }

    public async Task<Admission> Cancel(string owner, Guid id, CancellationToken ct)
    {
        await admission.WaitAsync(ct);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            var run = await db.MatchingRuns.SingleOrDefaultAsync(x => x.UserId == owner && x.Id == id, ct);
            if (run == null) return new(null, "NotFound");
            if (run.CompletedAt != null || !active.TryGetValue(id, out var source)) return new(null, "Finished");
            await source.CancelAsync();
            return new(RunInfo.From(run), null);
        }
        finally { admission.Release(); }
    }

    protected override Task ExecuteAsync(CancellationToken stop) =>
        Task.WhenAll(Enumerable.Range(0, options.Concurrency).Select(_ => Consume(stop)));

    private async Task Consume(CancellationToken stop)
    {
        await foreach (var id in queue.Reader.ReadAllAsync(stop))
        {
            using var signal = CancellationTokenSource.CreateLinkedTokenSource(stop, active[id].Token);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<MatchingStore>().Execute(id, signal.Token);
            }
            catch (Exception ex)
            {
                var state = stop.IsCancellationRequested ? RunState.Interrupted :
                    signal.IsCancellationRequested ? RunState.Cancelled : RunState.Failed;
                log.LogWarning("Matching ended with {State} ({Kind})", state, ex.GetType().Name);
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
                var now = clock.GetUtcNow().UtcDateTime;
                await db.MatchingRuns.Where(x => x.Id == id && x.CompletedAt == null).ExecuteUpdateAsync(s =>
                    s.SetProperty(x => x.Status, state).SetProperty(x => x.CompletedAt, now)
                     .SetProperty(x => x.ErrorSummary, state.ToString()));
            }
            finally
            {
                await admission.WaitAsync();
                try { if (active.TryRemove(id, out var source)) source.Dispose(); }
                finally { admission.Release(); }
            }
        }
    }
}
