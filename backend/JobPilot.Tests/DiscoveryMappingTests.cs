using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using Xunit;

namespace JobPilot.Tests;

public sealed class DiscoveryMappingTests
{
    [Theory]
    [InlineData("just posted", 0)]
    [InlineData("today", 0)]
    [InlineData("3 days ago", -3)]
    [InlineData("30+ days ago", -30)]
    [InlineData("2 weeks ago", -14)]
    [InlineData("1 month ago", -30)]
    public void RelativePostedAtParsesRelativeText(string text, int expectedDays)
    {
        var now = new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);

        var parsed = RelativePostedAtParser.Parse(text, now);

        Assert.NotNull(parsed);
        Assert.Equal(now.AddDays(expectedDays), parsed!.Value);
    }

    [Fact]
    public void RelativePostedAtReturnsNullForUnknownText()
    {
        Assert.Null(RelativePostedAtParser.Parse("whenever", DateTimeOffset.UtcNow));
        Assert.Null(RelativePostedAtParser.Parse(null, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void MapsApplicationDomainsToSeededSources()
    {
        Assert.Equal("jobstreet", JobSourceUrlMapper.ResolveSourceCode("https://my.jobstreet.com/job/96199768"));
        Assert.Equal("indeed", JobSourceUrlMapper.ResolveSourceCode("https://malaysia.indeed.com/viewjob?jk=abc"));
        Assert.Equal("hiredly", JobSourceUrlMapper.ResolveSourceCode("https://my.hiredly.com/jobs/123"));
        Assert.Equal("ricebowl", JobSourceUrlMapper.ResolveSourceCode("https://www.ricebowl.my/job/1"));
        Assert.Equal("maukerja", JobSourceUrlMapper.ResolveSourceCode("https://www.maukerja.my/job/1"));
        Assert.Equal("other", JobSourceUrlMapper.ResolveSourceCode("https://www.jobleads.com/my/job/abc"));
        Assert.Equal("other", JobSourceUrlMapper.ResolveSourceCode("https://notjobstreet.com.example/job/1"));
        Assert.Equal("other", JobSourceUrlMapper.ResolveSourceCode("not-a-url"));
    }

    [Fact]
    public void ExtractsExternalIdsAndNormalizesRedirectUrls()
    {
        var jobStreet = JobSourceUrlMapper.NormalizeApplicationUrl(
            "https://my.jobstreet.com/job/96199768?type=standard&ref=search-standalone&origin=cardTitle#sol=abc");
        Assert.NotNull(jobStreet);
        Assert.Equal("96199768", JobSourceUrlMapper.ExtractExternalJobId(jobStreet, "jobstreet"));
        Assert.Equal("https://my.jobstreet.com/job/96199768?type=standard", jobStreet!.AbsoluteUri);

        var indeed = JobSourceUrlMapper.NormalizeApplicationUrl(
            "https://malaysia.indeed.com/viewjob?jk=f768e13573f6ed1d&utm_campaign=google_jobs_apply&utm_source=google_jobs_apply&gclid=abc");
        Assert.Equal("https://malaysia.indeed.com/viewjob?jk=f768e13573f6ed1d", indeed!.AbsoluteUri);
        Assert.Equal("f768e13573f6ed1d", JobSourceUrlMapper.ExtractExternalJobId(indeed, "indeed"));

        var indeedRedirect = JobSourceUrlMapper.NormalizeApplicationUrl(
            "https://malaysia.indeed.com/rc/clk?jk=f768e13573f6ed1d&bb=tracking&xkcb=more");
        Assert.Equal("https://malaysia.indeed.com/viewjob?jk=f768e13573f6ed1d", indeedRedirect!.AbsoluteUri);
    }

    [Theory]
    [InlineData("RM 180K–RM 300K a year", 180000, 300000, "MYR", JobSalaryPeriod.Annual)]
    [InlineData("RM 6K–RM 9K a month", 6000, 9000, "MYR", JobSalaryPeriod.Monthly)]
    [InlineData("RM 1K–RM 1.3K a month", 1000, 1300, "MYR", JobSalaryPeriod.Monthly)]
    [InlineData("RM 8,000 - RM 12,000 per month", 8000, 12000, "MYR", JobSalaryPeriod.Monthly)]
    [InlineData("RM 2,000 - RM 3,500 a month", 2000, 3500, "MYR", JobSalaryPeriod.Monthly)]
    public void SalaryNormalizerHandlesThousandSuffixAndExistingFormats(string text, decimal minimum, decimal maximum, string currency, JobSalaryPeriod period)
    {
        var normalized = JobListingNormalizer.Normalize(new RawJobListing
        {
            Title = "Engineer",
            CompanyName = "Acme",
            SalaryText = text
        });

        Assert.Equal(minimum, normalized.SalaryMin);
        Assert.Equal(maximum, normalized.SalaryMax);
        Assert.Equal(currency, normalized.SalaryCurrency);
        Assert.Equal(period, normalized.SalaryPeriod);
    }

    [Theory]
    [InlineData("https://jobs.example/job/123?utm_source=feed&jobId=123#details", "https://jobs.example/job/123?jobId=123")]
    [InlineData("https://jobs.example/job/123?gclid=abc&gbraid=def&gad_source=1&gad_campaignid=5", "https://jobs.example/job/123")]
    [InlineData("https://jobs.example/job/123?tracking=abc&origin=cardTitle&ref=search", "https://jobs.example/job/123")]
    [InlineData("https://my.jobstreet.com/job/96199768?type=standard&ref=search-standalone#sol=abc", "https://my.jobstreet.com/job/96199768?type=standard")]
    public void CanonicalUrlDropsTrackingParameters(string input, string expected)
    {
        Assert.Equal(expected, JobListingNormalizer.CanonicalizeUrl(input));
    }

    [Theory]
    [InlineData(null, SalaryQuality.NotDisclosed, null)]
    [InlineData("negotiable", SalaryQuality.Unknown, SalaryReason.AmbiguousSalary)]
    [InlineData("RM 3M", SalaryQuality.Unknown, SalaryReason.AmbiguousSalary)]
    [InlineData("RM 5000–3000 monthly", SalaryQuality.Suspicious, SalaryReason.InvalidRange)]
    [InlineData("RM -15 per hour", SalaryQuality.Suspicious, SalaryReason.InvalidAmount)]
    [InlineData("RM 1,2 per month", SalaryQuality.Suspicious, SalaryReason.InvalidAmount)]
    [InlineData("RM 15 per hour or month", SalaryQuality.Conflicting, SalaryReason.ConflictingPeriod)]
    [InlineData("RM 15–USD 20", SalaryQuality.Conflicting, SalaryReason.MixedCurrency)]
    [InlineData("EUR 15 hourly", SalaryQuality.Suspicious, SalaryReason.UnsupportedCurrency)]
    [InlineData("$15 hourly", SalaryQuality.Suspicious, SalaryReason.MissingCurrency)]
    [InlineData("15 hourly", SalaryQuality.Suspicious, SalaryReason.MissingCurrency)]
    [InlineData("RM 3000", SalaryQuality.Suspicious, SalaryReason.MissingPeriod)]
    [InlineData("RM 3000 plus 500 allowance per month", SalaryQuality.Suspicious, SalaryReason.PossibleSupplement)]
    [InlineData("RM 3000 monthly for 5 days", SalaryQuality.Suspicious, SalaryReason.MultipleNumbers)]
    [InlineData("RM15/hour", SalaryQuality.Reliable, null)]
    [InlineData("up to RM 5000 monthly", SalaryQuality.Reliable, null)]
    [InlineData("from MYR 3000 monthly", SalaryQuality.Reliable, null)]
    [InlineData("USD 50000 annually", SalaryQuality.Reliable, null)]
    public void SalaryClassification(string? text, SalaryQuality quality, SalaryReason? reason)
    {
        var salary = JobListingNormalizer.ParseSalary(text);
        Assert.Equal(quality, salary.Quality);
        if (reason.HasValue) Assert.Contains(reason.Value, salary.Reasons);
        if (quality is SalaryQuality.Unknown or SalaryQuality.NotDisclosed)
        {
            Assert.Null(salary.Minimum);
            Assert.Null(salary.Maximum);
        }
    }

    [Fact]
    public void StructuredEvidenceAndComparability()
    {
        var fields = new StructuredSalary("15", null, "MYR", "MONTH");
        var disputed = JobListingNormalizer.ParseSalary("RM 15 per hour", fields);
        Assert.Equal(SalaryQuality.Conflicting, disputed.Quality);
        Assert.Contains(SalaryReason.StructuredTextConflict, disputed.Reasons);
        Assert.Equal(JobSalaryPeriod.Monthly, disputed.Period);
        Assert.Null(disputed.Maximum);
        var monthly = JobListingNormalizer.ParseSalary(null, fields);
        Assert.Equal(SalaryQuality.Reliable, monthly.Quality);
        Assert.False(monthly.ComparableTo(JobListingNormalizer.ParseSalary("RM 15 per hour")));
        Assert.False(monthly.ComparableTo(JobListingNormalizer.ParseSalary("USD 15 monthly")));
        var review = JobListingNormalizer.ParseSalary("MYR 12 - 24 per month", monthlyReviewBelow: 100);
        Assert.Equal(SalaryQuality.Suspicious, review.Quality);
        Assert.Equal(JobSalaryPeriod.Monthly, review.Period);
        Assert.Contains(SalaryReason.SuspiciousMonthlyAmount, review.Reasons);
        var old = JobListingNormalizer.ParseSalary("RM 15 hourly", legacy: true);
        Assert.Equal(SalaryQuality.Suspicious, old.Quality);
        Assert.Contains(SalaryReason.LegacyEvidenceIncomplete, old.Reasons);
        Assert.Equal((5000m, 3000m), (JobListingNormalizer.ParseSalary("RM 5000-3000 monthly").Minimum,
            JobListingNormalizer.ParseSalary("RM 5000-3000 monthly").Maximum));
    }

    [Fact]
    public void PreferenceResolvesConflictButRetainsReason()
    {
        var a = new SalaryCandidate("a", Guid.NewGuid(), JobListingNormalizer.ParseSalary("RM 15 hourly"), true, true);
        var b = new SalaryCandidate("b", Guid.NewGuid(), JobListingNormalizer.ParseSalary("RM 3000 monthly"), true, true);
        Assert.Equal(SalaryQuality.Conflicting, SalarySelection.Select([a,b]).Evidence.Quality);
        foreach (var weaker in new[] { b with { Current = false }, b with { Detail = false } })
        {
            var result = SalarySelection.Select([weaker, a]);
            Assert.Equal(a.ListingId, result.ListingId);
            Assert.Contains(SalaryReason.CrossSourceConflict, result.Evidence.Reasons);
            Assert.Equal(SalaryQuality.Reliable, result.Evidence.Quality);
        }
    }
}
