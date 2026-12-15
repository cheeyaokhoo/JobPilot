using System.Net;
using System.Text.Json;
using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.Scheduling;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Discovery.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace JobPilot.Tests;

public sealed class SerpApiBudgetTests
{
    private static readonly GoogleJobsRunSettings Settings = new()
    {
        Keywords = ["one", "two", "three", "four"], Location = "Malaysia", PagesPerKeyword = 2
    };
    private const string Page = """
        {"jobs_results":[{"title":"Dev","company_name":"Example","job_id":"id1",
         "apply_options":[{"link":"https://my.jobstreet.com/job/123"}]}],
         "serpapi_pagination":{"next_page_token":"next"}}
        """;
    private const string Sensitive = "https://example.test/search?api_key=test-secret Authorization: Bearer PRIVATE";
    private static string Account(int left) => JsonSerializer.Serialize(new
    {
        searches_per_month = 250, plan_searches_left = left, total_searches_left = left, this_month_usage = 250 - left
    });
    private static HttpResponseMessage Response(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        StubHttpMessageHandlerFactory.Json(status, body);

    private sealed class Scenario(Func<HttpResponseMessage> account, Func<int, HttpResponseMessage> search)
    {
        public int Attempts { get; private set; }
        public List<string> Queries { get; } = [];
        public SerpApiGoogleJobsAdapter Adapter() => new(new StubHttpMessageHandlerFactory(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/account.json") return account();
            Assert.Equal("/search", request.RequestUri.AbsolutePath);
            Queries.Add(request.RequestUri.Query);
            return search(++Attempts);
        }), Options.Create(new SerpApiOptions { ApiKey = "test-secret", MaxTransientRetries = 2 }));
    }

