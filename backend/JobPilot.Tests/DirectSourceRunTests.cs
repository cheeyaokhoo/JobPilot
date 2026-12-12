using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace JobPilot.Tests;

/// <summary>Direct-source runs against a migrated SQLite database (relational, not EF InMemory), fixtures only.</summary>
public sealed class DirectSourceRunTests
{
    private static async Task EnableAsync(JobPilotDbContext db, params string[] codes)
    {
        foreach (var source in await db.JobSources.Where(source => codes.Contains(source.Code)).ToListAsync())
            source.IsEnabled = true;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static DirectSourceDiscoveryService Service(JobPilotDbContext db) =>
        new(new JobDiscoveryRepository(db), new DirectSourceRunSettings());

    private static FixtureFetcher RicebowlSite() => DirectSourceFixtures.SiteWithDetails("ricebowl",
        (DirectSourceFixtures.RicebowlWatsonsUrl, "ricebowl-detail-80ZIiYzgRF.html"),
        (DirectSourceFixtures.RicebowlSalesManagerUrl, "ricebowl-detail-1LI7k1NPnp.html"));

    private static FixtureFetcher MauKerjaSite() => DirectSourceFixtures.SiteWithDetails("maukerja",
        (DirectSourceFixtures.MauKerjaWatsonsUrl, "maukerja-detail-80ZIiYzgRF.html"),
        (DirectSourceFixtures.MauKerjaSalesManagerUrl, "maukerja-detail-1LI7k1NPnp.html"));

    [Fact]
    public async Task SitemapRunCreatesJobsAndRerunSkipsRecentlySeenDetailPages()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "ricebowl");

        var fetcher = RicebowlSite();
        var first = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", fetcher));

        Assert.Equal(DiscoveryRunStatus.Succeeded, first.Status);
        Assert.Equal(2, first.Candidates);
        Assert.Equal(2, first.DetailsFetched);
        Assert.Equal(2, first.Created);
        Assert.Equal(4, first.Requests); // index + one child sitemap + two detail pages; the 2026-10-06 entry is outside the lastmod window
        Assert.DoesNotContain(fetcher.Requests, url => url.Contains("OldOldOld1", StringComparison.Ordinal));
        Assert.DoesNotContain(fetcher.Requests, url => url.EndsWith("rb_job2.xml", StringComparison.Ordinal));
        Assert.Equal(100d, first.TemplateHealthPercent);

        var listings = await db.JobSourceListings.AsNoTracking().OrderBy(listing => listing.ExternalJobId).ToListAsync();
        Assert.Equal(["1LI7k1NPnp", "80ZIiYzgRF"], listings.Select(listing => listing.ExternalJobId!).ToArray());
        Assert.All(listings, listing => Assert.NotNull(listing.DetailEnrichedAt));
        var watsons = await db.Jobs.AsNoTracking().SingleAsync(job => job.Id == listings[1].JobId);
        Assert.Contains("Watsons", watsons.Title, StringComparison.Ordinal);
        Assert.Equal(JobEmploymentType.PartTime, watsons.EmploymentType);
        var run = await db.DiscoveryRuns.AsNoTracking().SingleAsync();
        Assert.Equal(4, run.RequestCount);
        Assert.Equal(0, run.IncrementalSkipCount);

        // Backdate LastSeenAt so the re-run can prove it only touches it.
        var backdated = DateTimeOffset.UtcNow.AddDays(-1);
        foreach (var listing in await db.JobSourceListings.ToListAsync()) listing.LastSeenAt = backdated;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var second = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", fetcher));

