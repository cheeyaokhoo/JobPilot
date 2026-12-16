using System.Text.Json;
using System.Text.RegularExpressions;
using JobPilot.Application.Matching;

namespace JobPilot.Infrastructure.Matching;

// Paths and codes are constants. The only variable path component is a bounded array index.
public sealed record ValidationIssue(string Stage, string? Reference, string Field, string Code);

internal static class AnalysisValidator
{
    private sealed class Invalid(string stage, string field, string code) : Exception
    {
        public ValidationIssue Issue(string? reference) => new(stage, reference, field, code);
    }

    private static JsonElement Required(JsonElement parent, string name, JsonValueKind? kind = null)
    {
        if (parent.ValueKind != JsonValueKind.Object) throw new Invalid("Schema", "$", "WrongType");
        if (!parent.TryGetProperty(name, out var value)) throw new Invalid("Schema", name, "MissingField");
        if (parent.EnumerateObject().Count(x => x.NameEquals(name)) != 1)
            throw new Invalid("Schema", name, "DuplicateField");
        if (kind.HasValue && value.ValueKind != kind)
            throw new Invalid("Schema", name, value.ValueKind == JsonValueKind.Null ? "NullForbidden" : "WrongType");
        return value;
    }

    public static BatchResult Parse(ReadOnlyMemory<byte> bytes, Dictionary<string, SemanticInput> batch)
    {
        int? input = null, output = null;
        List<ValidationIssue> issues = [];
        Dictionary<string, Analysis> valid = [];
        void Report(ValidationIssue issue)
        {
            if (issues.Count < 24) issues.Add(issue);
        }
        BatchResult Failed(ValidationIssue issue) => new([], "InvalidResponse", false, input, output)
        { Issues = [issue], Rejected = batch.Count };

        var path = "$";
        try
        {
            if (bytes.Length > 65536) throw new Invalid("Envelope", path, "Oversized");
            using var envelope = JsonDocument.Parse(bytes);
            var root = envelope.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new Invalid("Envelope", path, "WrongType");
            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                int? Tokens(string name) => usage.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number &&
                    v.TryGetInt32(out var n) && n >= 0 ? n : null;
                input = Tokens("prompt_tokens");
                output = Tokens("completion_tokens");
            }
            var choices = Required(root, "choices", JsonValueKind.Array);
            if (choices.GetArrayLength() != 1) throw new Invalid("Envelope", "choices", "WrongCount");
            var choice = choices[0];
            var message = Required(choice, "message", JsonValueKind.Object);
            if (Required(choice, "finish_reason", JsonValueKind.String).GetString() != "stop")
                throw new Invalid("Envelope", "finish_reason", "Incomplete");
            if (Required(message, "role", JsonValueKind.String).GetString() != "assistant")
                throw new Invalid("Envelope", "role", "UnexpectedRole");
            if (message.TryGetProperty("tool_calls", out var tools) && tools.ValueKind != JsonValueKind.Null)
                throw new Invalid("Envelope", "tool_calls", "Forbidden");
            path = "message.content";
            using var json = JsonDocument.Parse(Required(message, "content", JsonValueKind.String).GetString()!);
            var items = Required(json.RootElement, "items", JsonValueKind.Array);
            if (json.RootElement.EnumerateObject().Count() != 1) throw new Invalid("Schema", "items", "ExtraField");

            Dictionary<string, List<JsonElement>> groups = [];
            foreach (var item in items.EnumerateArray())
            {
                try
                {
                    var key = Required(item, "jobReference", JsonValueKind.String).GetString()!;
                    if (!batch.ContainsKey(key)) throw new Invalid("Correlation", "jobReference", "UnexpectedReference");
                    if (!groups.TryGetValue(key, out var group)) groups[key] = group = [];
                    group.Add(item);
                }
                catch (Invalid e) { Report(e.Issue(null)); }
                catch (InvalidOperationException) { Report(new("Schema", null, "jobReference", "InvalidText")); }
            }
            foreach (var (key, data) in batch)
            {
                // Only locally generated opaque GUIDs are safe to reproduce.
                var reference = Guid.TryParseExact(key, "N", out var guid) ? guid.ToString("N") : null;
                try
                {
                    if (!groups.TryGetValue(key, out var matches)) throw new Invalid("Correlation", "jobReference", "MissingItem");
                    if (matches.Count != 1) throw new Invalid("Correlation", "jobReference", "DuplicateReference");
                    valid.Add(key, Validate(matches[0], data));
                }
                catch (Invalid e) { Report(e.Issue(reference)); }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException or JsonException)
                { Report(new("Schema", reference, "items[]", "InvalidText")); }
            }
            return new(valid, issues.Count == 0 ? null : "InvalidItems", false, input, output)
            {
                Issues = issues.ToArray(),
                Rejected = Math.Max(batch.Count, items.GetArrayLength()) - valid.Count
            };
        }
        catch (Invalid e) { return Failed(e.Issue(null)); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        { return Failed(new("Parse", null, path, "InvalidJson")); }
    }

    private static Analysis Validate(JsonElement item, SemanticInput data)
    {
        double? Score(string key, bool supported)
        {
            var v = Required(item, key);
            if (v.ValueKind == JsonValueKind.Null) return null;
            if (v.ValueKind != JsonValueKind.Number) throw new Invalid("Schema", key, "WrongType");
            if (!v.TryGetDouble(out var d) || !(d is >= 0 and <= 100)) throw new Invalid("Schema", key, "OutOfRange");
            if (!supported) throw new Invalid("Semantic", key, "MustBeNull");
            return d;
        }
        static string Plain(JsonElement value, string field, int max)
        {
            if (value.ValueKind != JsonValueKind.String)
                throw new Invalid("Schema", field, value.ValueKind == JsonValueKind.Null ? "NullForbidden" : "WrongType");
            var s = value.GetString()!;
            if (s.Length > max) throw new Invalid("Schema", field, "StringTooLong");
            if (string.IsNullOrWhiteSpace(s) || s.Any(char.IsControl) ||
                Regex.IsMatch(s, @"[<>@]|://|www\.|\d{7,}", RegexOptions.IgnoreCase))
                throw new Invalid("Schema", field, "UnsafeText");
            return s;
        }
        string[] List(string key)
        {
            var a = Required(item, key, JsonValueKind.Array);
            if (a.GetArrayLength() > 12) throw new Invalid("Schema", key, "ArrayTooLong");
            return a.EnumerateArray().Select((x, i) => Plain(x, $"{key}[{i}]", 120)).ToArray();
        }

        var result = new Analysis(Score("roleMatch", data.Roles.Length > 0),
            Score("skillMatch", data.Skills.Length > 0), Score("experienceMatch", data.Years.HasValue && data.RequiredYears.HasValue),
            List("matchedSkills"), List("relatedSkills"), List("missingSkills"), List("unknownRequirements"),
            List("strengths"), List("concerns"), Plain(Required(item, "summary"), "summary", 400));
        if (item.EnumerateObject().Count() != 11) throw new Invalid("Schema", "items[]", "ExtraField");
        if (result.RoleMatch == null && result.SkillMatch == null) throw new Invalid("Semantic", "roleMatch|skillMatch", "NoScore");
        if (result.MatchedSkills.Any(s => !data.Skills.Contains(Policy.Normalize(s))))
            throw new Invalid("Semantic", "matchedSkills", "UnsupportedSkill");
        if (result.MissingSkills.Any(s => data.Skills.Any(skill => SkillEvidence.Supports(skill, Policy.Normalize(s))) ||
            result.RelatedSkills.Any(related => Policy.Normalize(related) == Policy.Normalize(s))))
            throw new Invalid("Semantic", "missingSkills", "ConflictingSkill");
        return result;
    }
}
