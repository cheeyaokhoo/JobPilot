using System.Net;
using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace JobPilot.Tests;

public sealed class GoogleJobsPersistenceTests
{
    [Theory]
    [InlineData(false, 7, 17)]
    [InlineData(true, 10, 10)]
    public async Task GoogleIdentityFixturePersistsAndReplays(bool allEligible, int jobs, int listings)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var json = File.ReadAllText(TestRepositoryPaths.Fixture("backend", "JobPilot.Tests", "Fixtures",
            "SerpApi", "google_jobs_software_engineer.json"));
        if (allEligible)
        {
            var fixture = System.Text.Json.Nodes.JsonNode.Parse(json)!;
            var results = fixture["jobs_results"]!.AsArray();
            for (var i = 0; i < results.Count; i++)
                results[i]!["apply_options"] = new System.Text.Json.Nodes.JsonArray(
                    new System.Text.Json.Nodes.JsonObject { ["title"] = "Example", ["link"] = $"https://careers.example.org/jobs/{i}" });
            json = fixture.ToJsonString();
        }
        var http = new StubHttpMessageHandlerFactory(request => StubHttpMessageHandlerFactory.Json(HttpStatusCode.OK,
            request.RequestUri!.AbsolutePath == "/account.json"
                ? """{"searches_per_month":250,"plan_searches_left":249,"total_searches_left":249,"this_month_usage":1,"last_hour_searches":0}"""
                : json));
        var adapter = new SerpApiGoogleJobsAdapter(http, Microsoft.Extensions.Options.Options.Create(new SerpApiOptions { ApiKey = "mock" }));
        var service = new GoogleJobsDiscoveryService(new JobDiscoveryRepository(db), adapter,
            Settings with { ExcludedApplicationDomains = new GoogleJobsOptions().EffectiveExcludedApplicationDomains });
        var first = await service.RunAsync();
        Assert.Equal((10, jobs, 10 - jobs, 0), (first.JobsDiscovered, first.JobsCreated, first.JobsSkipped, first.Errors));
        var replay = await service.RunAsync();
        Assert.Equal((0, jobs, 0), (replay.JobsCreated, replay.JobsUpdated, replay.Errors));
        Assert.Equal(jobs, await db.JobCompanies.CountAsync());
        var ids = await db.JobSourceListings.Select(x => x.DiscoveryChannelJobId).ToListAsync();
        Assert.Equal(listings, ids.Count);
        Assert.All(ids, id => Assert.Matches("^sha256:v1:[0-9a-f]{64}$", id!));
    }

    private static RawGoogleJob Candidate(string id, int route) => GroupedJob() with
    {
        GoogleJobId = id,
        ApplicationLinks = [new GoogleJobApplicationLink { SourceCode = "other", Url = $"https://careers.example.org/jobs/{route}" }]
    };

    [Fact]
    public async Task GoogleIdentityBoundsAndReservedInputStayDistinct()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        var repo = new JobDiscoveryRepository(db);
        var prefix = new string('a', 200);
        var raw = prefix + "鱼";
        var encoded = "sha256:v1:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)));
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.AddRange([Candidate(prefix, 1), Candidate(raw, 2), Candidate(prefix + "x", 3), Candidate(encoded, 4)]);
        var result = await repo.RunChannelAsync(source, adapter, Settings, default);
        Assert.Equal(4, result.JobsCreated);
        var ids = await db.JobSourceListings.Select(x => x.DiscoveryChannelJobId).ToListAsync();
        Assert.Contains(prefix, ids);
        Assert.Contains(encoded, ids);
        Assert.Equal(4, ids.Distinct().Count());
        Assert.All(ids, id => Assert.InRange(id!.Length, 1, 200));
        var changed = new FakeGoogleJobsAdapter();
        changed.Jobs.AddRange([Candidate(raw, 5), Candidate(encoded, 6)]);
        Assert.Equal(2, (await repo.RunChannelAsync(source, changed, Settings, default)).JobsUpdated);
        Assert.Equal(4, await db.Jobs.CountAsync());
    }

    [Fact]
    public async Task LegacySqliteGoogleIdMatchesEvenWithNewRoute()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        var repo = new JobDiscoveryRepository(db);
        var raw = new string('z', 748);
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(Candidate(raw, 1));
        await repo.RunChannelAsync(source, adapter, Settings, default);
        await db.JobSourceListings.ExecuteUpdateAsync(s => s.SetProperty(x => x.DiscoveryChannelJobId, raw));
        var changed = new FakeGoogleJobsAdapter();
        changed.Jobs.Add(Candidate(raw, 2));
        Assert.Equal(1, (await repo.RunChannelAsync(source, changed, Settings, default)).JobsUpdated);
        await repo.RunChannelAsync(source, adapter, Settings, default);
        Assert.Single(await db.Jobs.ToListAsync());
        Assert.Equal(2, await db.JobSourceListings.CountAsync());
        Assert.All(await db.JobSourceListings.AsNoTracking().ToListAsync(), x => Assert.StartsWith("sha256:v1:", x.DiscoveryChannelJobId));
    }

    [Fact]
    public async Task GoogleIdentityFailureReportsOnlyMetadataAndRecovers()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        if (db.Database.IsSqlite())
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER reject_long BEFORE INSERT ON JobSourceListings WHEN length(NEW.SourcePostedText)>100
                BEGIN SELECT RAISE(ABORT, 'private-value'); END;
                """);
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(Candidate("private-id", 1) with { PostedText = "private-value" + new string('x', 100) });
        adapter.Jobs.Add(Candidate("valid", 2));
        var result = await new JobDiscoveryRepository(db).RunChannelAsync(source, adapter, Settings, default);
        Assert.Equal(DiscoveryRunStatus.PartialFailure, result.Status);
        var run = await db.DiscoveryRuns.AsNoTracking().SingleAsync();
        Assert.Contains(run.Id.ToString(), run.ErrorSummary);
        Assert.Contains("google_jobs", run.ErrorSummary);
        Assert.Contains("DbUpdateException", run.ErrorSummary);
        Assert.Contains("EF length JobSourceListing.SourcePostedText=113/100", run.ErrorSummary);
        Assert.DoesNotContain("private", run.ErrorSummary);
        if (IntegrationDatabase.Postgres) Assert.Contains("SQLSTATE=22001", run.ErrorSummary);
        Assert.Single(await db.Jobs.ToListAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedGoogleUnitRollsBackAndNextResultCommits(bool failAfterListing)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var source = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        // The second fault occurs during rollup, after the listing save has succeeded.
        await db.Database.ExecuteSqlRawAsync(failAfterListing
            ? """
              CREATE TRIGGER fail_rollup BEFORE UPDATE ON Jobs WHEN NEW.Title='Rejected'
                AND EXISTS (SELECT 1 FROM JobSourceListings WHERE JobId=NEW.Id)
              BEGIN SELECT RAISE(ABORT, 'controlled rollup fault'); END;
              """
            : """
              CREATE TRIGGER fail_listing BEFORE INSERT ON JobSourceListings WHEN NEW.ExternalJobId='202'
              BEGIN SELECT RAISE(ABORT, 'controlled listing fault'); END;
              """);
        var adapter = new FakeGoogleJobsAdapter();
        foreach (var (id, title) in new[] { ("101", "Before"), ("202", "Rejected"), ("303", "After") })
            adapter.Jobs.Add(GroupedJob(title) with
            {
                GoogleJobId = id,
                ApplicationLinks = [new GoogleJobApplicationLink
                    { Url = "https://my.jobstreet.com/job/" + id, SourceCode = "jobstreet", ExternalJobId = id }]
            });
        var result = await new JobDiscoveryRepository(db).RunChannelAsync(source, adapter, Settings, default);
        Assert.Equal(DiscoveryRunStatus.PartialFailure, result.Status);
        Assert.Equal(3, result.JobsDiscovered);
        Assert.Equal(2, result.JobsCreated);
        Assert.Equal(1, result.Errors);
        await db.SaveChangesAsync();
        Assert.Equal(["After", "Before"], await db.Jobs.AsNoTracking().OrderBy(x => x.Title).Select(x => x.Title).ToArrayAsync());
        var rows = await db.JobSourceListings.AsNoTracking().OrderBy(x => x.ExternalJobId).ToListAsync();
        Assert.Equal(["101", "303"], rows.Select(x => x.ExternalJobId));
        Assert.All(rows, row =>
        {
            Assert.NotNull(row.SalaryEvidenceJson);
            Assert.Single(ApplicationEvidence.Read(row.ApplicationUrlsJson));
        });
    }

    [Fact]
    public async Task StaleContextCannotOverwriteNewVerificationSalaryOrDestination()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var repo = new JobDiscoveryRepository(db);
        var source = await db.JobSources.SingleAsync(x => x.Code == "jobstreet");
        var now = DateTimeOffset.UtcNow;
        var old = new RawJobListing { Title = "Engineer", CompanyName = "Example", ExternalJobId = "123",
            SalaryText = "RM 3000 monthly", Url = "https://my.jobstreet.com/job/123",
            Verification = new(JobSourceStatus.Active, now.AddDays(-1), null) };
        await repo.PersistAsync(source, [old], [], false, default);
        var tracked = await db.JobSourceListings.SingleAsync();
        var newer = old with { SalaryText = "RM 8000 monthly", Url = old.Url + "?route=new",
            DetailApplicationUrl = "https://my.jobstreet.com/job/123?ref=new",
            Verification = new(JobSourceStatus.Closed, now, now.AddDays(1)) };
        await using var next = new JobPilot.Infrastructure.Persistence.JobPilotDbContext(
            new DbContextOptionsBuilder<JobPilot.Infrastructure.Persistence.JobPilotDbContext>().UseSqlite(keeper).Options);
        await new JobDiscoveryRepository(next).PersistAsync(source, [newer], [], false, default);
        var saved = await next.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal(JobSourceStatus.Closed, saved.SourceStatus);
        Assert.NotNull(saved.ApplicationUrlsJson);
        var result = await repo.PersistAsync(source, [old], [], false, default);
        Assert.Equal(1, result.Skipped);
        var row = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal((tracked.Id, tracked.JobId), (row.Id, row.JobId));
        Assert.Equal((now, now.AddDays(1), JobSourceStatus.Closed), (row.LastVerifiedAt, row.SourceExpiresAt, row.SourceStatus));
        Assert.Equal(newer.Url, row.OriginalUrl);
        Assert.Equal(saved.SalaryEvidenceJson, row.SalaryEvidenceJson);
        Assert.Equal(saved.ApplicationUrlsJson, row.ApplicationUrlsJson);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepeatedRoutesAndDirectEvidenceSurviveReopeningInEitherOrder(bool directFirst)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var group = GroupedJob();
        const string url = "https://my.jobstreet.com/job/96199768";
        const string ats = "https://maxine.wd3.myworkdayjobs.com/en-US/Maxis-Career/job/Sunway-Pinnacle/Recovery-Analyst_JR13909";
        var routes = new[] { "?tenant=1&ref=a", "?tenant=1&ref=b" }
            .Select(q => group.ApplicationLinks[0] with { Url = url + q }).ToArray();
        var source = await db.JobSources.SingleAsync(x => x.Code == "jobstreet");
        var channel = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        var options = new DbContextOptionsBuilder<JobPilot.Infrastructure.Persistence.JobPilotDbContext>().UseSqlite(keeper).Options;
        var now = DateTimeOffset.UtcNow;
        async Task Direct()
        {
            await using var next = new JobPilot.Infrastructure.Persistence.JobPilotDbContext(options);
            var raw = new RawJobListing { Title = group.Title, CompanyName = group.CompanyName,
                ExternalJobId = "96199768", Url = url, DetailApplicationUrl = ats,
                Verification = new(JobSourceStatus.Active, now, null) };
            await new JobDiscoveryRepository(next).PersistAsync(source, [raw], [], false, default);
        }
        async Task Search(GoogleJobApplicationLink[] links)
        {
            await using var next = new JobPilot.Infrastructure.Persistence.JobPilotDbContext(options);
            var adapter = new FakeGoogleJobsAdapter();
            adapter.Jobs.Add(group with { ApplicationLinks = links });
            await new JobDiscoveryRepository(next).RunChannelAsync(channel, adapter, Settings, default);
        }
        if (directFirst) await Direct();
        await Search(routes);
        var initial = await db.JobSourceListings.AsNoTracking().SingleAsync();
        if (!directFirst) await Direct();
        await Search(routes.Reverse().ToArray());
        await Search([routes[0]]);
        var policy = new ApplicationLinks(new JobLifecycle(new LifecycleOptions()), []);
        for (int repeat = 0; repeat < 2; repeat++)
        {
            await using var next = new JobPilot.Infrastructure.Persistence.JobPilotDbContext(options);
            var row = await next.JobSourceListings.SingleAsync();
            Assert.Equal((initial.Id, initial.JobId, source.Id), (row.Id, row.JobId, row.JobSourceId));
            Assert.Equal(url, row.OriginalUrl);
            Assert.Equal(url, row.CanonicalUrl);
            Assert.Equal(now, row.LastVerifiedAt);
            var evidence = ApplicationEvidence.Read(row.ApplicationUrlsJson);
            Assert.Equal(3, evidence.Length);
            Assert.All(routes, r => Assert.Contains(evidence, e => e.Url == r.Url && e.Channel == "serpapi_google_jobs"));
            Assert.Equal(ats, policy.Select(row.JobId, [(row, source.Code)], now).Selected!.Url);
            Assert.Equal(1, await next.Jobs.CountAsync());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OfflineReportPreservesHistoricalEvidence(bool excludedOnly)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var channel = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        var group = GroupedJob();
        const string route = "https://malaysia.indeed.com/rc/clk?jk=abcd&source=route&ref=private";
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(group with { ApplicationLinks = excludedOnly ? [group.ApplicationLinks[2]] :
            [group.ApplicationLinks[0] with { SourceCode = "other" },
             new GoogleJobApplicationLink { SourceCode = "indeed", Url = route }] });
        await new JobDiscoveryRepository(db).RunChannelAsync(channel, adapter, Settings, default);
        db.ChangeTracker.Clear();
        var rows = await db.JobSourceListings.AsNoTracking().ToListAsync();
        var id = await db.Jobs.Select(x => x.Id).SingleAsync();
        var policy = new ApplicationLinks(new JobLifecycle(new LifecycleOptions()),
            new GoogleJobsOptions().EffectiveExcludedApplicationDomains);
        var report = await ApplicationLinkReport.ReadAsync(db, policy, DateTimeOffset.UtcNow, default);
        Assert.Equal(excludedOnly ? 1 : 0, report.OnlyExcluded);
        Assert.Equal(excludedOnly ? 0 : 1, report.EligibleJobs);
        Assert.DoesNotContain("private", report.ToString());
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.All(rows, row => Assert.Equal(id, row.JobId));
        Assert.Equal(rows.Select(x => x.Id).Order(), (await db.JobSourceListings.Select(x => x.Id).ToListAsync()).Order());
        if (excludedOnly) return;
        var codes = await db.JobSources.ToDictionaryAsync(x => x.Id, x => x.Code);
        var indeed = rows.Single(x => codes[x.JobSourceId] == "indeed");
        Assert.Equal("https://malaysia.indeed.com/viewjob?jk=abcd", indeed.CanonicalUrl);
        Assert.Equal(route, indeed.OriginalUrl);
        var result = policy.Select(id, rows.Select(x => (x, codes[x.JobSourceId])), DateTimeOffset.UtcNow);
        Assert.Contains(result.Options, x => x.SourceCode == "jobstreet" && x.Url == group.ApplicationLinks[0].Url);
        Assert.Contains(result.Options, x => x.Url == route && !x.Verified);
    }

    private static GoogleJobsRunSettings Settings => new()
    {
        Keywords = ["software engineer"],
        Location = "Kuala Lumpur, Malaysia",
        MaxSearchesPerRun = 4
    };

    private static RawGoogleJob GroupedJob(string title = "Senior Software Engineer", string description = "Short discovery description") => new()
    {
        Title = title,
        CompanyName = "Finago",
        Location = "Kuala Lumpur, Federal Territory of Kuala Lumpur",
        Description = description,
        SalaryText = "RM 6K–RM 9K a month",
        EmploymentType = "Full-time",
        PostedText = "3 days ago",
        PublishedAt = DateTimeOffset.UtcNow.AddDays(-3),
        Via = "Indeed",
        GoogleJobId = "serpapi-job-1",
        ApplicationLinks =
        [
            new GoogleJobApplicationLink
            {
                Url = "https://my.jobstreet.com/job/96199768?type=standard&ref=search-standalone&utm_source=google_jobs_apply#sol=abc",
                SourceCode = "jobstreet",
                ExternalJobId = "96199768"
            },
            new GoogleJobApplicationLink
            {
                Url = "https://malaysia.indeed.com/viewjob?jk=f768e13573f6ed1d&utm_campaign=google_jobs_apply&utm_source=google_jobs_apply",
                SourceCode = "indeed",
                ExternalJobId = "f768e13573f6ed1d"
            },
            new GoogleJobApplicationLink
            {
                Url = "https://www.jobleads.com/my/job/senior-software-engineer--kuala-lumpur--e64eb848?utm_campaign=google_jobs_apply",
                SourceCode = "other"
            }
        ]
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DirectDetailBeatsIncompatibleSearchInEitherOrder(bool directFirst)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var connection = keeper;
        await using var context = db;
        var repo = new JobDiscoveryRepository(db);
        var source = await db.JobSources.SingleAsync(x => x.Code == "jobstreet");
        var channel = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        var group = GroupedJob();
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(group with { ApplicationLinks = [group.ApplicationLinks[0]] });
        var raw = new RawJobListing { Title = group.Title, CompanyName = group.CompanyName,
            ExternalJobId = "96199768", Url = group.ApplicationLinks[0].Url, SalaryText = "from RM 15 hourly" };
        async Task Direct() => await repo.PersistAsync(source, [raw], [], false, default);
        if (directFirst) await Direct();
        await repo.RunChannelAsync(channel, adapter, Settings, default);
        if (!directFirst) await Direct();
        var job = await db.Jobs.AsNoTracking().SingleAsync();
        Assert.Equal(15m, job.SalaryMin);
        Assert.Null(job.SalaryMax);
        Assert.Equal("MYR", job.SalaryCurrency);
        Assert.Equal(JobSalaryPeriod.Hourly, job.SalaryPeriod);
        Assert.Equal(raw.SalaryText, (await db.JobSourceListings.AsNoTracking().SingleAsync()).OriginalSalaryText);

        await using var next = new JobPilot.Infrastructure.Persistence.JobPilotDbContext(
            new DbContextOptionsBuilder<JobPilot.Infrastructure.Persistence.JobPilotDbContext>()
                .UseSqlite(keeper).Options);
        var later = new FakeGoogleJobsAdapter();
        later.Jobs.Add(group);
        await new JobDiscoveryRepository(next).RunChannelAsync(channel, later, Settings, default);
        Assert.Equal(3, await next.JobSourceListings.CountAsync());
        var rows = await next.JobSourceListings.AsNoTracking().ToListAsync();
        var chosen = ListingSalaryEvidence.Select(rows, DateTimeOffset.UnixEpoch);
        Assert.Equal("direct", chosen.Winner!.Origin);
        Assert.Contains(SalaryReason.CrossSourceConflict, chosen.Evidence.Reasons);
        var evidence = ListingSalaryEvidence.Read(rows.Single(x => x.Id == chosen.ListingId).SalaryEvidenceJson);
        Assert.Equal(raw.SalaryText, evidence.Detail!.PublishedText);
        Assert.Equal(group.SalaryText, evidence.Search!.PublishedText);
        Assert.Equal("google_jobs", evidence.Search.Origin);
        var persisted = await next.Jobs.AsNoTracking().SingleAsync();
        Assert.Equal((15m, (decimal?)null, "MYR", JobSalaryPeriod.Hourly),
            (persisted.SalaryMin, persisted.SalaryMax, persisted.SalaryCurrency, persisted.SalaryPeriod));
    }

    [Fact]
    public async Task OneGoogleResultCreatesOneJobWithOneListingPerApplicationLink()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var channel = await db.JobSources.SingleAsync(source => source.Code == "google_jobs");
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(GroupedJob());

        var result = await new JobDiscoveryRepository(db).RunChannelAsync(channel, adapter, Settings, CancellationToken.None);

        Assert.Equal(DiscoveryRunStatus.Succeeded, result.Status);
        Assert.Equal(1, result.JobsDiscovered);
        Assert.Equal(1, result.JobsCreated);
        Assert.Equal(3, await db.JobSourceListings.CountAsync());
        var job = await db.Jobs.SingleAsync();
        Assert.Equal("Senior Software Engineer", job.Title);
        Assert.Equal(6000m, job.SalaryMin);
        Assert.Equal(9000m, job.SalaryMax);
        Assert.Equal("MYR", job.SalaryCurrency);
        Assert.Equal(JobSalaryPeriod.Monthly, job.SalaryPeriod);
        Assert.Equal(JobEmploymentType.FullTime, job.EmploymentType);
        Assert.Equal(JobStatus.Unknown, job.Status); // No verified detail evidence.

        var listings = await db.JobSourceListings.ToListAsync();
        var sourceCodes = await db.JobSources.ToDictionaryAsync(source => source.Id, source => source.Code);
        Assert.Equal(["indeed", "jobstreet", "other"], listings.Select(listing => sourceCodes[listing.JobSourceId]).OrderBy(code => code).ToArray());
        Assert.All(listings, listing =>
        {
            Assert.Equal(SerpApiGoogleJobsAdapter.DiscoveryChannelName, listing.DiscoveryChannel);
            Assert.Equal("serpapi-job-1", listing.DiscoveryChannelJobId);
            Assert.Equal("3 days ago", listing.SourcePostedText);
            Assert.Equal("RM 6K–RM 9K a month", listing.OriginalSalaryText);
            Assert.DoesNotContain("utm_", listing.CanonicalUrl, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sol=", listing.CanonicalUrl, StringComparison.OrdinalIgnoreCase);
        });
        var indeedListing = listings.Single(listing => sourceCodes[listing.JobSourceId] == "indeed");
        Assert.Equal("f768e13573f6ed1d", indeedListing.ExternalJobId);
        Assert.Equal("https://malaysia.indeed.com/viewjob?jk=f768e13573f6ed1d", indeedListing.CanonicalUrl);
    }

    [Theory]
    [InlineData(JobSourceStatus.Closed, JobStatus.Closed)]
    [InlineData(JobSourceStatus.Expired, JobStatus.Expired)]
    public async Task SearchCannotReopenVerifiedListings(JobSourceStatus terminal, JobStatus expected)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var channel = await db.JobSources.SingleAsync(x => x.Code == "google_jobs");
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(GroupedJob());
        var repository = new JobDiscoveryRepository(db);
        await repository.RunChannelAsync(channel, adapter, Settings, default);
        var at = DateTimeOffset.UnixEpoch;
        foreach (var listing in await db.JobSourceListings.ToListAsync())
        {
            Assert.Null(listing.LastVerifiedAt);
            JobLifecycle.Apply(listing, new(terminal, at, at));
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await repository.RunChannelAsync(channel, adapter, Settings, default);
        Assert.Equal(expected, (await db.Jobs.SingleAsync()).Status);
        Assert.All(await db.JobSourceListings.ToListAsync(), x =>
        {
            Assert.Equal(terminal, x.SourceStatus);
            Assert.Equal(at, x.LastVerifiedAt);
            Assert.Equal(at, x.SourceExpiresAt);
        });
    }

    [Fact]
    public async Task RepeatRunDoesNotDuplicateJobsOrListingsAndKeepsLongerDescription()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var channel = await db.JobSources.SingleAsync(source => source.Code == "google_jobs");
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(GroupedJob());
        var repository = new JobDiscoveryRepository(db);

        await repository.RunChannelAsync(channel, adapter, Settings, CancellationToken.None);

        var job = await db.Jobs.SingleAsync();
        job.Description = new string('x', 4000);
        job.NormalizedDescription = new string('x', 4000);
        await db.SaveChangesAsync();

        var second = await repository.RunChannelAsync(channel, adapter, Settings, CancellationToken.None);

        Assert.Equal(DiscoveryRunStatus.Succeeded, second.Status);
        Assert.Equal(1, second.JobsUpdated);
        Assert.Equal(3, second.DuplicatesDetected);
        Assert.Equal(1, await db.Jobs.CountAsync());
        Assert.Equal(3, await db.JobSourceListings.CountAsync());
        Assert.Equal(4000, (await db.Jobs.SingleAsync()).Description!.Length);
    }

    [Fact]
    public async Task SourceBlockIsIsolatedAndSecretIsRedactedInErrorSummary()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var channel = await db.JobSources.SingleAsync(source => source.Code == "google_jobs");
        var adapter = new FakeGoogleJobsAdapter
        {
            SearchException = new SourceBlockedException("SerpApi returned HTTP 429; api_key=leak-me")
        };

        var result = await new JobDiscoveryRepository(db).RunChannelAsync(channel, adapter, Settings, CancellationToken.None);

        Assert.Equal(DiscoveryRunStatus.Failed, result.Status);
        Assert.Contains("Source blocked", result.ErrorSummary, StringComparison.Ordinal);
        Assert.Contains("api_key=[REDACTED]", result.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("leak-me", result.ErrorSummary, StringComparison.Ordinal);
        var run = await db.DiscoveryRuns.SingleAsync();
        Assert.DoesNotContain("leak-me", run.ErrorSummary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiscoveryServiceSkipsRunWhenMonthlyQuotaThresholdIsReached()
    {
        var repository = new RecordingGoogleJobsRepository();
        var adapter = new FakeGoogleJobsAdapter
        {
            Quota = new SerpApiQuota("Free Plan", 250, 10, 10, 240, 0)
        };
        var service = new GoogleJobsDiscoveryService(repository, adapter, Settings);

        var result = await service.RunAsync();

        Assert.Equal(DiscoveryRunStatus.Skipped, result.Status);
        Assert.Equal(0, repository.RunCalls);
        Assert.Contains("quota", repository.SkippedReason!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("10", repository.SkippedReason!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiscoveryServiceRunsWhenQuotaIsHealthy()
    {
        var repository = new RecordingGoogleJobsRepository();
        var adapter = new FakeGoogleJobsAdapter
        {
            Quota = new SerpApiQuota("Free Plan", 250, 240, 240, 10, 0)
        };
        var service = new GoogleJobsDiscoveryService(repository, adapter, Settings);

        var result = await service.RunAsync();

        Assert.Equal(DiscoveryRunStatus.Succeeded, result.Status);
        Assert.Equal(1, repository.RunCalls);
        Assert.NotNull(result.Quota);
    }

    [Fact]
    public async Task SQLiteMigrationAddsDiscoveryChannelColumnsAndSourceSeeds()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;

        var columns = await db.Database.SqlQueryRaw<string>(
                "SELECT name AS Value FROM pragma_table_info('JobSourceListings')")
            .ToListAsync();
        foreach (var expected in new[] { "DiscoveryChannel", "DiscoveryChannelJobId", "SourcePostedText", "OriginalSalaryText", "DetailEnrichedAt", "DetailContentHash" })
            Assert.Contains(expected, columns);

        var codes = await db.JobSources.Select(source => source.Code).OrderBy(code => code).ToListAsync();
        Assert.Equal(8, codes.Count); // Phase 2G adds the disabled myfuturejobs seed
        Assert.Contains("myfuturejobs", codes);
        Assert.Contains("indeed", codes);
        Assert.Contains("other", codes);
        Assert.Contains("google_jobs", codes);
    }
}
