using System.Net;
using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace JobPilot.Tests;

public sealed class DeepSeekEnrichmentTests
{
    private static JobStreetEnrichmentSettings Settings(bool enabled = true, int maxPerRun = 30) => new()
    {
        Enabled = enabled,
        MaxPerRun = maxPerRun,
        MinimumDescriptionLength = 300,
        RecheckDays = 7,
        MinimumDelaySeconds = 0,
        MaximumDelaySeconds = 0,
        MaxConsecutiveFailures = 3,
        MinimumSuccessRatePercent = 70
    };

    private static EnrichmentCandidate Candidate(int index) =>
        new(Guid.NewGuid(), Guid.NewGuid(), $"https://my.jobstreet.com/job/{96000000 + index}", null);

    [Fact]
    public async Task DisabledEnrichmentSkipsWithoutFetching()
    {
        var store = new FakeEnrichmentStore();
        store.Candidates.Add(Candidate(1));
        var fetcher = new FakeDetailFetcher();
        var service = new JobStreetEnrichmentService(store, fetcher, new FakeJobDetailContentExtractor(), new RecordingDelay(), Settings(enabled: false));

        var result = await service.RunAsync();

        Assert.Equal(DiscoveryRunStatus.Skipped, result.Status);
        Assert.Empty(fetcher.RequestedUrls);
        Assert.Empty(store.Applied);
    }

