using System.Net;
using System.Text;
using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Discovery.DirectSources;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace JobPilot.Tests;

public sealed class PoliteHttpFetcherTests
{
    private sealed class ScriptedFactory(Func<HttpRequestMessage, int, HttpResponseMessage> responder) : IHttpClientFactory
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public int InFlight;
        public int MaxInFlight;

        public HttpClient CreateClient(string name) => new(new Handler(this));

        private sealed class Handler(ScriptedFactory owner) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                int index;
                lock (owner.Requests)
                {
                    owner.Requests.Add(request);
                    index = owner.Requests.Count - 1;
                }
                var current = Interlocked.Increment(ref owner.InFlight);
                owner.MaxInFlight = Math.Max(owner.MaxInFlight, current);
                await Task.Delay(20, cancellationToken);
                Interlocked.Decrement(ref owner.InFlight);
                var response = owner.Responder(request, index);
                response.RequestMessage ??= request;
                return response;
            }
        }

        public Func<HttpRequestMessage, int, HttpResponseMessage> Responder { get; } = responder;
    }

    private static HttpResponseMessage Html(HttpStatusCode status, string body = "<html><body>ok</body></html>") =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "text/html") };

    private static CrawlSession Session(int budget = 150, int retries = 2) =>
        new("test", new CrawlPoliteness { MinimumDelaySeconds = 3, MaximumDelaySeconds = 6, MaxRequestsPerRun = budget, MaxTransientRetries = retries, UserAgent = "JobPilot-Test/1.0" });

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task BlockingStatusThrowsWithoutRetry(HttpStatusCode status)
    {
        var factory = new ScriptedFactory((_, _) => Html(status));
        var fetcher = new PoliteHttpFetcher(factory, new RecordingDelay());

        await Assert.ThrowsAsync<SourceBlockedException>(() => fetcher.GetAsync(new Uri("https://a.test/job/1"), Session(), CancellationToken.None));
        Assert.Single(factory.Requests);
    }

    [Fact]
    public async Task ChallengePageAndLoginRedirectAreBlocked()
    {
        var challenge = new ScriptedFactory((_, _) => Html(HttpStatusCode.OK, "<html><title>Just a moment...</title><script src=\"/cdn-cgi/challenge-platform/h/b/orchestrate/chl_page\"></script></html>"));
        await Assert.ThrowsAsync<SourceBlockedException>(() =>
            new PoliteHttpFetcher(challenge, new RecordingDelay()).GetAsync(new Uri("https://a.test/job/1"), Session(), CancellationToken.None));

        var login = new ScriptedFactory((request, _) =>
        {
            var response = Html(HttpStatusCode.OK, "<html><form>password</form></html>");
            response.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://a.test/jobseeker-login?redirect=/job/1");
            return response;
        });
        await Assert.ThrowsAsync<SourceBlockedException>(() =>
            new PoliteHttpFetcher(login, new RecordingDelay()).GetAsync(new Uri("https://a.test/job/1"), Session(), CancellationToken.None));
    }

    [Fact]
    public async Task TransientErrorsRetryAtMostTwiceWithBackoffAndCountEachAttempt()
    {
        var factory = new ScriptedFactory((_, _) => Html(HttpStatusCode.ServiceUnavailable));
        var delay = new RecordingDelay();
        var session = Session();

        var page = await new PoliteHttpFetcher(factory, delay, () => 0).GetAsync(new Uri("https://a.test/job/1"), session, CancellationToken.None);

        Assert.Equal(503, page.StatusCode);
        Assert.Equal(FetchClassification.Transient, page.Classification);
        Assert.Equal(3, factory.Requests.Count); // first try + 2 retries
        Assert.Equal(3, session.RequestsMade);
        Assert.Equal(2, delay.Delays.Count);
        Assert.True(delay.Delays[0] > TimeSpan.FromSeconds(1.5) && delay.Delays[0] <= TimeSpan.FromSeconds(3.1));
        Assert.True(delay.Delays[1] > TimeSpan.FromSeconds(3.5) && delay.Delays[1] <= TimeSpan.FromSeconds(4.1));
    }

    [Fact]
    public async Task NotFoundIsReturnedWithoutRetry()
    {
        var factory = new ScriptedFactory((_, _) => Html(HttpStatusCode.NotFound));
        var page = await new PoliteHttpFetcher(factory, new RecordingDelay()).GetAsync(new Uri("https://a.test/gone"), Session(), CancellationToken.None);
        Assert.Equal(FetchClassification.Gone, page.Classification);
        Assert.Single(factory.Requests);
    }

    [Fact]
    public async Task RequestsToTheSameHostAreSpacedByTheConfiguredRandomGap()
    {
        var factory = new ScriptedFactory((_, _) => Html(HttpStatusCode.OK));
        var delay = new RecordingDelay();
        var fetcher = new PoliteHttpFetcher(factory, delay, () => 0.5);
        var session = Session();

        await fetcher.GetAsync(new Uri("https://a.test/1"), session, CancellationToken.None);
        await fetcher.GetAsync(new Uri("https://a.test/2"), session, CancellationToken.None);
        await fetcher.GetAsync(new Uri("https://b.test/1"), session, CancellationToken.None);

        var gap = Assert.Single(delay.Delays); // only the second a.test request waited; b.test is another host
        Assert.InRange(gap.TotalSeconds, 4.0, 4.5);
        Assert.All(factory.Requests, request => Assert.Equal("JobPilot-Test/1.0", request.Headers.UserAgent.ToString()));
        Assert.All(factory.Requests, request => Assert.False(request.Headers.Contains("Cookie")));
    }

    [Fact]
    public async Task OnlyOneRequestPerHostIsInFlight()
    {
        var factory = new ScriptedFactory((_, _) => Html(HttpStatusCode.OK));
        var fetcher = new PoliteHttpFetcher(factory, new RecordingDelay());
        var session = Session();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(index => fetcher.GetAsync(new Uri($"https://a.test/{index}"), session, CancellationToken.None)));

        Assert.Equal(5, factory.Requests.Count);
        Assert.Equal(1, factory.MaxInFlight);
    }

    [Fact]
    public async Task BudgetIsEnforcedAndCancellationIsHonoured()
    {
        var factory = new ScriptedFactory((_, _) => Html(HttpStatusCode.OK));
        var fetcher = new PoliteHttpFetcher(factory, new RecordingDelay());
        var session = Session(budget: 1);
        await fetcher.GetAsync(new Uri("https://a.test/1"), session, CancellationToken.None);
        await Assert.ThrowsAsync<CrawlBudgetExhaustedException>(() => fetcher.GetAsync(new Uri("https://a.test/2"), session, CancellationToken.None));
        Assert.Single(factory.Requests);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fetcher.GetAsync(new Uri("https://c.test/1"), Session(), cancelled.Token));
    }
}

