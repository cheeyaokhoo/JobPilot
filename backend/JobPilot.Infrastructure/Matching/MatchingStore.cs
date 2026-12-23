using System.Text.Json;
using System.Data;
using JobPilot.Application.Discovery;
using JobPilot.Application.Explorer;
using JobPilot.Application.Matching;
using JobPilot.Application.SearchProfiles;
using JobPilot.Domain.Matching;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JobPilot.Infrastructure.Matching;

public sealed record Recommendation(JobItem Job, double MatchScore, double RankingScore, double EvidenceCoverage,
    string MatchGrade, string AnalysisMode, Dimension[] Breakdown, string[] MatchedSkills, string[] RelatedSkills,
    string[] MissingSkills, string[] UnknownRequirements, string[] Strengths, string[] Concerns, string Summary,
    DateTime EvaluatedAt, DateTime ExpiresAt, string Freshness, string Commute = "NotCalculated");
public sealed record RecommendationPage(Recommendation[] Items, Pagination Pagination);

public sealed partial class MatchingStore(JobPilotDbContext db, IJobExplorer explorer, MatchingOptions options,
    TimeProvider clock, SemanticClient client, MatchingBudget budget, ILogger<MatchingStore> log)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> Snapshot(CancellationToken ct) =>
        db.Database.BeginTransactionAsync(db.Database.IsSqlite() ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead, ct);

    public async Task<Preferences?> Profile(string owner, CancellationToken ct, bool validate = false)
    {
        var p = await db.SearchProfiles.AsNoTracking().AsSplitQuery().Include(x => x.Keywords).Include(x => x.Skills)
            .Include(x => x.Locations).Include(x => x.EmploymentTypes).Include(x => x.WorkArrangements)
            .SingleOrDefaultAsync(x => x.UserId == owner && x.IsEnabled, ct);
        if (p == null) return null;
        if (validate)
        {
            var request = new SearchProfileRequest(p.IsEnabled,
                new(p.MinimumSalary, p.MaximumSalary, p.SalaryCurrency, p.SalaryPeriod,
                    p.EmploymentTypes.Select(x => x.Type).ToArray(), p.WorkArrangements.Select(x => x.Type).ToArray()),
                p.Keywords.Select(x => new SearchKeywordRequest(x.Keyword, x.Type)).ToArray(),
                p.Locations.Select(x => new SearchLocationRequest(x.CountryCode, x.State, x.City)).ToArray(),
                new(p.HighestEducation, p.FieldOfStudy, p.YearsOfExperience, p.Skills.Select(x => x.SkillName).ToArray()));
            if (SearchProfileApi.ValidateSearchProfile(request).Count > 0) return null;
        }
        return Preferences.From(p);
    }

    private async Task<List<Candidate>> Candidates(string owner, Preferences p, Guid[]? ids, CancellationToken ct)
    {
        List<Candidate> result = [];
        var jobs = db.Jobs.AsNoTracking();
        if (ids != null) jobs = jobs.Where(j => ids.Contains(j.Id));
        var content = await jobs.Select(j => new { j.Id, j.Description, j.ExperienceLevel }).ToListAsync(ct);
        var now = clock.GetUtcNow();
        foreach (var chunk in content.Chunk(500))
        {
            var summaries = await explorer.Summaries(owner, chunk.Select(x => x.Id).ToArray(), now, ct);
            foreach (var row in chunk)
                if (summaries.TryGetValue(row.Id, out var job) && Policy.Eligible(p, job))
                    result.Add(new(job, row.Description, row.ExperienceLevel));
        }
        return result;
    }

    private sealed record Ranked(Candidate Candidate, Assessment Score);
    private static IOrderedEnumerable<Ranked> Rank(IEnumerable<Ranked> items) => items
        .OrderByDescending(x => x.Score.RankingScore).ThenByDescending(x => x.Score.EvidenceCoverage)
        .ThenByDescending(x => x.Candidate.Job.Availability == Availability.Active)
        .ThenByDescending(x => x.Candidate.Job.PublishedAt ?? x.Candidate.Job.FirstDiscoveredAt)
        .ThenBy(x => x.Candidate.Job.Id);
    private bool Qualified(Assessment score) => score.MatchScore.HasValue && score.EvidenceCoverage >= options.MinimumCoverage;

    public async Task<RecommendationPage> Read(string owner, string? q, string? grade, double? minScore,
        string? mode, int page, int pageSize, CancellationToken ct)
    {
        await using var snapshot = await Snapshot(ct);
        var profile = await Profile(owner, ct);
        List<Ranked> eligible = [];
        var now = Now;
        var fp = profile == null ? "" : Policy.Hash(profile);
        var version = options.Version;
        var rows = await db.JobMatchResults.AsNoTracking().Where(x => x.UserId == owner && x.ExpiresAt > now &&
            x.ProfileFingerprint == fp && x.AlgorithmVersion == version && x.FinalScore != null &&
            x.EvidenceCoverage >= options.MinimumCoverage).ToDictionaryAsync(x => x.JobId, ct);
        if (profile != null && rows.Count > 0)
            foreach (var c in await Candidates(owner, profile, rows.Keys.ToArray(), ct))
            {
                var r = rows[c.Job.Id];
                if (r.JobFingerprint != c.Fingerprint) continue;
                if (r.AnalysisJson != null && (!options.Enabled || SemanticInput.Prepare(profile, c)?.Key(options) != r.SemanticFingerprint)) continue;
                eligible.Add(new(c, JsonSerializer.Deserialize<Assessment>(r.ScoreBreakdownJson)!));
            }
        var list = Rank(eligible).Take(options.Target).Where(x =>
            (q == null || $"{x.Candidate.Job.Title} {x.Candidate.Job.CompanyName} {x.Candidate.Description}".Contains(q, StringComparison.OrdinalIgnoreCase))
            && (grade == null || grade == x.Score.MatchGrade) && !(x.Score.MatchScore < minScore)
            && (mode == null || mode == x.Score.AnalysisMode)).ToArray();
        var pages = (list.Length + pageSize - 1) / pageSize;
        var items = list.Skip((int)Math.Min(list.Length, (long)(page - 1) * pageSize)).Take(pageSize).Select(x =>
        {
            var s = x.Score;
            var a = s.Evidence;
            var r = rows[x.Candidate.Job.Id];
            return new Recommendation(x.Candidate.Job, s.MatchScore!.Value, s.RankingScore!.Value, s.EvidenceCoverage,
                s.MatchGrade!, s.AnalysisMode, s.Breakdown, a.MatchedSkills, a.RelatedSkills, a.MissingSkills, a.UnknownRequirements,
                a.Strengths, a.Concerns, a.Summary, r.EvaluatedAt, r.ExpiresAt, "Current");
        }).ToArray();
        return new(items, new(page, pageSize, list.Length, pages, page < pages, page > 1));
    }

    private sealed record Pending(Guid JobId, string Reference, SemanticInput Data);

    private async Task<string?> Analyze(MatchingRun run, List<Pending> pending,
        Dictionary<Guid, Analysis> results, CancellationToken ct, Guid? preferenceVersion = null)
    {
        string? error = null;
        if (pending.Count > 0 && !client.Available) return "Unavailable";
        foreach (var group in pending.Chunk(options.BatchSize))
        {
            var batch = group;
            for (var attempt = 0; attempt <= options.MaxRetry; attempt++)
            {
                if (attempt > 0) await Task.Delay(TimeSpan.FromSeconds(1), clock, ct);
                var profile = await Profile(run.UserId!, ct);
                if (profile == null || Policy.Hash(profile) != run.ProfileFingerprint)
                    throw new InvalidOperationException("Profile changed");
                if (preferenceVersion.HasValue && !await db.DigestPreferences.AnyAsync(x =>
                    x.UserId == run.UserId && x.Enabled && x.Version == preferenceVersion.Value, ct))
                    return "SettingsChanged";
                var n = await budget.Reserve(db, run, batch.Length, attempt > 0, ct);
                if (n == 0) return "BudgetExhausted";
                if (n < batch.Length) error = "BudgetExhausted";
                batch = batch.Take(n).ToArray();
                var reply = await client.Send(batch.ToDictionary(x => x.Reference, x => x.Data), ct);
                await MatchingBudget.Record(db, run, reply);
                foreach (var issue in reply.Issues)
                    log.LogWarning("Matching {Stage} {Code} at {Field} for {Reference}. Accepted {Accepted}, rejected {Rejected}",
                        issue.Stage, issue.Code, issue.Field, issue.Reference, reply.Accepted, reply.Rejected);
                foreach (var job in batch)
                    if (reply.Items.TryGetValue(job.Reference, out var analysis)) results[job.JobId] = analysis;
                if (reply.Error == null) break;
                if (reply.Retryable && attempt < options.MaxRetry) continue;
                error = reply.Error;
                if (error.StartsWith("HTTP", StringComparison.Ordinal) || error is "Network" or "Timeout") return error;
                break;
            }
        }
        return error;
    }

    private void Shortlist(IEnumerable<Ranked> ordered, Preferences p, Dictionary<Guid, JobMatchResult> old,
        MatchingRun run, Dictionary<Guid, Analysis> semantic, Dictionary<Guid, string> keys, List<Pending> pending, int limit)
    {
        int shortlisted = 0;
        if (options.Enabled)
            foreach (var item in ordered)
            {
                var c = item.Candidate;
                if (!item.Score.MatchScore.HasValue && !CareerPolicy.CanResolve(p, c)) continue;
                var input = SemanticInput.Prepare(p, c, out var reason);
                if (reason != null) log.LogDebug("Matching input preparation: {Reason}", reason);
                if (input == null) continue;
                shortlisted++;
                var key = keys[c.Job.Id] = input.Key(options);
                if (old.TryGetValue(c.Job.Id, out var previous) && previous.SemanticFingerprint == key &&
                    previous.ExpiresAt > Now && previous.AnalysisJson != null)
                {
                    semantic[c.Job.Id] = JsonSerializer.Deserialize<Analysis>(previous.AnalysisJson)!;
                    run.CacheHitCount++;
                }
                else if (shortlisted <= limit)
                    pending.Add(new(c.Job.Id, Guid.NewGuid().ToString("N"), input));
            }
    }

    public async Task Execute(Guid id, CancellationToken ct)
    {
        var run = await db.MatchingRuns.SingleAsync(x => x.Id == id, ct);
        if (run.CompletedAt != null || run.UserId is not string owner) return;
        run.StartedAt = Now;
        run.Status = RunState.Running;
        await db.SaveChangesAsync(ct);
        var p = await Profile(owner, ct);
        if (p == null || run.ProfileFingerprint != Policy.Hash(p) || run.AlgorithmVersion != options.Version ||
            await db.MatchingRuns.AnyAsync(x => x.UserId == owner && x.RequestedAt > run.RequestedAt, ct))
            throw new InvalidOperationException("Obsolete run");
        var candidates = await Candidates(owner, p, null, ct);
        run.CandidateCount = candidates.Count;
        await db.SaveChangesAsync(ct);
        var old = await db.JobMatchResults.Where(x => x.UserId == owner).ToDictionaryAsync(x => x.JobId, ct);
        List<Ranked> preliminary = [];
        foreach (var c in candidates)
        {
            ct.ThrowIfCancellationRequested();
            preliminary.Add(new(c, Policy.Evaluate(p, c, options)));
        }
        run.AnalysedCount = preliminary.Count;
        Dictionary<Guid, Analysis> semantic = [];
        Dictionary<Guid, string> keys = [];
        List<Pending> pending = [];
        Shortlist(Rank(preliminary), p, old, run, semantic, keys, pending, options.Shortlist);
        await db.SaveChangesAsync(ct);
        var error = await Analyze(run, pending, semantic, ct);
        // Publish the complete set and its terminal status together, after all external calls.
        await using var publication = await Snapshot(ct);
        var current = await Profile(owner, ct);
        if (current == null || Policy.Hash(current) != run.ProfileFingerprint ||
            !await db.MatchingRuns.AnyAsync(x => x.Id == id && x.UserId == owner && x.Status == RunState.Running, ct) ||
            await db.MatchingRuns.AnyAsync(x => x.UserId == owner && x.RequestedAt > run.RequestedAt, ct))
            throw new InvalidOperationException("Obsolete run");

        var now = Now;
        var fresh = (await Candidates(owner, p, candidates.Select(x => x.Job.Id).ToArray(), ct)).ToDictionary(x => x.Job.Id);
        var requested = pending.Select(x => x.JobId).ToHashSet();
        var qualified = 0;
        foreach (var (candidate, rule) in preliminary)
        {
            var jobId = candidate.Job.Id;
            if (!fresh.TryGetValue(jobId, out var c) || c.Fingerprint != candidate.Fingerprint) continue;
            var ai = semantic.GetValueOrDefault(jobId);
            if (!old.TryGetValue(jobId, out var row))
            {
                row = new() { JobId = jobId, UserId = owner };
                db.JobMatchResults.Add(row);
            }
            if (ai == null || requested.Contains(jobId)) row.ExpiresAt = now.AddDays(options.CacheDays);
            else if (row.ExpiresAt <= now) continue;
            var score = ai == null ? rule : Policy.Evaluate(p, c, options, ai);
            if (Qualified(score)) qualified++;
            row.RunId = id;
            row.ProfileFingerprint = run.ProfileFingerprint;
            row.AlgorithmVersion = run.AlgorithmVersion;
            row.JobFingerprint = c.Fingerprint;
            row.SemanticFingerprint = keys.GetValueOrDefault(jobId, "");
            row.AnalysisJson = ai == null ? null : JsonSerializer.Serialize(ai);
            row.ScoreBreakdownJson = JsonSerializer.Serialize(score);
            row.FinalScore = score.MatchScore;
            row.RankingScore = score.RankingScore;
            row.EvidenceCoverage = score.EvidenceCoverage;
            row.EvaluatedAt = now;
        }
        run.RecommendedCount = Math.Min(options.Target, qualified);
        run.CompletedAt = Now;
        run.ErrorSummary = error;
        run.Status = error == null ? RunState.Succeeded : RunState.PartialFailure;
        await db.SaveChangesAsync(ct);
        await publication.CommitAsync(ct);
    }
}
