using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobPilot.Application.Digests;
using JobPilot.Domain.Digests;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Infrastructure.Digests;
using JobPilot.Infrastructure.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static JobPilot.Tests.ExplorerFixture;

namespace JobPilot.Tests;

public partial class MatchingIntegrationTests
{
    private const string Root = "/api/v1/daily-digest";
    private DigestWorker Worker => fixture.Factory.Services.GetRequiredService<DigestWorker>();
    private DigestOptions Switch => fixture.Factory.Services.GetRequiredService<DigestOptions>();
    private Task Tick() => Worker.Tick("Test", default);
    private async Task Enable()
    {
        if (!User.DefaultRequestHeaders.Contains("X-XSRF-TOKEN")) await Token(User);
        Switch.SchedulerEnabled = true; // Host started disabled. Drive the same worker explicitly with the fixture clock.
        (await User.PutAsJsonAsync(Root + "/settings", new { enabled = true })).EnsureSuccessStatusCode();
    }

    private async Task<JsonElement> Today() => await Send(User, Root + "/today");

    [Fact]
    public async Task DigestSettingsWakeRealBackgroundWorkerWithoutWaitingForProvider()
    {
        settings.Enabled = block = true;
        Switch.SchedulerEnabled = true;
        await Worker.StartAsync(default);
        try
        {
            await Enable().WaitAsync(TimeSpan.FromSeconds(10));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("Preparing", (await Today()).GetProperty("status").GetString());
            await Enable();
            release.TrySetResult();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var scope = Scope();
            while (!await Db(scope).DailyDigests.AnyAsync(timeout.Token)) await Task.Delay(40, timeout.Token);
            Assert.Single(await Db(scope).DailyDigestRuns.ToListAsync());
            Assert.Equal(1, calls);
        }
        finally
        {
            release.TrySetResult();
            await Worker.StopAsync(default);
        }
    }

    [Fact]
    public async Task DigestRetriesOnceAfterRollbackAndRecoversUnfinishedOnly()
    {
        await Enable();
        using var scope = Scope();
        var db = Db(scope);
        await db.Database.ExecuteSqlRawAsync(db.Database.IsNpgsql()
            ? """ALTER TABLE "DailyDigestItems" ADD CONSTRAINT fail_items CHECK (false)"""
            : """
            CREATE TRIGGER fail_items BEFORE INSERT ON DailyDigestItems
            BEGIN SELECT RAISE(ABORT, 'forced rollback'); END;
            """);
        await Tick();
        Assert.Empty(await db.DailyDigests.ToArrayAsync());
        Assert.Empty(await db.DailyDigestItems.ToArrayAsync());
        Assert.Equal("Failed", (await Today()).GetProperty("status").GetString());
        await db.Database.ExecuteSqlRawAsync(db.Database.IsNpgsql()
            ? """ALTER TABLE "DailyDigestItems" DROP CONSTRAINT fail_items"""
            : "DROP TRIGGER fail_items");
        await Tick();
        Assert.Single(await db.DailyDigestRuns.ToArrayAsync());
        fixture.Now = Start.AddMinutes(5);
        await Tick();
        Assert.Single(await db.DailyDigests.ToArrayAsync());
        db.Add(new DailyDigestRun { UserId = owner, DigestDate = DigestTime.At(Start.AddDays(1)).Date,
            Trigger = "Test", StartedAt = Start.UtcDateTime, ProfileFingerprint = "" });
        await db.SaveChangesAsync();
        Assert.Equal(1, await DigestWorker.Recover(db, Start.AddDays(1), default));
        Assert.Equal(0, await DigestWorker.Recover(db, Start.AddDays(1), default));
    }

