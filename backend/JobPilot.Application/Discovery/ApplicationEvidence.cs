using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public sealed class ApplicationEvidenceOptions
{
    public int MaxDestinations { get; set; } = 10;
}

public enum ApplicationOrigin { Detail, SourceCard, GoogleOption, GoogleSource }

public sealed record ApplicationObservation(string Url, ApplicationOrigin Origin, DateTimeOffset ObservedAt)
{
    public string Channel => Origin is ApplicationOrigin.GoogleOption or ApplicationOrigin.GoogleSource
        ? "serpapi_google_jobs" : "direct";
}

// The containing listing supplies the immutable source and listing IDs.
public sealed record ApplicationEvidence(int Version, ApplicationObservation[] Destinations)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter<ApplicationOrigin>(allowIntegerValues: false) }
    };

    public static bool IsNavigationUrl(string? value)
    {
        if (value is not { Length: > 0 and <= 2000 } ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString() ||
            uri.Scheme is not ("https" or "http") || uri.UserInfo.Length != 0 || value.Any(char.IsControl))
            return false;
        // Reject the entire observation. Redacting individual fields could change routing.
        return !Regex.IsMatch(Uri.UnescapeDataString(value),
            @"[?&#;](?:api[_-]?key|key|(?:access|refresh|id|auth)?[_-]?token|auth(?:orization)?|password|passwd|secret|client[_-]?secret|signature|x-amz-signature|session(?:[_-]?id)?)=",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static ApplicationObservation[] Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Version", out var v) ||
                v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version != 1 ||
                !root.TryGetProperty("Destinations", out var items) || items.ValueKind != JsonValueKind.Array) return [];
            var valid = new List<ApplicationObservation>();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("Origin", out var origin) ||
                    origin.ValueKind != JsonValueKind.String || !Enum.IsDefined(typeof(ApplicationOrigin), origin.GetString()!)) continue;
                try
                {
                    var entry = item.Deserialize<ApplicationObservation>(Json);
                    if (entry != null && entry.ObservedAt != default && IsNavigationUrl(entry.Url)) valid.Add(entry);
                }
                catch (JsonException) { /* Ignore only the incompatible entry. */ }
            }
            return Rank(valid).ToArray();
        }
        catch (JsonException) { return []; }
        catch (InvalidOperationException) { return []; } // Invalid escaped Unicode in a JSON string.
    }

    // Origin order is strongest first. Exact navigation text includes the query and fragment.
    private static IEnumerable<ApplicationObservation> Rank(IEnumerable<ApplicationObservation> items) =>
        items.OrderBy(x => x.Origin).ThenByDescending(x => x.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(x => x.ObservedAt).ThenBy(x => x.Url, StringComparer.Ordinal)
            .DistinctBy(x => x.Url, StringComparer.Ordinal);

    public static void Merge(JobSourceListing listing, IEnumerable<ApplicationObservation> incoming, int limit)
    {
        var valid = incoming.Where(x => IsNavigationUrl(x.Url) && x.ObservedAt != default && Enum.IsDefined(x.Origin)).ToArray();
        if (valid.Length == 0) return;
        var kept = Rank(Read(listing.ApplicationUrlsJson).Concat(valid)).Take(Math.Clamp(limit, 1, 50)).ToArray();
        listing.ApplicationUrlsJson = JsonSerializer.Serialize(new ApplicationEvidence(1, kept), Json);
    }
}
