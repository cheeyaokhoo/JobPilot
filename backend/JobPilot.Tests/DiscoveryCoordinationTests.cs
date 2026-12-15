using System.Net;
using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Application.Discovery.Scheduling;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Discovery.DirectSources;
using JobPilot.Infrastructure.Discovery.Scheduling;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace JobPilot.Tests;

public sealed class DiscoveryCoordinationTests
{
    private static readonly GoogleJobsRunSettings Settings = new() { Keywords = ["dev"], Location = "Malaysia" };

    private sealed class PausedProvider(bool pauseAccount) : HttpMessageHandler, IHttpClientFactory
    {
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Accounts;
        public int Searches;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var account = request.RequestUri!.AbsolutePath == "/account.json";
            if (account) Interlocked.Increment(ref Accounts);
            else Interlocked.Increment(ref Searches);
            if (account == pauseAccount)
            {
                Entered.TrySetResult();
                await Resume.Task.WaitAsync(token);
            }
            return StubHttpMessageHandlerFactory.Json(HttpStatusCode.OK, account
                ? """{"searches_per_month":250,"plan_searches_left":51,"total_searches_left":51,"this_month_usage":199}"""
                : """{"jobs_results":[]}""");
        }
    }

    private static async Task Smoke(IGoogleJobsSourceAdapter adapter, CancellationToken token)
    {
        await foreach (var _ in adapter.DiscoverAsync(Settings with { MaxSearchesPerRun = 1 }, token)) { }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task OneOwnerAcrossManualScheduledAndSmokeScopes(bool smokeFirst, bool pauseAccount)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var setup = db;
        (await db.JobSources.SingleAsync(x => x.Code == "google_jobs")).IsEnabled = true;
        await db.SaveChangesAsync();
        using var http = new PausedProvider(pauseAccount);
        var services = new ServiceCollection();
        services.AddSingleton<DiscoveryExecution>();
        services.AddSingleton<IHttpClientFactory>(http);
        services.AddSingleton(Options.Create(new SerpApiOptions { ApiKey = "synthetic" }));
        services.AddSingleton(Options.Create(new GoogleJobsOptions()));
        services.AddSingleton(Options.Create(new DiscoverySchedulerOptions
            { Sources = [new() { Code = "google_jobs" }, new() { Code = "google_jobs" }] }));
        services.AddSingleton(Settings);
        services.AddDbContext<JobPilotDbContext>(options => options.UseSqlite(keeper));
        services.AddScoped<JobDiscoveryRepository>();
        services.AddScoped<IGoogleJobsDiscoveryRepository>(p => p.GetRequiredService<JobDiscoveryRepository>());
        services.AddScoped<IDiscoveryRunGuard>(p => p.GetRequiredService<JobDiscoveryRepository>());
        services.AddScoped<IGoogleJobsSourceAdapter, SerpApiGoogleJobsAdapter>();
        services.AddScoped<GoogleJobsDiscoveryService>();
        services.AddScoped<DiscoveryRunAllService>();
        await using var root = services.BuildServiceProvider();
        await using var first = root.CreateAsyncScope();
        await using var second = root.CreateAsyncScope();
        var a = first.ServiceProvider;
        var b = second.ServiceProvider;
        Task owner = smokeFirst ? Smoke(a.GetRequiredService<IGoogleJobsSourceAdapter>(), default)
            : a.GetRequiredService<GoogleJobsDiscoveryService>().RunAsync();
        await http.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            var other = await b.GetRequiredService<GoogleJobsDiscoveryService>().RunAsync();
            Assert.Equal(DiscoveryRunStatus.Skipped, other.Status);
            var outcomes = await b.GetRequiredService<DiscoveryRunAllService>().RunAllAsync(null, null, default);
            Assert.Equal("Skipped", Assert.Single(outcomes).Status);
            await Assert.ThrowsAsync<SourceBlockedException>(() => Smoke(b.GetRequiredService<IGoogleJobsSourceAdapter>(), default));
            Assert.Equal(1, http.Accounts);
            Assert.Equal(pauseAccount ? 0 : 1, http.Searches);
        }
        finally { http.Resume.TrySetResult(); }
        await owner;
        Assert.Equal(1, http.Searches);
        Assert.Equal(smokeFirst ? 1 : 2, http.Accounts);
        using var released = b.GetRequiredService<DiscoveryExecution>().TryEnter("GOOGLE_JOBS", default);
        Assert.NotNull(released);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationDuringAccountOrSearchReleasesGuard(bool pauseAccount)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        using var http = new PausedProvider(pauseAccount);
        var execution = new DiscoveryExecution();
        var adapter = new SerpApiGoogleJobsAdapter(http, Options.Create(new SerpApiOptions { ApiKey = "synthetic" }), execution);
        var service = new GoogleJobsDiscoveryService(new JobDiscoveryRepository(db), adapter, Settings, execution);
        using var stop = new CancellationTokenSource();
        var owner = service.RunAsync(stop.Token);
        await http.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => owner);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(stop.Token));
        Assert.Equal(pauseAccount ? 0 : 1, http.Searches);
        Assert.Equal(1, http.Accounts);
        using var lease = execution.TryEnter("google_jobs", default);
        Assert.NotNull(lease);
    }

    [Fact]
    public async Task CancellationInsideListingSaveRollsBackAndClearsTrackedChanges()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var setup = db;
        await using var context = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>().UseSqlite(keeper).Options);
        using var stop = new CancellationTokenSource();
        keeper.CreateFunction("cancel_save", () => { stop.Cancel(); return 0; });
        await context.Database.ExecuteSqlRawAsync("""
            CREATE TEMP TRIGGER cancel_save AFTER INSERT ON JobSourceListings
            BEGIN SELECT cancel_save(); END;
            """);
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(new RawGoogleJob { Title = "Dev", CompanyName = "Example",
            ApplicationLinks = [new GoogleJobApplicationLink { SourceCode = "jobstreet", Url = "https://my.jobstreet.com/job/123" }] });
        var execution = new DiscoveryExecution();
        var service = new GoogleJobsDiscoveryService(new JobDiscoveryRepository(context), adapter, Settings, execution);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(stop.Token));
        await context.SaveChangesAsync();
        Assert.Empty(await context.Jobs.AsNoTracking().ToListAsync());
        Assert.Empty(await context.JobSourceListings.AsNoTracking().ToListAsync());
        var run = await context.DiscoveryRuns.AsNoTracking().SingleAsync();
        Assert.Equal(DiscoveryRunStatus.Cancelled, run.Status);
        Assert.Equal(1, run.RequestCount);
        using var released = execution.TryEnter("google_jobs", default);
        Assert.NotNull(released);
    }

    private sealed class PausedDelay : IAsyncDelay
    {
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task DelayAsync(TimeSpan delay, CancellationToken token)
        {
            Entered.TrySetResult();
            return Task.Delay(Timeout.Infinite, token);
        }
    }

    [Fact]
    public async Task ActiveDirectOwnerSurvivesStaleCutoffAndCancellationDuringPoliteDelay()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var setup = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == "hiredly");
        source.IsEnabled = true;
        await db.SaveChangesAsync();
        var delay = new PausedDelay();
        var http = new StubHttpMessageHandlerFactory(_ => StubHttpMessageHandlerFactory.Json(HttpStatusCode.OK,
            DirectSourceFixtures.Read("hiredly-list-page1.html")));
        var adapter = new HiredlyAdapter(DirectSourceFixtures.HiredlyListOptions(), CrawlPoliteness.DefaultUserAgent,
            new PoliteHttpFetcher(http, delay), DirectSourceFixtures.Templates());
        var execution = new DiscoveryExecution();
        var service = new DirectSourceDiscoveryService(new JobDiscoveryRepository(db), new(), execution: execution);
        using var stop = new CancellationTokenSource();
        var owner = service.RunAsync(adapter, cancellationToken: stop.Token);
        await delay.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await using var other = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>().UseSqlite(keeper).Options);
        var running = await other.DiscoveryRuns.SingleAsync();
        running.StartedAt = DateTimeOffset.UtcNow.AddHours(-4);
        await other.SaveChangesAsync();
        var repo = new JobDiscoveryRepository(other);
        var services = new ServiceCollection();
        services.AddSingleton<IDiscoveryRunGuard>(repo);
        services.AddSingleton<IDirectSourceDiscoveryRepository>(repo);
        services.AddSingleton<IDirectJobSourceAdapter>(adapter);
        services.AddSingleton(new DirectSourceDiscoveryService(repo, new(), execution: execution));
        await using var provider = services.BuildServiceProvider();
        var runner = new DiscoveryRunAllService(provider, Options.Create(new DiscoverySchedulerOptions
            { Sources = [new() { Code = "hiredly" }] }));
        var outcome = Assert.Single(await runner.RunAllAsync(null, null, default));
        Assert.Equal("Skipped", outcome.Status);
        Assert.Equal(DiscoveryRunStatus.Running, (await other.DiscoveryRuns.AsNoTracking().SingleAsync()).Status);
        Assert.Single(http.Requests);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => owner);
        var cancelled = await other.DiscoveryRuns.AsNoTracking().SingleAsync();
        Assert.Equal(DiscoveryRunStatus.Cancelled, cancelled.Status);
        Assert.Equal(1, cancelled.RequestCount);
        using var lease = execution.TryEnter("hiredly", default);
        Assert.NotNull(lease);
    }

    [Fact]
    public void IndependentSourcesAndIdempotentRelease()
    {
        var execution = new DiscoveryExecution();
        var first = execution.TryEnter("ricebowl", default)!;
        using var sibling = execution.TryEnter("maukerja", default);
        Assert.NotNull(sibling);
        Assert.Null(execution.TryEnter("RiceBowl", default));
        first.Dispose();
        using var next = execution.TryEnter("ricebowl", default);
        first.Dispose();
        Assert.NotNull(next);
        Assert.Null(execution.TryEnter("ricebowl", default));
    }

    [Fact]
    public async Task FailureAndRejectedPreflightReleaseGuard()
    {
        var execution = new DiscoveryExecution();
        var repo = new RecordingGoogleJobsRepository();
        var adapter = new FakeGoogleJobsAdapter { Quota = new(null, 250, 50, 50, 200, 0) };
        var service = new GoogleJobsDiscoveryService(repo, adapter, Settings, execution);
        Assert.Equal(DiscoveryRunStatus.Skipped, (await service.RunAsync()).Status);
        adapter.Quota = new(null, 250, 51, 51, 199, 0);
        Assert.Equal(DiscoveryRunStatus.Succeeded, (await service.RunAsync()).Status);
        var http = new StubHttpMessageHandlerFactory(_ => StubHttpMessageHandlerFactory.Json(HttpStatusCode.BadGateway, "{}"));
        var failed = new SerpApiGoogleJobsAdapter(http, Options.Create(new SerpApiOptions { ApiKey = "synthetic" }), execution);
        await Assert.ThrowsAsync<SourceBlockedException>(() => Smoke(failed, default));
        using var lease = execution.TryEnter("google_jobs", default);
        Assert.NotNull(lease);
    }
}
