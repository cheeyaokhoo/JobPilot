using JobPilot.Application.Companies;

namespace JobPilot.Infrastructure.Companies;

// Entries are exact, independently reviewed company/page bindings, never model output.
public record Permission(string Company, string Url, string Category, string Basis, string Status,
    bool Discover, bool Retrieve, bool Store, bool Analyze, bool Navigate, string? ReviewedExcerpt = null);

public sealed class SourcePolicy(IEnumerable<Permission> rules)
{
    public static bool SafeUrl(string url)
    {
        if (url.Length > 500 || !Uri.TryCreate(url, UriKind.Absolute, out var u) ||
            u.Scheme != "https" || !u.IsDefaultPort || u.UserInfo != "" || u.HostNameType != UriHostNameType.Dns ||
            u.Query != "" || u.Fragment != "" || u.AbsoluteUri != url || !u.Host.Contains('.') ||
            !u.Host.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.') ||
            u.Host.Split('.').Any(x => x.Length == 0 || x.StartsWith("xn--", StringComparison.Ordinal)) ||
            !u.AbsolutePath.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-' or '.')) return false;
        return !new[] { "local", "localhost", "internal", "home", "lan", "arpa", "linkedin.com", "lnkd.in",
            "jobstreet.com", "glassdoor.com", "indeed.com", "reddit.com" }
            .Any(d => u.Host == d || u.Host.EndsWith("." + d, StringComparison.Ordinal));
    }

    public Permission? Find(string company, string url) => rules.SingleOrDefault(x => x.Company == company && x.Url == url);
    public Permission[] Eligible(string company) => rules.Where(x => x.Company == company && x.Status == "Approved" &&
        x.Discover && x.Store && x.Analyze && x.Navigate && !string.IsNullOrWhiteSpace(x.Basis) &&
        (x.Category is not ("Candidate" or "Employee") || Research.Safe(x.ReviewedExcerpt, 300)) &&
        x.Category is "Official" or "News" or "Filing" or "Employee" or "Candidate" && SafeUrl(x.Url)).Take(5).ToArray();
}

public sealed class ResearchOptions
{
    public bool Enabled { get; set; }
    public int Searches { get; set; } = 5;
    public int Fetches { get; set; } = 5;
    public int OutputTokens { get; set; } = 6000;
    public int RequestSeconds { get; set; } = 45;
    public int TotalSeconds { get; set; } = 180;

    public void Validate()
    {
        if (Searches is < 1 or > 5 || Fetches is < 0 or > 5 || OutputTokens is < 1 or > 6000 ||
            RequestSeconds is < 1 or > 60 || TotalSeconds < RequestSeconds || TotalSeconds > 180)
            throw new InvalidOperationException("Invalid CompanyResearch bounds.");
    }
}
