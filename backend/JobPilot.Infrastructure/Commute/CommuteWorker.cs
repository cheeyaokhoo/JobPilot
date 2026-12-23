using System.Collections.Concurrent;
using System.Threading.Channels;
using JobPilot.Application.Commute;
using JobPilot.Domain.Commute;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace JobPilot.Infrastructure.Commute;

public sealed record Ticket(Guid Id, string Owner, Guid Version, string Mode, Guid[] Jobs, Guid? DigestId = null)
{
    public CancellationTokenSource Stop { get; } = new();
    public TaskCompletionSource<Completion> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class CommuteWorker(IServiceScopeFactory scopes, TimeProvider clock) : BackgroundService
{
    private readonly Channel<Ticket> queue = Channel.CreateBounded<Ticket>(10);
    private readonly ConcurrentDictionary<string, Ticket> active = new();
    // Serialize admission, settings replacement, cancellation and publication, never network I/O.
    internal readonly SemaphoreSlim Gate = new(1);
    public bool Ready { get; private set; }
    public Ticket? Current(string owner) => active.GetValueOrDefault(owner);
    public static Progress View(CommuteRun r) => new(r.Id, r.Status, r.Total, r.Processed,
        DateTime.SpecifyKind(r.RequestedAt, DateTimeKind.Utc),
        r.CompletedAt.HasValue ? DateTime.SpecifyKind(r.CompletedAt.Value, DateTimeKind.Utc) : null);

    public override async Task StartAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        Ready = (await db.Database.GetAppliedMigrationsAsync(ct)).Any(x => x.EndsWith("_AddCommuteIntelligence", StringComparison.Ordinal));
        if (Ready) await Recover(db, clock.GetUtcNow().UtcDateTime, ct);
        await base.StartAsync(ct);
    }

    public static Task<int> Recover(JobPilotDbContext db, DateTime now, CancellationToken ct) =>
        db.CommuteRuns.Where(x => x.CompletedAt == null).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status, "Interrupted").SetProperty(x => x.CompletedAt, now), ct);

    public async Task<Ticket?> Start(string owner, Guid version, string mode, Guid[] ids, CancellationToken ct, Guid? digestId = null)
    {
        await Gate.WaitAsync(ct);
        try
        {
            if (Current(owner) is { } previous && previous.Reply.Task.IsCompleted)
                active.TryRemove(owner, out _);
            if (active.Count >= 10 || active.ContainsKey(owner)) return null;
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            if (!await db.UserCommuteSettings.AnyAsync(x => x.UserId == owner && x.Version == version && x.IsEnabled, ct)
                || await db.CommuteRuns.AnyAsync(x => x.UserId == owner && x.CompletedAt == null, ct)) return null;
            var run = new CommuteRun { UserId = owner, Version = version, Total = ids.Length, RequestedAt = clock.GetUtcNow().UtcDateTime };
            db.Add(run);
            await db.SaveChangesAsync(ct);
            var ticket = new Ticket(run.Id, owner, version, mode, ids, digestId);
            active[owner] = ticket;
            await queue.Writer.WriteAsync(ticket);
            return ticket;
        }
        finally { Gate.Release(); }
    }

    public async Task<bool> Cancel(string owner, Guid id, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            if (Current(owner) is not { } ticket || ticket.Id != id || ticket.Reply.Task.IsCompleted) return false;
            await ticket.Stop.CancelAsync();
            return true;
        }
        finally { Gate.Release(); }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var ticket in queue.Reader.ReadAllAsync(stoppingToken))
        {
            using var signal = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, ticket.Stop.Token);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<Commutes>().Execute(ticket, signal.Token);
            }
            catch (Exception error)
            {
                if (error is DbUpdateException or System.Data.Common.DbException) CommuteDiagnostics.Record(error);
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
                    var run = await db.CommuteRuns.SingleAsync(x => x.Id == ticket.Id);
                    if (run.CompletedAt == null)
                    {
                        run.Status = stoppingToken.IsCancellationRequested ? "Interrupted" :
                            signal.IsCancellationRequested ? "Cancelled" : "Failed";
                        run.CompletedAt = clock.GetUtcNow().UtcDateTime;
                        await db.SaveChangesAsync();
                    }
                    ticket.Reply.TrySetResult(new(View(run), []));
                }
                catch { ticket.Reply.TrySetException(new InvalidOperationException("Unavailable")); }
            }
            finally
            {
                await Gate.WaitAsync();
                try
                {
                    active.TryRemove(new KeyValuePair<string, Ticket>(ticket.Owner, ticket));
                    ticket.Stop.Dispose();
                }
                finally { Gate.Release(); }
            }
        }
    }
}
