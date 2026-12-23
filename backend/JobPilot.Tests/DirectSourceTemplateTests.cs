using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Domain.Jobs;
using Xunit;

namespace JobPilot.Tests;

/// <summary>Template extraction against live probe responses (Phase 2G). No test touches the network.</summary>
public sealed class DirectSourceTemplateTests
{
    [Fact]
    public void MultipleOfficesCannotBeJoinedOrReplacedByCompanyAddress()
    {
        var adapter = DirectSourceFixtures.Hiredly(new FixtureFetcher());
        const string html = """
            <html><script type="application/ld+json">
            {"@type":"JobPosting","title":"Role","description":"Example",
             "hiringOrganization":{"name":"Company","address":{"streetAddress":"55 Jalan HQ"}},
             "jobLocation":[{"address":{"addressLocality":"City A"}},
                            {"address":{"streetAddress":"55 Jalan Mock","addressLocality":"City B"}}]}
            </script></html>
            """;
        var listing = adapter.ExtractDetail(html, new DirectSourceCandidate(DirectSourceFixtures.HiredlyAveryUrl, null, null)).Listing!;
        Assert.True(listing.Workplace!.Conflict);
        Assert.Null(listing.Workplace.Destination());
    }

    [Fact]
    public void HiredlyListTemplateExtractsThirtyCardsPerPageWithoutOverlap()
    {
        var adapter = DirectSourceFixtures.Hiredly(new FixtureFetcher());
        var template = DirectSourceFixtures.Templates().Get("hiredly.list.v1");
        Assert.True(template.Listing!.Verified);

        var page1 = adapter.ExtractListPage(template, DirectSourceFixtures.Read("hiredly-list-page1.html"), out var health1);
        var page2 = adapter.ExtractListPage(template, DirectSourceFixtures.Read("hiredly-list-page2.html"), out var health2);

        Assert.Equal(30, page1.Count);
        Assert.Equal(30, page2.Count);
        Assert.True(health1.IsHealthy);
        Assert.True(health2.IsHealthy);
        Assert.Empty(page1.Select(card => card.ExternalJobId).Intersect(page2.Select(card => card.ExternalJobId)));
        Assert.Equal(DirectSourceFixtures.HiredlyKaiiceUrl, page1[0].Url);
        Assert.Equal("09782d64-7b94-4f6e-9f8e-11e01ee57403", page1[0].ExternalJobId);
        Assert.All(page1, card => Assert.StartsWith("https://my.hiredly.com/jobs/jobs-malaysia-", card.Url));
    }

    [Fact]
    public void HiredlyDetailTemplateExtractsJsonLdAndNextDataFields()
    {
        var adapter = DirectSourceFixtures.Hiredly(new FixtureFetcher());
        var result = adapter.ExtractDetail(DirectSourceFixtures.Read("hiredly-detail-kaiice.html"), new DirectSourceCandidate(DirectSourceFixtures.HiredlyKaiiceUrl, null, null));

        var listing = Assert.IsType<RawJobListing>(result.Listing);
        Assert.Equal(result.RequiredFieldTotal, result.RequiredFieldHits);
        Assert.Equal("Sales & Marketing Executive (Mandarin-Speaking)", listing.Title);
        Assert.Equal("Kaiice Malaysia", listing.CompanyName);
        Assert.Equal("09782d64-7b94-4f6e-9f8e-11e01ee57403", listing.ExternalJobId);
        Assert.Equal("Kuala Lumpur, Selangor", listing.Location);
        Assert.Equal("MYR 2500 - 3500 per month", listing.SalaryText);
        Assert.Equal("2500 - 3500", listing.OriginalSalary);
        Assert.Equal("FULL_TIME", listing.EmploymentType);
        Assert.Equal("Junior Executive", listing.ExperienceLevel);
        Assert.Equal("Active", listing.SourceStatus);
        Assert.Contains("KAIICE", listing.DescriptionHtml);

        var normalized = JobListingNormalizer.Normalize(listing);
        Assert.Equal(JobEmploymentType.FullTime, normalized.EmploymentType);
        Assert.Equal(2500m, normalized.SalaryMin);
        Assert.Equal(3500m, normalized.SalaryMax);
        Assert.Equal("MYR", normalized.SalaryCurrency);
        Assert.Equal(JobSalaryPeriod.Monthly, normalized.SalaryPeriod);
    }