    [Fact]
    public async Task SuccessfulFetchesAreAppliedWithContentHashAndRunStats()
    {
        var store = new FakeEnrichmentStore();
        store.Candidates.Add(Candidate(1));
        store.Candidates.Add(Candidate(2));
        var fetcher = new FakeDetailFetcher();
        fetcher.Enqueue(
            new JobDetailFetchResult(JobDetailFetchStatus.Success, "# Job\n\nA real fetched description.", "Job"),
            new JobDetailFetchResult(JobDetailFetchStatus.Success, "# Job 2\n\nAnother fetched description.", "Job 2"));
        var delay = new RecordingDelay();
        var extractor = new FakeJobDetailContentExtractor();
        var service = new JobStreetEnrichmentService(store, fetcher, extractor, delay, Settings() with { MinimumDelaySeconds = 1, MaximumDelaySeconds = 1 });

        var result = await service.RunAsync();

        Assert.Equal(DiscoveryRunStatus.Succeeded, result.Status);
        Assert.Equal(2, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(100, result.SuccessRatePercent);
        Assert.Equal(2, store.Applied.Count);
        Assert.All(store.Applied, applied => Assert.Equal(64, applied.Hash.Length));
        Assert.Single(delay.Delays);
        Assert.Equal((2, 2, 0, DiscoveryRunStatus.Succeeded), (store.Finished!.Value.Discovered, store.Finished.Value.Updated, store.Finished.Value.Errors, store.Finished.Value.Status));
    }

    [Fact]
    public async Task ThreeConsecutiveFailuresStopTheRun()
    {
        var store = new FakeEnrichmentStore();
        for (var index = 0; index < 6; index++) store.Candidates.Add(Candidate(index));
        var fetcher = new FakeDetailFetcher();
        for (var index = 0; index < 6; index++)
            fetcher.Enqueue(new JobDetailFetchResult(JobDetailFetchStatus.NotFound, Reason: "HTTP 404 blocked"));
        var service = new JobStreetEnrichmentService(store, fetcher, new FakeJobDetailContentExtractor(), new RecordingDelay(), Settings());

        var result = await service.RunAsync();

        Assert.True(result.StoppedOnConsecutiveFailures);
        Assert.Equal(3, fetcher.RequestedUrls.Count);
        Assert.Equal(3, result.Failed);
        Assert.Equal(0, result.Succeeded);
        Assert.Equal(DiscoveryRunStatus.Failed, result.Status);
        Assert.Contains("Stopped after 3 consecutive", result.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal(3, store.Attempts.Count);
    }

    [Fact]
    public async Task FailureBelowSuccessThresholdIsReported()
    {
        var store = new FakeEnrichmentStore { };
        store.Candidates.Add(Candidate(1));
        store.Candidates.Add(Candidate(2));
        store.Candidates.Add(Candidate(3));
        store.Candidates.Add(Candidate(4));
        var fetcher = new FakeDetailFetcher();
        fetcher.Enqueue(
            new JobDetailFetchResult(JobDetailFetchStatus.Success, "# ok", "ok"),
            new JobDetailFetchResult(JobDetailFetchStatus.Blocked, Reason: "challenge page"),
            new JobDetailFetchResult(JobDetailFetchStatus.Success, "# ok", "ok"),
            new JobDetailFetchResult(JobDetailFetchStatus.Failed, Reason: "network"));
        var service = new JobStreetEnrichmentService(store, fetcher, new FakeJobDetailContentExtractor(), new RecordingDelay(), Settings(maxPerRun: 4));

        var result = await service.RunAsync();

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(2, result.Failed);
        Assert.Equal(50, result.SuccessRatePercent);
        Assert.Contains("below the configured 70%", result.ErrorSummary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FetchClientMapsDeepSeekResponses()
    {
        static DeepSeekFetchClient Create(HttpStatusCode status, string body)
        {
            var factory = new StubHttpMessageHandlerFactory(_ => StubHttpMessageHandlerFactory.Json(status, body));
            return new DeepSeekFetchClient(factory, Options.Create(new DeepSeekOptions { ApiKey = "deepseek-test-key" }));
        }

        var success = await Create(HttpStatusCode.OK, """{"title":"Job page","content":"# Job\n\nDetails"}""").FetchAsync("https://my.jobstreet.com/job/1", CancellationToken.None);
        Assert.Equal(JobDetailFetchStatus.Success, success.Status);
        Assert.Equal("Job page", success.PageTitle);
        Assert.Contains("Details", success.Markdown, StringComparison.Ordinal);

        Assert.Equal(JobDetailFetchStatus.Blocked, (await Create(HttpStatusCode.Forbidden, "{}").FetchAsync("https://x.example/1", CancellationToken.None)).Status);
        Assert.Equal(JobDetailFetchStatus.NotFound, (await Create(HttpStatusCode.NotFound, "{}").FetchAsync("https://x.example/1", CancellationToken.None)).Status);
        Assert.Equal(JobDetailFetchStatus.RateLimited, (await Create(HttpStatusCode.TooManyRequests, "{}").FetchAsync("https://x.example/1", CancellationToken.None)).Status);
        Assert.Equal(JobDetailFetchStatus.Failed, (await Create(HttpStatusCode.PaymentRequired, "{}").FetchAsync("https://x.example/1", CancellationToken.None)).Status);
        Assert.Equal(JobDetailFetchStatus.Failed, (await Create(HttpStatusCode.InternalServerError, "{}").FetchAsync("https://x.example/1", CancellationToken.None)).Status);
        var badJson = await Create(HttpStatusCode.OK, "not-json").FetchAsync("https://x.example/1", CancellationToken.None);
        Assert.Equal(JobDetailFetchStatus.Failed, badJson.Status);
        Assert.DoesNotContain("deepseek-test-key", badJson.Reason ?? "", StringComparison.Ordinal);

        var invalidUrl = await Create(HttpStatusCode.OK, "{}").FetchAsync("ftp://user:pass@example.com/x", CancellationToken.None);
        Assert.Equal(JobDetailFetchStatus.NotFound, invalidUrl.Status);
    }

    [Theory]
    [InlineData("Just a moment...")]
    [InlineData("Please verify you are human to continue")]
    [InlineData("Additional Verification Required. Enable JavaScript and cookies to continue.")]
    public async Task FetchClientTreatsChallengePagesAsBlocked(string challengeText)
    {
        var factory = new StubHttpMessageHandlerFactory(_ => StubHttpMessageHandlerFactory.Json(HttpStatusCode.OK,
            System.Text.Json.JsonSerializer.Serialize(new { title = "Security check", content = challengeText })));
        var client = new DeepSeekFetchClient(factory, Options.Create(new DeepSeekOptions { ApiKey = "deepseek-test-key" }));

        var result = await client.FetchAsync("https://my.jobstreet.com/job/1", CancellationToken.None);

        Assert.Equal(JobDetailFetchStatus.Blocked, result.Status);
        Assert.Contains("challenge", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CancelledRunStopsBeforeFetching()
    {
        var store = new FakeEnrichmentStore();
        store.Candidates.Add(Candidate(1));
        var fetcher = new FakeDetailFetcher();
        var service = new JobStreetEnrichmentService(store, fetcher, new FakeJobDetailContentExtractor(), new RecordingDelay(), Settings());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(cancellation.Token));
        Assert.Empty(fetcher.RequestedUrls);
    }

    [Fact]
    public void TemplateDrivenExtractorParsesFetchedMarkdown()
    {
        const string markdown = """
            # Senior Software Engineer

            Location: Kuala Lumpur
            Posted: 3 days ago
            Salary: RM 8,000 - RM 12,000 a month
            Full-time

            ## Description
            Build and maintain the platform.
            """;
        var options = Options.Create(new TemplateOptions
        {
            Directory = TestRepositoryPaths.Fixture("backend", "JobPilot.Infrastructure", "Discovery", "Templates")
        });
        var extractor = new TemplateDrivenJobDetailExtractor(options);
        var now = DateTimeOffset.UtcNow;

        var extraction = extractor.Extract(markdown, "https://my.jobstreet.com/job/1", now);

        Assert.Equal("Kuala Lumpur", extraction.Location);
        Assert.Equal("3 days ago", extraction.PostedText);
        Assert.NotNull(extraction.PublishedAt);
        Assert.Equal("RM 8,000 - RM 12,000 a month", extraction.SalaryText);
        Assert.Equal("Full-time", extraction.EmploymentType);
        Assert.Contains("Build and maintain the platform.", extraction.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("# Senior", extraction.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("jobstreet-96083213.json", "What You Will Be Doing")]
    [InlineData("jobstreet-96049324.json", "production-ready features")]
    public void TemplateDrivenExtractorUsesRealJobStreetMarkdown(string fixtureName, string expectedPhrase)
    {
        var fixturePath = TestRepositoryPaths.Fixture("backend", "JobPilot.Tests", "Fixtures", "DeepSeek", fixtureName);
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(fixturePath));
        var markdown = fixture.RootElement.GetProperty("content").GetString()!;
        var options = Options.Create(new TemplateOptions
        {
            Directory = TestRepositoryPaths.Fixture("backend", "JobPilot.Infrastructure", "Discovery", "Templates")
        });
        var extractor = new TemplateDrivenJobDetailExtractor(options);

        var extraction = extractor.Extract(markdown, "https://my.jobstreet.com/job/1", DateTimeOffset.UtcNow);

        Assert.NotNull(extraction.Description);
        Assert.True(extraction.Description!.Length > 800, $"description was only {extraction.Description.Length} chars");
        Assert.Contains(expectedPhrase, extraction.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("Skip to content", extraction.Description, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Employer questions", extraction.Description, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Report this job advert", extraction.Description, StringComparison.OrdinalIgnoreCase);
        // Neither real sample contains a salary or employment-type line; nothing may be invented.
        Assert.Null(extraction.SalaryText);
        Assert.Null(extraction.EmploymentType);
    }

    [Fact]
    public async Task StoreOnlyFillsMissingValuesAndUpdatesEnrichmentState()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var source = await db.JobSources.SingleAsync(item => item.Code == "jobstreet");
        var job = new Job
        {
            Id = Guid.NewGuid(),
            Title = "Software Engineer",
            NormalizedTitle = "software engineer",
            CompanyName = "Acme",
            NormalizedCompanyName = "acme",
            Description = "Existing longer description that must survive.",
            SalaryMin = 15, SalaryMax = 20, SalaryCurrency = "USD", SalaryPeriod = JobSalaryPeriod.Hourly,
            Location = null,
            FirstDiscoveredAt = DateTimeOffset.UtcNow,
            LastSeenAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.Jobs.Add(job);
        var listing = new JobSourceListing
        {
            Id = Guid.NewGuid(),
            JobId = job.Id,
            JobSourceId = source.Id,
            OriginalUrl = "https://my.jobstreet.com/job/96199768",
            CanonicalUrl = "https://my.jobstreet.com/job/96199768",
            OriginalTitle = "Software Engineer",
            OriginalCompanyName = "Acme",
            ContentHash = new string('a', 64),
            FirstSeenAt = DateTimeOffset.UtcNow,
            LastSeenAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.JobSourceListings.Add(listing);
        await db.SaveChangesAsync();
        var store = new JobStreetEnrichmentStore(db);
        var candidate = (await store.GetCandidatesAsync("jobstreet", 10, 300, DateTimeOffset.UtcNow.AddDays(-7), CancellationToken.None)).Single();

        var now = DateTimeOffset.UtcNow;
        await store.ApplyAsync(candidate, new JobDetailExtraction(
            "A much longer enriched description. " + new string('d', 400),
            "RM 5,000 a month", "Full-time", "Remote", "Penang", "2 days ago", now.AddDays(-2), "Engineering"),
            new string('b', 64), now, CancellationToken.None);

        var refreshed = await db.JobSourceListings.SingleAsync();
        Assert.Equal(new string('b', 64), refreshed.DetailContentHash);
        Assert.Equal(now, refreshed.DetailEnrichedAt);
        Assert.NotNull(refreshed.OriginalSalaryText);
        var refreshedJob = await db.Jobs.SingleAsync();
        Assert.Equal("Penang", refreshedJob.Location);
        Assert.Equal(5000m, refreshedJob.SalaryMin);
        Assert.Equal(5000m, refreshedJob.SalaryMax);
        Assert.Equal("MYR", refreshedJob.SalaryCurrency);
        Assert.Equal(JobSalaryPeriod.Monthly, refreshedJob.SalaryPeriod);
        Assert.Equal(JobEmploymentType.FullTime, refreshedJob.EmploymentType);
        Assert.Equal(JobWorkArrangement.Remote, refreshedJob.WorkArrangement);

        // Empty extraction must never erase stored data or mark a change.
        var previousDescription = refreshedJob.Description;
        await store.ApplyAsync(candidate, new JobDetailExtraction(null, null, null, null, null, null, null, null),
            new string('c', 64), now.AddMinutes(1), CancellationToken.None);
        refreshed = await db.JobSourceListings.SingleAsync();
        Assert.Equal(previousDescription, (await db.Jobs.SingleAsync()).Description);
        Assert.Equal("RM 5,000 a month", refreshed.OriginalSalaryText);
        db.ChangeTracker.Clear();
        var detail = ListingSalaryEvidence.Read((await db.JobSourceListings.SingleAsync()).SalaryEvidenceJson).Detail;
        Assert.Equal("enrichment", detail!.Origin);
        Assert.Equal("RM 5,000 a month", detail.PublishedText);
    }

    [Fact]
    public async Task CandidateSelectionHonestAboutEnrichmentInterval()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var source = await db.JobSources.SingleAsync(item => item.Code == "jobstreet");
        var job = new Job
        {
            Id = Guid.NewGuid(), Title = "Engineer", NormalizedTitle = "engineer", CompanyName = "Acme", NormalizedCompanyName = "acme",
            FirstDiscoveredAt = DateTimeOffset.UtcNow, LastSeenAt = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.Jobs.Add(job);
        db.JobSourceListings.Add(new JobSourceListing
        {
            Id = Guid.NewGuid(), JobId = job.Id, JobSourceId = source.Id,
            OriginalUrl = "https://my.jobstreet.com/job/1", CanonicalUrl = "https://my.jobstreet.com/job/1",
            OriginalTitle = "Engineer", OriginalCompanyName = "Acme", ContentHash = new string('a', 64),
            OriginalDescription = "short", DetailEnrichedAt = null,
            FirstSeenAt = DateTimeOffset.UtcNow, LastSeenAt = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        });
        db.JobSourceListings.Add(new JobSourceListing
        {
            Id = Guid.NewGuid(), JobId = job.Id, JobSourceId = source.Id,
            OriginalUrl = "https://my.jobstreet.com/job/2", CanonicalUrl = "https://my.jobstreet.com/job/2",
            OriginalTitle = "Engineer", OriginalCompanyName = "Acme", ContentHash = new string('b', 64),
            OriginalDescription = new string('d', 500), DetailEnrichedAt = DateTimeOffset.UtcNow.AddDays(-1),
            FirstSeenAt = DateTimeOffset.UtcNow, LastSeenAt = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var store = new JobStreetEnrichmentStore(db);

        var candidates = await store.GetCandidatesAsync("jobstreet", 10, 300, DateTimeOffset.UtcNow.AddDays(-7), CancellationToken.None);

        // Only the short description that has not been enriched in the last 7 days qualifies;
        // the long description and the recently attempted one are excluded.
        Assert.Single(candidates);
        Assert.EndsWith("/job/1", candidates[0].Url, StringComparison.Ordinal);
    }
}
