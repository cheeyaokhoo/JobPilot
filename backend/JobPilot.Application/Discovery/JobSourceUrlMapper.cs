namespace JobPilot.Application.Discovery;

/// <summary>
/// Maps an application/aggregator URL to one of the seeded <c>JobSource</c> codes and extracts the
/// source-native external job id when the URL format is known. Unknown domains fall back to the
/// generic <c>other</c> source; the normalized URL is then the only identity.
/// </summary>
public static class JobSourceUrlMapper
{
    public const string OtherSourceCode = "other";

    private static readonly (string Domain, string SourceCode)[] DomainMap =
    [
        ("jobstreet.com", "jobstreet"),
        ("indeed.com", "indeed"),
        ("hiredly.com", "hiredly"),
        ("ricebowl.my", "ricebowl"),
        ("maukerja.my", "maukerja")
    ];

    public static string ResolveSourceCode(string? url)
    {
        if (!TryCreateHttpUri(url, out var uri)) return OtherSourceCode;
        var host = NormalizedHost(uri);
        foreach (var (domain, sourceCode) in DomainMap)
        {
            if (host.Equals(domain, StringComparison.Ordinal) || host.EndsWith("." + domain, StringComparison.Ordinal))
                return sourceCode;
        }
        return OtherSourceCode;
    }

    /// <summary>
    /// Cleans tracking parameters and rewrites known redirect-style links into the canonical
    /// identity URL for the source. Returns null for non-HTTP(S) or malformed URLs.
    /// </summary>
    public static Uri? NormalizeApplicationUrl(string? url)
    {
        if (!TryCreateHttpUri(url, out var uri)) return null;
        var sourceCode = ResolveSourceCode(url);

        if (sourceCode == "indeed")
        {
            var jk = GetQueryValue(uri, "jk");
            if (!string.IsNullOrWhiteSpace(jk))
            {
                // Indeed search results link to /rc/clk or /viewjob with many tracking parameters.
                // /viewjob?jk=... is the stable identity URL.
                var builder = new UriBuilder(uri.Scheme, uri.Host)
                {
                    Path = "/viewjob",
                    Query = "jk=" + Uri.EscapeDataString(jk)
                };
                return builder.Uri;
            }
        }

        var canonical = JobListingNormalizer.CanonicalizeUrl(url);
        return Uri.TryCreate(canonical, UriKind.Absolute, out var normalized) ? normalized : null;
    }

    public static string? ExtractExternalJobId(Uri? uri, string sourceCode)
    {
        if (uri is null) return null;
        switch (sourceCode)
        {
            case "jobstreet":
                {
                    // https://my.jobstreet.com/job/96431288 and /company/job/96431288 forms.
                    var match = System.Text.RegularExpressions.Regex.Match(uri.AbsolutePath, @"/job/(?<id>\d+)(?:/|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (match.Success) return match.Groups["id"].Value;
                    var last = uri.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault();
                    return int.TryParse(last, out _) ? last : null;
                }
            case "indeed":
                return GetQueryValue(uri, "jk");
            case "hiredly":
                {
                    var jobId = GetQueryValue(uri, "jobId") ?? GetQueryValue(uri, "id");
                    if (!string.IsNullOrWhiteSpace(jobId)) return jobId;
                    var match = System.Text.RegularExpressions.Regex.Match(uri.AbsolutePath, @"(?:/jobs?/)(?<id>\d+)(?:/|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    return match.Success ? match.Groups["id"].Value : null;
                }
            case "ricebowl":
            case "maukerja":
                {
                    var jobId = GetQueryValue(uri, "jobId") ?? GetQueryValue(uri, "id");
                    if (!string.IsNullOrWhiteSpace(jobId)) return jobId;
                    // Both sites share one job database: /job/{10-char id}-{site-language slug}, optionally
                    // under a language prefix (/en/job/...). The bare id is the cross-site identity;
                    // the slug differs per site and language.
                    var idMatch = System.Text.RegularExpressions.Regex.Match(uri.AbsolutePath, @"/job/(?<id>[A-Za-z0-9]{10})(?:-|/|$)");
                    if (idMatch.Success) return idMatch.Groups["id"].Value;
                    var match = System.Text.RegularExpressions.Regex.Match(uri.AbsolutePath, @"(?:/job/|/jobs/)(?<id>[A-Za-z0-9_-]+)(?:/|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    return match.Success ? match.Groups["id"].Value : null;
                }
            default:
                return null;
        }
    }

    /// <summary>
    /// True when the URL's host is on the excluded (aggregator/repost) list. An entry <c>example.com</c>
    /// matches the host and its subdomains; an entry <c>example.*</c> matches any host that has the
    /// label <c>example</c> followed by a suffix (glassdoor.com, glassdoor.com.br, glassdoor.ca).
    /// Company career sites and ATS hosts are never listed, so they stay under <c>other</c>.
    /// </summary>
    public static bool IsExcludedDomain(string? url, IEnumerable<string>? excludedDomains)
    {
        if (excludedDomains is null || !TryCreateHttpUri(url, out var uri)) return false;
        var host = NormalizedHost(uri);
        var labels = host.Split('.');
        foreach (var raw in excludedDomains)
        {
            var entry = raw?.Trim().TrimEnd('.').ToLowerInvariant();
            if (string.IsNullOrEmpty(entry)) continue;
            if (entry.EndsWith(".*", StringComparison.Ordinal))
            {
                var label = entry[..^2];
                var index = Array.IndexOf(labels, label);
                if (index >= 0 && index < labels.Length - 1) return true;
                continue;
            }
            try { entry = new System.Globalization.IdnMapping().GetAscii(entry).ToLowerInvariant(); }
            catch (ArgumentException) { continue; }
            if (host.Equals(entry, StringComparison.Ordinal) || host.EndsWith("." + entry, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    internal static string NormalizedHost(Uri uri) => uri.IdnHost.TrimEnd('.').ToLowerInvariant();

    private static bool TryCreateHttpUri(string? url, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed)) return false;
        if (parsed.Scheme is not ("http" or "https")) return false;
        if (!string.IsNullOrEmpty(parsed.UserInfo)) return false;
        try { _ = NormalizedHost(parsed); }
        catch (UriFormatException) { return false; }
        uri = parsed;
        return true;
    }

    private static string? GetQueryValue(Uri uri, string name)
    {
        var query = uri.Query.TrimStart('?');
        if (query.Length == 0) return null;
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0].Equals(name, StringComparison.OrdinalIgnoreCase))
                return Uri.UnescapeDataString(parts[1]);
        }
        return null;
    }
}
