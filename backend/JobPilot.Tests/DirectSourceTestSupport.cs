using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Infrastructure.Discovery.DirectSources;

namespace JobPilot.Tests;

/// <summary>Offline fetcher: serves recorded probe responses by URL; never touches the network.</summary>
internal sealed class FixtureFetcher : IPoliteHttpFetcher
{
    private readonly Dictionary<string, (int Status, string Body)> _responses = new(StringComparer.Ordinal);
    public List<string> Requests { get; } = [];
    public int DefaultStatus { get; set; } = 404;

    public FixtureFetcher Add(string url, string body, int status = 200)
    {
        _responses[url] = (status, body);
        return this;
    }

    public FixtureFetcher AddFile(string url, string fixtureName, int status = 200) =>
        Add(url, File.ReadAllText(DirectSourceFixtures.Path(fixtureName)), status);

    public Task<FetchedPage> GetAsync(Uri uri, CrawlSession session, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        session.ReserveRequest();
        Requests.Add(uri.AbsoluteUri);
        var (status, body) = _responses.TryGetValue(uri.AbsoluteUri, out var response) ? response : (DefaultStatus, "");
        var (classification, reason) = BlockDetection.Classify(status, uri, uri, body);
        if (classification == FetchClassification.Blocked) throw new SourceBlockedException(reason ?? "blocked");
        return Task.FromResult(new FetchedPage(status, uri, uri, body, classification, reason));
    }
}

internal static class DirectSourceFixtures
{
    public static string Path(string name) => TestRepositoryPaths.Fixture("backend", "JobPilot.Tests", "Fixtures", "DirectSources", name);
    public static string Read(string name) => File.ReadAllText(Path(name));

    public static DiscoveryTemplateLibrary Templates() =>
        new(TestRepositoryPaths.Fixture("backend", "JobPilot.Infrastructure", "Discovery", "Templates"));

    public const string RicebowlWatsonsUrl = "https://www.ricebowl.my/job/80ZIiYzgRF-part-time-sales-assistant-watsons-jalan-ali-muar";
    public const string RicebowlSalesManagerUrl = "https://www.ricebowl.my/job/1LI7k1NPnp-sales-assistant-manager";
    public const string MauKerjaWatsonsUrl = "https://www.maukerja.my/job/80ZIiYzgRF-part-time-pembantu-jualan-watsons-jalan-ali-muar";
    public const string MauKerjaSalesManagerUrl = "https://www.maukerja.my/job/1LI7k1NPnp-sales-assistant-manager";
    public const string HiredlyKaiiceUrl = "https://my.hiredly.com/jobs/jobs-malaysia-kaiice-malaysia-job-sales-marketing-executive-mandarin-speaking";
    public const string HiredlyAveryUrl = "https://my.hiredly.com/jobs/jobs-malaysia-avery-media-fox-job-internship-hr";

    /// <summary>Mirrors the checked-in appsettings.json values for the shared Ricebowl/MauKerja adapter.</summary>
    public static DirectSourceOptions RicebowlMauKerjaOptions(string code, int maxRequests = 150)
    {
        var (domain, prefix, sibling) = code == "ricebowl" ? ("www.ricebowl.my", "rb", "maukerja") : ("www.maukerja.my", "mk", "ricebowl");
        return new DirectSourceOptions
        {
            DiscoveryMode = DirectDiscoveryModes.Sitemap,
            SitemapUrl = $"https://{domain}/{prefix}_job.xml",
            ChildSitemapPattern = $@"/{prefix}_job\d+\.xml$",
            MaxChildSitemaps = 2,
            LastModifiedDays = 2,
            DetailTemplate = "ricebowl-maukerja.detail.v1",
            DetailUrlPattern = $@"^https://{domain.Replace(".", @"\.")}/job/[A-Za-z0-9]{{10}}-",
            ExternalIdPattern = @"/job/(?<id>[A-Za-z0-9]{10})-",
            SharedIdentitySources = [sibling],
            MatchLegacySlugExternalIds = true,
            MaxRequestsPerRun = maxRequests
        };
    }

    public static DirectSourceOptions HiredlyListOptions(int maxRequests = 150, int listPages = 1) => new()
    {
        DiscoveryMode = DirectDiscoveryModes.List,
        ListUrlTemplate = "https://my.hiredly.com/jobs?page={page}",
        ListPages = listPages,
        ListTemplate = "hiredly.list.v1",
        DetailTemplate = "hiredly.detail.v1",
        MaxRequestsPerRun = maxRequests
    };

    public static RicebowlMauKerjaAdapter RicebowlMauKerja(string code, FixtureFetcher fetcher, int maxRequests = 150) =>
        new(code, RicebowlMauKerjaOptions(code, maxRequests), CrawlPoliteness.DefaultUserAgent, fetcher, Templates())
        {
            UtcNow = () => new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero)
        };

    public static HiredlyAdapter Hiredly(FixtureFetcher fetcher, int maxRequests = 150, int listPages = 1) =>
        new(HiredlyListOptions(maxRequests, listPages), CrawlPoliteness.DefaultUserAgent, fetcher, Templates())
        {
            UtcNow = () => new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero)
        };

    /// <summary>A Ricebowl/MauKerja site whose sitemap lists exactly the given detail URLs (newest lastmod).</summary>
    public static FixtureFetcher SiteWithDetails(string code, params (string Url, string Fixture)[] details)
    {
        var (domain, prefix) = code == "ricebowl" ? ("www.ricebowl.my", "rb") : ("www.maukerja.my", "mk");
        var fetcher = new FixtureFetcher()
            .Add($"https://{domain}/{prefix}_job.xml",
                $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><sitemapindex xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\"><sitemap><loc>https://{domain}/{prefix}_job1.xml</loc></sitemap><sitemap><loc>https://{domain}/{prefix}_job2.xml</loc></sitemap></sitemapindex>")
            .Add($"https://{domain}/{prefix}_job1.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">"
                + string.Concat(details.Select((detail, index) => $"<url><loc>{detail.Url}</loc><lastmod>2026-12-{12 - (index % 2)}</lastmod></url>"))
                + "<url><loc>https://" + domain + "/job/OldOldOld1-old-job</loc><lastmod>2026-10-06</lastmod></url></urlset>");
        fetcher.Add($"https://{domain}/{prefix}_job2.xml",
            $"<urlset><url><loc>https://{domain}/job/OldOldOld1-old-job</loc><lastmod>2026-10-06</lastmod></url></urlset>");
        foreach (var (url, fixture) in details) fetcher.AddFile(url, fixture);
        return fetcher;
    }
}
