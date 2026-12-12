using System.Globalization;
using JobPilot.Application.Discovery.Templates;

namespace JobPilot.Application.Discovery.DirectSources;

/// <summary>
/// Maps template-extracted detail fields to the raw listing consumed by the shared normalizer. Values
/// are passed through in the source language (MauKerja titles/descriptions are often Malay); nothing
/// is translated or inferred. Structured salary fields are rendered as text the normalizer parses.
/// </summary>
public static class ExtractedJobMapper
{
    public static RawJobListing? ToRawListing(ExtractedDocument document, DirectSourceCandidate candidate, DateTimeOffset nowUtc)
    {
        var title = document.Get("title");
        var company = document.Get("companyName");
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(company)) return null;

        var validThrough = ParseDate(document.Get("validThrough"));
        var expired = string.Equals(document.Get("expired"), "true", StringComparison.OrdinalIgnoreCase)
            || (validThrough is not null && validThrough.Value < nowUtc);

        return new RawJobListing
        {
            Title = title,
            CompanyName = company,
            ExternalJobId = document.Get("externalId") ?? candidate.ExternalJobId,
            Url = candidate.Url,
            Location = CombineLocation(document.Get("location"), document.Get("region")),
            DescriptionHtml = CombineDescription(document.Get("description"), document.Get("requirements")),
            SalaryText = BuildSalaryText(document) ?? document.Get("salaryText"),
            EmploymentType = document.Get("employmentType"),
            WorkArrangement = document.Get("workArrangement"),
            ExperienceLevel = document.Get("experienceLevel"),
            Category = document.Get("category"),
            SourceStatus = expired ? "Expired" : "Active",
            PublishedAt = ParseDate(document.Get("postedAt"))
        };
    }

    public static string? BuildSalaryText(ExtractedDocument document)
    {
        var minimum = ParseDecimal(document.Get("salaryMin"));
        var maximum = ParseDecimal(document.Get("salaryMax"));
        if (minimum is null && maximum is null) return null;
        var currency = document.Get("salaryCurrency");
        var unit = document.Get("salaryUnit")?.Trim().ToUpperInvariant() switch
        {
            "MONTH" => "per month",
            "YEAR" => "per year",
            "HOUR" => "per hour",
            null or "" => null,
            var other => "per " + other.ToLowerInvariant()
        };
        var range = minimum is not null && maximum is not null && minimum != maximum
            ? $"{Format(minimum.Value)} - {Format(maximum.Value)}"
            : Format((minimum ?? maximum)!.Value);
        return string.Join(' ', new[] { currency, range, unit }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    public static string? CombineLocation(string? locality, string? region)
    {
        locality = string.IsNullOrWhiteSpace(locality) ? null : locality.Trim();
        region = string.IsNullOrWhiteSpace(region) ? null : region.Trim();
        if (locality is null) return region;
        if (region is null
            || region.Contains(locality, StringComparison.OrdinalIgnoreCase)
            || locality.Contains(region, StringComparison.OrdinalIgnoreCase))
            return locality;
        return $"{locality}, {region}";
    }

    private static string? CombineDescription(string? description, string? requirements)
    {
        if (string.IsNullOrWhiteSpace(requirements)) return description;
        if (string.IsNullOrWhiteSpace(description)) return requirements;
        return description.Contains(requirements, StringComparison.Ordinal) ? description : description + "\n\n" + requirements;
    }

    private static DateTimeOffset? ParseDate(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var value)
            ? value : null;

    private static decimal? ParseDecimal(string? text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string Format(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
