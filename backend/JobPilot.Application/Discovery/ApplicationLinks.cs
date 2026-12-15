using System.Text.RegularExpressions;
using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public enum Destination { EmployerCareer, RecognizedAts, RecognizedJobPlatform, Aggregator, Unknown, Invalid }
public enum LinkReason { Eligible, Missing, Invalid, Excluded, UnknownDestination, RequiresHttps, MissingAttribution, Lifecycle }
public sealed record ApplicationOption(string? Url, Destination Category, Guid ListingId, string SourceCode,
    Availability Availability, bool Verified, LinkReason Reason, DateTimeOffset EvidenceAt);
public sealed record ApplicationLinkSelection(ApplicationOption? Selected, IReadOnlyList<ApplicationOption> Options);
public sealed record EmployerAttribution(Guid JobId, string Host, string CareerPathPrefix);

public sealed class ApplicationLinks(JobLifecycle lifecycle, IReadOnlyList<string> exclusions)
{
    public static bool CanReplace(string existing, string incoming)
    {
        if (!Uri.TryCreate(incoming, UriKind.Absolute, out var next) || next.Scheme is not ("http" or "https") ||
            !next.IsWellFormedOriginalString() || next.UserInfo.Length != 0 || !next.IsDefaultPort) return false;
        if (!Uri.TryCreate(existing, UriKind.Absolute, out var prior)) return true;
        if (prior.Scheme == "https" && next.Scheme != "https") return false;
        if (!string.Equals(prior.Host, next.Host, StringComparison.OrdinalIgnoreCase)) return false;
        return prior.Query.Length == 0 || prior.Query == next.Query;
    }

    public Destination Classify(string? value, Guid jobId, EmployerAttribution? trusted = null)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString() ||
            uri.Scheme is not ("https" or "http") || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            uri.HostNameType != UriHostNameType.Dns || uri.IsLoopback || value.Any(char.IsControl) ||
            value.Contains('\\') || value.Split("://", 2)[^1].Split('/', '?', '#')[0].Contains('@'))
            return Destination.Invalid;
        string host;
        try { host = JobSourceUrlMapper.NormalizedHost(uri); }
        catch (UriFormatException) { return Destination.Invalid; }
        if (!host.Contains('.') || host.EndsWith(".localhost", StringComparison.Ordinal) ||
            host.EndsWith(".local", StringComparison.Ordinal) || host.Split('.').All(x => x.All(char.IsDigit)))
            return Destination.Invalid;
        if (JobSourceUrlMapper.IsExcludedDomain(value, exclusions)) return Destination.Aggregator;
        var path = uri.AbsolutePath;
        if (trusted is not null && jobId != Guid.Empty && trusted.JobId == jobId &&
            host.Equals(trusted.Host, StringComparison.OrdinalIgnoreCase) &&
            trusted.CareerPathPrefix is { Length: > 1 } prefix && prefix.EndsWith('/') &&
            path.StartsWith(prefix, StringComparison.Ordinal) && path.Length > prefix.Length)
            return Destination.EmployerCareer;

        // Tenant and route pairs observed in the saved Hiredly list fixture.
        if (host == "bpinternational.wd3.myworkdayjobs.com" && Regex.IsMatch(path, @"^/bpCareers/job/[^/]+/[^/]+_RQ[0-9]+/?$") ||
            host == "maxine.wd3.myworkdayjobs.com" && Regex.IsMatch(path, @"^/en-US/Maxis-Career/job/[^/]+/[^/]+_JR[0-9]+/?$"))
            return Destination.RecognizedAts;
        var recognized = host switch
        {
            "my.jobstreet.com" => Regex.IsMatch(path, @"^/(?:company/)?job/[0-9]+/?$"),
            "malaysia.indeed.com" => path is "/viewjob" or "/rc/clk" &&
                !string.IsNullOrWhiteSpace(JobSourceUrlMapper.ExtractExternalJobId(uri, "indeed")),
            "my.hiredly.com" => Regex.IsMatch(path, @"^/jobs/[A-Za-z0-9_-]+/?$"),
            "www.ricebowl.my" or "www.maukerja.my" => Regex.IsMatch(path, @"^/(?:[a-z]{2}/)?job/[A-Za-z0-9]{10}(?:-[^/]+)?/?$"),
            _ => false
        };
        return recognized ? Destination.RecognizedJobPlatform : Destination.Unknown;
    }

    public ApplicationLinkSelection Select(Guid jobId, IEnumerable<(JobSourceListing Listing, string Code)> rows,
        DateTimeOffset now, EmployerAttribution? trusted = null)
    {
        var options = new List<ApplicationOption>();
        foreach (var (row, code) in rows)
        {
            var state = lifecycle.Evaluate(row, code, now);
            var retained = ApplicationEvidence.Read(row.ApplicationUrlsJson);
            foreach (var entry in retained)
                Evaluate(entry.Url, entry.ObservedAt);
            if (!retained.Any(x => x.Url == row.OriginalUrl))
                Evaluate(row.OriginalUrl, row.LastVerifiedAt ?? row.LastSeenAt);

            void Evaluate(string url, DateTimeOffset observedAt)
            {
                var category = ApplicationEvidence.IsNavigationUrl(url) ? Classify(url, jobId, trusted) : Destination.Invalid;
                var reason = string.IsNullOrWhiteSpace(url) ? LinkReason.Missing
                    : category == Destination.Invalid ? LinkReason.Invalid
                    : category == Destination.Aggregator ? LinkReason.Excluded
                    : category == Destination.Unknown ? LinkReason.UnknownDestination
                    : !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? LinkReason.RequiresHttps
                    : row.JobId != jobId || jobId == Guid.Empty || row.Id == Guid.Empty ||
                        row.JobSourceId == Guid.Empty || string.IsNullOrWhiteSpace(code) ? LinkReason.MissingAttribution
                    : state is not (Availability.Active or Availability.Candidate) ? LinkReason.Lifecycle
                    : LinkReason.Eligible;
                options.Add(new(reason == LinkReason.Eligible ? url : null, category, row.Id, code,
                    state, state == Availability.Active, reason, observedAt));
            }
        }
        var ordered = options.OrderBy(x => x.Reason).ThenByDescending(x => x.Verified)
            .ThenBy(x => x.Category).ThenByDescending(x => x.EvidenceAt).ThenBy(x => x.SourceCode, StringComparer.Ordinal)
            .ThenBy(x => x.Url, StringComparer.Ordinal).ThenBy(x => x.ListingId).ToArray();
        return new(ordered.FirstOrDefault(x => x.Reason == LinkReason.Eligible), ordered);
    }
}
