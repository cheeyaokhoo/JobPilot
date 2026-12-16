using System.Text.Json;
using JobPilot.Application.Matching;
using JobPilot.Domain.Matching;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Matching;

public sealed record Attempt(DateTime At, int Jobs, bool Retry, string? Failure = "Unconfirmed",
    int? Input = null, int? Output = null);

public sealed record RunInfo(Guid Id, RunState Status, DateTime RequestedAt, DateTime? StartedAt, DateTime? CompletedAt,
    int CandidateCount, int AnalysedCount, int RecommendedCount, int CacheHitCount, int AiAnalysisAttemptCount,
    int AiRequestCount, int Retries, int FailedRequests, long? InputTokens, long? OutputTokens, string? ErrorSummary)
{
    public static RunInfo From(MatchingRun r)
    {
        var a = MatchingBudget.Attempts(r.AttemptsJson);
        return new(r.Id, r.Status, r.RequestedAt, r.StartedAt, r.CompletedAt, r.CandidateCount, r.AnalysedCount,
            r.RecommendedCount, r.CacheHitCount, a.Sum(x => x.Jobs), a.Count, a.Count(x => x.Retry),
            a.Count(x => x.Failure != null),
            a.Count > 0 && a.All(x => x.Input.HasValue) ? a.Sum(x => (long)x.Input!.Value) : null,
            a.Count > 0 && a.All(x => x.Output.HasValue) ? a.Sum(x => (long)x.Output!.Value) : null, r.ErrorSummary);
    }
}

// One instance per host. Only the short read/commit section is serialized, never HTTP.
public sealed class MatchingBudget(MatchingOptions options, TimeProvider clock)
{
    private readonly SemaphoreSlim gate = new(1);
    private static readonly TimeZoneInfo Malaysia = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kuala_Lumpur");
    internal static List<Attempt> Attempts(string json) => JsonSerializer.Deserialize<List<Attempt>>(json)!;

    public async Task<int> Reserve(JobPilotDbContext db, MatchingRun run, int wanted, bool retry, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var start = TimeZoneInfo.ConvertTimeToUtc(TimeZoneInfo.ConvertTimeFromUtc(now, Malaysia).Date, Malaysia);
            var rows = await db.MatchingRuns.AsNoTracking().Where(x => x.LastAttemptAt >= start)
                .Select(x => new { x.UserId, x.AttemptsJson }).ToListAsync(ct);
            var global = options.DailyGlobal;
            var mine = options.DailyPerUser;
            var requests = options.DailyRequests;
            foreach (var row in rows)
                foreach (var a in Attempts(row.AttemptsJson).Where(x => x.At >= start))
                {
                    global -= a.Jobs;
                    if (row.UserId == run.UserId) mine -= a.Jobs;
                    requests--;
                }
            var n = Math.Min(wanted, Math.Min(mine, global));
            if (n <= 0 || requests <= 0 || !await db.MatchingRuns.AnyAsync(r => r.Id == run.Id &&
                r.UserId == run.UserId && r.UserId != null && r.CompletedAt == null, ct)) return 0;
            var attempts = Attempts(run.AttemptsJson);
            attempts.Add(new(now, n, retry));
            run.LastAttemptAt = now;
            run.AttemptsJson = JsonSerializer.Serialize(attempts);
            await db.SaveChangesAsync(ct);
            return n;
        }
        finally { gate.Release(); }
    }

    public static async Task Record(JobPilotDbContext db, MatchingRun run, BatchResult response)
    {
        var attempts = Attempts(run.AttemptsJson);
        attempts[^1] = attempts[^1] with { Failure = response.Error, Input = response.Input, Output = response.Output };
        run.AttemptsJson = JsonSerializer.Serialize(attempts);
        await db.SaveChangesAsync();
    }
}
