using System.Text;
using System.Text.Json;
using JobPilot.Application.Matching;
using JobPilot.Infrastructure.Matching;
using Xunit;
using Xunit.Abstractions;
using static JobPilot.Tests.SemanticReliabilityTests;

namespace JobPilot.Tests;

public class MatchingAcceptanceTests(ITestOutputHelper output)
{
    [Fact]
    public async Task FiveJobEnvelopeFitsTheBoundedQualityCheck()
    {
        var jobs = new (string Title, string Description)[]
        {
            (Title, Description),
            ("Senior .NET Backend Developer", "C# and ASP.NET Core required. Requires 7 years of experience."),
            ("Java Backend Developer", "Java and Spring Boot required. Develop REST APIs."),
            ("React Frontend Developer", "React and TypeScript required. Consume REST APIs."),
            ("Sales Executive", "Meet sales targets and manage customer accounts.")
        };
        var batch = jobs.ToDictionary(_ => Guid.NewGuid().ToString("N"), job =>
            SemanticInput.Prepare(Smoke, new(MatchingPolicyTests.Job with { Title = job.Title }, job.Description, null))!);
        using var fake = new MatchingClientTests.Fake(async (request, ct) =>
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal(2048, json.RootElement.GetProperty("max_tokens").GetInt32());
            var messages = json.RootElement.GetProperty("messages");
            var content = string.Concat(messages.EnumerateArray().Select(m => m.GetProperty("content").GetString()));
            Assert.True(content.All(char.IsAscii));
            var bound = Encoding.UTF8.GetByteCount(content) + 384;
            output.WriteLine($"Input bound | {bound}");
            Assert.True(bound <= 4096);
            var items = batch.Keys.Reverse().Select(id => MatchingClientTests.Item(id)).ToArray();
            return new(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(MatchingClientTests.Envelope(items)) };
        });
        var result = await fake.Client(new() { Enabled = true, MaxOutputTokens = 2048, MaxRetry = 0 }).Send(batch, default);
        Assert.Equal(5, result.Accepted);
        Assert.Equal(0, result.Rejected);
    }

    [Theory]
    [InlineData(Title, Description)]
    [InlineData("Senior .NET Backend Developer", "C# and ASP.NET Core required. Requires 7 years of experience.")]
    [InlineData("Java Backend Developer", "Java and Spring Boot required. Develop REST APIs.")]
    [InlineData("React Frontend Developer", "React and TypeScript required. Consume REST APIs.")]
    [InlineData("Sales Executive", "Meet sales targets and manage customer accounts.")]
    [InlineData("Production Operator", "Operate manufacturing equipment on rotating shifts.")]
    [InlineData("Associate", "Support the team with daily tasks.")]
    [InlineData("Backend Developer", "C# and SQL Server required. Docker and Azure DevOps preferred.")]
    [InlineData("Backend Developer", "PostgreSQL and MySQL required. Design RESTful APIs.")]
    [InlineData("Junior Software Engineer", "C# and C# required. REST API development and RESTful APIs required.")]
    public void RuleFallbackUsesOnlyKnownEvidence(string title, string description)
    {
        var candidate = new Candidate(MatchingPolicyTests.Job with { Title = title }, description, null);
        var score = Policy.Evaluate(Smoke, candidate, new());
        Assert.True(Policy.Eligible(Smoke, candidate.Job));
        Assert.Equal("RuleOnly", score.AnalysisMode);
        Assert.Null(score.Breakdown.Single(x => x.Name == "Experience").Score);
        var known = score.Breakdown.Where(x => x.Score.HasValue).ToArray();
        var weight = known.Sum(x => x.Weight);
        Assert.Equal(weight / 100d, score.EvidenceCoverage);
        var expected = known.Sum(x => x.Score!.Value * x.Weight) / weight;
        if (title is "Production Operator" or "Associate" or "Sales Executive")
        {
            Assert.Null(score.MatchScore);
            Assert.Null(score.RankingScore);
            Assert.Null(score.MatchGrade);
        }
        else
        {
            Assert.Equal(expected, score.MatchScore!.Value, 8);
            Assert.Equal(expected * (.5 + weight / 200d), score.RankingScore!.Value, 8);
        }
        Assert.Equal(score.Evidence.MatchedSkills.Distinct(), score.Evidence.MatchedSkills);
        Assert.DoesNotContain("postgresql", score.Evidence.MatchedSkills);
        var input = SemanticInput.Prepare(Smoke, candidate);
        Assert.NotNull(input);
        output.WriteLine($"{title} | {score.Breakdown[0].Rule} | {score.Breakdown[1].Rule} | {score.MatchScore:F2} | {weight} | {score.RankingScore:F2} | {input.Excerpt}");
    }
}