        Assert.Equal(DiscoveryRunStatus.Succeeded, second.Status);
        Assert.Equal(2, second.IncrementalSkipped);
        Assert.Equal(0, second.DetailsFetched);
        Assert.Equal(2, second.Requests); // sitemaps only, no detail page re-fetched
        Assert.Equal(2, await db.Jobs.CountAsync());
        Assert.Equal(2, await db.JobSourceListings.CountAsync());
        Assert.All(await db.JobSourceListings.AsNoTracking().ToListAsync(), listing => Assert.True(listing.LastSeenAt > backdated));
        var secondRun = await db.DiscoveryRuns.AsNoTracking().OrderByDescending(item => item.StartedAt).FirstAsync();
        Assert.Equal(2, secondRun.IncrementalSkipCount);
    }

    [Fact]
    public async Task ListingsSeenLongerAgoThanTheWindowAreFetchedAgainWithoutDuplicates()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "ricebowl");
        var fetcher = RicebowlSite();
        await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", fetcher));
        foreach (var listing in await db.JobSourceListings.ToListAsync()) listing.DetailEnrichedAt = listing.LastSeenAt = DateTimeOffset.UtcNow.AddDays(-5);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var rerun = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", fetcher));

        Assert.Equal(0, rerun.IncrementalSkipped);
        Assert.Equal(2, rerun.DetailsFetched);
        Assert.Equal(0, rerun.Created);
        Assert.Equal(2, await db.Jobs.CountAsync());
        Assert.Equal(2, await db.JobSourceListings.CountAsync());
    }

    [Theory]
    [InlineData(403, "")]
    [InlineData(429, "")]
    [InlineData(200, "<html><head><title>Just a moment...</title></head><body>Checking your browser</body></html>")]
    [InlineData(200, "<html><body><div class=\"cf-turnstile\"></div>Verify you are human</body></html>")]
    public async Task BlockedDetailPageStopsTheSourceRunAndMarksItFailed(int status, string body)
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "ricebowl");
        var fetcher = RicebowlSite();
        fetcher.Add(DirectSourceFixtures.RicebowlWatsonsUrl, body, status); // newest entry, fetched first

        var result = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", fetcher));

        Assert.Equal(DiscoveryRunStatus.Failed, result.Status);
        Assert.Contains("blocked", result.ErrorSummary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, fetcher.Requests.Count); // index, child sitemap, the blocked page; nothing after it
        Assert.DoesNotContain(DirectSourceFixtures.RicebowlSalesManagerUrl, fetcher.Requests);
        Assert.Equal(0, await db.Jobs.CountAsync());
        Assert.Equal(DiscoveryRunStatus.Failed, (await db.DiscoveryRuns.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task BlockedSitemapStopsTheRunBeforeAnyDetailRequest()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "maukerja");
        var fetcher = MauKerjaSite().Add("https://www.maukerja.my/mk_job.xml", "", 429);

        var result = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("maukerja", fetcher));

        Assert.Equal(DiscoveryRunStatus.Failed, result.Status);
        Assert.Single(fetcher.Requests);
        Assert.Equal(0, await db.JobSourceListings.CountAsync());
    }

    [Fact]
    public async Task LoginRedirectIsTreatedAsBlocked()
    {
        var (classification, reason) = BlockDetection.Classify(200,
            new Uri(DirectSourceFixtures.RicebowlWatsonsUrl), new Uri("https://www.ricebowl.my/login?next=/job/80ZIiYzgRF"), "<html>Sign in</html>");
        Assert.Equal(FetchClassification.Blocked, classification);
        Assert.NotNull(reason);
        Assert.Equal(FetchClassification.Gone, BlockDetection.Classify(404, new Uri("https://x.test/a"), null, "").Classification);
        Assert.Equal(FetchClassification.Transient, BlockDetection.Classify(503, new Uri("https://x.test/a"), null, "").Classification);
        Assert.Equal(FetchClassification.Ok, BlockDetection.Classify(200, new Uri(DirectSourceFixtures.RicebowlWatsonsUrl), null,
            DirectSourceFixtures.Read("ricebowl-detail-80ZIiYzgRF.html")).Classification);
    }

    [Fact]
    public async Task TemplateHealthBelowThresholdWritesNothing()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "ricebowl");
        var broken = "<html><head><script type=\"application/ld+json\">{\"@type\":\"JobPosting\",\"title\":\"Only a title\"}</script></head><body></body></html>";
        var urls = Enumerable.Range(1, 4).Select(index => $"https://www.ricebowl.my/job/Broken{index:0000}-changed-markup").ToArray();
        var fetcher = DirectSourceFixtures.SiteWithDetails("ricebowl");
        fetcher.Add("https://www.ricebowl.my/rb_job1.xml",
            "<?xml version=\"1.0\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">"
            + string.Concat(urls.Select(url => $"<url><loc>{url}</loc><lastmod>2026-12-12</lastmod></url>")) + "</urlset>");
        foreach (var url in urls) fetcher.Add(url, broken);

        var result = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", fetcher));

        Assert.Equal(DiscoveryRunStatus.Failed, result.Status);
        Assert.True(result.TemplateHealthFailed);
        Assert.Contains("Template may be broken", result.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal(3, result.DetailsFetched); // stops after the minimum sample instead of spending the budget
        Assert.Equal(0, await db.Jobs.CountAsync());
        Assert.Equal(0, await db.JobSourceListings.CountAsync());
    }

    [Fact]
    public async Task RicebowlAndMauKerjaListingsOfTheSameIdShareOneJob()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "ricebowl", "maukerja");

        var ricebowl = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", RicebowlSite()));
        var maukerja = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("maukerja", MauKerjaSite()));

        Assert.Equal(2, ricebowl.Created);
        Assert.Equal(0, maukerja.Created);
        Assert.Equal(2, await db.Jobs.CountAsync());
        Assert.Equal(4, await db.JobSourceListings.CountAsync());
        var codes = await db.JobSources.AsNoTracking().ToDictionaryAsync(source => source.Id, source => source.Code);
        foreach (var group in (await db.JobSourceListings.AsNoTracking().ToListAsync()).GroupBy(listing => listing.JobId))
            Assert.Equal(["maukerja", "ricebowl"], group.Select(listing => codes[listing.JobSourceId]).OrderBy(code => code).ToArray());
        // The Malay MauKerja text is kept as the listing's original text.
        var maukerjaId = codes.Single(pair => pair.Value == "maukerja").Key;
        var malay = await db.JobSourceListings.AsNoTracking()
            .SingleAsync(listing => listing.ExternalJobId == "80ZIiYzgRF" && listing.JobSourceId == maukerjaId);
        Assert.Contains("Pembantu Jualan", malay.OriginalTitle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HiredlyListRunRespectsTheRequestBudget()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "hiredly");
        var fetcher = new FixtureFetcher()
            .AddFile("https://my.hiredly.com/jobs?page=1", "hiredly-list-page1.html")
            .AddFile(DirectSourceFixtures.HiredlyKaiiceUrl, "hiredly-detail-kaiice.html");

        var result = await Service(db).RunAsync(DirectSourceFixtures.Hiredly(fetcher, maxRequests: 3));

        Assert.Equal(3, result.Requests);
        Assert.Equal(3, fetcher.Requests.Count);
        Assert.Equal(30, result.Candidates);
        Assert.Equal(1, result.Created);
        Assert.Contains("budget", result.ErrorSummary, StringComparison.OrdinalIgnoreCase);
        var listing = await db.JobSourceListings.AsNoTracking().SingleAsync();
        Assert.Equal(DirectSourceFixtures.HiredlyKaiiceUrl, listing.CanonicalUrl);
        Assert.NotNull(listing.ExternalJobId);
    }

    [Fact]
    public async Task DisabledSourceIsSkippedWithoutRequests()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        var fetcher = RicebowlSite();

        var result = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", fetcher));

        Assert.Equal(DiscoveryRunStatus.Skipped, result.Status);
        Assert.Empty(fetcher.Requests);
        Assert.Equal(0, await db.DiscoveryRuns.CountAsync());
    }

    [Fact]
    public async Task SerpApiListingWithLegacySlugIdIsUpgradedByTheDirectRunInsteadOfDuplicated()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "ricebowl");
        var channel = await db.JobSources.AsNoTracking().SingleAsync(source => source.Code == "google_jobs");
        var adapter = new FakeGoogleJobsAdapter();
        adapter.Jobs.Add(new RawGoogleJob
        {
            Title = "Part-Time Sales Assistant (Watsons Jalan Ali Muar)",
            CompanyName = "Watsons Personal Care Stores",
            Location = "Muar, Johor",
            Description = "Short discovery description",
            GoogleJobId = "serpapi-watsons",
            ApplicationLinks =
            [
                // Phase 2F stored the slug as the external id; Phase 2G uses the 10-character id.
                new GoogleJobApplicationLink { Url = DirectSourceFixtures.RicebowlWatsonsUrl, SourceCode = "ricebowl", ExternalJobId = "80ZIiYzgRF-part-time-sales-assistant-watsons-jalan-ali-muar" },
                new GoogleJobApplicationLink { Url = "https://my.jobstreet.com/job/90000001", SourceCode = "jobstreet", ExternalJobId = "90000001" }
            ]
        });
        await new JobDiscoveryRepository(db).RunChannelAsync(channel, adapter, new GoogleJobsRunSettings { Keywords = ["sales"], Location = "Malaysia", MaxSearchesPerRun = 1 }, CancellationToken.None);
        db.ChangeTracker.Clear();
        var serpJob = await db.Jobs.AsNoTracking().SingleAsync();

        var direct = await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("ricebowl", RicebowlSite()));

        Assert.Equal(DiscoveryRunStatus.Succeeded, direct.Status);
        Assert.Equal(0, direct.IncrementalSkipped); // a SerpApi-only listing has no fetched detail page yet
        Assert.Equal(1, direct.Created); // only the job SerpApi never saw
        Assert.Equal(2, await db.Jobs.CountAsync());
        var ricebowlId = (await db.JobSources.AsNoTracking().SingleAsync(source => source.Code == "ricebowl")).Id;
        var watsonsListing = await db.JobSourceListings.AsNoTracking().SingleAsync(listing => listing.JobSourceId == ricebowlId && listing.CanonicalUrl == DirectSourceFixtures.RicebowlWatsonsUrl);
        Assert.Equal("80ZIiYzgRF", watsonsListing.ExternalJobId);
        Assert.Equal(serpJob.Id, watsonsListing.JobId);
        Assert.Equal(2, await db.JobSourceListings.CountAsync(listing => listing.JobId == serpJob.Id)); // ricebowl + jobstreet
        Assert.Equal(3, await db.JobSourceListings.CountAsync());
    }

    [Fact]
    public async Task SerpApiLinkToADirectlyCrawledJobJoinsTheSameJobAndListing()
    {
        var (keeper, db) = await SqliteDiscoveryDatabase.CreateAsync();
        await using var keeperScope = keeper;
        await using var dbScope = db;
        await EnableAsync(db, "maukerja");
        await Service(db).RunAsync(DirectSourceFixtures.RicebowlMauKerja("maukerja", MauKerjaSite()));
        var maukerjaId = (await db.JobSources.AsNoTracking().SingleAsync(source => source.Code == "maukerja")).Id;
        var directListing = await db.JobSourceListings.AsNoTracking().SingleAsync(listing => listing.JobSourceId == maukerjaId && listing.ExternalJobId == "80ZIiYzgRF");

        var channel = await db.JobSources.AsNoTracking().SingleAsync(source => source.Code == "google_jobs");
        var adapter = new FakeGoogleJobsAdapter();
        var englishUrl = "https://www.maukerja.my/en/job/80ZIiYzgRF-part-time-sales-assistant-watsons-jalan-ali-muar?utm_campaign=google_jobs_apply&utm_source=google_jobs_apply";
        adapter.Jobs.Add(new RawGoogleJob
        {
            Title = "Part-Time Sales Assistant (Watsons Jalan Ali Muar)",
            CompanyName = "Watsons Personal Care Stores",
            Location = "Muar, Johor",
            Description = "Short discovery description",
            GoogleJobId = "serpapi-watsons",
            ApplicationLinks =
            [
                new GoogleJobApplicationLink { Url = englishUrl, SourceCode = "maukerja", ExternalJobId = JobSourceUrlMapper.ExtractExternalJobId(new Uri(englishUrl), "maukerja") }
            ]
        });
        await new JobDiscoveryRepository(db).RunChannelAsync(channel, adapter, new GoogleJobsRunSettings { Keywords = ["sales"], Location = "Malaysia", MaxSearchesPerRun = 1 }, CancellationToken.None);

        Assert.Equal("80ZIiYzgRF", JobSourceUrlMapper.ExtractExternalJobId(new Uri(englishUrl), "maukerja"));
        Assert.Equal(2, await db.Jobs.CountAsync());
        Assert.Equal(2, await db.JobSourceListings.CountAsync());
        var after = await db.JobSourceListings.AsNoTracking().SingleAsync(listing => listing.Id == directListing.Id);
        Assert.Equal(directListing.JobId, after.JobId);
    }
}
