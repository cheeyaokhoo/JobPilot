using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobPilot.Application.Discovery;
using JobPilot.Application.Explorer;
using JobPilot.Domain.Jobs;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Domain.SearchProfiles;

namespace JobPilot.Application.Matching;

public sealed class MatchingOptions
{
    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = "https://api.deepseek.com/chat/completions";
    public string Model { get; set; } = "deepseek-flash";
    public string Algorithm { get; set; } = "rules-2";
    public string Prompt { get; set; } = "semantic-3";
    public string Schema { get; set; } = "analysis-2";
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxOutputTokens { get; set; } = 3000;
    public int Shortlist { get; set; } = 40;
    public int Target { get; set; } = 20;
    public int BatchSize { get; set; } = 5;
    public int Concurrency { get; set; } = 2;
    public int MaxRetry { get; set; } = 1;
    public int CacheDays { get; set; } = 7;
    public int CooldownMinutes { get; set; } = 30;
    public int DailyPerUser { get; set; } = 40;
    public int DailyGlobal { get; set; } = 400;
    public int DailyRequests { get; set; } = 80;
    public int Capacity { get; set; } = 10;
    public double MinimumCoverage { get; set; } = .5;
    public int[]? Weights { get; set; }
    public int[] EffectiveWeights => Weights ?? [25, 30, 15, 10, 10, 5, 5];
    public bool Valid() => EffectiveWeights.Length == 7 && EffectiveWeights.All(w => w is >= 0 and <= 100)
        && EffectiveWeights.Sum() == 100 && MinimumCoverage is >= 0 and <= 1
        && Shortlist is > 0 and <= 200 && Target is > 0 and <= 100 && BatchSize is > 0 and <= 10
        && Concurrency is 1 or 2 && MaxRetry is 0 or 1 && Capacity is > 0 and <= 100
        && CacheDays is > 0 and <= 365 && CooldownMinutes is >= 0 and <= 1440
        && DailyPerUser is >= 0 and <= 10000 && DailyGlobal is >= 0 and <= 100000
        && DailyRequests is >= 0 and <= 100000 && TimeoutSeconds is > 0 and <= 180
        && MaxOutputTokens is >= 256 and <= 8192
        && Endpoint is "https://api.deepseek.com/chat/completions" or "https://api.deepseek.com/v1/chat/completions"
        && new[] { Model, Algorithm, Prompt, Schema }.All(x => x != null && Regex.IsMatch(x, @"\A[\w.-]{1,80}\z"));
    public string Version => Policy.Hash(new { Revision = 2, CareerPolicy.Version, Algorithm, EffectiveWeights, MinimumCoverage, CacheDays });
}

public sealed record Preferences(string[] Roles, string[] Excluded, string[] Skills, string[] Locations,
    string[] Work, string[] Employment, decimal? Minimum, decimal? Maximum, string Currency, string Period, decimal? Years)
{
    public static Preferences From(SearchProfile p)
    {
        static string[] Sorted(IEnumerable<string> values) => values.Select(Policy.Normalize)
            .Distinct().Order(StringComparer.Ordinal).ToArray();
        string[] Keywords(KeywordType type) => Sorted(p.Keywords.Where(k => k.Type == type).Select(k => k.Keyword));
        return new(Keywords(KeywordType.Include), Keywords(KeywordType.Exclude), Sorted(p.Skills.Select(s => s.SkillName)),
            Sorted(p.Locations.Select(l => $"{l.CountryCode}|{l.State}|{l.City}")),
            Sorted(p.WorkArrangements.Select(w => w.Type.ToString())), Sorted(p.EmploymentTypes.Select(e => e.Type.ToString())),
            p.MinimumSalary, p.MaximumSalary, p.SalaryCurrency, p.SalaryPeriod.ToString(), p.YearsOfExperience);
    }
}

public sealed record Candidate(JobItem Job, string? Description, string? Experience)
{
    public string Fingerprint => Policy.Hash(new
    {
        Job.Title,
        Description,
        Experience,
        Job.Location,
        Job.EmploymentType,
        Job.WorkArrangement,
        Job.Salary.Minimum,
        Job.Salary.Maximum,
        Job.Salary.Quality,
        Job.Salary.Period,
        Job.Salary.Currency
    });
}

public sealed record Analysis(double? RoleMatch, double? SkillMatch, double? ExperienceMatch, string[] MatchedSkills,
    string[] RelatedSkills, string[] MissingSkills, string[] UnknownRequirements, string[] Strengths,
    string[] Concerns, string Summary);
public sealed record Dimension(string Name, int Weight, double? Rule, double? Ai, double? Score, string State);
public sealed record Assessment(double? MatchScore, double? RankingScore, double EvidenceCoverage, string? MatchGrade,
    string AnalysisMode, Dimension[] Breakdown, Analysis Evidence);

