using System.Text.RegularExpressions;

namespace JobPilot.Application.Matching;

public enum Importance { Unspecified, Preferred, Required }
public enum Alignment { Explicit, Equivalent, Related, Unevidenced }
public sealed record Requirement(string Term, Importance Importance, Alignment Alignment)
{
    public double Weight => Importance == Importance.Preferred ? .5 : 1;
    public double Credit => Alignment switch { Alignment.Related => .5, Alignment.Unevidenced => 0, _ => 1 };
}

public static class SkillEvidence
{
    // Extraction hints only. Arbitrary explicit skills participate independently of this list.
    private static readonly string[] Known = ["c#", "c++", "f#", "asp.net core", ".net", "node.js", "javascript",
        "typescript", "react", "angular", "docker", "kubernetes", "sql", "sql server", "postgresql", "python",
        "java", "azure", "azure devops", "aws", "ci/cd", "oauth 2.0", "relational databases", "rest api"];

    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["c sharp"] = "c#",
        ["nodejs"] = "node.js",
        ["dotnet"] = ".net",
        ["js"] = "javascript",
        ["rest apis"] = "rest api",
        ["restful api"] = "rest api",
        ["restful apis"] = "rest api",
        ["rest api development"] = "rest api",
        ["relational database"] = "relational databases"
    };

    private static string Canonical(string term) => Aliases.GetValueOrDefault(term, term);

    private static readonly Regex Technical = new(@"(?<![\p{L}\p{N}_#+])(?:" +
        string.Join('|', Known.Concat(Aliases.Keys).Select(Regex.Escape)) + @")(?![\p{L}\p{N}_#+])");
    public static bool HasTechnicalTerm(string normalized) => Technical.IsMatch(normalized);

    private static bool Related(string skill, string requirement) => (skill, requirement) switch
    {
        ("typescript", "javascript") or ("javascript", "typescript") => true,
        ("asp.net core", ".net") or (".net", "asp.net core") => true,
        ("sql server", "postgresql") or ("postgresql", "sql server") => true,
        ("sql server" or "postgresql", "sql" or "relational databases") => true,
        _ => false
    };

    public static bool Supports(string skill, string term) =>
        Canonical(skill) == Canonical(term) || Related(Canonical(skill), Canonical(term));

    private static Importance Classify(string clause)
    {
        var required = Regex.IsMatch(clause, @"\b(required|mandatory|must|requires?|essential)\b|^(develop|maintain|work with|implement|build)\b");
        var preferred = Regex.IsMatch(clause, @"\b(preferred|desirable|optional|nice to have|a plus|an advantage)\b");
        if (required == preferred || Regex.IsMatch(clause, @"\b(not|never|no)\b")) return Importance.Unspecified;
        return required ? Importance.Required : Importance.Preferred;
    }

    public static Requirement[] Extract(Preferences p, Candidate c)
    {
        var terms = Known.Concat(Aliases.Keys).Concat(p.Skills).Where(s => s.Length > 0)
            .Distinct().OrderByDescending(s => s.Length).Select(Regex.Escape);
        // Longest first. "SQL Server" consumes its SQL token and "Azure DevOps" consumes Azure.
        var pattern = @"(?<![\p{L}\p{N}_#+])(?:" + string.Join('|', terms) + @")(?![\p{L}\p{N}_#+])";
        var found = new Dictionary<string, Requirement>();
        var clauses = Regex.Split(c.Description ?? "", @"(?:[!?;。]|\.(?=\s|$)|[\r\n]+)")
            .Prepend(c.Job.Title);
        foreach (var raw in clauses)
        {
            var clause = Policy.Normalize(raw);
            if (clause.Length == 0) continue;
            var clauseImportance = Classify(clause);
            foreach (Match match in Regex.Matches(clause, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            {
                var key = Canonical(match.Value);
                var importance = clauseImportance;
                var alignment = p.Skills.Contains(match.Value) ? Alignment.Explicit :
                    p.Skills.Any(s => Canonical(s) == key) ? Alignment.Equivalent :
                    p.Skills.Any(s => Related(Canonical(s), key)) ? Alignment.Related : Alignment.Unevidenced;
                if (found.TryGetValue(key, out var prior))
                {
                    if (prior.Importance > importance) importance = prior.Importance;
                    if (prior.Alignment < alignment) alignment = prior.Alignment;
                }
                found[key] = new(key, importance, alignment);
            }
        }
        return found.Values.OrderBy(x => x.Term, StringComparer.Ordinal).ToArray();
    }
}
