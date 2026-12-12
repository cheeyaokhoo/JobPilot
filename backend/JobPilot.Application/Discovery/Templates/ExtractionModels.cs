namespace JobPilot.Application.Discovery.Templates;

/// <summary>One extracted search-result card. Values are trimmed; missing fields are null.</summary>
public sealed class ExtractedListing
{
    public ExtractedListing(IReadOnlyDictionary<string, string?> fields, string? url)
    {
        Fields = fields;
        Url = url;
    }

    /// <summary>Field name to extracted value, using the field names declared by the template.</summary>
    public IReadOnlyDictionary<string, string?> Fields { get; }

    /// <summary>Canonical job URL, derived from the template URL pattern or an explicit <c>url</c> field strategy.</summary>
    public string? Url { get; }

    /// <summary>Returns the trimmed field value, or null when the field was not extracted.</summary>
    public string? Get(string field) =>
        Fields.TryGetValue(field, out var value) ? value : null;
}

/// <summary>One extracted job-detail document. Values are trimmed; missing fields are null.</summary>
public sealed class ExtractedDocument
{
    public ExtractedDocument(IReadOnlyDictionary<string, string?> fields, string? url)
    {
        Fields = fields;
        Url = url;
    }

    /// <summary>Field name to extracted value, using the field names declared by the template.</summary>
    public IReadOnlyDictionary<string, string?> Fields { get; }

    /// <summary>Detail URL when the detail template declares an explicit <c>url</c> field strategy; otherwise null.</summary>
    public string? Url { get; }

    /// <summary>Returns the trimmed field value, or null when the field was not extracted.</summary>
    public string? Get(string field) =>
        Fields.TryGetValue(field, out var value) ? value : null;
}

/// <summary>
/// Required-field coverage of the last extraction. Hits and totals are reported per required field;
/// totals are the number of cards (or 1 for a detail document), so a hit count lower than its total
/// means at least one record was missing that field.
/// </summary>
public sealed class TemplateHealthReport
{
    public static TemplateHealthReport Empty { get; } = new(
        new Dictionary<string, int>(StringComparer.Ordinal),
        new Dictionary<string, int>(StringComparer.Ordinal),
        [],
        0,
        false,
        0);

    public TemplateHealthReport(
        IReadOnlyDictionary<string, int> requiredFieldHits,
        IReadOnlyDictionary<string, int> requiredFieldTotals,
        IReadOnlyList<string> missingFieldNames,
        double requiredFieldSuccessRate,
        bool isHealthy,
        int recordsExtracted)
    {
        RequiredFieldHits = requiredFieldHits;
        RequiredFieldTotals = requiredFieldTotals;
        MissingFieldNames = missingFieldNames;
        RequiredFieldSuccessRate = requiredFieldSuccessRate;
        IsHealthy = isHealthy;
        RecordsExtracted = recordsExtracted;
    }

    /// <summary>Number of records where each required field was extracted with a non-empty value.</summary>
    public IReadOnlyDictionary<string, int> RequiredFieldHits { get; }

    /// <summary>Number of records that should have carried each required field.</summary>
    public IReadOnlyDictionary<string, int> RequiredFieldTotals { get; }

    /// <summary>Required fields that were missing at least once, or all required fields when no records were found.</summary>
    public IReadOnlyList<string> MissingFieldNames { get; }

    /// <summary>Total required-field hits divided by total required-field evaluations; 0 when nothing was evaluated.</summary>
    public double RequiredFieldSuccessRate { get; }

    /// <summary>True only when at least one record was extracted and every required field was present on every record.</summary>
    public bool IsHealthy { get; }

    /// <summary>Number of cards (or detail documents) the report covers.</summary>
    public int RecordsExtracted { get; }
}
