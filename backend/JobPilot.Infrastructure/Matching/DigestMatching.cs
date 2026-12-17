using JobPilot.Application.Matching;
using JobPilot.Domain.Digests;
using JobPilot.Domain.Matching;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Matching;

internal record Pick(Guid JobId, string Fingerprint, bool IsNew, Assessment Score);

public sealed partial class MatchingStore
{
    // Manual run status must also work before a site applies the optional Digest schema.
    public const string DigestLedgerPrefix = "digest:";

    private static IEnumerable<Ranked> Prioritize(IEnumerable<Ranked> pool, DateTime previous) =>
        Rank(pool).OrderByDescending(x => x.Candidate.Job.FirstDiscoveredAt > previous);

    internal async Task<Pick[]> PrepareDigest(DailyDigestRun run, Preferences profile, MatchingWorker worker, CancellationToken ct)
    {
        var owner = run.UserId;
        var previous = await db.DailyDigests.Where(x => x.UserId == owner && x.DigestDate < run.DigestDate)
            .OrderByDescending(x => x.DigestDate).Select(x => (DateTime?)x.DiscoveryCutoffAt).FirstOrDefaultAsync(ct)
            ?? run.StartedAt.AddDays(-7);
        var boundary = run.DigestDate.AddDays(-30);
        var recent = db.DailyDigests.Where(x => x.UserId == owner && x.DigestDate > boundary && x.DigestDate < run.DigestDate)
            .SelectMany(x => x.Items).Select(i => i.JobId);
        var ids = await db.Jobs.Where(j => !recent.Contains(j.Id)).Select(j => j.Id).ToArrayAsync(ct);
        var preliminary = new List<Ranked>();
        foreach (var candidate in await Candidates(owner, profile, ids, ct))
        {
            ct.ThrowIfCancellationRequested();
            if (candidate.Job.FirstDiscoveredAt <= run.StartedAt)
                preliminary.Add(new(candidate, Policy.Evaluate(profile, candidate, options)));
        }

        Dictionary<Guid, Analysis> semantic = [];
        if (options.Enabled)
        {
            var old = await db.JobMatchResults.AsNoTracking().Where(x => x.UserId == owner && x.AnalysisJson != null &&
                x.ExpiresAt > Now).ToDictionaryAsync(x => x.JobId, ct);
            var now = Now;
            var ledger = new MatchingRun
            {
                Id = run.Id, UserId = owner, RequestedAt = now, StartedAt = now, Status = RunState.Running,
                AlgorithmVersion = DigestLedgerPrefix + options.Version, ProfileFingerprint = run.ProfileFingerprint,
                CandidateCount = preliminary.Count, AnalysedCount = preliminary.Count
            };
            List<Pending> pending = [];
            var pool = preliminary.Where(x => x.Candidate.Job.FirstDiscoveredAt > previous).ToList();
            if (pool.Count(x => Qualified(x.Score)) < 20) pool = preliminary;
            Shortlist(Prioritize(pool, previous), profile, old, ledger, semantic, [], pending, Math.Min(40, options.Shortlist));
            if (pending.Count > 0)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(90));
                try
                {
                    run.FallbackReason = !client.Available ? "Unavailable" :
                        await worker.AnalyzeDigest(db, ledger, () => Analyze(ledger, pending, semantic, timeout.Token, run.PreferenceVersion), ct);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { run.FallbackReason = "Timeout"; }
            }
        }
        else run.FallbackReason = "Disabled";

        var scored = preliminary.Select(x => semantic.TryGetValue(x.Candidate.Job.Id, out var ai)
            ? new Ranked(x.Candidate, Policy.Evaluate(profile, x.Candidate, options, ai)) : x);
        return Prioritize(scored.Where(x => Qualified(x.Score)), previous).Take(40)
            .Select(x => new Pick(x.Candidate.Job.Id, x.Candidate.Fingerprint, x.Candidate.Job.FirstDiscoveredAt > previous, x.Score))
            .ToArray();
    }

    internal async Task<Pick[]> Revalidate(string owner, Preferences profile, Pick[] picks, CancellationToken ct)
    {
        var current = (await Candidates(owner, profile, picks.Select(x => x.JobId).ToArray(), ct))
            .ToDictionary(x => x.Job.Id);
        return picks.Where(x => current.TryGetValue(x.JobId, out var c) && c.Fingerprint == x.Fingerprint).Take(20).ToArray();
    }
}
