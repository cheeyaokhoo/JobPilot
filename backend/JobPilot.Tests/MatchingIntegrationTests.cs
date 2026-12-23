using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobPilot.Application.Matching;
using JobPilot.Domain.Matching;
using JobPilot.Domain.SearchProfiles;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Matching;
using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using static JobPilot.Tests.MatchingClientTests;

namespace JobPilot.Tests;

public partial class MatchingIntegrationTests : IAsyncLifetime
{
    private const string Runs = "/api/v1/matching/runs", Recs = "/api/v1/recommendations";
    private readonly MatchingOptions settings = new() { Shortlist = 2, BatchSize = 2, Capacity = 1 };
    private ExplorerFixture fixture = null!;
    private HttpClient User => fixture.User;
    private IServiceScope Scope() => fixture.Factory.Services.CreateScope();
    private static JobPilotDbContext Db(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
    private int calls;
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool block;
    private int firstResponse;
    private string owner = null!;
    private Fake fake = null!;
    private bool? rejectSynthetic;
    private bool noScore;
    private readonly SafeLog diagnostics = new();

    private sealed class SafeLog : ILogger<MatchingStore>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }

    private async Task<HttpResponseMessage> Provider(HttpRequestMessage request, CancellationToken ct)
    {
        using var scope = Scope();
        var run = await Db(scope).MatchingRuns.AsNoTracking().SingleAsync(x => x.CompletedAt == null, ct);
        calls++;
        Assert.True(RunInfo.From(run).AiRequestCount > 0);
        started.TrySetResult();
        if (block) await release.Task.WaitAsync(ct);
        if (calls == 1 && firstResponse != 0) return new((HttpStatusCode)firstResponse);
        using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
        using var data = JsonDocument.Parse(json.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
        if (rejectSynthetic is bool reject)
        {
            var input = Assert.Single(data.RootElement.EnumerateArray());
            var dto = input.GetProperty("data");
            Assert.Equal(SemanticReliabilityTests.Smoke.Skills, dto.GetProperty("skills").Deserialize<string[]>());
            Assert.Contains("restful apis", dto.GetProperty("excerpt").GetString());
            Assert.Contains("azure devops is preferred", dto.GetProperty("excerpt").GetString());
            Assert.Equal(JsonValueKind.Null, dto.GetProperty("years").ValueKind);
            Assert.Equal(JsonValueKind.Null, dto.GetProperty("requiredYears").ValueKind);
            var result = new
            {
                jobReference = input.GetProperty("jobReference").GetString(),
                roleMatch = noScore ? (int?)null : 90,
                skillMatch = noScore ? (int?)null : 80,
                experienceMatch = reject && !noScore ? 50 : (int?)null,
                matchedSkills = SemanticReliabilityTests.Smoke.Skills,
                relatedSkills = new[] { ".NET", "Relational databases" },
                missingSkills = new[] { "Docker", "Azure DevOps" },
                unknownRequirements = new[] { "Experience" },
                strengths = new[] { "Backend alignment" },
                concerns = new[] { "Preferred tools not evidenced" },
                summary = "Synthetic comparison"
            };
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Envelope(result)) };
        }
        var items = data.RootElement.EnumerateArray().Select(x => Item(x.GetProperty("jobReference").GetString()!)).ToArray();
        return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Envelope(items)) };
    }

    public async Task InitializeAsync()
    {
        fake = new Fake(Provider);
        fixture = new ExplorerFixture
        {
            ConfigureTestServices = s =>
            {
                s.AddSingleton(settings);
                s.AddSingleton(fake.Client(settings));
                s.AddSingleton<ILogger<MatchingStore>>(diagnostics);
            }
        };
        await fixture.InitializeAsync();
        using var scope = Scope();
        var db = Db(scope);
        var p = await db.SearchProfiles.SingleAsync();
        owner = p.UserId;
        p.MinimumSalary = 3000;
        p.Keywords.Add(new() { Keyword = "Engineer" });
        // The shared Explorer seeds use a list of tools and "Lead" as titles for these two IDs.
        // Give the matching, budget and cutoff fixtures an explicit occupation.
        await db.Jobs.Where(j => j.Id == ExplorerFixture.Id(1) || j.Id == ExplorerFixture.Id(2))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Title, j => j.Title + " Engineer"));
        p.Skills.Add(new() { SkillName = "C#" });
        p.WorkArrangements.Add(new() { Type = WorkArrangement.Hybrid });
        p.EmploymentTypes.Add(new() { Type = EmploymentType.FullTime });
        p.Locations.Add(new() { CountryCode = "MY", City = "Petaling Jaya" });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        release.TrySetResult();
        await fixture.DisposeAsync();
        fake.Dispose();
    }

    private static async Task Token(HttpClient c)
    {
        var token = await c.GetFromJsonAsync<JsonElement>("/api/v1/security/csrf-token");
        c.DefaultRequestHeaders.Add("X-XSRF-TOKEN", token.GetProperty("requestToken").GetString());
    }
    private static async Task<JsonElement> Send(HttpClient client, string url, int status = 200, bool post = false)
    {
        using var response = post ? await client.PostAsync(url, null) : await client.GetAsync(url);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return status is 200 or 202 ? await response.Content.ReadFromJsonAsync<JsonElement>() : default;
    }
    private async Task<JsonElement> Finish(string expected)
    {
        for (int n = 0; n < 250; n++)
        {
            var run = await Send(User, Runs + "/latest");
            if (run.GetProperty("completedAt").ValueKind != JsonValueKind.Null)
            {
                Assert.Equal(expected, run.GetProperty("status").GetString());
                return run;
            }
            await Task.Delay(40);
        }
        throw new TimeoutException();
    }

    [Fact]
    public async Task PrivateRoutesPaginationAndFreshEligibility()
    {
        using var anonymous = fixture.Factory.CreateClient();
        await Send(anonymous, Recs, 401);
        await Send(User, Runs, 400, true);
        await Token(User);
        var paths = (await User.GetFromJsonAsync<JsonElement>("/openapi/v1.json")).GetProperty("paths").EnumerateObject()
            .Where(x => x.Name.StartsWith(Runs) || x.Name.StartsWith(Recs)).ToArray();
        Assert.Equal(6, paths.Length);
        var id = (await Send(User, Runs, 202, true)).GetProperty("id").GetGuid();
        var run = await Finish("Succeeded");
        Assert.Equal(20, run.GetProperty("recommendedCount").GetInt32());
        await Send(User, Runs, 429, true);
        await Send(User, Recs + "?pageSize=101", 400);
        await Send(User, Recs + "?grade=Other", 400);
        await Send(User, Recs + "?minScore=-1", 400);
        fixture.Reads.Clear();
        var list = await Send(User, Recs + "?pageSize=1");
        var reads = fixture.Reads.Count;
        Assert.Equal(20, list.GetProperty("pagination").GetProperty("totalItems").GetInt32());
        fixture.Reads.Clear();
        var all = await Send(User, Recs);
        Assert.Equal(reads, fixture.Reads.Count);
        Assert.InRange(reads, 1, 14);
        var item = list.GetProperty("items")[0];
        var job = item.GetProperty("job").GetProperty("id").GetGuid();
        Assert.Equal(job, all.GetProperty("items")[0].GetProperty("job").GetProperty("id").GetGuid());
        var filtered = await Send(User, Recs + "?q=Engineer&mode=RuleOnly&grade=Excellent&minScore=90&pageSize=1&page=2");
        Assert.Equal(20, filtered.GetProperty("pagination").GetProperty("totalItems").GetInt32());
        Assert.NotEqual(job, filtered.GetProperty("items")[0].GetProperty("job").GetProperty("id").GetGuid());
        await Send(User, Recs + "/" + job);
        using var scope = Scope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var account = new ApplicationUser { UserName = "second@example.test", Email = "second@example.test", EmailConfirmed = true };
        Assert.True((await manager.CreateAsync(account, "Test!Password234")).Succeeded);
        Assert.True((await manager.AddToRoleAsync(account, RoleNames.User)).Succeeded);
        foreach (var role in new[] { "second", RoleNames.Admin })
        {
            using var other = await fixture.Login(role);
            await Token(other);
            await Send(other, Runs + "/" + id, 404);
            await Send(other, Runs + "/" + id + "/cancel", 404, true);
            await Send(other, Recs + "/" + job, 404);
            await Send(other, Runs, 409, true);
        }
        var personal = "/api/v1/my-jobs/" + job;
        (await User.PutAsync(personal + "/ignored", null)).EnsureSuccessStatusCode();
        await Send(User, Recs + "/" + job, 404);
        (await User.DeleteAsync(personal + "/ignored")).EnsureSuccessStatusCode();
        (await User.PutAsync(personal + "/application", null)).EnsureSuccessStatusCode();
        await Send(User, Recs + "/" + job, 404);
        (await User.PatchAsJsonAsync(personal + "/application/status", new { status = "NotApplied" })).EnsureSuccessStatusCode();
        await Send(User, Recs + "/" + job);
        await Db(scope).JobSourceListings.Where(x => x.JobId == job).ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.SourceStatus, JobPilot.Domain.Jobs.JobSourceStatus.Closed));
        await Send(User, Recs + "/" + job, 404);
        // Age evidence independently of the result TTL and the authentication cookie.
        var stale = fixture.Now.AddDays(-7);
        await Db(scope).JobSourceListings.ExecuteUpdateAsync(s => s.SetProperty(x => x.LastVerifiedAt, stale));
        Assert.Empty((await Send(User, Recs)).GetProperty("items").EnumerateArray());
        Assert.Equal(0, calls);
        Assert.Equal(0, fixture.Outbound);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SyntheticSmokeThroughWorker(bool reject) => await CheckSynthetic(reject);

    [Fact]
    public async Task AllNullScoresConsumeOneAttemptAndFallBackWithoutCaching()
    {
        noScore = true;
        await CheckSynthetic(true);
    }

    private async Task CheckSynthetic(bool reject)
    {
        settings.Enabled = true;
        settings.Shortlist = settings.BatchSize = settings.DailyPerUser = settings.DailyRequests = settings.DailyGlobal = 1;
        settings.MaxRetry = 0;
        settings.MaxOutputTokens = 512;
        rejectSynthetic = reject;
        using var scope = Scope();
        var db = Db(scope);
        var id = ExplorerFixture.Id(1);
        await db.JobSourceListings.Where(x => x.JobId != id).ExecuteUpdateAsync(s => s.SetProperty(x => x.SourceStatus, JobPilot.Domain.Jobs.JobSourceStatus.Closed));
        await db.Jobs.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Title, SemanticReliabilityTests.Title)
            .SetProperty(x => x.Description, SemanticReliabilityTests.Description));
        await db.SearchProfiles.ExecuteDeleteAsync();
        db.SearchProfiles.Add(new SearchProfile
        {
            Id = Guid.NewGuid(),
            UserId = owner,
            Keywords = SemanticReliabilityTests.Smoke.Roles.Select(x => new SearchKeyword { Id = Guid.NewGuid(), Keyword = x }).ToList(),
            Skills = SemanticReliabilityTests.Smoke.Skills.Select(x => new SearchSkill { Id = Guid.NewGuid(), SkillName = x }).ToList()
        });
        await db.SaveChangesAsync();
        await Token(User);
        await Send(User, Runs, 202, true);
        var run = await Finish(reject ? "PartialFailure" : "Succeeded");
        Assert.Equal(1, calls);
        Assert.Equal(1, run.GetProperty("aiRequestCount").GetInt32());
        Assert.Equal(1, run.GetProperty("aiAnalysisAttemptCount").GetInt32());
        Assert.Equal(0, run.GetProperty("retries").GetInt32());
        Assert.Equal(reject ? 1 : 0, run.GetProperty("failedRequests").GetInt32());
        var item = await Send(User, Recs + "/" + id);
        Assert.Equal(reject ? "RuleOnly" : "Hybrid", item.GetProperty("analysisMode").GetString());
        Assert.Equal(.55, item.GetProperty("evidenceCoverage").GetDouble());
        Assert.Equal(reject ? 84.41558441558442 : 84.49350649350649, item.GetProperty("matchScore").GetDouble(), 8);
        Assert.Equal(reject ? 65.42207792207793 : 65.48246753246752, item.GetProperty("rankingScore").GetDouble(), 8);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("breakdown")[6].GetProperty("score").ValueKind);
        Assert.DoesNotContain("MustBeNull", item.ToString());
        if (reject)
        {
            var expected = noScore ? "Semantic NoScore at roleMatch|skillMatch" : "Semantic MustBeNull at experienceMatch";
            Assert.Contains(diagnostics.Messages, s => s.Contains(expected) && s.Contains("Accepted 0, rejected 1"));
            Assert.DoesNotContain("NoScore", item.ToString());
        }
        Assert.Equal(reject, (await db.JobMatchResults.AsNoTracking().SingleAsync()).AnalysisJson == null);
        fixture.Now = fixture.Now.AddMinutes(31);
        await Send(User, Runs, 202, true);
        var next = await Finish(reject ? "PartialFailure" : "Succeeded");
        Assert.Equal(reject ? 0 : 1, next.GetProperty("cacheHitCount").GetInt32());
        if (reject) Assert.Equal("BudgetExhausted", next.GetProperty("errorSummary").GetString());
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(402)]
    [InlineData(429)]
    public async Task DurableAttemptsRetryFallbackAndReuse(int code)
    {
        settings.Enabled = true;
        settings.DailyPerUser = 4;
        firstResponse = code;
        await Token(User);
        await Send(User, Runs, 202, true);
        var retry = code == 429;
        var run = await Finish(retry ? "Succeeded" : "PartialFailure");
        Assert.Equal(retry ? 2 : 1, calls);
        Assert.Equal(calls * 2, run.GetProperty("aiAnalysisAttemptCount").GetInt32());
        Assert.Equal(1, run.GetProperty("failedRequests").GetInt32());
        Assert.Equal(JsonValueKind.Null, run.GetProperty("inputTokens").ValueKind);
        var list = await Send(User, Recs);
        Assert.Equal(retry ? "Hybrid" : "RuleOnly", list.GetProperty("items")[0].GetProperty("analysisMode").GetString());
        Assert.Equal(retry ? 2 : 1, calls);
        if (!retry) return;
        fixture.Now = fixture.Now.AddMinutes(31);
        using var scope = Scope();
        await Db(scope).SearchProfiles.ExecuteUpdateAsync(s => s.SetProperty(x => x.MinimumSalary, 3100m));
        Assert.Empty((await Send(User, Recs)).GetProperty("items").EnumerateArray());
        await Send(User, Runs, 202, true);
        run = await Finish("Succeeded");
        Assert.Equal(2, run.GetProperty("cacheHitCount").GetInt32());
        Assert.Equal(0, run.GetProperty("aiRequestCount").GetInt32());
        fixture.Now = fixture.Now.AddMinutes(31);
        settings.Prompt = "changed";
        await Send(User, Runs, 202, true);
        run = await Finish("PartialFailure");
        Assert.Equal("BudgetExhausted", run.GetProperty("errorSummary").GetString());
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProgressOverlapCancellationOrProfileChange(bool cancel)
    {
        settings.Enabled = true;
        block = true;
        await Token(User);
        var id = (await Send(User, Runs, 202, true)).GetProperty("id").GetGuid();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var progress = await Send(User, Runs + "/" + id);
        Assert.Equal("Running", progress.GetProperty("status").GetString());
        Assert.True(progress.GetProperty("analysedCount").GetInt32() > 0);
        await Send(User, Runs, 409, true);
        using var admin = await fixture.Login(RoleNames.Admin);
        await Token(admin);
        await Send(admin, Runs, 429, true);
        using var scope = Scope();
        if (cancel) await Send(User, Runs + "/" + id + "/cancel", 202, true);
        else
        {
            await Db(scope).SearchProfiles.ExecuteUpdateAsync(s => s.SetProperty(x => x.YearsOfExperience, 5m));
            release.TrySetResult();
        }
        await Finish(cancel ? "Cancelled" : "Failed");
        Assert.Empty(await Db(scope).JobMatchResults.ToListAsync());
    }

    [Fact]
    public async Task ReuseDoesNotExtendSemanticExpiry()
    {
        settings.Enabled = true;
        await Token(User);
        await Send(User, Runs, 202, true);
        await Finish("Succeeded");
        using var scope = Scope();
        var rows = Db(scope).JobMatchResults.AsNoTracking().Where(x => x.AnalysisJson != null);
        var expiry = fixture.Now.UtcDateTime.AddDays(7);
        Assert.Equal(2, await rows.CountAsync());
        Assert.All(await rows.ToListAsync(), row => Assert.Equal(expiry, row.ExpiresAt));
        fixture.Now = fixture.Now.AddMinutes(31);
        await Send(User, Runs, 202, true);
        var reuse = await Finish("Succeeded");
        Assert.Equal(2, reuse.GetProperty("cacheHitCount").GetInt32());
        Assert.Equal(0, reuse.GetProperty("aiRequestCount").GetInt32());
        Assert.All(await rows.ToListAsync(), row => Assert.Equal(expiry, row.ExpiresAt));
        fixture.Now = new DateTimeOffset(expiry);
        Assert.Empty((await Send(User, Recs + "?mode=Hybrid")).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task CancellationBetweenBatchesRetainsTheFirstDebitAndPreviousPublication()
    {
        await Token(User);
        var published = (await Send(User, Runs, 202, true)).GetProperty("id").GetGuid();
        await Finish("Succeeded");
        settings.Enabled = true;
        settings.BatchSize = 1;
        using var scope = Scope();
        var db = Db(scope);
        var store = scope.ServiceProvider.GetRequiredService<MatchingStore>();
        var run = new MatchingRun
        {
            UserId = owner,
            RequestedAt = fixture.Now.AddMinutes(31).UtcDateTime,
            ProfileFingerprint = Policy.Hash((await store.Profile(owner, default))!),
            AlgorithmVersion = settings.Version
        };
        db.Add(run);
        await db.SaveChangesAsync();
        using var cancel = new CancellationTokenSource();
        // Stop after recording the first response, before the next reservation.
        db.SavedChanges += (_, _) =>
        {
            if (RunInfo.From(run).InputTokens == 101) cancel.Cancel();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.Execute(run.Id, cancel.Token));
        Assert.Equal(1, calls);
        Assert.Equal(1, RunInfo.From(await db.MatchingRuns.AsNoTracking().SingleAsync(x => x.Id == run.Id)).AiRequestCount);
        Assert.Equal(published, Assert.Single(await db.JobMatchResults.Select(x => x.RunId).Distinct().ToArrayAsync()));
    }

    [Fact]
    public async Task OlderRunCannotReplaceNewerResults()
    {
        await Token(User);
        var id = (await Send(User, Runs, 202, true)).GetProperty("id").GetGuid();
        await Finish("Succeeded");
        using var scope = Scope();
        var db = Db(scope);
        var first = await db.MatchingRuns.SingleAsync();
        var obsolete = new MatchingRun
        {
            UserId = owner,
            RequestedAt = first.RequestedAt.AddMinutes(-1),
            ProfileFingerprint = first.ProfileFingerprint,
            AlgorithmVersion = first.AlgorithmVersion
        };
        db.Add(obsolete);
        await db.SaveChangesAsync();
        var store = scope.ServiceProvider.GetRequiredService<MatchingStore>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.Execute(obsolete.Id, default));
        Assert.Equal(id, Assert.Single(await db.JobMatchResults.Select(r => r.RunId).Distinct().ToArrayAsync()));
    }

    [Fact]
    public async Task PartialBatchCommitsIndependentResultsAndExactUsage()
    {
        settings.Enabled = true;
        settings.DailyPerUser = 1;
        await Token(User);
        await Send(User, Runs, 202, true);
        var run = await Finish("PartialFailure");
        Assert.Equal(1, run.GetProperty("aiAnalysisAttemptCount").GetInt32());
        Assert.Equal(101, run.GetProperty("inputTokens").GetInt64());
        Assert.Equal(50, run.GetProperty("outputTokens").GetInt64());
        using var scope = Scope();
        var db = Db(scope);
        var hybrid = await db.JobMatchResults.AsNoTracking().SingleAsync(r => r.AnalysisJson != null);
        Assert.True(await db.JobMatchResults.AnyAsync(r => r.AnalysisJson == null));
        await db.Jobs.Where(x => x.Id == hybrid.JobId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Description, "Updated role"));
        await Send(User, Recs + "/" + hybrid.JobId, 404);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ConcurrentReservationRestartAndMalaysiaMidnight()
    {
        fixture.Now = new DateTimeOffset(2026, 12, 15, 15, 59, 59, TimeSpan.Zero);
        settings.DailyGlobal = 3;
        settings.DailyRequests = 2;
        settings.DailyPerUser = 2;
        using var scope = Scope();
        var db = Db(scope);
        var other = await db.Users.Where(x => x.Id != owner).Select(x => x.Id).SingleAsync();
        var a = new MatchingRun { UserId = owner, RequestedAt = fixture.Now.UtcDateTime };
        var b = new MatchingRun { UserId = other, RequestedAt = a.RequestedAt };
        db.AddRange(a, b);
        await db.SaveChangesAsync();
        var budget = new MatchingBudget(settings, fixture);
        using var second = Scope();
        var remote = Db(second);
        var otherRun = await remote.MatchingRuns.SingleAsync(x => x.Id == b.Id);
        var amounts = await Task.WhenAll(Task.Run(() => budget.Reserve(db, a, 5, false, default)),
            Task.Run(() => budget.Reserve(remote, otherRun, 5, false, default)));
        Assert.Equal(3, amounts.Sum());
        Assert.Equal(2, amounts.Max());
        Assert.Equal(2, await MatchingWorker.Recover(db, fixture.Now.UtcDateTime, default));
        db.ChangeTracker.Clear();
        Assert.All(await db.MatchingRuns.ToListAsync(), r => Assert.Equal(RunState.Interrupted, r.Status));
        var next = new MatchingRun { UserId = owner, RequestedAt = fixture.Now.UtcDateTime };
        db.Add(next);
        await db.SaveChangesAsync();
        var restarted = new MatchingBudget(settings, fixture);
        Assert.Equal(0, await restarted.Reserve(db, next, 2, false, default));
        fixture.Now = fixture.Now.AddSeconds(1);
        Assert.Equal(2, await restarted.Reserve(db, next, 5, false, default));
    }
}