    [Fact]
    public async Task DigestWaitsForValidProfileAndNeverReplaysMissedDates()
    {
        await Enable();
        using var scope = Scope();
        var db = Db(scope);
        await db.SearchProfiles.ExecuteUpdateAsync(s => s.SetProperty(x => x.MinimumSalary, -1));
        await Tick();
        Assert.Equal("ProfileRequired", (await Today()).GetProperty("status").GetString());
        await db.SearchProfiles.ExecuteUpdateAsync(s => s.SetProperty(x => x.MinimumSalary, 3000));
        fixture.Now = Start.AddHours(10);
        await Tick();
        Assert.Equal("MissedWindow", (await Today()).GetProperty("status").GetString());
        fixture.Now = Start.AddDays(4);
        await Tick();
        Assert.Equal("Weekend", (await Today()).GetProperty("status").GetString());
        Assert.Empty(await db.DailyDigestRuns.ToListAsync());
        fixture.Now = Start.AddDays(6).AddHours(9).AddMinutes(59);
        var job = await db.Jobs.SingleAsync(x => x.Id == Id(1));
        job.FirstDiscoveredAt = Start.AddDays(5);
        await db.SaveChangesAsync();
        await db.JobSourceListings.Where(x => x.JobId == Id(1)).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastVerifiedAt, fixture.Now));
        await Tick();
        var d = await db.DailyDigests.Include(x => x.Items).SingleAsync();
        Assert.Equal(DigestTime.At(fixture.Now).Date, d.DigestDate);
        Assert.Contains(d.Items, x => x.JobId == Id(1) && x.IsNew);
    }

    [Fact]
    public async Task DigestRechecksIgnoredJobsAndKeepsOriginalCutoff()
    {
        fixture.Now = Start.AddMinutes(-15);
        await Enable();
        await Tick();
        using var scope = Scope();
        var db = Db(scope);
        var draft = await db.DailyDigestRuns.AsNoTracking().SingleAsync();
        var first = JsonDocument.Parse(draft.PreparedJson!).RootElement[0].GetProperty("JobId").GetGuid();
        var state = new UserJob { UserId = owner, JobId = first };
        state.Ignore(true, Start.UtcDateTime);
        db.Add(state);
        await db.SaveChangesAsync();
        fixture.Now = Start.AddMinutes(3);
        await Tick();
        var d = await db.DailyDigests.Include(x => x.Items).SingleAsync();
        Assert.Equal(Start.AddMinutes(-15).UtcDateTime, d.DiscoveryCutoffAt);
        Assert.Equal(fixture.Now.UtcDateTime, d.PublishedAt);
        Assert.DoesNotContain(d.Items, i => i.JobId == first);
        Assert.Equal(20, d.Items.Count);
    }

    [Fact]
    public async Task DigestFallsBackWhenManualAnalysisOwnsTheSlot()
    {
        await Enable();
        settings.Enabled = block = true;
        await Send(User, Runs, 202, true);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Tick();
        using var scope = Scope();
        Assert.Equal("RuleOnly", (await Db(scope).DailyDigests.SingleAsync()).MatchingMode);
        Assert.Equal(1, calls);
        release.TrySetResult();
        await Finish("Succeeded");
    }

    [Fact]
    public async Task DigestRemainsOptInAndNeverSchedulesThroughReads()
    {
        using var scope = Scope();
        var db = Db(scope);
        await Token(User);
        await User.PutAsJsonAsync(Root + "/settings", new { enabled = true });
        Assert.Equal("SchedulerDisabled", (await Today()).GetProperty("status").GetString());
        await Tick();
        Assert.Empty(await db.DailyDigestRuns.ToArrayAsync());
        await User.PutAsJsonAsync(Root + "/settings", new { enabled = false });
        Switch.SchedulerEnabled = true;
        await Tick();
        Assert.Empty(await db.DailyDigestRuns.ToArrayAsync());
        Assert.False(DigestEntry.IsReviewed(new(true, false, ApplicationStatus.NotApplied, true)));
        Assert.True(DigestEntry.IsReviewed(new(false, false, ApplicationStatus.Applied, true)));
        Assert.Equal(0, fixture.Outbound);
    }

    [Fact]
    public void DigestWeekdayBoundaries()
    {
        DigestTime Monday(int hour, int minute) => DigestTime.At(new DateTimeOffset(2026, 12, 14, hour, minute, 0, TimeSpan.FromHours(8)));
        Assert.False(Monday(7, 44).CanBegin);
        Assert.True(Monday(7, 45).CanBegin);
        Assert.False(Monday(7, 59).CanPublish);
        Assert.True(Monday(8, 0).CanPublish);
        Assert.True(Monday(17, 59).CanBegin);
        Assert.False(Monday(18, 0).CanBegin);
        Assert.True(Monday(18, 0).CanPublish);
        foreach (var date in new[] { 12, 13 })
            Assert.False(DigestTime.At(new DateTimeOffset(2026, 12, date, 2, 0, 0, TimeSpan.Zero)).CanBegin);
    }

    [Fact]
    public async Task DigestApiIsPrivateIdempotentAndLiveOnlyForJobData()
    {
        using var anonymous = fixture.Factory.CreateClient();
        await Send(anonymous, Root + "/today", 401);
        Assert.Equal(HttpStatusCode.BadRequest, (await User.PutAsJsonAsync(Root + "/settings", new { enabled = true })).StatusCode);
        Assert.Equal("Disabled", (await Today()).GetProperty("status").GetString());
        await Enable();
        Assert.Equal(HttpStatusCode.BadRequest, (await User.PutAsJsonAsync(Root + "/settings", new { enabled = true, userId = "another" })).StatusCode);
        var paths = (await User.GetFromJsonAsync<JsonElement>("/openapi/v1.json")).GetProperty("paths")
            .EnumerateObject().Where(x => x.Name.StartsWith(Root)).ToArray();
        Assert.Equal(4, paths.Length);
        Assert.Contains("X-XSRF-TOKEN", paths.Single(x => x.Name.EndsWith("/settings")).Value.ToString());
        using var scope = Scope();
        var db = Db(scope);
        Assert.Empty(await db.DailyDigestRuns.ToListAsync());
        await Task.WhenAll(Tick(), Tick());
        await Enable();
        await Tick();
        var d = await db.DailyDigests.Include(x => x.Items).SingleAsync();
        Assert.Equal(20, d.JobCount);
        Assert.Single(await db.DailyDigestRuns.ToArrayAsync());
        var url = Root + "/" + d.Id;
        var detail = await Send(User, url);
        var items = detail.GetProperty("items");
        Assert.Equal(20, items.GetArrayLength());
        Assert.Equal(1, items[0].GetProperty("rank").GetInt32());
        var snapshot = items[0].GetProperty("snapshot").GetRawText();
        using var admin = await fixture.Login("Admin");
        await Send(admin, url, 404);
        Assert.Empty((await Send(admin, Root + "/history")).GetProperty("items").EnumerateArray());
        Assert.False((await Send(admin, Root + "/settings")).GetProperty("enabled").GetBoolean());
        await Send(User, Root + "/history?pageSize=101", 400);
        var id = d.Items.Single(x => x.Rank == 1).JobId;
        var state = new UserJob { UserId = owner, JobId = id };
        state.Save(true, Start.UtcDateTime);
        db.Add(state);
        await db.SaveChangesAsync();
        Assert.Equal(0, (await Send(User, url)).GetProperty("reviewed").GetInt32());
        state.Ignore(true, Start.UtcDateTime);
        await db.SaveChangesAsync();
        await db.SearchProfiles.ExecuteUpdateAsync(s => s.SetProperty(x => x.MinimumSalary, 9000));
        await db.JobSourceListings.Where(x => x.JobId == id).ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.SourceStatus, JobPilot.Domain.Jobs.JobSourceStatus.Closed).SetProperty(x => x.LastVerifiedAt, Start));
        var updated = await Send(User, url);
        Assert.Equal(1, updated.GetProperty("reviewed").GetInt32());
        var first = updated.GetProperty("items")[0];
        Assert.Equal(snapshot, first.GetProperty("snapshot").GetRawText());
        Assert.Equal("Closed", first.GetProperty("job").GetProperty("availability").GetString());
        state.Ignore(false, Start.UtcDateTime);
        await db.SaveChangesAsync();
        Assert.Equal(20, (await Send(User, url)).GetProperty("remaining").GetInt32());
        state.Apply(Start.UtcDateTime);
        await db.SaveChangesAsync();
        Assert.Equal(1, (await Send(User, url)).GetProperty("reviewed").GetInt32());
        state.Application!.Change(ApplicationStatus.NotApplied, Start.UtcDateTime.AddMinutes(1));
        await db.SaveChangesAsync();
        var restored = await Send(User, url);
        Assert.Equal(0, restored.GetProperty("reviewed").GetInt32());
        Assert.Equal(snapshot, restored.GetProperty("items")[0].GetProperty("snapshot").GetRawText());
        Assert.Equal(0, calls);
        Assert.Equal(0, fixture.Outbound);
    }

    [Fact]
    public async Task DigestCareerGateAppliesToNewAndAdditionalPicksWithoutFilling()
    {
        await Enable();
        using var scope = Scope();
        var db = Db(scope);
        var jobs = await db.Jobs.OrderBy(x => x.Id).ToArrayAsync();
        foreach (var job in jobs)
        {
            job.Title = "Content Producer";
            job.Description = "Interview a software engineer about C# and edit videos.";
            job.FirstDiscoveredAt = job.Id.CompareTo(Id(30)) < 0 ? Start : Start.AddDays(-10);
        }
        // Even-numbered listings above 20 are stale in ExplorerFixture.
        var ids = new[] { 21, 23, 25, 41, 43 }.Select(Id).ToHashSet();
        var wanted = jobs.Where(j => ids.Contains(j.Id)).ToArray();
        foreach (var job in wanted)
        {
            job.Title = "Software Engineer";
            job.Description = "Develop software using C#.";
        }
        await db.SaveChangesAsync();
        await Tick();
        await Tick();
        var report = await db.DailyDigests.Include(d => d.Items).SingleAsync();
        Assert.Equal(5, report.JobCount);
        Assert.Equal(3, report.NewJobCount);
        Assert.Equal(wanted.Select(x => x.Id).Order(), report.Items.Select(x => x.JobId).Order());
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task DigestRechecksLegacyPreparedScoresButPreservesPublishedJson()
    {
        fixture.Now = Start.AddMinutes(-15);
        await Enable();
        using var scope = Scope();
        var db = Db(scope);
        var old = new DailyDigest { UserId = owner, DigestDate = DigestTime.At(Start).Date.AddDays(-1),
            MatchingMode = "RuleOnly", DiscoveryCutoffAt = Start.AddDays(-2).UtcDateTime,
            Items = [new() { JobId = Id(3), Rank = 1, SnapshotJson = "{\"legacy\":true}" }] };
        db.Add(old);
        await db.SaveChangesAsync();
        await Tick();
        var run = await db.DailyDigestRuns.SingleAsync();
        var draft = System.Text.Json.Nodes.JsonNode.Parse(run.PreparedJson!)!.AsArray();
        foreach (var pick in draft)
        {
            pick!.AsObject().Remove("PolicyVersion");
            pick["Score"]!["MatchScore"] = 999;
        }
        run.PreparedJson = draft.ToJsonString();
        await db.SaveChangesAsync();
        fixture.Now = Start;
        await Tick();
        db.ChangeTracker.Clear();
        var reports = await db.DailyDigests.Include(x => x.Items).OrderBy(x => x.DigestDate).ToArrayAsync();
        Assert.Equal("{\"legacy\":true}", Assert.Single(reports[0].Items).SnapshotJson);
        Assert.Equal(20, reports[1].Items.Count);
        Assert.All(reports[1].Items, item =>
            Assert.InRange(JsonDocument.Parse(item.SnapshotJson).RootElement.GetProperty("MatchScore").GetDouble(), 0, 100));
    }

    [Fact]
    public async Task DigestCutoffExclusionPriorityAndEmpty()
    {
        await Enable();
        using var scope = Scope();
        var db = Db(scope);
        var date = DigestTime.At(Start).Date;
        var jobs = await db.Jobs.OrderBy(x => x.Id).ToArrayAsync();
        foreach (var job in jobs) job.FirstDiscoveredAt = Start.AddDays(-8);
        jobs[0].FirstDiscoveredAt = Start.AddDays(-2);
        jobs[1].FirstDiscoveredAt = Start.AddHours(1);
        jobs[2].FirstDiscoveredAt = Start.AddDays(-7);
        DailyDigest Prior(int days, Guid job) => new()
        {
            UserId = owner, DigestDate = date.AddDays(-days), DiscoveryCutoffAt = Start.AddDays(-7).UtcDateTime,
            MatchingMode = "RuleOnly", Items = [new() { JobId = job, Rank = 1, SnapshotJson = "{}" }]
        };
        db.AddRange(Prior(30, Id(1)), Prior(29, Id(3)));
        await db.JobSourceListings.Where(x => x.JobId.CompareTo(Id(12)) > 0).ExecuteDeleteAsync();
        await db.SaveChangesAsync();
        await Tick();
        var d = await db.DailyDigests.Include(x => x.Items).SingleAsync(x => x.DigestDate == date);
        Assert.InRange(d.JobCount, 2, 10);
        Assert.Equal(1, d.NewJobCount);
        Assert.Equal(Id(1), d.Items.Single(x => x.Rank == 1).JobId);
        Assert.DoesNotContain(d.Items, x => x.JobId == Id(3) || x.JobId == Id(2));
        fixture.Now = Start.AddDays(1);
        await db.JobSourceListings.Where(x => x.JobId == Id(2)).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastVerifiedAt, fixture.Now));
        await Tick();
        var next = await db.DailyDigests.Include(x => x.Items).SingleAsync(x => x.DigestDate == date.AddDays(1));
        Assert.Contains(next.Items, x => x.JobId == Id(2) && x.IsNew);
        fixture.Now = Start.AddDays(2);
        await db.JobSourceListings.ExecuteUpdateAsync(s => s.SetProperty(x => x.SourceStatus, JobPilot.Domain.Jobs.JobSourceStatus.Closed)
            .SetProperty(x => x.LastVerifiedAt, fixture.Now));
        await Tick();
        Assert.Equal("Empty", (await Today()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task DigestFirstUseRespectsAdmissionAndResumesOnlyTodaysPreparedWork()
    {
        using var scope = Scope();
        var db = Db(scope);
        fixture.Now = Start.AddDays(-2); // Sunday
        await Enable();
        await Tick();
        Assert.Equal("Weekend", (await Today()).GetProperty("status").GetString());
        fixture.Now = Start.AddDays(-1).AddHours(10);
        await Enable();
        await Tick();
        Assert.Equal("MissedWindow", (await Today()).GetProperty("status").GetString());
        Assert.Empty(await db.DailyDigestRuns.ToListAsync());
        fixture.Now = Start.AddMinutes(-16);
        Assert.Equal(60, (await Today()).GetProperty("nextCheckSeconds").GetInt32());
        await Task.WhenAll(Enable(), Enable());
        fixture.Now = Start.AddMinutes(-15);
        await Tick();
        Assert.Equal("Prepared", (await db.DailyDigestRuns.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(0, await DigestWorker.Recover(db, fixture.Now, default));
        fixture.Now = Start.AddHours(10).AddMinutes(1);
        Assert.Equal(0, await DigestWorker.Recover(db, fixture.Now, default));
        await Tick();
        var published = await db.DailyDigests.SingleAsync();
        Assert.Equal(fixture.Now.UtcDateTime, published.PublishedAt);
        (await User.PutAsJsonAsync(Root + "/settings", new { enabled = false })).EnsureSuccessStatusCode();
        Assert.Equal("Ready", (await Today()).GetProperty("status").GetString());
        await Enable();
        await Tick();
        Assert.Single(await db.DailyDigestRuns.ToListAsync());
        Assert.Equal(0, fixture.Outbound);
    }

    [Fact]
    public async Task DigestPreparationRevalidatesSettingsProfileAndEligibility()
    {
        fixture.Now = Start.AddMinutes(-15);
        await Enable();
        await Tick();
        using var scope = Scope();
        var db = Db(scope);
        Assert.Empty(await db.DailyDigests.ToListAsync());
        Assert.Equal("Preparing", (await Today()).GetProperty("status").GetString());
        await db.SearchProfiles.ExecuteUpdateAsync(s => s.SetProperty(x => x.MinimumSalary, 3100));
        fixture.Now = Start;
        await Tick();
        Assert.Empty(await db.DailyDigests.ToListAsync());
        Assert.Equal("ProfileChanged", (await db.DailyDigestRuns.SingleAsync()).FailureCode);
        fixture.Now = Start.AddMinutes(6);
        await Tick();
        Assert.Single(await db.DailyDigests.ToListAsync());
        fixture.Now = Start.AddDays(1).AddMinutes(-14);
        await Tick();
        await User.PutAsJsonAsync(Root + "/settings", new { enabled = false });
        fixture.Now = Start.AddDays(1);
        await Tick();
        Assert.Single(await db.DailyDigests.ToListAsync());
        Assert.Equal("Disabled", (await Today()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task DigestHybridCacheAndManualResultsStayIndependent()
    {
        await Enable();
        settings.Enabled = true;
        await Send(User, Runs, 202, true);
        await Finish("Succeeded");
        var before = (await Send(User, Recs)).GetRawText();
        fixture.Now = Start.AddMinutes(31);
        await Tick();
        Assert.Equal(1, calls);
        using var scope = Scope();
        var db = Db(scope);
        var d = await db.DailyDigests.Include(x => x.Items).SingleAsync();
        Assert.Contains(d.Items, i => i.SnapshotJson.Contains("Hybrid"));
        Assert.Equal(before, (await Send(User, Recs)).GetRawText());
        Assert.Single(await db.MatchingRuns.ToListAsync());
    }

    [Fact]
    public async Task DigestExcludesPriorItemsBeforeAiAndSeparatesOwners()
    {
        await Enable();
        settings.Enabled = true;
        using var scope = Scope();
        var db = Db(scope);
        var other = await db.Users.Where(u => u.Id != owner).Select(u => u.Id).SingleAsync();
        await db.JobSourceListings.Where(x => x.JobId != Id(1) && x.JobId != Id(8)).ExecuteDeleteAsync();
        DailyDigest Prior(string user, int n) => new()
        {
            UserId = user, DigestDate = DigestTime.At(Start).Date.AddDays(-2),
            DiscoveryCutoffAt = Start.AddDays(-2).UtcDateTime, MatchingMode = "RuleOnly",
            Items = [new() { Rank = 1, JobId = Id(n), SnapshotJson = "{}" }]
        };
        db.AddRange(Prior(owner, 8), Prior(other, 1));
        await db.SaveChangesAsync();
        await Tick();
        var ledger = RunInfo.From(await db.MatchingRuns.SingleAsync());
        Assert.Equal(1, ledger.AiAnalysisAttemptCount);
        var today = await db.DailyDigests.Include(x => x.Items).SingleAsync(x => x.DigestDate == new DateOnly(2026,12,15));
        Assert.Equal(Id(1), Assert.Single(today.Items).JobId);
        var duplicate = Prior(owner, 1);
        db.Add(duplicate);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Add(new DailyDigestItem { DailyDigestId = today.Id, JobId = Id(8), Rank = 1, SnapshotJson = "{}" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Task Delete() => db.Jobs.Where(j => j.Id == Id(1)).ExecuteDeleteAsync();
        if (db.Database.IsNpgsql())
            Assert.Equal("23503", (await Assert.ThrowsAsync<Npgsql.PostgresException>(Delete)).SqlState);
        else await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(Delete);
    }

    [Theory]
    [InlineData(0, 2, "Mixed")]
    [InlineData(200, 2, "RuleOnly")]
    [InlineData(402, 2, "RuleOnly")]
    [InlineData(0, 0, "RuleOnly")]
    public async Task DigestUsesSharedReservationsAndFallback(int code, int allowance, string mode)
    {
        settings.Enabled = true;
        settings.DailyPerUser = allowance;
        firstResponse = code;
        await Enable();
        await Tick();
        using var scope = Scope();
        var db = Db(scope);
        Assert.Equal(mode, (await db.DailyDigests.SingleAsync()).MatchingMode);
        Assert.Empty(await db.JobMatchResults.ToListAsync());
        Assert.Equal(allowance, RunInfo.From(await db.MatchingRuns.SingleAsync()).AiAnalysisAttemptCount);
        await Send(User, Runs + "/latest", 404);
        fixture.Now = Start.AddMinutes(31);
        await Send(User, Runs, 202, true);
        await Finish("PartialFailure");
        Assert.Equal(allowance > 0 ? 1 : 0, calls);
    }
}
