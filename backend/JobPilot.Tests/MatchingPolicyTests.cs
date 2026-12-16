using JobPilot.Application.Discovery;
using JobPilot.Application.Explorer;
using JobPilot.Application.Matching;
using JobPilot.Domain.Jobs;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Infrastructure.Matching;
using Xunit;

namespace JobPilot.Tests;

public class MatchingPolicyTests
{
    public static readonly Preferences Profile = new(["developer"], [], ["c#", "javascript"], ["my||ipoh"],
        ["hybrid"], ["fulltime"], 3000, 5000, "MYR", "Monthly", 3);
    public static readonly JobItem Job = new(Guid.NewGuid(), "Developer", "Example", "Ipoh", JobEmploymentType.FullTime,
        JobWorkArrangement.Hybrid, new(4000, 6000, "MYR", JobSalaryPeriod.Monthly, SalaryQuality.Reliable, null, []),
        Availability.Active, null, DateTime.UtcNow, null, [], true, new(true, false, ApplicationStatus.NotApplied, false));
    public static readonly Candidate C = new(Job, "C# TypeScript Docker requires 2 years of experience", null);
    private static Assessment Score(Candidate c, Preferences? p = null) => Policy.Evaluate(p ?? Profile, c, new());

    [Fact]
    public void CurrentEligibility()
    {
        foreach (var state in Enum.GetValues<Availability>())
            Assert.Equal(state is Availability.Active or Availability.Candidate, Policy.Eligible(Profile, Job with { Availability = state }));
        Assert.False(Policy.Eligible(Profile, Job with { HasEligibleApplicationUrl = false }));
        Assert.False(Policy.Eligible(Profile, Job with { Personal = new(false, true, ApplicationStatus.NotApplied, false) }));
        Assert.False(Policy.Eligible(Profile, Job with { Personal = new(true, false, ApplicationStatus.Applied, true) }));
        Assert.True(Policy.Eligible(Profile, Job with { Personal = new(true, false, ApplicationStatus.NotApplied, true) }));
        Assert.False(Policy.Eligible(Profile with { Excluded = ["developer"] }, Job));
    }

    [Theory]
    [InlineData("c#")]
    [InlineData("c++")]
    [InlineData(".net")]
    [InlineData("asp.net core")]
    [InlineData("node.js")]
    public void TechnicalWords(string word)
    {
        Assert.True(Policy.Contains("lead " + word + " engineer", word));
        Assert.False(Policy.Contains("a" + word + "s", word));
        Assert.False(Policy.Contains("c# c++", "c"));
    }

    [Fact]
    public void DimensionsAndHybrid()
    {
        var a = Score(C);
        Assert.Equal(new double?[] { 100, 50, 100, 100, 100, 100, 100 }, a.Breakdown.Select(d => d.Score));
        Assert.Equal(85, a.MatchScore);
        Assert.Equal(1, a.EvidenceCoverage);
        Assert.Equal("c#", Assert.Single(a.Evidence.MatchedSkills));
        Assert.Equal("typescript", Assert.Single(a.Evidence.RelatedSkills));
        Assert.Equal("docker", Assert.Single(a.Evidence.MissingSkills));
        var hybrid = Policy.Evaluate(Profile, C, new(), a.Evidence with { RoleMatch = 50, SkillMatch = 100 });
        Assert.Equal(70, hybrid.Breakdown[0].Score);
        Assert.Equal(80, hybrid.Breakdown[1].Score);
        Assert.Equal(86.5, hybrid.MatchScore);
        Assert.Equal("Hybrid", hybrid.AnalysisMode);
        Assert.Null(Score(C, Profile with { Years = null }).Breakdown[6].Score);
        Assert.Equal(0, Score(C, Profile with { Years = 1 }).Breakdown[6].Score);
        Assert.Equal(0, Score(C, Profile with { Work = ["remote"] }).Breakdown[4].Score);
        Assert.Equal(0, Score(C, Profile with { Employment = ["contract"] }).Breakdown[5].Score);
        Assert.Null(Score(C with { Description = null }).Breakdown[1].Score);
        Assert.Null(Score(C with { Job = Job with { Location = null } }).Breakdown[3].Score);
    }

    [Fact]
    public void PayBoundsAndQuality()
    {
        double? Pay(JobPay pay)
        {
            var job = Job with { Salary = pay };
            Assert.True(Policy.Eligible(Profile, job));
            return Score(C with { Job = job }).Breakdown[2].Score;
        }
        var s = Job.Salary;
        foreach (var q in Enum.GetValues<SalaryQuality>().Where(q => q != SalaryQuality.Reliable))
            Assert.Null(Pay(s with { Quality = q }));
        Assert.Null(Pay(s with { Currency = "USD" }));
        Assert.Null(Pay(s with { Period = JobSalaryPeriod.Hourly }));
        Assert.Null(Pay(s with { Period = JobSalaryPeriod.Annual }));
        Assert.Equal(100, Pay(s with { Maximum = null }));
        Assert.Equal(0, Pay(s with { Minimum = null, Maximum = 2500 }));
        Assert.Null(Pay(s with { Minimum = null, Maximum = 6000 }));
        Assert.Null(Pay(s with { Minimum = 2000, Maximum = null }));
    }

    [Fact]
    public void UnknownsCoverageRankingGradesAndConfiguration()
    {
        var p = Profile with { Skills = [], Locations = [], Work = [], Employment = [], Minimum = null, Maximum = null, Years = null };
        var a = Score(C, p);
        Assert.Equal(.25, a.EvidenceCoverage);
        Assert.Equal(62.5, a.RankingScore);
        Assert.True(a.EvidenceCoverage < new MatchingOptions().MinimumCoverage);
        Assert.Equal("NotApplicable", a.Breakdown[1].State);
        Assert.Equal("Unknown", a.Breakdown[6].State);
        Assert.Null(Score(C, p with { Roles = [] }).MatchScore);
        Assert.Equal(new[] { "Low", "Partial", "Good", "Strong", "Excellent", "Excellent" },
            new double[] { 49.99, 50, 65, 80, 90, 100 }.Select(x => Policy.Grade(x)));
        Assert.True(new MatchingOptions().Valid());
        Assert.False(new MatchingOptions { Weights = [100] }.Valid());
        Assert.False(new MatchingOptions { MinimumCoverage = 1.1 }.Valid());
        Assert.False(new MatchingOptions { MaxRetry = 2 }.Valid());
        Assert.False(new MatchingOptions { Endpoint = "https://unsafe.invalid/" }.Valid());
    }

    [Fact]
    public void FingerprintsSeparateSemanticAndNumericInputs()
    {
        var input = SemanticInput.Prepare(Profile, C)!;
        var changed = C with { Job = Job with { Salary = Job.Salary with { Minimum = 1 } } };
        Assert.NotEqual(changed.Fingerprint, C.Fingerprint);
        Assert.Equal(input.Key(new()), SemanticInput.Prepare(Profile, changed)!.Key(new()));
        Assert.NotEqual(input.Key(new()), input.Key(new() { Prompt = "next" }));
        Assert.NotEqual(input.Key(new()), input.Key(new() { Model = "next" }));
        Assert.NotEqual(input.Key(new()), input.Key(new() { Schema = "next" }));
        Assert.NotEqual(new MatchingOptions().Version, new MatchingOptions { Algorithm = "next" }.Version);
        Assert.NotEqual(C.Fingerprint, (C with { Description = "changed" }).Fingerprint);
        Assert.NotEqual(Policy.Hash(Profile), Policy.Hash(Profile with { Skills = [] }));
    }
}
