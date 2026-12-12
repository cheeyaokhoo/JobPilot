using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public static partial class JobListingNormalizer
{
    public static NormalizedJobListing Normalize(RawJobListing listing)
    {
        var originalTitle = listing.Title.Trim();
        var originalCompany = CollapseWhitespace(listing.CompanyName);
        var title = ToDisplayTitle(originalTitle);
        var company = originalCompany;
        var location = NormalizeLocation(listing.Location);
        var description = CleanDescription(listing.DescriptionHtml);
        var salary = ParseSalary(listing.SalaryText);

        return new NormalizedJobListing
        {
            OriginalTitle = originalTitle,
            Title = title,
            NormalizedTitle = NormalizeKey(title),
            OriginalCompanyName = originalCompany,
            CompanyName = company,
            NormalizedCompanyName = NormalizeCompanyKey(company),
            Location = location,
            NormalizedLocation = location is null ? null : NormalizeKey(location),
            Description = description,
            NormalizedDescription = description is null ? null : NormalizeKey(description),
            EmploymentType = ParseEmploymentType(listing.EmploymentType),
            WorkArrangement = ParseWorkArrangement(listing.WorkArrangement),
            SalaryMin = salary.Minimum,
            SalaryMax = salary.Maximum,
            SalaryCurrency = salary.Currency,
            SalaryPeriod = salary.Period,
            ExperienceLevel = NullIfEmpty(listing.ExperienceLevel),
            Category = NullIfEmpty(listing.Category)
        };
    }

    public static string? CanonicalizeUrl(string? input)
    {
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo))
            return null;

        var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fbclid", "gclid", "gbraid", "wbraid", "msclkid", "yclid", "srsltid", "mc_cid", "mc_eid",
            "ref", "source", "tracking", "origin", "bb", "xkcb", "fccid", "cmp", "ti", "vjs", "vjk", "from"
        };
        var query = Uri.UnescapeDataString(uri.Query.TrimStart('?'))
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(pair => !pair[0].StartsWith("utm_", StringComparison.OrdinalIgnoreCase)
                && !pair[0].StartsWith("gad_", StringComparison.OrdinalIgnoreCase)
                && !ignored.Contains(pair[0]))
            .OrderBy(pair => pair[0], StringComparer.Ordinal)
            .Select(pair => pair.Length == 1 ? Uri.EscapeDataString(pair[0]) : $"{Uri.EscapeDataString(pair[0])}={Uri.EscapeDataString(pair[1])}");
        var path = uri.GetComponents(UriComponents.Path, UriFormat.UriEscaped).TrimEnd('/');
        var result = $"{uri.Scheme.ToLowerInvariant()}://{uri.Authority.ToLowerInvariant()}/{path}";
        var queryString = string.Join('&', query);
        return queryString.Length == 0 ? result : $"{result}?{queryString}";
    }

    private static string ToDisplayTitle(string title)
    {
        if (title.Length == 0) return title;
        var normalized = CollapseWhitespace(title);
        normalized = Regex.Replace(normalized, @"[!|]+$", "", RegexOptions.CultureInvariant).Trim();
        return Regex.Replace(normalized, @"\b[\p{L}\p{N}]+\b", match =>
        {
            var token = match.Value;
            var letters = token.Where(char.IsLetter).ToArray();
            return letters.Length > 1 && letters.All(char.IsUpper)
                ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(token.ToLowerInvariant())
                : token;
        }, RegexOptions.CultureInvariant);
    }

    private static string? NormalizeLocation(string? input)
    {
        var location = NullIfEmpty(input);
        if (location is null) return null;
        if (Regex.IsMatch(location, @"^(KL|Kuala Lumpur)(,\s*Malaysia)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return "Kuala Lumpur, Malaysia";
        return location;
    }

    private static string? CleanDescription(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var noActiveContent = Regex.Replace(input, @"<(script|style|noscript)\b[^>]*>.*?</\1\s*>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
        var text = WebUtility.HtmlDecode(Regex.Replace(noActiveContent, @"<[^>]+>", " ", RegexOptions.CultureInvariant));
        return NullIfEmpty(CollapseWhitespace(text));
    }

    private static (decimal? Minimum, decimal? Maximum, string? Currency, JobSalaryPeriod? Period) ParseSalary(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || Regex.IsMatch(input, "negotiable|undisclosed|not disclosed", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return (null, null, null, null);
        var numbers = new List<decimal>(2);
        foreach (Match match in SalaryNumberPattern().Matches(input))
        {
            if (!decimal.TryParse(match.Groups["number"].Value.Replace(",", "", StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
                continue;
            var suffix = match.Groups["suffix"].Value.Trim().ToLowerInvariant();
            value *= suffix switch { "k" => 1_000m, "m" => 1_000_000m, _ => 1m };
            numbers.Add(value);
            if (numbers.Count == 2) break;
        }
        if (numbers.Count == 0) return (null, null, null, null);
        JobSalaryPeriod? period = Regex.IsMatch(input, "hour|per hr", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? JobSalaryPeriod.Hourly
            : Regex.IsMatch(input, "annual|year", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? JobSalaryPeriod.Annual
            : Regex.IsMatch(input, "month|monthly", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? JobSalaryPeriod.Monthly : null;
        var currency = Regex.IsMatch(input, @"\bRM\b|\bMYR\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? "MYR"
            : Regex.IsMatch(input, @"\bUSD\b|\$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? "USD" : null;
        return (numbers[0], numbers.Count > 1 ? numbers[1] : numbers[0], currency, period);
    }

    [GeneratedRegex(@"(?<number>\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?)(?<suffix>\s*[kKmM])?", RegexOptions.CultureInvariant)]
    private static partial Regex SalaryNumberPattern();

    // schema.org values (FULL_TIME, PART_TIME, INTERN, CONTRACTOR, TEMPORARY) use underscores.
    private static JobEmploymentType? ParseEmploymentType(string? value) => value?.Trim().Replace('_', ' ').ToLowerInvariant() switch
    {
        "full-time" or "full time" or "permanent" => JobEmploymentType.FullTime,
        "part-time" or "part time" => JobEmploymentType.PartTime,
        "contract" or "contractor" => JobEmploymentType.Contract,
        "intern" or "internship" => JobEmploymentType.Internship,
        "temporary" or "temp" => JobEmploymentType.Temporary,
        "freelance" or "freelancer" => JobEmploymentType.Freelance,
        _ => null
    };

    private static JobWorkArrangement? ParseWorkArrangement(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "on-site" or "onsite" or "office" => JobWorkArrangement.OnSite,
        "hybrid" => JobWorkArrangement.Hybrid,
        "remote" or "work from home" or "wfh" => JobWorkArrangement.Remote,
        _ => null
    };

    private static string NormalizeKey(string value) => Regex.Replace(value.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ", RegexOptions.CultureInvariant).Trim();
    private static string NormalizeCompanyKey(string value)
    {
        var normalized = NormalizeKey(value);
        return Regex.Replace(normalized, @"(?:\s+(?:sdn\s+bhd|berhad|limited|ltd|incorporated|inc))+$", "", RegexOptions.CultureInvariant).Trim();
    }
    private static string CollapseWhitespace(string? value) => Regex.Replace(value?.Trim() ?? "", @"\s+", " ", RegexOptions.CultureInvariant);
    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : CollapseWhitespace(value);
}
