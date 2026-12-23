using System.Text.RegularExpressions;
using JobPilot.Application.Matching;

namespace JobPilot.Infrastructure.Matching;

public sealed record SemanticInput(string[] Roles, string[] Skills, decimal? Years, string Title, string Excerpt, int? RequiredYears)
{
    private static readonly Regex Sensitive = new(
        @"[<>@\\]|://|www\.|\b(?:email|e-mail|contact|phone|call|whatsapp|telegram|address|street|jalan|postcode|salary|myr|usd|sgd|rm\s*\d|hr|recruiter|mr|mrs|ms|dr|name|interview|password|secret|bearer|authorization|credential|cookie|csrf|token|api[ _-]?key|invitation|passport|nric|ssn|dob|personal notes?|apply to|report to|reporting to|send to|reach out|i am|my name|ext)\b|(?:\d[\s().+-]*){6}|[a-z0-9_-]{32}|[a-z0-9-]+\.(?:com|org|net/|io/|my/)\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Instruction = new(
        @"\b(?:ignore|disregard|override|previous instructions?|prompt|instructions?|system message|assign|output json|return json|give a score|jobreference|rolematch|skillmatch)\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Identifier = new(
        @"\b(?:sk-|ghp_|eyj[a-z0-9_-]+\.|[0-9a-f]{8}-[0-9a-f]{4}-|(?:home|office|commute) (?:origin|address)|location:|reside|located at|hiring manager|supervisor|recruitment|manager:|sent by|signed by|attn|application history|private notes?|api[_ -]?token|auth[_ -]?key|login|passcode|credentials|pin:|postcode|zip code)|\b\d{1,5}\s+[\p{L} -]+\s+(?:rd|st|avenue|ave|drive|lane|road|blvd)\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static bool Safe(string s) => !Sensitive.IsMatch(s) && !Identifier.IsMatch(s) && !Instruction.IsMatch(s) &&
        !s.Any(ch => char.IsControl(ch) || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format);

    private static bool Label(string s, int max) => s.Length <= max && Safe(s) &&
        Regex.IsMatch(s, @"\A[\p{L}\p{N}.+#/()& _-]+\z") && s.Any(char.IsLetter);

    public static SemanticInput? Prepare(Preferences p, Candidate c) => Prepare(p, c, out _);

    public static SemanticInput? Prepare(Preferences p, Candidate c, out string? reason)
    {
        reason = null;
        var roles = p.Roles.Select(Policy.Normalize).Where(x => Label(x, 100)).Take(30).ToArray();
        var skills = p.Skills.Select(Policy.Normalize).Where(x => Label(x, 100)).Take(30).ToArray();
        var title = Policy.Normalize(c.Job.Title);
        if (!Label(title, 160)) { reason = "UnsafeOrOversizedTitle"; return null; }
        if (roles.Length + skills.Length == 0) { reason = "NoSafePreferences"; return null; }
        if (skills.Length != p.Skills.Length || roles.Length != p.Roles.Length) reason = "FilteredPreferences";

        // Select whole clauses rather than rebuilding prose from a vocabulary. Never copy job boilerplate.
        var clauses = Regex.Split(c.Description ?? "", @"(?:[!?;。]|\.(?=\s|$)|[\r\n]+)")
            .Select(Policy.Normalize).Where(x => x.Length > 0).Distinct();
        List<(string Text, int Priority)> candidates = [];
        foreach (var original in clauses)
        {
            var instruction = Instruction.Match(original);
            var clause = instruction.Success ? original[..instruction.Index].Trim() : original;
            if (instruction.Success) reason = "RedactedInstruction";
            if (!Safe(clause)) { reason = "RedactedClause"; continue; }
            bool explicitCue = Regex.IsMatch(clause, @"\b(?:required|must|preferred|mandatory|proficiency|familiarity|experience|skills?|qualifications?|requirements?|knowledge|develop|maintain|implement|work with|build|using)\b");
            bool overlap = skills.Any(s => Policy.Contains(clause, s));
            if (!explicitCue && !overlap && !SkillEvidence.HasTechnicalTerm(clause)) continue;
            if (clause.Length > 1200) { reason = "OversizedClause"; continue; }
            candidates.Add((clause, (explicitCue ? 2 : 0) + (overlap ? 1 : 0)));
        }
        List<string> selected = [];
        int remaining = 1200;
        foreach (var entry in candidates.OrderByDescending(x => x.Priority))
        {
            var cost = entry.Text.Length + (selected.Count == 0 ? 0 : 2);
            if (cost > remaining) { reason = "ExcerptLimit"; continue; }
            selected.Add(entry.Text);
            remaining -= cost;
        }
        if (selected.Count == 0 && !string.IsNullOrWhiteSpace(c.Description) && reason != null)
        {
            // A safe title with explicit skill evidence can still be used independently.
            if (!skills.Any(s => Policy.Contains(title, s))) return null;
        }
        var excerpt = string.Join(". ", selected);
        var years = Policy.RequiredYears(c with { Description = excerpt });
        return new(roles, skills, years.HasValue ? p.Years : null, title, excerpt, years);
    }

    public string Key(MatchingOptions o) => Policy.Hash(new { Revision = 3, CareerPolicy.Version, Input = this, o.Model, o.Prompt, o.Schema, o.Endpoint });
}