    [Fact]
    public void HiredlyInternshipMapsSchemaOrgInternValue()
    {
        var adapter = DirectSourceFixtures.Hiredly(new FixtureFetcher());
        var listing = adapter.ExtractDetail(DirectSourceFixtures.Read("hiredly-detail-avery.html"), new DirectSourceCandidate(DirectSourceFixtures.HiredlyAveryUrl, null, null)).Listing!;
        Assert.NotNull(listing.Workplace?.Street);
        Assert.NotNull(listing.Workplace.PostalCode);
        Assert.NotNull(listing.Workplace.Country);
        Assert.Equal("Internship HR", listing.Title);
        Assert.Equal(JobEmploymentType.Internship, JobListingNormalizer.Normalize(listing).EmploymentType);
    }

    [Fact]
    public void RicebowlAndMauKerjaShareOneTemplateAndTheSameJobId()
    {
        var ricebowl = DirectSourceFixtures.RicebowlMauKerja("ricebowl", new FixtureFetcher());
        var maukerja = DirectSourceFixtures.RicebowlMauKerja("maukerja", new FixtureFetcher());

        var english = ricebowl.ExtractDetail(DirectSourceFixtures.Read("ricebowl-detail-80ZIiYzgRF.html"), new DirectSourceCandidate(DirectSourceFixtures.RicebowlWatsonsUrl, "80ZIiYzgRF", null)).Listing!;
        var malay = maukerja.ExtractDetail(DirectSourceFixtures.Read("maukerja-detail-80ZIiYzgRF.html"), new DirectSourceCandidate(DirectSourceFixtures.MauKerjaWatsonsUrl, "80ZIiYzgRF", null)).Listing!;

        Assert.NotNull(english.Workplace?.Street);
        Assert.NotNull(malay.Workplace?.Street);
        Assert.Equal(english.Workplace.PostalCode, malay.Workplace.PostalCode);
        Assert.Equal("80ZIiYzgRF", english.ExternalJobId);
        Assert.Equal("80ZIiYzgRF", malay.ExternalJobId);
        Assert.Equal("Part-Time Sales Assistant (Watsons Jalan Ali Muar)", english.Title);
        // MauKerja keeps the Malay source text; nothing is translated.
        Assert.Equal("Part-Time Pembantu Jualan (Watsons Jalan Ali Muar)", malay.Title);
        Assert.Equal("Khidmat Pelanggan / Bantuan Pelanggan", malay.Category);
        Assert.Contains("Menerapkan standard perkhidmatan pelanggan", malay.DescriptionHtml);
        Assert.Equal(english.CompanyName, malay.CompanyName);
        Assert.Equal("Muar, Johor", english.Location);
        Assert.Equal("MYR 12 - 24 per month", english.SalaryText);
        Assert.Null(english.OriginalSalary);
        Assert.Equal("MONTH", english.StructuredSalary!.Unit);
        Assert.Equal("PART_TIME", english.EmploymentType);
        Assert.Equal(JobEmploymentType.PartTime, JobListingNormalizer.Normalize(malay).EmploymentType);
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 7, 11, 42, TimeSpan.Zero), english.PublishedAt);
    }

    [Fact]
    public void SitemapIndexAndUrlSetAreParsed()
    {
        var index = SitemapParser.Parse(DirectSourceFixtures.Read("ricebowl-sitemap-index.xml"));
        Assert.True(index.IsIndex);
        Assert.Equal(["https://www.ricebowl.my/rb_job1.xml", "https://www.ricebowl.my/rb_job2.xml"], index.Entries.Select(entry => entry.Location));

        var urls = SitemapParser.Parse(DirectSourceFixtures.Read("ricebowl-sitemap-jobs-excerpt.xml"));
        Assert.False(urls.IsIndex);
        Assert.Equal(40, urls.Entries.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero), urls.Entries[0].LastModified);
    }

    [Fact]
    public void SitemapLastModifiedWindowKeepsOnlyRecentUrlsNewestFirst()
    {
        var adapter = DirectSourceFixtures.RicebowlMauKerja("ricebowl", new FixtureFetcher());
        var entries = SitemapParser.Parse(DirectSourceFixtures.Read("ricebowl-sitemap-jobs-excerpt.xml")).Entries;

        var candidates = adapter.SelectSitemapCandidates(entries);

        // 17 entries from 2026-12-12 and 8 from 2026-12-11 are inside the 2-day window; 15 from 2026-10-06 are not.
        Assert.Equal(25, candidates.Count);
        Assert.All(candidates, candidate => Assert.True(candidate.LastModified >= new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal(candidates.OrderByDescending(candidate => candidate.LastModified).Select(candidate => candidate.Url), candidates.Select(candidate => candidate.Url));
        Assert.All(candidates, candidate => Assert.Matches("^[A-Za-z0-9]{10}$", candidate.ExternalJobId!));
        Assert.Equal("1LI7k1NPnp", candidates[0].ExternalJobId);
    }

    [Fact]
    public void UninformativeLastModifiedDoesNotFilter()
    {
        // Hiredly stamps every sitemap URL with the generation time; it carries no recency signal.
        var entries = SitemapParser.Parse(DirectSourceFixtures.Read("hiredly-sitemap-jobs-excerpt.xml")).Entries;
        Assert.Equal(30, entries.Count);
        Assert.False(SitemapParser.HasInformativeLastModified(entries, TimeSpan.FromHours(12)));
        Assert.True(SitemapParser.HasInformativeLastModified(
            SitemapParser.Parse(DirectSourceFixtures.Read("maukerja-sitemap-jobs-excerpt.xml")).Entries, TimeSpan.FromHours(12)));
    }

    [Fact]
    public void SharedAdapterConfigurationSeparatesTheTwoSites()
    {
        var ricebowl = DirectSourceFixtures.RicebowlMauKerja("ricebowl", new FixtureFetcher());
        var maukerja = DirectSourceFixtures.RicebowlMauKerja("maukerja", new FixtureFetcher());
        Assert.Same(ricebowl.GetType(), maukerja.GetType());
        Assert.Equal("ricebowl", ricebowl.SourceCode);
        Assert.Equal("maukerja", maukerja.SourceCode);
        Assert.Equal(["maukerja"], ricebowl.SharedIdentitySourceCodes);
        Assert.Equal(["ricebowl"], maukerja.SharedIdentitySourceCodes);

        var maukerjaEntries = SitemapParser.Parse(DirectSourceFixtures.Read("maukerja-sitemap-jobs-excerpt.xml")).Entries;
        Assert.Empty(ricebowl.SelectSitemapCandidates(maukerjaEntries));
        var own = maukerja.SelectSitemapCandidates(maukerjaEntries);
        Assert.Equal(25, own.Count);
        Assert.All(own, candidate => Assert.StartsWith("https://www.maukerja.my/job/", candidate.Url));
    }

    [Fact]
    public void BrokenMarkupFailsDetailHealthInsteadOfReturningPartialData()
    {
        var adapter = DirectSourceFixtures.RicebowlMauKerja("ricebowl", new FixtureFetcher());
        var result = adapter.ExtractDetail("<html><body><h1>Sales Assistant</h1></body></html>", new DirectSourceCandidate(DirectSourceFixtures.RicebowlWatsonsUrl, "80ZIiYzgRF", null));
        Assert.Null(result.Listing);
        Assert.True(result.RequiredFieldHits < result.RequiredFieldTotal);
        Assert.Contains("required template fields missing", result.FailureReason);
    }

    [Fact]
    public void MyFutureJobsServesOnlyAnSpaShellWithoutJobData()
    {
        // Every MYFutureJobs path (search, detail, even sitemap.xml) returned this same Angular shell in
        // the probe: the job data is loaded by the browser from a separate JSON backend, so the
        // HTML templates cannot be verified against a real server response.
        var shell = DirectSourceFixtures.Read("myfuturejobs-spa-shell.html");
        Assert.Contains("<swipe-root>", shell);
        Assert.DoesNotContain("jobId=", shell);
        Assert.DoesNotContain("list__item", shell);
        Assert.DoesNotContain("application/ld+json", shell);
    }
}
