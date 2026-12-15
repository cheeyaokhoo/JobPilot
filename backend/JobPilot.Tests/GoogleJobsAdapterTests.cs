using System.Net;
using JobPilot.Application.Discovery;
using JobPilot.Infrastructure.Discovery;
using Microsoft.Extensions.Options;
using Xunit;

namespace JobPilot.Tests;

public sealed class GoogleJobsAdapterTests
{
    [Fact]
    public async Task SameSourceIdKeepsDistinctObservedOptionsUntilPersistence()
    {
        var factory = CreateFactory("""
            {"jobs_results":[{"title":"Developer","company_name":"Example","apply_options":[
              {"link":"https://malaysia.indeed.com/rc/clk?jk=abc&ref=one"},
              {"link":"https://malaysia.indeed.com/rc/clk?jk=abc&ref=two"},
              {"link":"https://malaysia.indeed.com/rc/clk?jk=abc&ref=two"}]}]}
            """);
        var adapter = new SerpApiGoogleJobsAdapter(factory, Options.Create(CreateOptions()));
        var jobs = new List<RawGoogleJob>();
        await foreach (var job in adapter.DiscoverAsync(CreateSettings(), default)) jobs.Add(job);
        var links = Assert.Single(jobs).ApplicationLinks;
        Assert.Single(links.Select(x => x.Url).Distinct());
        Assert.Equal(2, links.Select(x => x.ObservedUrl).Distinct().Count());
    }

    private static readonly string FixturePath = TestRepositoryPaths.Fixture(
        "backend", "JobPilot.Tests", "Fixtures", "SerpApi", "google_jobs_software_engineer.json");

    private static SerpApiOptions CreateOptions(string? apiKey = "unit-test-api-key") => new()
    {
        ApiKey = apiKey,
        BaseUrl = "https://serpapi.com",
        Engine = "google_jobs",
        TimeoutSeconds = 10,
        MaxTransientRetries = 0
    };

    private static GoogleJobsRunSettings CreateSettings(int maxSearches = 4) => new()
    {
        Keywords = ["software engineer"],
        Location = "Kuala Lumpur, Malaysia",
        Gl = "my",
        Hl = "en",
        MaxSearchesPerRun = maxSearches,
        PagesPerKeyword = 1
    };

