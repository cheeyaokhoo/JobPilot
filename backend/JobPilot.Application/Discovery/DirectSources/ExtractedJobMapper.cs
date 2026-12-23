using JobPilot.Domain.Jobs;
using System.Globalization;
using JobPilot.Application.Discovery.Templates;

namespace JobPilot.Application.Discovery.DirectSources;

/// <summary>
/// Maps template-extracted detail fields to the raw listing consumed by the shared normalizer. Values
/// are passed through in the source language (MauKerja titles/descriptions are often Malay); nothing
/// is translated or inferred. Structured fields remain separate from the legacy display representation.
/// </summary>
public static class ExtractedJobMapper
{
    public static RawJobListing? ToRawListing(ExtractedDocument document, DirectSourceCandidate candidate, DateTimeOffset nowUtc)
    {
        var title = document.Get("title");
        var company = document.Get("companyName");
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(company)) return null;

        var deadline = ParseDeadline(document.Get("validThrough"));
        var flag = document.Get("expired");
        var hasFlag = bool.TryParse(flag, out var expired);
        var status = expired || deadline <= nowUtc ? JobSourceStatus.Expired : JobSourceStatus.Active;
        var complete = !string.IsNullOrWhiteSpace(document.Get("description")) &&
            !string.IsNullOrWhiteSpace(document.Get("externalId"));
        var identityMatches = candidate.ExternalJobId is null || candidate.ExternalJobId == document.Get("externalId");
        var positive = (hasFlag || flag is null) && (deadline.HasValue ||
            (hasFlag && string.IsNullOrWhiteSpace(document.Get("validThrough"))));
        var verified = complete && identityMatches && (status == JobSourceStatus.Expired || positive);

        return new RawJobListing
        {
            Title = title,
            CompanyName = company,
            ExternalJobId = document.Get("externalId") ?? candidate.ExternalJobId,
            Url = candidate.Url,
            CardApplicationUrl = identityMatches ? candidate.CardApplicationUrl : null,
            DetailApplicationUrl = document.Get("applicationUrl"),
            Workplace = identityMatches ? WorkplaceEvidence.Extract(document) : null,
            Location = CombineLocation(document.Get("location"), document.Get("region")),
            DescriptionHtml = CombineDescription(document.Get("description"), document.Get("requirements")),
            StructuredSalary = StructuredSalary.Create(document.Get("salaryMin"), document.Get("salaryMax"),
                document.Get("salaryCurrency"), document.Get("salaryUnit"), document.Get("salaryValue")),
            PublishedSalaryText = document.Get("salaryText"),
            SalaryText = BuildSalaryText(document) ?? document.Get("salaryText"),
            EmploymentType = document.Get("employmentType"),
            WorkArrangement = document.Get("workArrangement"),
            ExperienceLevel = document.Get("experienceLevel"),
            Category = document.Get("category"),
            SourceStatus = verified ? status.ToString() : "Unknown",
            Verification = verified ? new Verification(status, nowUtc, deadline) : null,
            PublishedAt = ParseDate(document.Get("postedAt"))
        };
    }

    // No current adapter documents date-only inclusivity. Never use the host timezone.
    public static DateTimeOffset? ParseDeadline(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string[] formats = ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mmzzz"];
        var value = text.Trim();
        if (value.EndsWith('Z')) value = value[..^1] + "+00:00";
        return DateTimeOffset.TryParseExact(value, formats, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal, out var result) ? result : null;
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
