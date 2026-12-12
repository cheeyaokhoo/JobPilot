using System.Net;
using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace JobPilot.Tests;

public sealed class GoogleJobsPersistenceTests
{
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
        Assert.Equal(JobStatus.Active, job.Status);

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