    [Theory]
    [InlineData(100, 4)]
    [InlineData(55, 4)]
    [InlineData(54, 4)]
    [InlineData(53, 3)]
    [InlineData(52, 2)]
    [InlineData(51, 1)]
    [InlineData(50, 0)]
    [InlineData(49, 0)]
    [InlineData(0, 0)]
    public async Task SharedBudgetControlsActualPagesAndKeywords(int left, int expected)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var scenario = new Scenario(() => Response(Account(left)), _ => Response(Page));
        var result = await new GoogleJobsDiscoveryService(new JobDiscoveryRepository(db), scenario.Adapter(), Settings).RunAsync();
        var run = await db.DiscoveryRuns.AsNoTracking().SingleAsync();
        Assert.Equal(expected, scenario.Attempts);
        Assert.Equal(expected, run.RequestCount);
        Assert.Equal(expected, result.SearchesUsed);
        Assert.Equal(expected, run.JobsDiscovered);
        Assert.Equal(expected == 0 ? DiscoveryRunStatus.Skipped : DiscoveryRunStatus.Succeeded, run.Status);
        Assert.Contains(expected == 0 ? "threshold" : "budget", run.ErrorSummary);
        Assert.Equal(0, run.ErrorCount);
        if (expected >= 2) Assert.Contains("next_page_token=next", scenario.Queries[1]);
        if (expected >= 3) Assert.Contains("q=two", scenario.Queries[2]);
    }

    [Theory]
    [InlineData(7, 3, 80, 1)]
    [InlineData(7, 2, 80, 0)]
    [InlineData(101, 22, 80, 1)]
    [InlineData(250, 55, 0, 0)]
    [InlineData(250, 55, -1, 0)]
    [InlineData(250, 55, 101, 0)]
    public void ProviderLimitAndConservativeRounding(int monthly, int left, int percent, int expected)
    {
        var quota = new SerpApiQuota(null, monthly, left, left, monthly - left, null);
        Assert.Equal(expected, SearchBudget.Evaluate(quota, Settings with { QuotaStopThresholdPercent = percent }).Limit);
    }

    [Fact]
    public async Task SavedQuotaShapeConstrainsHourlyAllowanceAndFractionalPercentage()
    {
        var scenario = new Scenario(() => Response("""
            {"searches_per_month":250,"plan_searches_left":249,"total_searches_left":249,
             "this_month_usage":1,"last_hour_searches":249,"account_rate_limit_per_hour":250}
            """), _ => Response(Page));
        await foreach (var _ in scenario.Adapter().DiscoverAsync(Settings, default)) { }
        Assert.Equal(1, scenario.Attempts);
        var account = new SerpApiQuota(null, 250, 51, 51, 199, 0);
        Assert.Equal(0, SearchBudget.Evaluate(account, Settings with { QuotaStopThresholdPercent = 79.99m }).Limit);
    }

    [Fact]
    public async Task StandaloneSmokeRejectsIncompleteQuotaAndUnreachableAccount()
    {
        foreach (var failed in new[] { true, false })
        {
            var scenario = new Scenario(() => failed ? Response(Sensitive, HttpStatusCode.BadGateway)
                : Response("""{"searches_per_month":250}"""), _ => Response(Page));
            var error = await Assert.ThrowsAsync<SourceBlockedException>(async () =>
            {
                await foreach (var _ in scenario.Adapter().DiscoverAsync(Settings with { MaxSearchesPerRun = 1 }, default)) { }
            });
            AssertSafe(error.Message);
            Assert.Equal(0, scenario.Attempts);
        }
    }

    [Fact]
    public void IndependentAllowancesCanOnlyReduceBudget()
    {
        var quota = new SerpApiQuota(null, 100, 70, 2, 30, 19, 20);
        Assert.Equal(1, SearchBudget.Evaluate(quota, Settings).Limit);
        Assert.Equal(2, SearchBudget.Evaluate(quota with { LastHourSearches = 10 }, Settings).Limit);
        Assert.Equal(0, SearchBudget.Evaluate(quota with { LastHourSearches = 20 }, Settings).Limit);
        Assert.Equal(0, SearchBudget.Evaluate(quota, Settings with { MaxSearchesPerRun = 0 }).Limit);
        Assert.Equal(0, SearchBudget.Evaluate(null, Settings).Limit);
    }

    [Theory]
    [InlineData("http")]
    [InlineData("timeout")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("""{"searches_per_month":250,"this_month_usage":1}""")]
    [InlineData("""{"searches_per_month":250,"plan_searches_left":249,"total_searches_left":249,"this_month_usage":null}""")]
    [InlineData("""{"searches_per_month":250,"plan_searches_left":249,"total_searches_left":249,"this_month_usage":2}""")]
    [InlineData("""{"searches_per_month":250,"plan_searches_left":249,"total_searches_left":251,"this_month_usage":1}""")]
    [InlineData("""{"searches_per_month":250,"plan_searches_left":249,"total_searches_left":-1,"this_month_usage":1}""")]
    [InlineData("""{"searches_per_month":0,"plan_searches_left":0,"total_searches_left":0,"this_month_usage":0}""")]
    [InlineData("""{"searches_per_month":"unlimited","plan_searches_left":249,"total_searches_left":249,"this_month_usage":1}""")]
    public async Task InvalidAccountSkipsBeforeSearch(string input)
    {
        var scenario = new Scenario(() => input switch
        {
            "http" => Response(Sensitive, HttpStatusCode.Unauthorized),
            "timeout" => throw new TaskCanceledException(Sensitive),
            _ => Response(input)
        }, _ => Response(Page));
        var repo = new RecordingGoogleJobsRepository();
        var result = await new GoogleJobsDiscoveryService(repo, scenario.Adapter(), Settings).RunAsync();
        Assert.Equal(DiscoveryRunStatus.Skipped, result.Status);
        Assert.Equal(0, repo.RunCalls);
        Assert.Equal(0, scenario.Attempts);
        Assert.Contains(input is "http" or "timeout" ? "unavailable" : "Invalid", result.ErrorSummary);
        AssertSafe(result.ErrorSummary!);
    }

    private static void AssertSafe(string text)
    {
        Assert.DoesNotContain("test-secret", text);
        Assert.DoesNotContain("PRIVATE", text);
        Assert.DoesNotContain("Authorization", text);
        Assert.DoesNotContain("https://", text);
    }

    [Theory]
    [InlineData(0, "429", "429")]
    [InlineData(1, "429", "429")]
    [InlineData(1, "quota", "quota exhausted")]
    [InlineData(0, "timeout", "timed out")]
    [InlineData(0, "error", "search error")]
    public async Task TerminalFailureRetainsPriorWorkAndCountsFailedAttempt(int successes, string fault, string reason)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var scenario = new Scenario(() => Response(Account(55)), n => n <= successes ? Response(Page) : fault switch
        {
            "429" => Response(Sensitive, HttpStatusCode.TooManyRequests),
            "quota" => Response(JsonSerializer.Serialize(new { error = "Quota exhausted " + Sensitive })),
            "timeout" => throw new TaskCanceledException(Sensitive),
            _ => Response(JsonSerializer.Serialize(new { error = new { message = Sensitive } }))
        });
        var result = await new GoogleJobsDiscoveryService(new JobDiscoveryRepository(db), scenario.Adapter(), Settings).RunAsync();
        var run = await db.DiscoveryRuns.AsNoTracking().SingleAsync();
        Assert.Equal(successes + 1, scenario.Attempts);
        Assert.Equal(scenario.Attempts, run.RequestCount);
        Assert.Equal(successes, await db.Jobs.CountAsync());
        Assert.Equal(successes == 0 ? DiscoveryRunStatus.Failed : DiscoveryRunStatus.PartialFailure, result.Status);
        Assert.Contains(reason, run.ErrorSummary);
        AssertSafe(run.ErrorSummary!);
    }

    [Fact]
    public async Task RetryConsumesSecondAndFinalUnit()
    {
        var scenario = new Scenario(() => Response(Account(52)), n => n == 1
            ? Response(Sensitive, HttpStatusCode.ServiceUnavailable) : Response(Page));
        var adapter = scenario.Adapter();
        var jobs = 0;
        await foreach (var _ in adapter.DiscoverAsync(Settings, default)) jobs++;
        Assert.Equal(1, jobs);
        Assert.Equal(2, scenario.Attempts);
        Assert.Equal(2, adapter.SearchesUsed);
        Assert.Equal(scenario.Queries[0], scenario.Queries[1]);
    }

    [Fact]
    public async Task LastUnitNetworkFailureCannotRetry()
    {
        var scenario = new Scenario(() => Response(Account(51)), _ => throw new HttpRequestException(Sensitive));
        var adapter = scenario.Adapter();
        var error = await Assert.ThrowsAsync<SourceBlockedException>(async () =>
        {
            await foreach (var _ in adapter.DiscoverAsync(Settings, default)) { }
        });
        AssertSafe(error.Message);
        Assert.Equal(1, scenario.Attempts);
        Assert.Equal(1, adapter.SearchesUsed);
    }

    [Fact]
    public async Task CancellationPersistsAttemptAndPropagates()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        using var cancellation = new CancellationTokenSource();
        var scenario = new Scenario(() => Response(Account(55)), _ =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });
        var service = new GoogleJobsDiscoveryService(new JobDiscoveryRepository(db), scenario.Adapter(), Settings);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(cancellation.Token));
        var run = await db.DiscoveryRuns.AsNoTracking().SingleAsync();
        Assert.Equal(DiscoveryRunStatus.Cancelled, run.Status);
        Assert.Equal(1, run.RequestCount);
        Assert.Equal(1, scenario.Attempts);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(49)]
    public async Task AccountOnlyAndStandaloneSmokeCannotSpendReserve(int left)
    {
        var scenario = new Scenario(() => Response(Account(left)), _ => Response(Page));
        var adapter = scenario.Adapter();
        await adapter.GetQuotaAsync(default);
        Assert.Equal(0, scenario.Attempts);
        await Assert.ThrowsAsync<SourceBlockedException>(async () =>
        {
            await foreach (var _ in adapter.DiscoverAsync(Settings with { MaxSearchesPerRun = 1 }, default)) { }
        });
        Assert.Equal(0, scenario.Attempts);
    }

    [Theory]
    [InlineData(false, 51, 0)]
    [InlineData(true, 51, 1)]
    [InlineData(true, 50, 0)]
    public async Task ScheduledAndManualRunAllUseSharedProtection(bool enabled, int left, int expected)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        source.IsEnabled = enabled;
        await db.SaveChangesAsync();
        var scenario = new Scenario(() => Response(Account(left)), _ => Response(Page));
        var repo = new JobDiscoveryRepository(db);
        var services = new ServiceCollection();
        services.AddSingleton<IDiscoveryRunGuard>(repo);
        services.AddSingleton<IGoogleJobsDiscoveryRepository>(repo);
        services.AddSingleton(Options.Create(new GoogleJobsOptions()));
        services.AddSingleton(new GoogleJobsDiscoveryService(repo, scenario.Adapter(), Settings));
        await using var provider = services.BuildServiceProvider();
        var all = new DiscoveryRunAllService(provider, Options.Create(new DiscoverySchedulerOptions
            { Sources = [new() { Code = "google_jobs" }] }));
        var outcome = Assert.Single(await all.RunAllAsync(null, null, default));
        Assert.Equal(expected == 0 ? "Skipped" : "Succeeded", outcome.Status);
        Assert.Equal(expected, scenario.Attempts);
        Assert.Equal(enabled ? 1 : 0, await db.DiscoveryRuns.CountAsync());
    }
}