public static class Policy
{
    public static string Hash(object input) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
    public static string Normalize(string s) => Regex.Replace(s.Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant(), @"\s+", " ");
    public static bool Contains(string normalized, string word) => word.Length > 0 &&
        Regex.IsMatch(normalized, @"(?<![\p{L}\p{N}_#+])" + Regex.Escape(word) + @"(?![\p{L}\p{N}_#+])",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static bool Eligible(Preferences p, JobItem j) =>
        j.Availability is Availability.Active or Availability.Candidate && j.HasEligibleApplicationUrl &&
        !j.Personal.IsIgnored && (!j.Personal.HasApplication || j.Personal.ApplicationStatus == ApplicationStatus.NotApplied) &&
        !p.Excluded.Any(k => Contains(Normalize(j.Title), k));

    public static string? Grade(double? n) => n switch
    { null => null, >= 90 => "Excellent", >= 80 => "Strong", >= 65 => "Good", >= 50 => "Partial", _ => "Low" };

    private static double? Pay(Preferences p, JobPay s)
    {
        if (s.Quality != SalaryQuality.Reliable || p.Currency != s.Currency || p.Period != s.Period?.ToString()) return null;
        bool Inside(decimal? n) => n.HasValue && !(n < p.Minimum || n > p.Maximum);
        if (Inside(s.Minimum) || Inside(s.Maximum)) return 100;
        if (s.Maximum < p.Minimum || s.Minimum > p.Maximum) return 0;
        return s.Minimum != null && s.Maximum != null ? 100 : null;
    }

    public static int? RequiredYears(Candidate c)
    {
        var text = Normalize($"{c.Experience} {c.Description}");
        if (Regex.IsMatch(text, @"(?:\d\s*(?:to|[-–—])|up to|less than)\s*\d+\+?\s+years?")) return null;
        var found = Regex.Matches(text,
            @"(?<![\d.\-])(\d{1,2})\+?\s+years?(?:'| of)? (?:relevant |professional |work )?experience\b")
            .Select(m => int.Parse(m.Groups[1].Value)).Distinct().ToArray();
        return found.Length == 1 && found[0] <= 60 ? found[0] : null;
    }

    public static Assessment Evaluate(Preferences p, Candidate c, MatchingOptions options, Analysis? semantic = null)
    {
        var career = CareerPolicy.Classify(p, c);
        var j = c.Job;
        var title = Normalize(j.Title);
        var text = title + " " + Normalize(c.Description ?? "");
        var evidence = SkillEvidence.Extract(p, c);
        var exact = evidence.Where(x => x.Alignment is Alignment.Explicit or Alignment.Equivalent).Select(x => x.Term).ToArray();
        var related = evidence.Where(x => x.Alignment == Alignment.Related).Select(x => x.Term).ToArray();
        var missing = evidence.Where(x => x.Alignment == Alignment.Unevidenced).Select(x => x.Term).ToArray();
        var years = RequiredYears(c);
        var weights = options.EffectiveWeights;
        var dimensions = new List<Dimension>();
        void Add(string name, bool applicable, double? rule, double? ai = null)
        {
            if (!applicable) rule = ai = null;
            double? value = rule.HasValue && ai.HasValue ? .4 * rule + .6 * ai : rule ?? ai;
            dimensions.Add(new(name, weights[dimensions.Count], rule, ai, value,
                !applicable ? "NotApplicable" : value == null ? "Unknown" : "Known"));
        }
        Add("Role", p.Roles.Length > 0, career == CareerRelevance.Relevant || p.Roles.Any(k => Contains(title, k)) ? 100 :
            p.Roles.Any(k => Contains(text, k)) ? 60 : 0, semantic?.RoleMatch);
        Add("Skill", p.Skills.Length > 0, evidence.Length == 0 ? null :
            100 * evidence.Sum(x => x.Weight * x.Credit) / evidence.Sum(x => x.Weight), semantic?.SkillMatch);
        Add("Salary", p.Minimum != null || p.Maximum != null, Pay(p, j.Salary));
        var location = Normalize(j.Location ?? "");
        Add("Location", p.Locations.Length > 0, p.Locations.Any(l =>
        {
            var parts = l.Split('|');
            return Contains(location, parts[2].Length > 0 ? parts[2] : parts[1]);
        }) ? 100 : null);
        Add("Work", p.Work.Length > 0, j.WorkArrangement == JobWorkArrangement.Unknown ? null :
            p.Work.Contains(Normalize(j.WorkArrangement.ToString())) ? 100 : 0);
        Add("Employment", p.Employment.Length > 0, j.EmploymentType == null ? null :
            p.Employment.Contains(Normalize(j.EmploymentType.Value.ToString())) ? 100 : 0);
        Add("Experience", true, years == null || p.Years == null ? null : p.Years >= years ? 100 : 0);

        var available = dimensions.Where(d => d.Score.HasValue).Sum(d => d.Weight);
        var coverage = available / 100d;
        if (career == CareerRelevance.Uncertain && semantic != null) career = CareerPolicy.Classify(p, c, semantic);
        double? score = available == 0 || career != CareerRelevance.Relevant ? null :
            dimensions.Sum(d => d.Weight * d.Score.GetValueOrDefault()) / available;
        var hybrid = dimensions.Any(x => x.Ai.HasValue);
        var analysis = hybrid ? semantic! : new Analysis(null, null, null, exact, related, missing,
            evidence.Length == 0 ? ["Skill requirements unclear"] : [],
            exact.Length > 0 ? ["Explicit skill overlap"] : [],
            missing.Length > 0 ? ["Some requirements are not evidenced by this profile"] : [], "Rule-based comparison");
        return new(score, score * (.5 + .5 * coverage), coverage, Grade(score), hybrid ? "Hybrid" : "RuleOnly",
            dimensions.ToArray(), analysis);
    }
}
