using System.Text.Json;
using System.Threading.Channels;
using JobPilot.Application.Companies;
using JobPilot.Domain.Companies;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobPilot.Infrastructure.Companies;

public record Admission(RunView? Run, string? Error = null, bool Started = false);

public sealed class ResearchWorker(IServiceScopeFactory scopes, IResearchProvider provider, TimeProvider clock,
    ResearchOptions limits, ILogger<ResearchWorker> log) : BackgroundService
{
    private readonly SemaphoreSlim gate = new(1);
    private readonly Channel<Guid> queue = Channel.CreateBounded<Guid>(2);
    private readonly Dictionary<Guid, CancellationTokenSource> leases = [];
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public override async Task StartAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        if ((await db.Database.GetAppliedMigrationsAsync(ct)).Any(x => x.EndsWith("_AddCompanyIntelligence", StringComparison.Ordinal)))
            await Recover(db, Now, ct);
        await base.StartAsync(ct);
    }

    public static Task<int> Recover(JobPilotDbContext db, DateTime now, CancellationToken ct) =>
        db.CompanyResearchRuns.Where(x => x.FinishedAt == null).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.State, "Failed").SetProperty(x => x.Failure, "Interrupted").SetProperty(x => x.FinishedAt, now), ct);

    public static RunView View(CompanyResearchRun run, string owner) =>
        new(run.Id, run.State, run.StartedAt, run.FinishedAt, run.Failure, run.Initiator == owner && run.State == "Running",
            run.Searches, run.Fetches, run.Analyses);

    public static IQueryable<Company> Linked(JobPilotDbContext db, Guid id) =>
        db.Companies.AsNoTracking().Where(x => x.Id == id && db.JobCompanies.Any(j => j.CompanyId == x.Id));

    public async Task<CompanyView?> Read(JobPilotDbContext db, Guid id, string owner, CancellationToken ct)
    {
        // Both reads must see the same publication even if the worker commits between them.
        var isolation = db.Database.IsNpgsql() ? System.Data.IsolationLevel.RepeatableRead
            : System.Data.IsolationLevel.Serializable;
        await using var snapshot = await db.Database.BeginTransactionAsync(isolation, ct);
        var company = await Linked(db, id).Include(x => x.Report!.Sources).SingleOrDefaultAsync(ct);
        if (company == null) return null;
        var report = company.Report;
        var last = await db.CompanyResearchRuns.AsNoTracking().Where(x => x.CompanyId == id)
            .OrderByDescending(x => x.FinishedAt == null).ThenByDescending(x => x.StartedAt).ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(ct);
        await snapshot.CommitAsync(ct);
        var expiry = report?.PublishedAt.AddDays(7);
        var retry = last?.State == "Failed" ? last.FinishedAt?.AddDays(3) : null;
        var status = report != null ? expiry <= Now ? "Stale" : report.Limited ? "LimitedInformation" : "Available"
            : last?.State switch { "Running" => "Researching", "Failed" => "Failed", _ => "NotResearched" };
        var reason = limits.Enabled ? provider.Reason(company) : "ServiceDisabled";
        return new(id, company.Name, status, report?.PublishedAt, expiry, retry > Now ? retry : null,
            report == null ? null : JsonSerializer.Deserialize<Report>(report.Content),
            report?.Sources.OrderBy(x => x.EvidenceId).Select(x => JsonSerializer.Deserialize<Evidence>(x.Metadata)!).ToArray() ?? [],
            last == null ? null : View(last, owner), reason == null,
            company.IdentityKey.StartsWith("job:", StringComparison.Ordinal) ? "Unresolved" : "Associated", reason);
    }

    public async Task<Admission> Start(JobPilotDbContext db, Guid id, string owner, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var current = await Read(db, id, owner, ct);
            if (current == null) return new(null, "NotFound");
            if (current.ExpiresAt > Now || current.LatestRun?.State == "Running") return new(current.LatestRun);
            if (current.RetryAt > Now) return new(null, "Cooldown");
            if (!current.Enabled) return new(null, "ResearchDisabled");
            if (leases.Count >= 2) return new(null, "Capacity");
            var run = new CompanyResearchRun { CompanyId = id, Initiator = owner, StartedAt = Now };
            db.Add(run);
            await db.SaveChangesAsync(CancellationToken.None);
            leases.Add(run.Id, new());
            if (!queue.Writer.TryWrite(run.Id)) throw new InvalidOperationException();
            return new(View(run, owner), Started: true);
        }
        finally { gate.Release(); }
    }

    public async Task<Admission> Cancel(JobPilotDbContext db, Guid id, Guid runId, string owner, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var run = await db.CompanyResearchRuns.SingleOrDefaultAsync(x =>
                x.Id == runId && x.CompanyId == id && x.Initiator == owner, ct);
            if (run == null) return new(null, "NotFound");
            if (run.State != "Running" || !leases.TryGetValue(runId, out var lease)) return new(null, "Inactive");
            run.State = "Cancelled";
            run.FinishedAt = Now;
            await db.SaveChangesAsync(CancellationToken.None);
            lease.Cancel();
            return new(View(run, owner));
        }
        finally { gate.Release(); }
    }

    protected override Task ExecuteAsync(CancellationToken stop) => Task.WhenAll(Consume(stop), Consume(stop));

    private async Task Consume(CancellationToken stop)
    {
        await foreach (var id in queue.Reader.ReadAllAsync(stop))
        {
            await gate.WaitAsync(CancellationToken.None);
            var lease = leases[id];
            gate.Release();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop, lease.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(limits.TotalSeconds));
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
                var run = await db.CompanyResearchRuns.SingleAsync(x => x.Id == id, timeout.Token);
                var company = await Linked(db, run.CompanyId).SingleAsync(timeout.Token);
                var result = await provider.Investigate(company, run, () => db.SaveChangesAsync(timeout.Token), timeout.Token);
                await gate.WaitAsync(timeout.Token);
                try
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    await Publish(db, run, result, Now, timeout.Token);
                }
                finally { gate.Release(); }
            }
            catch (Exception ex)
            {
                await gate.WaitAsync(CancellationToken.None);
                try
                {
                    if (lease.IsCancellationRequested) continue;
                    await Fail(id, stop.IsCancellationRequested ? "Interrupted" :
                        ex is OperationCanceledException ? "Timeout" : ex is HttpRequestException ? "ProviderFailure" : "InvalidResponse");
                }
                finally { gate.Release(); }
            }
            finally
            {
                await gate.WaitAsync(CancellationToken.None);
                leases.Remove(id);
                lease.Dispose();
                gate.Release();
            }
        }
    }

    private async Task Fail(Guid id, string failure)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
        var now = Now;
        await db.CompanyResearchRuns.Where(x => x.Id == id && x.FinishedAt == null).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.State, "Failed").SetProperty(x => x.Failure, failure).SetProperty(x => x.FinishedAt, now));
        log.LogWarning("Company research stopped ({Reason})", failure);
    }

    public static async Task Publish(JobPilotDbContext db, CompanyResearchRun run, Publication result, DateTime now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Linked(db, run.CompanyId).AnyAsync(ct) ||
            run.State != "Running" || !await db.CompanyResearchRuns.AnyAsync(x => x.Id == run.Id && x.State == "Running", ct))
            throw new InvalidOperationException();
        await db.CompanyResearchReports.Where(x => x.CompanyId == run.CompanyId).ExecuteDeleteAsync(ct);
        db.Add(new CompanyResearchReport
        {
            CompanyId = run.CompanyId, RunId = run.Id, PublishedAt = now, Limited = result.Report.Claims.Length == 0,
            Content = JsonSerializer.Serialize(result.Report),
            Sources = result.Sources.Select(x => new CompanyResearchSource
                { EvidenceId = x.Id, Metadata = JsonSerializer.Serialize(x) }).ToList()
        });
        run.State = "Completed";
        run.FinishedAt = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