    private static StubHttpMessageHandlerFactory CreateFactory(string? searchBody = null, HttpStatusCode searchStatus = HttpStatusCode.OK)
    {
        var fixture = File.ReadAllText(FixturePath);
        return new StubHttpMessageHandlerFactory(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/account.json")
                return StubHttpMessageHandlerFactory.Json(HttpStatusCode.OK,
                    """{"plan_name":"Free Plan","searches_per_month":250,"plan_searches_left":249,"total_searches_left":249,"this_month_usage":1,"last_hour_searches":0}""");
            if (path == "/search")
                return StubHttpMessageHandlerFactory.Json(searchStatus, searchBody ?? fixture);
            return StubHttpMessageHandlerFactory.Json(HttpStatusCode.NotFound, "{}");
        });
    }

    [Fact]
    public async Task ParsesSerpApiFixtureAndMapsFieldsAndLinks()
    {
        var factory = CreateFactory();
        var adapter = new SerpApiGoogleJobsAdapter(factory, Options.Create(CreateOptions()));
        var jobs = new List<RawGoogleJob>();
        await foreach (var job in adapter.DiscoverAsync(CreateSettings(), CancellationToken.None)) jobs.Add(job);

        Assert.Equal(10, jobs.Count);
        Assert.Equal(1, adapter.SearchesUsed);
        Assert.True(adapter.IsOperational);

        var first = jobs[0];
        Assert.Equal("Senior Software Engineer, Kuala Lumpur", first.Title);
        Assert.Equal("Finago", first.CompanyName);
        Assert.Equal("Kuala Lumpur, Federal Territory of Kuala Lumpur", first.Location);
        Assert.Equal("8 days ago", first.PostedText);
        Assert.NotNull(first.PublishedAt);
        Assert.InRange(first.PublishedAt!.Value, DateTimeOffset.UtcNow.AddDays(-9), DateTimeOffset.UtcNow.AddDays(-7));
        Assert.False(string.IsNullOrWhiteSpace(first.Description));
        Assert.Equal("Ats.talentadore.com", first.Via);
        Assert.NotNull(first.GoogleJobId);
        Assert.NotEmpty(first.ApplicationLinks);

        // Every link must be attributed to a seeded source code; talentadore/jobleads/trabajo/bebee are "other".
        Assert.All(first.ApplicationLinks, link => Assert.Equal(JobSourceUrlMapper.OtherSourceCode, link.SourceCode));
        Assert.All(first.ApplicationLinks, link => Assert.DoesNotContain("utm_", link.Url, StringComparison.OrdinalIgnoreCase));

        var indeedJob = jobs.First(job => job.ApplicationLinks.Any(link => link.SourceCode == "indeed"));
        var indeedLink = indeedJob.ApplicationLinks.First(link => link.SourceCode == "indeed");
        Assert.Matches("^[0-9a-f]{16}$", indeedLink.ExternalJobId);
        Assert.Contains("jk=", indeedLink.Url, StringComparison.Ordinal);
        Assert.DoesNotContain("utm_campaign", indeedLink.Url, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(indeedLink.ObservedUrl);
        Assert.Contains("jk=", indeedLink.ObservedUrl);

        var salaryJob = jobs.First(job => job.SalaryText is not null);
        Assert.Contains("RM", salaryJob.SalaryText, StringComparison.Ordinal);
        Assert.Equal("Full-time", salaryJob.EmploymentType);
        Assert.Equal("Internship", jobs[9].EmploymentType);
    }

    [Fact]
    public async Task ParsesQuotaWithoutBilling()
    {
        var factory = CreateFactory();
        var adapter = new SerpApiGoogleJobsAdapter(factory, Options.Create(CreateOptions()));

        var quota = await adapter.GetQuotaAsync(CancellationToken.None);

        Assert.Equal("Free Plan", quota.PlanName);
        Assert.Equal(250, quota.SearchesPerMonth);
        Assert.Equal(249, quota.TotalSearchesLeft);
        Assert.Equal(1, quota.ThisMonthUsage);
        Assert.Single(factory.Requests);
        Assert.Equal("/account.json", factory.Requests[0].RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task StopsWithoutRetryingOnTooManyRequestsAndDoesNotLeakKey()
    {
        var factory = CreateFactory(searchStatus: HttpStatusCode.TooManyRequests, searchBody: """{"error":"rate limited"}""");
        var adapter = new SerpApiGoogleJobsAdapter(factory, Options.Create(CreateOptions("super-secret-api-key")));

        var exception = await Assert.ThrowsAsync<SourceBlockedException>(async () =>
        {
            await foreach (var _ in adapter.DiscoverAsync(CreateSettings(), CancellationToken.None)) { }
        });

        Assert.Contains("429", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret-api-key", exception.Message, StringComparison.Ordinal);
        Assert.Single(factory.Requests, request => request.RequestUri!.AbsolutePath == "/search");
        Assert.Equal(1, adapter.SearchesUsed);
    }

    [Fact]
    public async Task HonorsMaxSearchesPerRun()
    {
        var factory = CreateFactory();
        var adapter = new SerpApiGoogleJobsAdapter(factory, Options.Create(CreateOptions()));
        var settings = CreateSettings(maxSearches: 1) with { PagesPerKeyword = 2, Keywords = ["software engineer", "dotnet developer"] };

        var count = 0;
        await foreach (var _ in adapter.DiscoverAsync(settings, CancellationToken.None)) count++;

        Assert.Equal(10, count);
        Assert.Equal(1, adapter.SearchesUsed);
        Assert.Single(factory.Requests, request => request.RequestUri!.AbsolutePath == "/search");
    }

    [Fact]
    public void MissingApiKeyMakesAdapterUnavailable()
    {
        var adapter = new SerpApiGoogleJobsAdapter(CreateFactory(), Options.Create(CreateOptions(apiKey: null)));
        Assert.False(adapter.IsOperational);
        Assert.Contains("SerpApi:ApiKey", adapter.UnavailableReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccountQuotaFailureIsSanitized()
    {
        var factory = new StubHttpMessageHandlerFactory(_ => StubHttpMessageHandlerFactory.Json(HttpStatusCode.Unauthorized, "{}"));
        var adapter = new SerpApiGoogleJobsAdapter(factory, Options.Create(CreateOptions("another-secret")));

        var exception = await Assert.ThrowsAsync<SourceBlockedException>(() => adapter.GetQuotaAsync(CancellationToken.None));

        Assert.Contains("401", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("another-secret", exception.Message, StringComparison.Ordinal);
    }
}

