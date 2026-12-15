using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Application.Discovery.Scheduling;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Discovery.Scheduling;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace JobPilot.Tests;

public sealed class DiscoverySchedulerTests
{
    private static readonly TimeZoneInfo KualaLumpur = DiscoveryScheduleSettings.ResolveTimeZone("Asia/Kuala_Lumpur");
    private static readonly IReadOnlyList<TimeOnly> NoonAndSix = DiscoveryScheduleSettings.ParseTimes(["18:00", "12:00"]);

    private static DateTimeOffset Utc(int day, int hour, int minute = 0, int second = 0) => new(2026, 12, day, hour, minute, second, TimeSpan.Zero);

    [Fact]
    public void KualaLumpurIsUtcPlusEightAndTimesAreSorted()
    {
        Assert.Equal(TimeSpan.FromHours(8), KualaLumpur.GetUtcOffset(Utc(12, 0)));
        Assert.Equal([new TimeOnly(12, 0), new TimeOnly(18, 0)], NoonAndSix);
    }

    [Theory]
    [InlineData(12, 3, 0, 12, 4)]   // 11:00 MYT → 12:00 MYT today
    [InlineData(12, 3, 59, 12, 4)]
    [InlineData(12, 9, 59, 12, 10)]
    [InlineData(12, 10, 0, 13, 4)]
    [InlineData(12, 16, 0, 13, 4)]
    [InlineData(12, 4, 0, 12, 10)]  // exactly 12:00 MYT → the next slot, never the same one
    [InlineData(12, 6, 30, 12, 10)] // 14:30 MYT → 18:00 MYT
    [InlineData(12, 10, 30, 13, 4)] // 18:30 MYT → 12:00 MYT tomorrow
    [InlineData(12, 17, 0, 13, 4)]  // 01:00 MYT on the 13th → 12:00 MYT on the 13th
    public void NextOccurrenceUsesKualaLumpurLocalTime(int day, int hour, int minute, int expectedDay, int expectedHour) =>
        Assert.Equal(Utc(expectedDay, expectedHour), DiscoveryScheduleCalculator.NextOccurrence(Utc(day, hour, minute), KualaLumpur, NoonAndSix));

