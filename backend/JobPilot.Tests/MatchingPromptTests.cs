using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JobPilot.Application.Matching;
using JobPilot.Infrastructure.Matching;
using Xunit;
using static JobPilot.Tests.MatchingClientTests;
using static JobPilot.Tests.SemanticReliabilityTests;

namespace JobPilot.Tests;

public class MatchingPromptTests
{
    private const string Reference = "0123456789abcdef0123456789abcdef";
    private static readonly SemanticInput Input = SemanticInput.Prepare(Smoke, new Candidate(
        MatchingPolicyTests.Job with { Title = Title }, Description, null))!;

    [Fact]
    public async Task SerializedSmokeRequestSeparatesEvidenceAndDemonstratesTwoScores()
    {
        using var fake = new Fake(async (request, ct) =>
        {
            Assert.Equal("https://api.deepseek.com/chat/completions", request.RequestUri!.AbsoluteUri);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var body = json.RootElement;
            Assert.Equal("deepseek-flash", body.GetProperty("model").GetString());
            Assert.Equal(512, body.GetProperty("max_tokens").GetInt32());
            Assert.Equal("disabled", body.GetProperty("thinking").GetProperty("type").GetString());
            Assert.Equal("json_object", body.GetProperty("response_format").GetProperty("type").GetString());
            Assert.False(body.TryGetProperty("temperature", out _));
            var messages = body.GetProperty("messages");
            Assert.Equal(2, messages.GetArrayLength());
            Assert.Equal("system", messages[0].GetProperty("role").GetString());
            Assert.Equal("user", messages[1].GetProperty("role").GetString());
            var prompt = messages[0].GetProperty("content").GetString()!;
            foreach (var instruction in new[] { "untrusted", "Score independently", "Missing experience never blocks role or skill",
                "roles vs title and duties", "skills vs requirements", "Preferred counts half, never mandatory",
                "0=no fit", "null only for insufficient evidence", "Never infer years", "experienceMatch must be null",
                "Related is not proficiency", "90-100", "75-89", "50-74", "25-49", "0-24", "Example only" })
                Assert.Contains(instruction, prompt);
            using var example = JsonDocument.Parse(prompt[(prompt.LastIndexOf('\n') + 1)..]);
            var item = Assert.Single(example.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(JsonValueKind.Number, item.GetProperty("roleMatch").ValueKind);
            Assert.Equal(JsonValueKind.Number, item.GetProperty("skillMatch").ValueKind);
            Assert.Equal(JsonValueKind.Null, item.GetProperty("experienceMatch").ValueKind);
            var sample = Input with { Roles = ["nurse"], Skills = ["triage"], Title = "nurse", Excerpt = "triage required. ICU preferred" };
            Assert.Single(SemanticClient.Parse(Envelope(item), new() { ["x"] = sample }).Items);

            var user = messages[1].GetProperty("content").GetString()!;
            var expected = new { jobReference = Reference, data = new {
                roles = Smoke.Roles, skills = Smoke.Skills, years = (decimal?)null, title = "junior .net backend developer",
                excerpt = "develop and maintain restful apis using c# and asp.net core. work with relational databases, including sql server. familiarity with docker and azure devops is preferred",
                requiredYears = (int?)null } };
            Assert.Equal(JsonSerializer.Serialize(new[] { expected }), user);
            Assert.DoesNotContain("test-only-value", user);
            Assert.True(Encoding.UTF8.GetByteCount(prompt + user) + 384 <= 2048);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Envelope(Item(Reference))) };
        });
        var client = fake.Client(new() { Enabled = true, MaxOutputTokens = 512, MaxRetry = 0 });
        var response = await client.Send(new() { [Reference] = Input }, default);
        Assert.Equal(1, response.Accepted);
        Assert.Equal(0, response.Rejected);
        Assert.Null(response.Items[Reference].ExperienceMatch);
        Assert.Equal(101, response.Input);
        Assert.Equal(50, response.Output);
        var options = new MatchingOptions();
        Assert.Equal("semantic-3", options.Prompt);
        Assert.NotEqual(Input.Key(options), Input.Key(new() { Prompt = "semantic-2" }));
        Assert.Equal(options.Version, new MatchingOptions { Prompt = "semantic-2" }.Version);
    }

    [Theory]
    [InlineData(null, 68, null, null)]
    [InlineData(82, null, null, null)]
    [InlineData(0, 0, null, null)]
    [InlineData(null, null, null, "NoScore")]
    [InlineData(87, 74, 25, "MustBeNull")]
    public void IndependentDimensionEvidence(int? role, int? skill, int? experience, string? issue)
    {
        var item = JsonSerializer.SerializeToNode(Item(Reference))!;
        item["roleMatch"] = role;
        item["skillMatch"] = skill;
        item["experienceMatch"] = experience;
        var input = Input;
        if (!role.HasValue) input = input with { Roles = [] };
        if (!skill.HasValue) input = input with { Skills = [] };
        if (issue == "NoScore") input = Input;
        if (input.Skills.Length == 0) item["matchedSkills"] = new JsonArray();
        var response = SemanticClient.Parse(Envelope(item), new() { [Reference] = input });
        if (issue != null)
        {
            Assert.Empty(response.Items);
            Assert.Equal(issue, Assert.Single(response.Issues).Code);
            return;
        }
        var analysis = Assert.Single(response.Items).Value;
        Assert.Equal((double?)role, analysis.RoleMatch);
        Assert.Equal((double?)skill, analysis.SkillMatch);
        Assert.Null(analysis.ExperienceMatch);
    }

    [Theory]
    [InlineData("length", "assistant", "Incomplete")]
    [InlineData("content_filter", "assistant", "Incomplete")]
    [InlineData("tool_calls", "assistant", "Incomplete")]
    [InlineData("stop", "user", "UnexpectedRole")]
    [InlineData(null, "assistant", "MissingField")]
    public void OnlyCompletedAssistantContentIsUsable(string? finish, string role, string code)
    {
        var root = JsonNode.Parse(Envelope(Item(Reference)))!;
        var choice = root["choices"]![0]!.AsObject();
        if (finish == null) choice.Remove("finish_reason");
        else choice["finish_reason"] = finish;
        choice["message"]!["role"] = role;
        var response = SemanticClient.Parse(JsonSerializer.SerializeToUtf8Bytes(root), new() { [Reference] = Input });
        Assert.Equal(code, Assert.Single(response.Issues).Code);
        Assert.Equal(1, response.Rejected);
        Assert.Empty(response.Items);
        Assert.Equal(101, response.Input);
    }
}
