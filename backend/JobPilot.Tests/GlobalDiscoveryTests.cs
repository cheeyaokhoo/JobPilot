using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Persistence;
using JobPilot.Infrastructure.Discovery;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace JobPilot.Tests;

public sealed class GlobalDiscoveryTests
{
    [Theory]
    [InlineData("hiredly", "https://my.hiredly.com/jobs/demo")]
    [InlineData("ricebowl", "https://www.ricebowl.my/job/123456-demo")]
    [InlineData("maukerja", "https://www.maukerja.my/job/123456-demo")]
    public async Task WorkplaceRediscoveryKeepsIdentityAndRejectsConflicts(string code, string url)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == code);
        var repo = new JobDiscoveryRepository(db);
        var raw = Listing(url, "A", "B", "Mock City", "C");
        var evidence = new WorkplaceEvidence("55, Jln Mock 1/2", "Mock City", "Mock State", "00000", "MY");
        foreach (var item in new WorkplaceEvidence?[] { null, evidence, null, evidence with { Street = "Mock City" },
            evidence with { Country = null, Region = null } })
            await repo.PersistAsync(source, [raw with { Workplace = item }], [], false, default);
        var first = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal("Mock City", (await db.Jobs.SingleAsync()).Location);
        Assert.Equal(evidence, WorkplaceEvidence.Read(first.WorkplaceEvidenceJson));
        Assert.NotNull(evidence.Destination());
        Assert.Null((evidence with { Street = "HQ 55 Jalan Mock" }).Destination());
        Assert.Null((evidence with { Street = "55 Jalan Mock registered office" }).Destination());
        await repo.PersistAsync(source, [raw with { Workplace = evidence with { Street = "56 Jalan Mock" } }], [], false, default);
        var last = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal(first.Id, last.Id);
        Assert.Equal(first.ContentHash, last.ContentHash);
        Assert.True(WorkplaceEvidence.Read(last.WorkplaceEvidenceJson)!.Conflict);
    }

    [Fact]
    public async Task DiscoveryUpsertsSourceIdentityAndLinksOnlyExactCrossSourceMatches()
    {
        var connectionString = $"Data Source=discovery-pipeline-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var keeper = new SqliteConnection(connectionString);
        await keeper.OpenAsync();
        var options = IntegrationDatabase.Options(await IntegrationDatabase.Create(connectionString));
        await using (var setup = new JobPilotDbContext(options))
        {
            await setup.Database.MigrateAsync();
            var sources = await setup.JobSources.Where(source => source.Code == "jobstreet" || source.Code == "ricebowl").ToListAsync();
            foreach (var source in sources) source.IsEnabled = true;
            await setup.SaveChangesAsync();
        }

        await using var db = new JobPilotDbContext(options);
        var adapters = new IJobSourceAdapter[]
        {
            new TestAdapter("jobstreet", [Listing("https://jobs.example/123", "Software Engineer", "ABC Sdn. Bhd.", "Kuala Lumpur, Malaysia", "v1"), Listing("https://jobs.example/123?utm_source=email", "Software Engineer", "ABC Sdn. Bhd.", "Kuala Lumpur, Malaysia", "v2")]),
            new TestAdapter("ricebowl", [Listing("https://ricebowl.example/job/88", "Software Engineer", "ABC", "KL, Malaysia", "copy")])
        };
        var service = new GlobalJobDiscoveryService(new JobDiscoveryRepository(db), adapters);

        var summary = await service.DiscoverAsync();

        Assert.Equal(2, summary.Sources.Count);
        Assert.Equal(1, summary.Sources[0].Created);
        Assert.Equal(1, summary.Sources[0].Updated);
        Assert.Equal(1, summary.Sources[1].DuplicatesDetected);
        Assert.Equal(1, await db.Jobs.CountAsync());
        Assert.Equal(2, await db.JobSourceListings.CountAsync());
        Assert.Equal(2, await db.DiscoveryRuns.CountAsync());
        var job = await db.Jobs.SingleAsync();
        Assert.Equal(job.CompanyName, (await db.JobCompanies.Include(j => j.Company).SingleAsync()).Company.Name);
        Assert.Equal(JobStatus.Unknown, job.Status); // No verified detail evidence.
        Assert.Equal("v2", job.Description);
        var jobStreetId = (await db.JobSources.SingleAsync(source => source.Code == "jobstreet")).Id;
        Assert.NotNull((await db.JobSourceListings.SingleAsync(listing => listing.JobSourceId == jobStreetId)).LastUpdatedAt);
    }

    [Fact]
    public async Task OneSourceFailureDoesNotStopLaterEnabledSource()
    {
        var connectionString = $"Data Source=discovery-isolation-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var keeper = new SqliteConnection(connectionString);
        await keeper.OpenAsync();
        var options = new DbContextOptionsBuilder<JobPilotDbContext>().UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly("JobPilot.Migrations.Sqlite")).Options;
        await using (var setup = new JobPilotDbContext(options))
        {
            await setup.Database.MigrateAsync();
            var sources = await setup.JobSources.Where(source => source.Code == "jobstreet" || source.Code == "ricebowl").ToListAsync();
            foreach (var source in sources) source.IsEnabled = true;
            await setup.SaveChangesAsync();
        }

        await using var db = new JobPilotDbContext(options);
        var service = new GlobalJobDiscoveryService(new JobDiscoveryRepository(db),
        [
            new TestAdapter("jobstreet", [], fail: true),
            new TestAdapter("ricebowl", [Listing("https://ricebowl.example/job/1", "Analyst", "Acme", "Penang", "description")])
        ]);

        var summary = await service.DiscoverAsync();

        Assert.Equal(DiscoveryRunStatus.Failed, summary.Sources.Single(source => source.SourceCode == "jobstreet").Status);
        Assert.Equal(DiscoveryRunStatus.Succeeded, summary.Sources.Single(source => source.SourceCode == "ricebowl").Status);
        Assert.Equal(1, await db.Jobs.CountAsync());
    }

    [Fact]
    public void NormalizerPreservesOriginalValuesAndNormalizesKnownFields()
    {
        var input = new RawJobListing
        {
            Title = "  SENIOR   Software Engineer! ",
            CompanyName = " ABC   Sdn. Bhd. ",
            Location = "KL, Malaysia",
            DescriptionHtml = "<p>Build <strong>reliable</strong> systems.</p><script>bad()</script>",
            SalaryText = "RM 8,000 - RM 12,000 per month",
            EmploymentType = "Full-time"
        };

        var result = JobListingNormalizer.Normalize(input);

        Assert.Equal("SENIOR   Software Engineer!", result.OriginalTitle);
        Assert.Equal("Senior Software Engineer", result.Title);
        Assert.Equal("ABC Sdn. Bhd.", result.CompanyName);
        Assert.Equal("abc", result.NormalizedCompanyName);
        Assert.Equal("Kuala Lumpur, Malaysia", result.Location);
        Assert.Equal("Build reliable systems.", result.Description);
        Assert.Equal(8000m, result.SalaryMin);
        Assert.Equal(12000m, result.SalaryMax);
        Assert.Equal("MYR", result.SalaryCurrency);
        Assert.Equal(JobSalaryPeriod.Monthly, result.SalaryPeriod);
        Assert.Equal(JobEmploymentType.FullTime, result.EmploymentType);
    }

    [Fact]
    public void NormalizerLeavesUnknownAndMissingFieldsUnknown()
    {
        var result = JobListingNormalizer.Normalize(new RawJobListing
        {
            Title = "Engineer",
            CompanyName = "Acme",
            SalaryText = "Attractive package"
        });

        Assert.Null(result.Location);
        Assert.Null(result.SalaryMin);
        Assert.Null(result.SalaryMax);
        Assert.Null(result.SalaryCurrency);
        Assert.Null(result.SalaryPeriod);
        Assert.Null(result.EmploymentType);
        Assert.Null(result.WorkArrangement);
    }

    [Theory]
    [InlineData("https://jobs.example/job/123?utm_source=feed&jobId=123#details", "https://jobs.example/job/123?jobId=123")]
    [InlineData("https://jobs.example/job/123?fbclid=abc", "https://jobs.example/job/123")]
    public void CanonicalUrlRemovesTrackingButKeepsIdentityParameters(string input, string expected)
    {
        Assert.Equal(expected, JobListingNormalizer.CanonicalizeUrl(input));
    }

    [Fact]
    public async Task SQLiteMigrationCreatesGlobalJobTablesAndUniqueSourceIdentity()
    {
        var connectionString = $"Data Source=discovery-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var keeper = new SqliteConnection(connectionString);
        await keeper.OpenAsync();
        var options = new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly("JobPilot.Migrations.Sqlite"))
            .Options;

        await using (var db = new JobPilotDbContext(options))
            await db.Database.MigrateAsync();

        await using var verify = new JobPilotDbContext(options);
        var tables = await verify.Database.SqlQueryRaw<string>(
            "SELECT name AS Value FROM sqlite_master WHERE type = 'table' AND name IN ('Jobs', 'JobSources', 'JobSourceListings', 'DiscoveryRuns') ORDER BY name")
            .ToListAsync();
        Assert.Equal(["DiscoveryRuns", "JobSourceListings", "JobSources", "Jobs"], tables);

        var externalIdIndex = verify.Model.FindEntityType(typeof(JobSourceListing))!.GetIndexes()
            .Single(index => index.Properties.Select(property => property.Name)
                .SequenceEqual([nameof(JobSourceListing.JobSourceId), nameof(JobSourceListing.ExternalJobId)]));
        Assert.True(externalIdIndex.IsUnique);

        await using var db2 = new JobPilotDbContext(options);
        Assert.Equal(8, await db2.JobSources.CountAsync()); // Phase 2G adds the disabled myfuturejobs source.
        var seededCodes = await db2.JobSources.Select(source => source.Code).ToListAsync();
        Assert.Contains("jobstreet", seededCodes);
        Assert.Contains("indeed", seededCodes);
        Assert.Contains("other", seededCodes);
        Assert.Contains("google_jobs", seededCodes);
    }

    [Theory]
    [InlineData("RM 3000-5000 monthly", "from RM 15 hourly", 15, null, "MYR", JobSalaryPeriod.Hourly)]
    [InlineData("RM 15 hourly", "RM 3000-5000 monthly", 3000, 5000, "MYR", JobSalaryPeriod.Monthly)]
    [InlineData("RM 3000-5000 monthly", "up to RM 4000 monthly", null, 4000, "MYR", JobSalaryPeriod.Monthly)]
    [InlineData("RM 3000-5000 monthly", "from RM 4000 monthly", 4000, null, "MYR", JobSalaryPeriod.Monthly)]
    [InlineData("RM 3000 monthly", "RM 4000+ monthly", 4000, null, "MYR", JobSalaryPeriod.Monthly)]
    [InlineData("RM 3000 monthly", "USD 40000 annually", 40000, 40000, "USD", JobSalaryPeriod.Annual)]
    [InlineData("RM 3000 monthly", null, 3000, 3000, "MYR", JobSalaryPeriod.Monthly)]
    [InlineData(null, null, null, null, null, null)]
    [InlineData("RM 3000 monthly", "RM 15", null, null, null, null)]
    public async Task ReopenedListingReplacesEntireSalary(string? before, string? after, int? min, int? max,
        string? currency, JobSalaryPeriod? period)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == "hiredly");
        var repo = new JobDiscoveryRepository(db);
        var raw = Listing("https://my.hiredly.com/jobs/demo", "A", "B", "KL", "C");
        var at = DateTimeOffset.Parse("2026-12-14T00:00:00Z");
        await repo.PersistAsync(source, [raw with { SalaryText = before,
            Verification = new(JobSourceStatus.Closed, at, null) }], [], false, default);
        var first = await db.JobSourceListings.AsNoTracking().SingleAsync();
        await repo.PersistAsync(source, [raw with { SalaryText = after,
            Verification = new(JobSourceStatus.Active, at.AddDays(1), null) }], [], false, default);
        var job = await db.Jobs.AsNoTracking().SingleAsync();
        Assert.Equal(first.JobId, job.Id);
        var last = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal(first.Id, last.Id);
        Assert.Equal(JobSourceStatus.Active, last.SourceStatus);
        Assert.Equal(after ?? before, last.OriginalSalaryText);
        Assert.Equal(((decimal?)min, (decimal?)max, currency, period),
            (job.SalaryMin, job.SalaryMax, job.SalaryCurrency, job.SalaryPeriod));
    }

    [Theory]
    [InlineData(false, "RM 15 hourly", true)]
    [InlineData(true, "RM 15 hourly", true)]
    [InlineData(false, "RM 6000-7000 monthly", true)]
    [InlineData(true, "RM 4000-6000 monthly", false)]
    [InlineData(false, "RM 4000-6000 monthly", false)]
    public async Task GenericDiscoveryUsesStableSelectionAcrossSources(bool reverse, string other, bool conflict)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var options = IntegrationDatabase.Options(db.Database.GetConnectionString()!);
        var rows = new[] { ("hiredly", "RM 3000-5000 monthly"), ("ricebowl", other) };
        foreach (var (code, salary) in reverse ? rows.Reverse() : rows)
        {
            await using var run = new JobPilotDbContext(options);
            var repo = new JobDiscoveryRepository(run);
            var source = await run.JobSources.SingleAsync(x => x.Code == code);
            var raw = Listing("https://example.org/" + code, "A", "B", "KL", "C") with { SalaryText = salary };
            await repo.RunSourceAsync(source, new TestAdapter(code, [raw]), default);
        }
        var job = await db.Jobs.AsNoTracking().SingleAsync();
        Assert.Equal(2, await db.JobSourceListings.CountAsync());
        var selected = ListingSalaryEvidence.Select(await db.JobSourceListings.AsNoTracking().ToListAsync(), DateTimeOffset.UnixEpoch);
        Assert.Equal(conflict ? SalaryQuality.Conflicting : SalaryQuality.Reliable, selected.Evidence.Quality);
        if (conflict) Assert.Contains(SalaryReason.CrossSourceConflict, selected.Evidence.Reasons);
        else Assert.StartsWith("hiredly/", selected.Winner!.Key);
        Assert.Equal(conflict ? null : 3000m, job.SalaryMin);
        Assert.Equal(conflict ? null : 5000m, job.SalaryMax);
        Assert.Equal(conflict ? null : "MYR", job.SalaryCurrency);
        Assert.Equal(conflict ? null : JobSalaryPeriod.Monthly, job.SalaryPeriod);
    }

    [Fact]
    public async Task StructuredAndTextEvidenceSurviveRestartAndRefreshWithoutMixing()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var options = IntegrationDatabase.Options(db.Database.GetConnectionString()!);
        var raw = Listing("https://my.hiredly.com/jobs/demo", "A", "B", "KL", "C") with { ExternalJobId = "demo" };
        async Task Save(string? text, StructuredSalary? fields)
        {
            await using var run = new JobPilotDbContext(options);
            var source = await run.JobSources.SingleAsync(x => x.Code == "hiredly");
            await new JobDiscoveryRepository(run).PersistAsync(source,
                [raw with { PublishedSalaryText = text, StructuredSalary = fields }], [], false, default);
        }
        var monthly = new StructuredSalary("15", null, "MYR", "MONTH");
        await Save("RM 15 hourly", monthly);
        var first = await db.JobSourceListings.AsNoTracking().SingleAsync();
        var selected = ListingSalaryEvidence.Select([first], DateTimeOffset.UnixEpoch);
        Assert.Contains(SalaryReason.StructuredTextConflict, selected.Evidence.Reasons);
        Assert.Equal("RM 15 hourly", selected.Winner!.PublishedText);
        Assert.Equal(monthly, selected.Winner.Structured);
        Assert.Null((await db.Jobs.AsNoTracking().SingleAsync()).SalaryMin);
        var longText = new string('x', 510);
        await Save(longText, monthly with { Min = "invalid" });
        var saved = ListingSalaryEvidence.Read((await db.JobSourceListings.AsNoTracking().SingleAsync()).SalaryEvidenceJson);
        Assert.Equal(longText, saved.Detail!.PublishedText);
        Assert.Equal("invalid", saved.Detail.Structured!.Min);
        await Save(null, monthly with { Unit = "HOUR" });
        await Save(null, null);
        var last = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal(first.Id, last.Id);
        Assert.Equal(first.JobId, last.JobId);
        var result = ListingSalaryEvidence.Select([last], DateTimeOffset.UnixEpoch);
        Assert.Equal(last.Id, result.ListingId);
        Assert.Equal("direct", result.Winner!.Origin);
        Assert.Null(result.Winner.PublishedText);
        var job = await db.Jobs.AsNoTracking().SingleAsync();
        Assert.Equal(15m, job.SalaryMin);
        Assert.Null(job.SalaryMax);
        Assert.Equal(JobSalaryPeriod.Hourly, job.SalaryPeriod);
    }

    [Fact]
    public void UnsupportedEvidenceCannotBeSilentlyReplaced()
    {
        Assert.Throws<System.Text.Json.JsonException>(() => ListingSalaryEvidence.Read("{\"Version\":2}"));
        Assert.Throws<System.Text.Json.JsonException>(() => ListingSalaryEvidence.Read("broken"));
    }

    private static RawJobListing Listing(string url, string title, string company, string location, string description) => new()
    {
        Url = url, Title = title, CompanyName = company, Location = location,
        DescriptionHtml = description, SourceStatus = "Active"
    };

    private sealed class TestAdapter(string sourceCode, IReadOnlyList<RawJobListing> listings, bool fail = false) : IJobSourceAdapter
    {
        public string SourceCode { get; } = sourceCode;
        public bool IsOperational => true;
        public string? UnavailableReason => null;
        public async IAsyncEnumerable<RawJobListing> DiscoverAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (fail) throw new HttpRequestException("source unavailable");
            foreach (var listing in listings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return listing;
                await Task.Yield();
            }
        }
    }
}
