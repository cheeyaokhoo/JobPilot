using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace JobPilot.Tests;

public sealed class ApplicationEvidenceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(56);
    private static readonly ApplicationLinks Policy = new(new JobLifecycle(new LifecycleOptions()),
        new GoogleJobsOptions().EffectiveExcludedApplicationDomains);
    private const string Platform = "https://my.jobstreet.com/job/123";
    private const string Ats = "https://bpinternational.wd3.myworkdayjobs.com/bpCareers/job/Malaysia---Kuala-Lumpur/Reporting-and-Data-SME_RQ118810";
    private static JobSourceListing Row() => new()
    {
        Id = Guid.NewGuid(), JobId = Guid.NewGuid(), JobSourceId = Guid.NewGuid(), OriginalUrl = Platform,
        OriginalTitle = "Title", OriginalCompanyName = "Example", ContentHash = "hash",
        LastVerifiedAt = Now, SourceStatus = JobSourceStatus.Active
    };

    [Fact]
    public void BoundedMergeIsIndependentOfBatchOrderAndOmissions()
    {
        var entries = Enumerable.Range(1, 20).Select(n =>
            new ApplicationObservation(Platform + "?ref=" + n, ApplicationOrigin.GoogleOption, Now.AddMinutes(n)))
            .Append(new(Ats, ApplicationOrigin.Detail, Now))
            .Append(new(Ats, ApplicationOrigin.GoogleOption, Now.AddDays(1))).ToArray();
        var first = Row();
        var second = Row();
        foreach (var entry in entries) ApplicationEvidence.Merge(first, [entry], 10);
        ApplicationEvidence.Merge(second, entries.Reverse(), 10);
        ApplicationEvidence.Merge(second, [], 10);
        Assert.Equal(first.ApplicationUrlsJson, second.ApplicationUrlsJson);
        var kept = ApplicationEvidence.Read(first.ApplicationUrlsJson);
        Assert.Equal(10, kept.Length);
        Assert.Equal(ApplicationOrigin.Detail, Assert.Single(kept, x => x.Url == Ats).Origin);
        Assert.Contains(kept, x => x.Url == Platform + "?ref=20");
        ApplicationEvidence.Merge(first, entries, 1);
        Assert.Equal(Ats, Assert.Single(ApplicationEvidence.Read(first.ApplicationUrlsJson)).Url);
    }

    [Theory]
    [InlineData("https://user:pass@my.jobstreet.com/job/123")]
    [InlineData("https://my.jobstreet.com/job/123?api_key=secret")]
    [InlineData("https://my.jobstreet.com/job/123#access_token=secret")]
    [InlineData("javascript:alert(1)")]
    public void RejectSensitiveOrUnsafeInputWithoutTruncation(string url)
    {
        var row = Row();
        ApplicationEvidence.Merge(row, [new(url, ApplicationOrigin.Detail, Now),
            new(Platform + "?ref=" + new string('x', 2000), ApplicationOrigin.Detail, Now)], 10);
        Assert.Null(row.ApplicationUrlsJson);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"Version":1,"Destinations":[]}""")]
    [InlineData("""{"Version":2,"Destinations":[]}""")]
    [InlineData("""{"Version":1,"Destinations":[null,{"Origin":"Future","Url":"https://my.jobstreet.com/job/5","ObservedAt":"2026-01-01T00:00:00Z"}]}""")]
    public void UnsupportedEvidenceFallsBackConservatively(string? json)
    {
        var row = Row();
        row.ApplicationUrlsJson = json;
        Assert.Empty(ApplicationEvidence.Read(json));
        Assert.Equal(Platform, Policy.Select(row.JobId, [(row, "jobstreet")], Now).Selected!.Url);
        row.OriginalUrl = "https://jobleads.com";
        Assert.Null(Policy.Select(row.JobId, [(row, "other")], Now).Selected);
    }

    [Fact]
    public void CompatibleEntriesSurviveDuplicatesAndUnknownProperties()
    {
        var entry = """{"Origin":"Detail","ObservedAt":"2026-01-01T00:00:00Z","Url":"https://my.jobstreet.com/job/123","Future":true}""";
        var json = """{"Version":1,"Destinations":[""" + entry + "," + entry + "," +
            """{"Origin":"Detail","Url":"file:///bad","ObservedAt":"2026-01-01T00:00:00Z"}]}""";
        Assert.Equal(Platform, Assert.Single(ApplicationEvidence.Read(json)).Url);
    }

    [Theory]
    [InlineData(JobSourceStatus.Expired, 0)]
    [InlineData(JobSourceStatus.Closed, 0)]
    [InlineData(JobSourceStatus.Active, 7)]
    [InlineData(JobSourceStatus.Unknown, 0)]
    public void ObservationCannotReviveVacancy(JobSourceStatus status, int age)
    {
        var row = Row();
        row.LastVerifiedAt = Now.AddDays(-age);
        row.SourceStatus = status;
        ApplicationEvidence.Merge(row, [new(Ats, ApplicationOrigin.Detail, Now)], 10);
        Assert.Null(Policy.Select(row.JobId, [(row, "jobstreet")], Now).Selected);
        Assert.Equal(Now.AddDays(-age), row.LastVerifiedAt);
    }

    [Fact]
    public void ExplicitDetailFieldIsIndependentOfCardAndDescription()
    {
        var adapter = DirectSourceFixtures.Hiredly(new FixtureFetcher());
        var original = DirectSourceFixtures.Read("hiredly-detail-kaiice.html");
        var candidate = new JobPilot.Application.Discovery.DirectSources.DirectSourceCandidate(
            DirectSourceFixtures.HiredlyKaiiceUrl, null, null) { CardApplicationUrl = Platform };
        var modified = original.Replace("\"externalJobUrl\":\"\"", $"\"externalJobUrl\":\"{Ats}\"");
        var raw = adapter.ExtractDetail(modified, candidate).Listing!;
        Assert.Equal(Platform, raw.CardApplicationUrl);
        Assert.Equal(Ats, raw.DetailApplicationUrl);
        Assert.Equal(candidate.Url, raw.Url);
        Assert.True(string.IsNullOrEmpty(adapter.ExtractDetail(original, candidate).Listing!.DetailApplicationUrl));
    }

    [Fact]
    public async Task SavedHiredlyCardRetainsWorkdayOnIncrementalTouch()
    {
        var adapter = DirectSourceFixtures.Hiredly(new FixtureFetcher());
        var cards = adapter.ExtractListPage(DirectSourceFixtures.Templates().Get("hiredly.list.v1"),
            DirectSourceFixtures.Read("hiredly-list-page2.html"), out _);
        var card = cards.First(x => x.CardApplicationUrl == Ats);
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == "hiredly");
        var repo = new JobDiscoveryRepository(db);
        var now = DateTimeOffset.UtcNow;
        var raw = new RawJobListing { Title = "Example", CompanyName = "Example", Url = card.Url,
            ExternalJobId = card.ExternalJobId, Verification = new(JobSourceStatus.Active, now, null) };
        await repo.PersistAsync(source, [raw], [], false, default);
        var before = await db.JobSourceListings.AsNoTracking().SingleAsync();
        await repo.TouchRecentlySeenAsync(source, [card], now.AddDays(-1), default);
        await using var next = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>().UseSqlite(keeper).Options);
        var row = await next.JobSourceListings.SingleAsync();
        Assert.Equal((before.Id, before.JobId, card.Url, before.CanonicalUrl, before.LastVerifiedAt, before.ContentHash),
            (row.Id, row.JobId, row.OriginalUrl, row.CanonicalUrl, row.LastVerifiedAt, row.ContentHash));
        Assert.Equal(ApplicationOrigin.SourceCard, Assert.Single(ApplicationEvidence.Read(row.ApplicationUrlsJson)).Origin);
        var selection = Policy.Select(row.JobId, [(row, source.Code)], now);
        Assert.Equal(Ats, selection.Selected!.Url);
        Assert.Contains(selection.Options, x => x.Url == card.Url);
        Assert.Equal(1, await next.Jobs.CountAsync());
    }

    [Fact]
    public async Task FreshDatabaseHonorsConfiguredLimitWithoutRefreshingVacancyOrContent()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        Assert.Contains("20261214124353_AddApplicationUrls", await db.Database.GetAppliedMigrationsAsync());
        var source = await db.JobSources.SingleAsync(x => x.Code == "jobstreet");
        var repo = new JobDiscoveryRepository(db, evidenceOptions: Microsoft.Extensions.Options.Options.Create(
            new ApplicationEvidenceOptions { MaxDestinations = 1 }));
        var raw = new RawJobListing { Title = "Example", CompanyName = "Company", Url = Platform,
            ExternalJobId = "123", Verification = new(JobSourceStatus.Active, Now, null) };
        await repo.PersistAsync(source, [raw], [], false, default);
        var before = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Null(before.ApplicationUrlsJson);
        await repo.PersistAsync(source, [raw with { DetailApplicationUrl = Ats, CardApplicationUrl = Platform }], [], false, default);
        await repo.PersistAsync(source, [raw], [], false, default);
        var after = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal(Ats, Assert.Single(ApplicationEvidence.Read(after.ApplicationUrlsJson)).Url);
        Assert.Equal((before.Id, before.ContentHash, before.LastUpdatedAt, before.LastVerifiedAt),
            (after.Id, after.ContentHash, after.LastUpdatedAt, after.LastVerifiedAt));
    }

    [Fact]
    public async Task UpgradeFromSalaryMigrationPreservesHistoricalDataAndRoundTrips()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite(connection, o => o.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options;
        await using var db = new JobPilotDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("20261214105828_AddSalaryEvidence");
        var source = await db.JobSources.FirstAsync();
        var job = Guid.NewGuid();
        var id = Guid.NewGuid();
        var ticks = Now.UtcTicks;
        var salary = """{"Version":1,"Detail":{"Origin":"direct","SourceKey":"example","PublishedText":"RM 3000"}}""";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Jobs (Id,Title,NormalizedTitle,CompanyName,NormalizedCompanyName,Status,FirstDiscoveredAt,LastSeenAt,CreatedAt,UpdatedAt)
            VALUES ({job},'A','a','B','b',1,{ticks},{ticks},{ticks},{ticks})
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO JobSourceListings (Id,JobId,JobSourceId,OriginalUrl,OriginalTitle,OriginalCompanyName,FirstSeenAt,LastSeenAt,SourceStatus,ContentHash,CreatedAt,UpdatedAt,SalaryEvidenceJson,LastVerifiedAt,SourceExpiresAt)
            VALUES ({id},{job},{source.Id},'https://example.org','A','B',{ticks},{ticks},1,'hash',{ticks},{ticks},{salary},{ticks},{Now.AddDays(1).UtcTicks})
            """);
        await db.Database.MigrateAsync();
        var row = await db.JobSourceListings.SingleAsync();
        Assert.Null(row.ApplicationUrlsJson);
        Assert.Equal((id, job, source.Id), (row.Id, row.JobId, row.JobSourceId));
        Assert.Equal(job, (await db.Jobs.SingleAsync()).Id);
        Assert.Equal(salary, row.SalaryEvidenceJson);
        Assert.Equal(Now, row.LastVerifiedAt);
        Assert.Equal(Now.AddDays(1), row.SourceExpiresAt);
        ApplicationEvidence.Merge(row, [new(Ats, ApplicationOrigin.Detail, Now),
            new("https://jobleads.com", ApplicationOrigin.SourceCard, Now)], 10);
        await db.SaveChangesAsync();
        await using var next = new JobPilotDbContext(options);
        var saved = await next.JobSourceListings.SingleAsync();
        Assert.Equal(row.ApplicationUrlsJson, saved.ApplicationUrlsJson);
        Assert.Equal(Ats, Policy.Select(job, [(saved, source.Code)], Now).Selected!.Url);
        Assert.Equal(1, (await ApplicationLinkReport.ReadAsync(next, Policy, Now, default)).EligibleJobs);
        saved.ApplicationUrlsJson = "{";
        await next.SaveChangesAsync();
        Assert.Equal(1, (await ApplicationLinkReport.ReadAsync(next, Policy, Now, default)).OnlyUnknown);
    }
}
