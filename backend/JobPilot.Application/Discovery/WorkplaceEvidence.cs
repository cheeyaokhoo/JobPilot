using System.Text.Json;
using System.Text.RegularExpressions;
using JobPilot.Application.Discovery.Templates;
using static JobPilot.Application.Commute.CommutePolicy;

namespace JobPilot.Application.Discovery;

// The containing listing supplies the job, source, external identity and URL.
public sealed record WorkplaceEvidence(string? Street, string? Locality, string? Region,
    string? PostalCode, string? Country, bool Conflict = false)
{
    public static WorkplaceEvidence? Extract(ExtractedDocument document)
    {
        if (document.Get("workplaceConflict") != null) return new(null, null, null, null, null, true);
        if (document.Get("streetAddress") is not { Length: > 0 and <= 300 } street) return null;
        var value = new WorkplaceEvidence(street, document.Get("location"), document.Get("region"),
            document.Get("postalCode"), document.Get("addressCountry"));
        return value.Parts().Any(s => s.Length > 300 || s.Any(char.IsControl)) ? null : value;
    }

    private IEnumerable<string> Parts() => new[] { Street, Locality, Region, PostalCode, Country }
        .OfType<string>().Where(s => !string.IsNullOrWhiteSpace(s));

    public string? Destination()
    {
        if (Conflict || Street == null || Locality == null && Region == null ||
            Country != null && Normalize(Country) is not ("MY" or "MALAYSIA") ||
            PostalCode != null && !Regex.IsMatch(PostalCode, @"\A[0-9]{5}\z") ||
            !Regex.IsMatch(StreetKey(Street), @"^\d+[A-Z]? (JALAN|LORONG|PERSIARAN|LEBUHRAYA) \S+") ||
            Regex.IsMatch(Street, @"(?i)\b(cawangan|ibu pejabat|pejabat berdaftar|another|multiple)\b|(?<!\d)/|/(?!\d)"))
            return null;
        var text = string.Join(", ", Parts().Distinct(StringComparer.OrdinalIgnoreCase));
        return Precise(text) ? text : null;
    }

    public static WorkplaceEvidence? Read(string? json) =>
        json == null ? null : JsonSerializer.Deserialize<WorkplaceEvidence>(json);

    public static string Merge(string? existing, WorkplaceEvidence next)
    {
        var old = Read(existing);
        if (old != null)
        {
            static bool Different(string? a, string? b) => a != null && b != null && StreetKey(a) != StreetKey(b);
            if (old.Conflict || next.Conflict || Different(old.Locality, next.Locality) ||
                Different(old.Region, next.Region) || Different(old.PostalCode, next.PostalCode) ||
                next.Country != null && Normalize(next.Country) is not ("MY" or "MALAYSIA") ||
                old.Destination() != null && next.Destination() != null && Different(old.Street, next.Street))
                next = old with { Conflict = true };
            else if (old.Destination() != null)
                next = next.Destination() == null ? old : next with
                {
                    Locality = next.Locality ?? old.Locality,
                    Region = next.Region ?? old.Region,
                    PostalCode = next.PostalCode ?? old.PostalCode,
                    Country = next.Country ?? old.Country
                };
        }
        return JsonSerializer.Serialize(next);
    }
}
