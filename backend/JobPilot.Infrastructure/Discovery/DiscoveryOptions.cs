namespace JobPilot.Infrastructure.Discovery;

/// <summary>
/// SerpApi connection settings. The API key is bound from the <c>SerpApi:ApiKey</c> configuration
/// entry (User Secrets in development, environment variable in production) and is never written to
/// logs, exceptions or stored discovery data.
/// </summary>
public sealed class SerpApiOptions
{
    public string? ApiKey { get; set; }
    public string BaseUrl { get; set; } = "https://serpapi.com";
    public string Engine { get; set; } = "google_jobs";
    public int TimeoutSeconds { get; set; } = 60;
    public int MaxTransientRetries { get; set; } = 2;
}

/// <summary>Non-secret Google Jobs discovery settings (configuration section Discovery:GoogleJobs).</summary>
public sealed class GoogleJobsOptions
{
    public bool Enabled { get; set; } = true;
    public string[] Keywords { get; set; } = ["software engineer"];
    public string Location { get; set; } = "Kuala Lumpur, Malaysia";
    public string Gl { get; set; } = "my";
    public string Hl { get; set; } = "en";
    public int MaxSearchesPerRun { get; set; } = 4;
    public int PagesPerKeyword { get; set; } = 1;
    public int MonthlyQuota { get; set; } = 250;
    public decimal QuotaStopThresholdPercent { get; set; } = 80;

    /// <summary>
    /// Aggregator/repost domains whose application links are dropped (no JobSourceListing). Empty
    /// configuration means <see cref="DefaultExcludedApplicationDomains"/>. Company and ATS sites are not listed.
    /// </summary>
    public string[] ExcludedApplicationDomains { get; set; } = [];

    public static readonly string[] DefaultExcludedApplicationDomains =
        ["jobleads.com", "trabajo.org", "bebee.com", "jooble.org", "talent.com", "jobrapido.com", "glassdoor.*", "linkedin.com"];

    public IReadOnlyList<string> EffectiveExcludedApplicationDomains =>
        ExcludedApplicationDomains is { Length: > 0 } configured ? configured : DefaultExcludedApplicationDomains;
}

/// <summary>DeepSeek Fetch connection settings; the key is bound from <c>DeepSeek:ApiKey</c>.</summary>
public sealed class DeepSeekOptions
{
    public string? ApiKey { get; set; }
    public string BaseUrl { get; set; } = "https://api.deepseek.com";
    public string FetchPath { get; set; } = "/v1/tools/fetch";
    public int TimeoutSeconds { get; set; } = 90;
}

/// <summary>Non-secret JobStreet enrichment settings (configuration section Discovery:DeepSeekEnrichment).</summary>
public sealed class DeepSeekEnrichmentOptions
{
    public bool Enabled { get; set; }
    public int MaxPerRun { get; set; } = 30;
    public int MinimumDescriptionLength { get; set; } = 300;
    public int RecheckDays { get; set; } = 7;
    public int MinimumDelaySeconds { get; set; } = 3;
    public int MaximumDelaySeconds { get; set; } = 6;
    public int MaxConsecutiveFailures { get; set; } = 3;
    public double MinimumSuccessRatePercent { get; set; } = 70;
}

/// <summary>Removes secrets from any text that could reach logs, exceptions or DiscoveryRun.ErrorSummary.</summary>
public static class SecretRedaction
{
    public static string? Redact(string? text, string? secret)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var redacted = text;
        if (!string.IsNullOrEmpty(secret))
            redacted = redacted.Replace(secret, "[REDACTED]", StringComparison.Ordinal);
        redacted = System.Text.RegularExpressions.Regex.Replace(
            redacted, @"api_key=[^&""'\s\\]*", "api_key=[REDACTED]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        redacted = System.Text.RegularExpressions.Regex.Replace(
            redacted, @"(?i)bearer\s+[A-Za-z0-9._\-]+", "Bearer [REDACTED]");
        return redacted;
    }
}
