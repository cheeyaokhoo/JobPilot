using JobPilot.Infrastructure.Matching;
using JobPilot.Infrastructure.Commute;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class MatchingEndpoints
{
    public sealed record Filters(string? q, string? grade, double? minScore, string? mode, int? page, int? pageSize, string? sort);

    public static void MapMatching(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1").WithTags("Personal matching").RequireAuthorization()
            .ProducesProblem(401).ProducesProblem(404).ProducesValidationProblem();
        var runs = group.MapGroup("/matching/runs");
        runs.MapPost("", async (MatchingWorker worker, HttpRequest r, CancellationToken ct) =>
            Accepted(await worker.Enqueue(r.Owner(), ct))).Produces<RunInfo>(202).ProducesProblem(409).ProducesProblem(429);
        runs.MapPost("/{runId:guid}/cancel", async (Guid runId, MatchingWorker worker, HttpRequest r, CancellationToken ct) =>
            Accepted(await worker.Cancel(r.Owner(), runId, ct))).Produces<RunInfo>(202).ProducesProblem(409);
        runs.MapGet("/latest", (JobPilotDbContext db, HttpRequest r, CancellationToken ct) =>
            Find(db, r.Owner(), null, ct)).Produces<RunInfo>();
        runs.MapGet("/{runId:guid}", (Guid runId, JobPilotDbContext db, HttpRequest r, CancellationToken ct) =>
            Find(db, r.Owner(), runId, ct)).Produces<RunInfo>();
        group.MapGet("/recommendations", List).Produces<RecommendationPage>();
        group.MapGet("/recommendations/{jobId:guid}", async (Guid jobId, MatchingStore store, Commutes commute, HttpRequest r, CancellationToken ct) =>
        {
            var list = await store.Read(r.Owner(), null, null, null, null, 1, 100, ct);
            return list.Items.SingleOrDefault(x => x.Job.Id == jobId) is { } item ? Results.Ok(item with
            {
                Commute = (await commute.States(r.Owner(), [jobId], ct)).GetValueOrDefault(jobId, "Unavailable")
            }) : Results.NotFound();
        }).Produces<Recommendation>();
    }

    private static IResult Accepted(Admission a) => a.Error switch
    {
        null => Results.Accepted($"/api/v1/matching/runs/{a.Run!.Id}", a.Run),
        "NotFound" => Results.NotFound(),
        _ => Results.Problem(title: a.Error, statusCode: a.Error is "QueueFull" or "Cooldown" ? 429 : 409)
    };

    private static async Task<IResult> Find(JobPilotDbContext db, string owner, Guid? id, CancellationToken ct)
    {
        var run = await db.MatchingRuns.AsNoTracking().Where(x => x.UserId == owner && (id == null || x.Id == id)
            && !x.AlgorithmVersion.StartsWith(MatchingStore.DigestLedgerPrefix))
            .OrderByDescending(x => x.RequestedAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        return run == null ? Results.NotFound() : Results.Ok(RunInfo.From(run));
    }

    private static async Task<IResult> List([AsParameters] Filters f, MatchingStore store, Commutes commute, HttpRequest r, CancellationToken ct)
    {
        if (f.sort is not (null or "BestMatch") || f.q?.Trim().Length > 200 || f.page <= 0 || f.pageSize is < 1 or > 100 ||
            f.minScore is double score && !(score is >= 0 and <= 100) ||
            f.grade is not (null or "Excellent" or "Strong" or "Good" or "Partial" or "Low") ||
            f.mode is not (null or "RuleOnly" or "Hybrid"))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["query"] = ["Invalid recommendation filters."] });
        var page = await store.Read(r.Owner(), f.q?.Trim(), f.grade, f.minScore, f.mode, f.page ?? 1, f.pageSize ?? 20, ct);
        var states = await commute.States(r.Owner(), page.Items.Select(x => x.Job.Id).ToArray(), ct);
        return Results.Ok(page with { Items = page.Items.Select(x => x with
            { Commute = states.GetValueOrDefault(x.Job.Id, "Unavailable") }).ToArray() });
    }
}