public sealed class AggregatorFilterTests
{
    private static readonly string[] Defaults = DiscoveryDefaults();

    private static string[] DiscoveryDefaults() => new GoogleJobsOptions().EffectiveExcludedApplicationDomains.ToArray();

    [Theory]
    [InlineData("https://www.jobleads.com/my/job/x", true)]
    [InlineData("https://my.trabajo.org/job-1", true)]
    [InlineData("https://my.bebee.com/job/1", true)]
    [InlineData("https://my.jooble.org/desc/1", true)]
    [InlineData("https://my.talent.com/view?id=1", true)]
    [InlineData("https://my.jobrapido.com/jobpreview/1", true)]
    [InlineData("https://www.glassdoor.com/job-listing/x", true)]
    [InlineData("https://www.glassdoor.com.br/vaga/x", true)]
    [InlineData("https://www.glassdoor.ca/job-listing/x", true)]
    [InlineData("https://my.linkedin.com/jobs/view/1", true)]
    [InlineData("https://careers.manulife.com/global/en/job/1", false)]
    [InlineData("https://ats.talentadore.com/apply/x", false)]
    [InlineData("https://my.jobstreet.com/job/1", false)]
    [InlineData("https://www.ricebowl.my/job/80ZIiYzgRF-x", false)]
    [InlineData("https://notglassdoor.example/x", false)]
    [InlineData("https://talent.company.com/x", false)]
    public void ExcludedDomainsMatchHostsAndSubdomainsOnly(string url, bool excluded) =>
        Assert.Equal(excluded, JobSourceUrlMapper.IsExcludedDomain(url, Defaults));

