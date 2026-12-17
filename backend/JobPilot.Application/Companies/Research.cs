using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace JobPilot.Application.Companies;

public record RunView(Guid Id, string State, DateTime StartedAt, DateTime? FinishedAt, string? Failure,
    bool CanCancel, int Searches, int Fetches, int Analyses);
public record CompanyView(Guid Id, string Name, string Status, DateTime? PublishedAt, DateTime? ExpiresAt,
    DateTime? RetryAt, Report? Report, Evidence[] Sources, RunView? LatestRun, bool Enabled,
    string IdentityStatus, string? UnavailableReason);
public record Evidence(string Id, string Url, string Title, string Category, string Method,
    DateTime ObservedAt, string? Date, string Text);
public record Claim(string Topic, string Kind, string Text, string EvidenceId, string Quote);
public record Report(int Version, string Company, Claim[] Claims, string[] Limitations);

public static partial class Research
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true, MaxDepth = 12
    };

    public static string[] Topics => ["Overview", "EmployeeExperience", "PositiveFeedback", "Concerns", "Management",
        "Benefits", "WorkLife", "Development", "Security", "Interview", "Technology", "News", "Workplace"];

    [GeneratedRegex(@"(?i)://|www\.|[\w-]+\.[a-z]{2,}\b|@|[<>]|\d(?:[ -]?\d){8}|ignore (all |the )?(previous|prior)|system prompt|javascript:|data:|file:")]
    private static partial Regex Unsafe();

    public static bool Safe(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max &&
        !value.Any(char.IsControl) && !Unsafe().IsMatch(value);

    public static Report Validate(string json, string name, Evidence[] packet)
    {
        var report = JsonSerializer.Deserialize<Report>(json, Json);
        if (report is not { Version: 1, Claims.Length: <= 20, Limitations.Length: <= 6 } || report.Company != name ||
            report.Limitations.Any(x => !Safe(x, 240))) throw new InvalidDataException();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (claim, i) in report.Claims.Select((x, i) => (x, i)))
        {
            if (claim == null || !Topics.Contains(claim.Topic) || !Safe(claim.Text, 400) || !Safe(claim.Quote, 240) ||
                claim.Quote.Trim().Length < 12 || !seen.Add(claim.Text.Trim()) ||
                packet.SingleOrDefault(x => x.Id == claim.EvidenceId) is not { } source ||
                !source.Text.Contains(claim.Quote, StringComparison.Ordinal) ||
                claim.Kind is not ("VerifiedFact" or "ReportedClaim" or "EmployeeOpinion" or "CandidateOpinion" or "AIInterpretation"))
                throw new InvalidDataException();

            var kind = source.Category switch
            {
                "Employee" when claim.Kind != "CandidateOpinion" && claim.Topic != "Interview" => "EmployeeOpinion",
                "Candidate" when claim.Kind != "EmployeeOpinion" && claim.Topic == "Interview" => "CandidateOpinion",
                "Employee" or "Candidate" => throw new InvalidDataException(),
                _ when claim.Kind is "EmployeeOpinion" or "CandidateOpinion" => throw new InvalidDataException(),
                _ when claim.Kind == "AIInterpretation" => "AIInterpretation",
                // Identity binding and exact excerpt required even for approved primary pages.
                "Official" when source.Method == "Fetch" && claim.Kind == "VerifiedFact" && claim.Text == claim.Quote
                    && claim.Topic == "Overview" && claim.Text.Contains(name, StringComparison.Ordinal) => "VerifiedFact",
                _ => "ReportedClaim"
            };
            report.Claims[i] = claim with { Kind = kind };
        }
        return report with { Limitations = [.. report.Limitations, "Coverage is limited to permitted sources. Individual opinions are not representative."] };
    }
}