    private sealed class FakeClock(DateTimeOffset start) : ISchedulerClock
    {
        public DateTimeOffset UtcNow { get; set; } = start;
        public Queue<TimeSpan> ExtraSleep { get; } = new();
        public List<TimeSpan> Waits { get; } = [];

        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Waits.Add(delay);
            UtcNow += delay + (ExtraSleep.Count > 0 ? ExtraSleep.Dequeue() : TimeSpan.Zero);
            return Task.CompletedTask;
        }
    }

    private static DiscoveryScheduleSettings Settings(bool enabled = true) => new()
    {
        Enabled = enabled,
        TimeZone = KualaLumpur,
        LocalTimes = NoonAndSix,
        MissedRunTolerance = TimeSpan.FromMinutes(10)
    };

    [Fact]
    public async Task EarlyWakeWaitsAgainAndRestartDoesNotReplayEvenInsideTolerance()
    {
        var clock = new FakeClock(Utc(12, 3, 59));
        clock.ExtraSleep.Enqueue(TimeSpan.FromSeconds(-1));
        var slots = new List<DateTimeOffset>();
        async Task OneSlot()
        {
            using var stop = new CancellationTokenSource();
            await new DiscoverySchedulerLoop(Settings(), clock).RunAsync((slot, _) =>
            {
                Assert.Equal(slot, clock.UtcNow);
                slots.Add(slot);
                stop.Cancel();
                return Task.CompletedTask;
            }, stop.Token);
        }
        await OneSlot();
        Assert.Equal(TimeSpan.FromSeconds(1), clock.Waits[1]);
        clock.UtcNow = Utc(12, 4, 1);
        await OneSlot();
        clock.UtcNow = Utc(13, 4, 11);
        await OneSlot();
        Assert.Equal([Utc(12, 4), Utc(12, 10), Utc(13, 10)], slots);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 10)]
    public async Task ToleranceIncludesExactLimitAndSlowRunSkipsPassedSlots(int extraTicks, int hour)
    {
        var clock = new FakeClock(Utc(12, 3));
        clock.ExtraSleep.Enqueue(TimeSpan.FromMinutes(10) + TimeSpan.FromTicks(extraTicks));
        var slots = new List<DateTimeOffset>();
        using var stop = new CancellationTokenSource();
        await new DiscoverySchedulerLoop(Settings(), clock).RunAsync((slot, _) =>
        {
            slots.Add(slot);
            clock.UtcNow = Utc(12, 10, 1);
            if (slots.Count == 2) stop.Cancel();
            return Task.CompletedTask;
        }, stop.Token);
        Assert.Equal([Utc(12, hour), Utc(13, 4)], slots);
    }

    [Fact]
    public async Task LoopRunsAtEachConfiguredSlotInOrder()
    {
        var clock = new FakeClock(Utc(12, 3));
        var slots = new List<DateTimeOffset>();
        using var stop = new CancellationTokenSource();

        await new DiscoverySchedulerLoop(Settings(), clock).RunAsync((slot, _) =>
        {
            slots.Add(slot);
            clock.UtcNow += TimeSpan.FromMinutes(20); // the run takes a while
            if (slots.Count == 3) stop.Cancel();
            return Task.CompletedTask;
        }, stop.Token);

        Assert.Equal([Utc(12, 4), Utc(12, 10), Utc(13, 4)], slots);
    }

    [Fact]
    public async Task MissedSlotIsNotCaughtUp()
    {
        var clock = new FakeClock(Utc(12, 3));
        clock.ExtraSleep.Enqueue(TimeSpan.FromHours(2)); // machine asleep through 12:00 MYT
        var slots = new List<DateTimeOffset>();
        var skipped = new List<DateTimeOffset>();
        using var stop = new CancellationTokenSource();
        var loop = new DiscoverySchedulerLoop(Settings(), clock);
        loop.SlotSkipped += (slot, _) => skipped.Add(slot);

        await loop.RunAsync((slot, _) =>
        {
            slots.Add(slot);
            stop.Cancel();
            return Task.CompletedTask;
        }, stop.Token);

        Assert.Equal([Utc(12, 4)], skipped);
        Assert.Equal([Utc(12, 10)], slots); // the next regular slot; 12:00 is not run late
    }

    [Fact]
    public async Task DisabledLoopNeverRuns()
    {
        var clock = new FakeClock(Utc(12, 3));
        var ran = false;
        await new DiscoverySchedulerLoop(Settings(enabled: false), clock).RunAsync((_, _) => { ran = true; return Task.CompletedTask; }, CancellationToken.None);
        Assert.False(ran);
        Assert.Empty(clock.Waits);
    }

    [Fact]
    public void SchedulerMasterSwitchIsOffByDefault()
    {
        Assert.False(new DiscoverySchedulerOptions().Enabled);
        var appsettings = File.ReadAllText(TestRepositoryPaths.Fixture("backend", "JobPilot.API", "appsettings.json"));
        using var json = System.Text.Json.JsonDocument.Parse(appsettings);
        var scheduler = json.RootElement.GetProperty("Discovery").GetProperty("Scheduler");
        Assert.False(scheduler.GetProperty("Enabled").GetBoolean());
        Assert.Equal("Asia/Kuala_Lumpur", scheduler.GetProperty("TimeZone").GetString());
        var myFutureJobs = scheduler.GetProperty("Sources").EnumerateArray().Single(item => item.GetProperty("Code").GetString() == "myfuturejobs");
        Assert.False(myFutureJobs.GetProperty("Enabled").GetBoolean());
    }

    private sealed class FakeGuard(params string[] running) : IDiscoveryRunGuard
    {
        public Task<RunGuardDecision> CheckBeforeRunAsync(string sourceCode, TimeSpan staleAfter, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
            Task.FromResult(running.Contains(sourceCode) ? new RunGuardDecision(false, 0, "already Running") : new RunGuardDecision(true, 0, null));
    }

    private sealed class FakeSource(string code, Func<CancellationToken, Task<ScheduledSourceOutcome>>? run = null) : IScheduledDiscoverySource
    {
        public string Code => code;
        public string RunSourceCode => code;
        public int Calls { get; private set; }

        public Task<ScheduledSourceOutcome> RunAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return run?.Invoke(cancellationToken) ?? Task.FromResult(new ScheduledSourceOutcome(code, "Succeeded", null));
        }
    }

    [Fact]
    public async Task RunnerSkipsRunningSourcesAndIsolatesFailures()
    {
        var running = new FakeSource("hiredly");
        var failing = new FakeSource("ricebowl", _ => throw new InvalidOperationException("boom"));
        var last = new FakeSource("maukerja");

        var outcomes = await new ScheduledDiscoveryRunner(new FakeGuard("hiredly"))
            .RunAllAsync([running, failing, last], TimeSpan.FromHours(3), () => Utc(12, 4), CancellationToken.None);

        Assert.Equal(["Skipped", "Failed", "Succeeded"], outcomes.Select(outcome => outcome.Status).ToArray());
        Assert.Equal(0, running.Calls);
        Assert.Equal(1, last.Calls);
        Assert.Equal("boom", outcomes[1].Message);
    }

    [Fact]
    public async Task RunnerStopsOnCancellation()
    {
        using var cancel = new CancellationTokenSource();
        var first = new FakeSource("hiredly", _ => { cancel.Cancel(); throw new OperationCanceledException(cancel.Token); });
        var second = new FakeSource("ricebowl");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ScheduledDiscoveryRunner(new FakeGuard()).RunAllAsync([first, second], TimeSpan.FromHours(3), () => Utc(12, 4), cancel.Token));
        Assert.Equal(0, second.Calls);
    }

    [Fact]
    public async Task DatabaseGuardSkipsFreshRunningRowsAndPreservesUnownedStaleOnes()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var source = await db.JobSources.SingleAsync(item => item.Code == "ricebowl");
        var now = DateTimeOffset.UtcNow;
        var stale = new DiscoveryRun { Id = Guid.NewGuid(), JobSourceId = source.Id, StartedAt = now.AddHours(-5), Status = DiscoveryRunStatus.Running };
        db.DiscoveryRuns.Add(stale);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var guard = new JobDiscoveryRepository(db);

        var afterStale = await guard.CheckBeforeRunAsync("ricebowl", TimeSpan.FromHours(3), now, CancellationToken.None);

        Assert.True(afterStale.MayRun);
        Assert.Equal(1, afterStale.StaleRunsIgnored);
        var expired = await db.DiscoveryRuns.AsNoTracking().SingleAsync(run => run.Id == stale.Id);
        Assert.Equal(DiscoveryRunStatus.Running, expired.Status);
        Assert.Null(expired.CompletedAt);
        Assert.False((await guard.CheckBeforeRunAsync("ricebowl", TimeSpan.FromHours(5), now, default)).MayRun);

        db.DiscoveryRuns.Add(new DiscoveryRun { Id = Guid.NewGuid(), JobSourceId = source.Id, StartedAt = now.AddMinutes(-10), Status = DiscoveryRunStatus.Running });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var fresh = await guard.CheckBeforeRunAsync("ricebowl", TimeSpan.FromHours(3), now, CancellationToken.None);
        Assert.False(fresh.MayRun);
        Assert.Equal(0, fresh.StaleRunsIgnored);
        var other = await guard.CheckBeforeRunAsync("maukerja", TimeSpan.FromHours(3), now, CancellationToken.None);
        Assert.True(other.MayRun);
    }

    private sealed class RecordingDirectAdapter(string code, bool operational = true) : IDirectJobSourceAdapter
    {
        public int Calls;
        public string SourceCode => code;
        public bool IsOperational => operational;
        public string? UnavailableReason => null;
        public CrawlPoliteness Politeness { get; } = new();
        public IReadOnlyCollection<string> SharedIdentitySourceCodes => [];
        public bool MatchesLegacySlugExternalIds => false;

        public Task<IReadOnlyList<DirectSourceCandidate>> DiscoverCandidatesAsync(CrawlSession session, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult<IReadOnlyList<DirectSourceCandidate>>([]);
        }

        public Task<DirectDetailResult> FetchDetailAsync(CrawlSession session, DirectSourceCandidate candidate, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async IAsyncEnumerable<RawJobListing> DiscoverAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            Interlocked.Increment(ref Calls);
            yield break;
        }
    }

    private static ServiceProvider RunAllServices(JobPilotDbContext db, DiscoverySchedulerOptions options, params IDirectJobSourceAdapter[] adapters)
    {
        var services = new ServiceCollection();
        var repository = new JobDiscoveryRepository(db);
        services.AddSingleton<IDirectSourceDiscoveryRepository>(repository);
        services.AddSingleton<IDiscoveryRunGuard>(repository);
        services.AddSingleton(new DirectSourceDiscoveryService(repository, new DirectSourceRunSettings()));
        services.AddSingleton(Options.Create(new GoogleJobsOptions { Enabled = false }));
        foreach (var adapter in adapters) services.AddSingleton(adapter);
        services.AddSingleton(Options.Create(options));
        services.AddSingleton<DiscoveryRunAllService>();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task DisabledEntryAndUnavailableAdapterMakeNoRequests()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var hiredly = new RecordingDirectAdapter("hiredly");
        var ricebowl = new RecordingDirectAdapter("ricebowl", false);
        foreach (var source in await db.JobSources.Where(x => x.Code == "hiredly" || x.Code == "ricebowl").ToListAsync())
            source.IsEnabled = true;
        await db.SaveChangesAsync();
        await using var provider = RunAllServices(db, new DiscoverySchedulerOptions
        {
            Sources = [new() { Code = "hiredly", Enabled = false }, new() { Code = "ricebowl" }]
        }, hiredly, ricebowl);
        var outcomes = await provider.GetRequiredService<DiscoveryRunAllService>().RunAllAsync(null, null, default);
        Assert.Equal(["Skipped", "Skipped"], outcomes.Select(x => x.Status));
        Assert.Equal(0, hiredly.Calls + ricebowl.Calls);
    }

    [Fact]
    public async Task RunAllNeverRunsMyFutureJobsWhileItIsDisabledAndSkipsGoogleJobsWhenOff()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var myFutureJobs = new RecordingDirectAdapter("myfuturejobs");
        var options = new DiscoverySchedulerOptions
        {
            Sources = [new() { Code = "google_jobs" }, new() { Code = "myfuturejobs", Enabled = true }]
        };
        await using var provider = RunAllServices(db, options, myFutureJobs);

        // Scheduler switch on but JobSource.IsEnabled = false (the seeded state): still not run.
        var outcomes = await provider.GetRequiredService<DiscoveryRunAllService>().RunAllAsync(null, null, CancellationToken.None);
        Assert.Equal(0, myFutureJobs.Calls);
        Assert.Equal(["Skipped", "Skipped"], outcomes.Select(outcome => outcome.Status).ToArray());
        Assert.False((await db.JobSources.AsNoTracking().SingleAsync(source => source.Code == "myfuturejobs")).IsEnabled);

        // Scheduler switch off: not run even when explicitly requested.
        options.Sources[1].Enabled = false;
        var requested = await provider.GetRequiredService<DiscoveryRunAllService>().RunAllAsync(["myfuturejobs"], null, CancellationToken.None);
        Assert.Equal("Skipped", Assert.Single(requested).Status);
        Assert.Equal(0, myFutureJobs.Calls);
        Assert.Equal(0, await db.DiscoveryRuns.CountAsync());
    }
}