    private static RawGoogleJob Job(string id, params (string Url, string Code)[] links) => new()
    {
        Title = "Data Analyst " + id,
        CompanyName = "Company " + id,
        Location = "Kuala Lumpur",
        Description = "Short",
        GoogleJobId = id,
        ApplicationLinks = links.Select(link => new GoogleJobApplicationLink { Url = link.Url, SourceCode = link.Code }).ToList()
    };

    [Fact]
    public async Task ExcludedLinksCreateNoListingsAndAllExcludedResultsCreateNoJob()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var channel = await db.JobSources.AsNoTracking().SingleAsync(source => source.Code == "google_jobs");
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(Job("a", ("https://my.jobstreet.com/job/91000001", "jobstreet"), ("https://www.jobleads.com/my/job/a", "other"), ("https://careers.example-company.com/jobs/a", "other")));
        adapter.Jobs.Add(Job("b", ("https://my.jooble.org/desc/b", "other"), ("https://www.glassdoor.com.br/vaga/b", "other")));
        var settings = new GoogleJobsRunSettings { Keywords = ["data"], Location = "Malaysia", MaxSearchesPerRun = 2, ExcludedApplicationDomains = Defaults };

        var result = await new JobDiscoveryRepository(db).RunChannelAsync(channel, adapter, settings, CancellationToken.None);

        Assert.Equal(3, result.ExcludedLinks);
        Assert.Equal(1, await db.Jobs.CountAsync());
        var urls = await db.JobSourceListings.AsNoTracking().Select(listing => listing.CanonicalUrl).ToListAsync();
        Assert.Equal(2, urls.Count);
        Assert.DoesNotContain(urls, url => url!.Contains("jobleads", StringComparison.Ordinal));
        Assert.Contains(urls, url => url!.Contains("example-company", StringComparison.Ordinal)); // company site stays as "other"
        var run = await db.DiscoveryRuns.AsNoTracking().SingleAsync();
        Assert.Equal(3, run.ExcludedLinkCount);
        Assert.True(result.JobsSkipped >= 1);
    }

    [Fact]
    public async Task FilterDoesNotDeleteListingsThatAlreadyExist()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var channel = await db.JobSources.AsNoTracking().SingleAsync(source => source.Code == "google_jobs");
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(Job("c", ("https://my.jobstreet.com/job/92000001", "jobstreet"), ("https://my.bebee.com/job/c", "other")));
        // First run without the filter (Phase 2F behaviour) stores the aggregator listing.
        await new JobDiscoveryRepository(db).RunChannelAsync(channel, adapter,
            new GoogleJobsRunSettings { Keywords = ["data"], Location = "Malaysia", MaxSearchesPerRun = 1 }, CancellationToken.None);
        db.ChangeTracker.Clear();
        Assert.Equal(2, await db.JobSourceListings.CountAsync());

        var filtered = new FakeGoogleJobsAdapter();
        filtered.Jobs.Add(Job("c", ("https://my.jobstreet.com/job/92000001", "jobstreet"), ("https://my.bebee.com/job/c", "other")));
        var result = await new JobDiscoveryRepository(db).RunChannelAsync(channel, filtered,
            new GoogleJobsRunSettings { Keywords = ["data"], Location = "Malaysia", MaxSearchesPerRun = 1, ExcludedApplicationDomains = Defaults }, CancellationToken.None);

        Assert.Equal(1, result.ExcludedLinks);
        Assert.Equal(2, await db.JobSourceListings.CountAsync());
        Assert.Equal(1, await db.Jobs.CountAsync());
    }
}
