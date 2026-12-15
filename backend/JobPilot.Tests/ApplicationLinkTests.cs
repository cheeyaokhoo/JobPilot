using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using Xunit;

namespace JobPilot.Tests;

public sealed class ApplicationLinkTests
{
    private readonly Guid job = Guid.NewGuid();
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(55);
    private static readonly ApplicationLinks Policy = new(new JobLifecycle(new LifecycleOptions()),
        new GoogleJobsOptions().EffectiveExcludedApplicationDomains);
    private const string Platform = "https://my.jobstreet.com/job/123";
    private const string Employer = "https://jobs.example.org/careers/123";
    private const string Ats = "https://bpinternational.wd3.myworkdayjobs.com/bpCareers/job/Malaysia---Kuala-Lumpur/Reporting-and-Data-SME_RQ118810";

    private JobSourceListing Row(string url) => new()
    {
        Id = Guid.NewGuid(), JobId = job, JobSourceId = Guid.NewGuid(), OriginalTitle = "Title",
        OriginalCompanyName = "Company", OriginalUrl = url, ContentHash = "hash",
        SourceStatus = JobSourceStatus.Active, LastVerifiedAt = Now, LastSeenAt = Now
    };

    [Theory]
    [InlineData("/jobs/123")]
    [InlineData("https://[")]
    [InlineData("https://user:pass@my.jobstreet.com/job/123")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/jobs")]
    [InlineData("https://localhost/")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://[::1]")]
    [InlineData("https://10.1.2.3")]
    [InlineData("https://[fd00::1]")]
    [InlineData("https://169.254.169.254")]
    [InlineData("https://[fe80::1]")]
    [InlineData("https://my.jobstreet.com:8080/job/123")]
    public void Invalid(string url) => Assert.Equal(Destination.Invalid, Policy.Classify(url, job));

    [Theory]
    [InlineData("https://MY.JOBSTREET.COM./job/123", Destination.RecognizedJobPlatform)]
    [InlineData("https://my.jobstreet.com.evil.example/job/123", Destination.Unknown)]
    [InlineData("https://my.jobstreet.com/redirect", Destination.Unknown)]
    [InlineData("https://evil.myworkdayjobs.com/job/123", Destination.Unknown)]
    [InlineData("https://jobleads.com", Destination.Aggregator)]
    [InlineData("https://www.jobleads.com./job/1", Destination.Aggregator)]
    [InlineData("https://notjobleads.com", Destination.Unknown)]
    [InlineData(Employer, Destination.Unknown)]
    [InlineData(Ats, Destination.RecognizedAts)]
    public void DestinationUsesActualHostAndRoute(string url, Destination expected) =>
        Assert.Equal(expected, Policy.Classify(url, job));

    [Fact]
    public void ExclusionsOverrideTrustAndNormalizeIdn()
    {
        var policy = new ApplicationLinks(new JobLifecycle(new LifecycleOptions()), ["bücher.example", "example.org"]);
        Assert.Equal(Destination.Aggregator, policy.Classify("https://xn--bcher-kva.example/job", job));
        Assert.Equal(Destination.Aggregator, policy.Classify(Employer, job, new(job, "jobs.example.org", "/careers/")));
    }

    [Theory]
    [InlineData("", LinkReason.Missing)]
    [InlineData("http://my.jobstreet.com/job/123", LinkReason.RequiresHttps)]
    [InlineData("https://jobleads.com", LinkReason.Excluded)]
    [InlineData(Employer, LinkReason.UnknownDestination)]
    public void NeverSubstituteCanonical(string url, LinkReason reason)
    {
        var row = Row(url);
        row.CanonicalUrl = Platform;
        var result = Policy.Select(job, [(row, "jobstreet")], Now);
        Assert.Null(result.Selected);
        Assert.Equal(reason, Assert.Single(result.Options).Reason);
        Assert.Null(result.Options[0].Url);
    }

    [Fact]
    public void VerificationOutranksDestinationAndNeverTransfers()
    {
        var platform = Row(Platform);
        var employer = Row(Employer);
        var ats = Row(Ats);
        var trust = new EmployerAttribution(job, "jobs.example.org", "/careers/");
        ApplicationOption? Pick() => Policy.Select(job, [(platform, "jobstreet"), (employer, "other"), (ats, "other")], Now, trust).Selected;
        Assert.Equal(Employer, Pick()!.Url);
        employer.LastVerifiedAt = null;
        employer.DiscoveryChannel = "serpapi_google_jobs";
        Assert.Equal(Ats, Pick()!.Url);
        ats.SourceStatus = JobSourceStatus.Expired;
        Assert.Equal(Platform, Pick()!.Url);
        platform.SourceStatus = JobSourceStatus.Closed;
        Assert.False(Pick()!.Verified);
        Assert.Equal(Availability.Candidate, Pick()!.Availability);
        employer.LastSeenAt = Now.AddDays(-3);
        Assert.Null(Pick());
        employer.DiscoveryChannel = null;
        Assert.Null(Pick());
    }

    [Fact]
    public void StableOrderingWithinCategory()
    {
        (JobSourceListing, string)[] rows = [(Row(Platform + "4"), "jobstreet"), (Row(Platform), "jobstreet"),
            (Row("https://jobleads.com"), "other"), (Row(Employer), "other")];
        var result = Policy.Select(job, rows, Now);
        Assert.Equal(Platform, result.Selected!.Url);
        Assert.Equal(result.Selected, Policy.Select(job, rows.Reverse(), Now).Selected);
        rows[1].Item1.LastVerifiedAt = Now.AddDays(-1);
        Assert.Equal(Platform + "4", Policy.Select(job, rows, Now).Selected!.Url);
    }
}
