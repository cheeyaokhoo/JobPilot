using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Application.Discovery.Templates;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace JobPilot.Tests;

public sealed class LifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
    private readonly JobLifecycle lifecycle = new(new LifecycleOptions());

    private static JobSourceListing Listing() => new()
    {
        OriginalTitle = "Engineer", OriginalCompanyName = "Company", ContentHash = "hash", LastSeenAt = Now
    };

    [Theory]
    [InlineData("2026-12-14T08:00:00+08:00", JobSourceStatus.Expired)]
    [InlineData("2026-12-14T00:00:00.001Z", JobSourceStatus.Active)]
    [InlineData("2026-12-13T23:59:59Z", JobSourceStatus.Expired)]
    [InlineData("2026-12-13", null)]
    [InlineData("2026-12-13T11:00:00", null)]
    [InlineData("invalid", null)]
    [InlineData(null, null)]
    public void DetailRequiresReliableEvidence(string? value, JobSourceStatus? expected)
    {
        var fields = new Dictionary<string, string?> { ["title"]="Analyst", ["companyName"]="Example",
            ["externalId"]="abc", ["description"]="Requirements", ["validThrough"]=value };
        RawJobListing? Map() => ExtractedJobMapper.ToRawListing(new ExtractedDocument(fields, null),
            new DirectSourceCandidate("https://example.org/job", "abc", null), Now);
        Assert.Equal(expected, Map()!.Verification?.Status);
        fields["expired"]="true";
        Assert.Equal(JobSourceStatus.Expired, Map()!.Verification!.Status);
        fields.Remove("description");
        Assert.Null(Map()!.Verification);
    }

    [Theory]
    [InlineData(JobSourceStatus.Closed, Availability.Closed)]
    [InlineData(JobSourceStatus.Expired, Availability.Expired)]
    public void OnlyNewVerificationReopens(JobSourceStatus terminal, Availability expected)
    {
        var row = Listing();
        JobLifecycle.Apply(row, new(terminal, Now, Now));
        row.DiscoveryChannel = "serpapi_google_jobs";
        row.LastSeenAt = Now.AddHours(2);
        JobLifecycle.Apply(row, null);
        JobLifecycle.Apply(row, new(JobSourceStatus.Active, Now.AddDays(-1), null));
        JobLifecycle.Apply(row, new(JobSourceStatus.Unavailable, Now.AddHours(1), null));
        Assert.Equal(expected, lifecycle.Evaluate(row, "hiredly", row.LastSeenAt));
        Assert.Equal(Now, row.LastVerifiedAt);
        Assert.Equal(Now, row.SourceExpiresAt);
        JobLifecycle.Apply(row, new(JobSourceStatus.Active, row.LastSeenAt, null));
        Assert.Null(row.SourceExpiresAt);
        Assert.Equal(Availability.Active, lifecycle.Evaluate(row, "hiredly", row.LastSeenAt));
    }

    [Fact]
    public void AgeIsIndependentOfTouchesAndDeadline()
    {
        var row = Listing();
        row.SourceStatus = JobSourceStatus.Unavailable;
        Assert.Equal(Availability.Unknown, lifecycle.Evaluate(row, "a", Now));
        row.SourceStatus = JobSourceStatus.Expired;
        Assert.Equal(Availability.Unknown, lifecycle.Evaluate(row, "a", Now));
        row.SourceStatus = JobSourceStatus.Unknown;
        row.DiscoveryChannel = "serpapi_google_jobs";
        Availability At(int days) => lifecycle.Evaluate(row, "a", Now.AddDays(days));
        Assert.Equal(Availability.Candidate, At(2));
        Assert.Equal(Availability.Stale, At(3));
        Assert.Equal(Availability.Stale, At(4));
        JobLifecycle.Apply(row, new(JobSourceStatus.Active, Now, Now.AddDays(9)));
        row.LastSeenAt = Now.AddDays(6);
        Assert.Equal(Availability.Active, At(6));
        Assert.Equal(Availability.Stale, At(7));
        Assert.Equal(Availability.Stale, At(8));
        Assert.Equal(Availability.Expired, At(9));
        Assert.Equal(JobSourceStatus.Active, row.SourceStatus);
    }

    [Fact]
    public void PolicyOverridesAndValidation()
    {
        var options = new LifecycleOptions { Sources = { ["a"] = new() { DirectDays = 1, SearchDays = 1 } } };
        var policy = new JobLifecycle(options);
        var row = Listing();
        row.DiscoveryChannel = "serpapi_google_jobs";
        Assert.Equal(Availability.Stale, policy.Evaluate(row, "a", Now.AddDays(1)));
        JobLifecycle.Apply(row, new(JobSourceStatus.Active, Now, null));
        Assert.Equal(Availability.Stale, policy.Evaluate(row, "a", Now.AddDays(1)));
        Assert.Equal(Availability.Active, policy.Evaluate(row, "b", Now.AddDays(1)));
        options.Sources["a"].DirectDays = 0;
        Assert.False(options.IsValid());
        Assert.False(new LifecycleOptions { SearchDays = -1 }.IsValid());
    }

    [Theory]
    [InlineData(Availability.Active, Availability.Expired, Availability.Active)]
    [InlineData(Availability.Active, Availability.Stale, Availability.Active)]
    [InlineData(Availability.Closed, Availability.Closed, Availability.Closed)]
    [InlineData(Availability.Expired, Availability.Expired, Availability.Expired)]
    [InlineData(Availability.Closed, Availability.Expired, Availability.Expired)]
    [InlineData(Availability.Stale, Availability.Unknown, Availability.Stale)]
    [InlineData(Availability.Unknown, Availability.Expired, Availability.Unknown)]
    [InlineData(Availability.Candidate, Availability.Unknown, Availability.Candidate)]
    public void Aggregate(Availability a, Availability b, Availability expected) =>
        Assert.Equal(expected, JobLifecycle.Rollup([a, b]));

    [Fact]
    public void EqualConflictIsIgnoredAndNewerConfirmationRetainsFutureDeadline()
    {
        var row = Listing();
        JobLifecycle.Apply(row, new(JobSourceStatus.Active, Now, Now.AddDays(5)));
        JobLifecycle.Apply(row, new(JobSourceStatus.Closed, Now, null));
        Assert.Equal(JobSourceStatus.Active, row.SourceStatus);
        JobLifecycle.Apply(row, new(JobSourceStatus.Active, Now.AddDays(1), null));
        Assert.Equal(Now.AddDays(5), row.SourceExpiresAt);
        Assert.Equal(Now.AddDays(1), row.LastVerifiedAt);
    }

    [Fact]
    public void EmptyRollupIsUnknown() => Assert.Equal(Availability.Unknown, JobLifecycle.Rollup([]));

    [Theory]
    [InlineData("Abc", JobSourceStatus.Active)]
    [InlineData("abc", null)]
    public void ExplicitFalseRequiresMatchingIdentity(string id, JobSourceStatus? expected)
    {
        var document = new ExtractedDocument(new Dictionary<string, string?>
        {
            ["title"]="A", ["companyName"]="B", ["description"]="C", ["expired"]="false", ["externalId"]="Abc"
        }, null);
        var raw = ExtractedJobMapper.ToRawListing(document, new("https://example.org/job", id, null), Now);
        Assert.Equal(expected, raw!.Verification?.Status);
    }

    [Fact]
    public async Task VerificationOnlyAdvancesEvidenceWhileEditsChangeHash()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.AsNoTracking().SingleAsync(x => x.Code == "hiredly");
        var clock = new Clock();
        var repo = new JobDiscoveryRepository(db, lifecycle, clock);
        async Task<JobSourceListing> Save(int day, string title)
        {
            clock.Time = Now.AddDays(day);
            var raw = new RawJobListing { Title = title, CompanyName = "B", ExternalJobId = "abc",
                Url = "https://my.hiredly.com/jobs/demo", Verification = new(JobSourceStatus.Active, clock.Time, null) };
            await repo.PersistAsync(source, [raw], [], false, default);
            return await db.JobSourceListings.AsNoTracking().SingleAsync();
        }
        var first = await Save(0, "Engineer");
        var verified = await Save(1, "Engineer");
        Assert.Equal(first.ContentHash, verified.ContentHash);
        Assert.Equal(first.LastUpdatedAt, verified.LastUpdatedAt);
        Assert.Equal(clock.Time, verified.LastVerifiedAt);
        var edited = await Save(2, "Senior Engineer");
        Assert.NotEqual(first.ContentHash, edited.ContentHash);
        Assert.Equal(clock.Time, edited.LastUpdatedAt);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Time = Now;
        public override DateTimeOffset GetUtcNow() => Time;
    }

    [Fact]
    public async Task DirectTouchAndReopeningKeepIdentity()
    {
        var (connection, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeper = connection;
        await using var context = db;
        var source = await db.JobSources.AsNoTracking().SingleAsync(x => x.Code == "hiredly");
        var clock = new Clock();
        var repo = new JobDiscoveryRepository(db, lifecycle, clock);
        var raw = new RawJobListing { Title = "Engineer", CompanyName = "Firm", Url = "https://my.hiredly.com/jobs/demo", ExternalJobId = "id" };
        async Task Save(Verification? evidence)
        {
            await repo.PersistAsync(source, [raw with { Verification = evidence }], [], false, default);
            db.ChangeTracker.Clear();
        }
        await Save(new(JobSourceStatus.Closed, Now, null));
        var original = await db.JobSourceListings.AsNoTracking().SingleAsync();
        clock.Time = Now.AddHours(2);
        await repo.TouchRecentlySeenAsync(source, [new(raw.Url!, "id", null)], Now.AddDays(-1), default);
        var touched = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal(clock.Time, touched.LastSeenAt);
        Assert.Equal(Now, touched.LastVerifiedAt);
        await Save(null);
        Assert.Equal(JobStatus.Closed, (await db.Jobs.SingleAsync()).Status);
        await Save(new(JobSourceStatus.Active, clock.Time, Now.AddDays(2)));
        var reopened = await db.JobSourceListings.SingleAsync();
        Assert.Equal(original.Id, reopened.Id);
        Assert.Equal(original.JobId, reopened.JobId);
        Assert.Equal(JobStatus.Active, (await db.Jobs.SingleAsync()).Status);
        Assert.Equal(Availability.Expired, lifecycle.Evaluate(reopened, source.Code, Now.AddDays(2)));
    }

    [Fact]
    public async Task UpgradePreservesLegacyRowsAndRoundTripsUtc()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new JobPilotDbContext(new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite(connection, o => o.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261212073246_AddDirectSourceCrawling");
        var source = await db.JobSources.FirstAsync();
        var job = Guid.NewGuid();
        var id = Guid.NewGuid();
        var ticks = Now.UtcTicks;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Jobs (Id,Title,NormalizedTitle,CompanyName,NormalizedCompanyName,Status,FirstDiscoveredAt,LastSeenAt,CreatedAt,UpdatedAt)
            VALUES ({job},'A','a','B','b',1,{ticks},{ticks},{ticks},{ticks})
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO JobSourceListings (Id,JobId,JobSourceId,OriginalUrl,OriginalTitle,OriginalCompanyName,FirstSeenAt,LastSeenAt,SourceStatus,ContentHash,CreatedAt,UpdatedAt)
            VALUES ({id},{job},{source.Id},'https://example.org','A','B',{ticks},{ticks},2,'hash',{ticks},{ticks})
            """);
        await db.GetService<IMigrator>().MigrateAsync("20261214072934_AddListingLifecycleEvidence");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE JobSourceListings SET OriginalSalaryText='RM 3000 monthly' WHERE Id={id}
            """);
        await db.Database.MigrateAsync();
        var row = await db.JobSourceListings.SingleAsync();
        Assert.Equal("RM 3000 monthly", row.OriginalSalaryText);
        var legacy = ListingSalaryEvidence.Select([row], Now);
        Assert.Equal(SalaryQuality.Suspicious, legacy.Evidence.Quality);
        Assert.Contains(SalaryReason.LegacyEvidenceIncomplete, legacy.Evidence.Reasons);
        Assert.Equal((id, job, source.Id), (row.Id, row.JobId, row.JobSourceId));
        Assert.Equal(job, (await db.Jobs.SingleAsync()).Id);
        Assert.Equal(Now, row.FirstSeenAt);
        Assert.Equal(Now, row.LastSeenAt);
        Assert.Null(row.SalaryEvidenceJson);
        Assert.Null(row.LastVerifiedAt);
        Assert.Null(row.SourceExpiresAt);
        Assert.Equal(Availability.Unknown, lifecycle.Evaluate(row, source.Code, Now));
        var local = Now.ToOffset(TimeSpan.FromHours(8));
        row.LastVerifiedAt = local;
        row.SourceExpiresAt = local.AddHours(1);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        row = await db.JobSourceListings.SingleAsync();
        Assert.True(Now.EqualsExact(row.LastVerifiedAt!.Value));
        Assert.True(Now.AddHours(1).EqualsExact(row.SourceExpiresAt!.Value));
    }
}
