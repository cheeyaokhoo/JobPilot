using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Application.Discovery.Templates;

namespace JobPilot.Infrastructure.Discovery.DirectSources;

/// <summary>
/// Shared direct-source adapter: discovery by sitemap (preferred; lastmod-filtered when it carries a
/// recency signal) or by paged list pages, and detail extraction by a versioned template. Every
/// request goes through <see cref="IPoliteHttpFetcher"/>. Source-specific classes only supply
/// configuration and, when needed, small post-processing.
/// </summary>
public abstract class TemplateDirectSourceAdapter : IDirectJobSourceAdapter, Scheduling.ITemplateBudgetOverride
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);
    private readonly IPoliteHttpFetcher _fetcher;
    private readonly DiscoveryTemplateLibrary _templates;
    private readonly string _defaultUserAgent;
    private readonly Regex? _detailUrlPattern;
    private readonly Regex? _externalIdPattern;
    private readonly Regex? _childSitemapPattern;

    protected TemplateDirectSourceAdapter(string sourceCode, DirectSourceOptions options, string defaultUserAgent, IPoliteHttpFetcher fetcher, DiscoveryTemplateLibrary templates)
    {
        SourceCode = sourceCode;
        Options = options;
        Politeness = options.ToPoliteness(defaultUserAgent);
        _fetcher = fetcher;
        _templates = templates;
        _defaultUserAgent = defaultUserAgent;
        _detailUrlPattern = Compile(options.DetailUrlPattern);
        _externalIdPattern = Compile(options.ExternalIdPattern);
        _childSitemapPattern = Compile(options.ChildSitemapPattern);
        UnavailableReason = ValidateConfiguration(options);
    }

    public string SourceCode { get; }
    public DirectSourceOptions Options { get; }
    public CrawlPoliteness Politeness { get; }
    public bool IsOperational => UnavailableReason is null;
    public string? UnavailableReason { get; }
    public IReadOnlyCollection<string> SharedIdentitySourceCodes => Options.SharedIdentitySources;
    public bool MatchesLegacySlugExternalIds => Options.MatchLegacySlugExternalIds;

    /// <summary>Clock used for lastmod filtering and expiry checks; overridable in tests.</summary>
    public Func<DateTimeOffset> UtcNow { get; init; } = () => DateTimeOffset.UtcNow;

    public Task<IReadOnlyList<DirectSourceCandidate>> DiscoverCandidatesAsync(CrawlSession session, CancellationToken cancellationToken) =>
        string.Equals(Options.DiscoveryMode, DirectDiscoveryModes.List, StringComparison.OrdinalIgnoreCase)
            ? DiscoverFromListPagesAsync(session, cancellationToken)
            : DiscoverFromSitemapAsync(session, cancellationToken);

    public async Task<DirectDetailResult> FetchDetailAsync(CrawlSession session, DirectSourceCandidate candidate, CancellationToken cancellationToken)
    {
        var page = await _fetcher.GetAsync(new Uri(candidate.Url), session, cancellationToken);
        if (page.Classification == FetchClassification.Gone) return new DirectDetailResult { Gone = true, FailureReason = page.Reason };
        if (page.Classification != FetchClassification.Ok)
            return new DirectDetailResult { FailureReason = $"{candidate.Url}: {page.Reason}" };
        return ExtractDetail(page.Body, candidate);
    }

    /// <summary>Extracts one detail page with the configured template (no network; used by tests and offline replay).</summary>
    public DirectDetailResult ExtractDetail(string html, DirectSourceCandidate candidate)
    {
        var extractor = new TemplateDrivenExtractor(_templates.Get(Options.DetailTemplate));
        var document = extractor.ExtractDetail(html);
        var health = extractor.LastDetailHealth;
        var hits = health?.RequiredFieldHits.Values.Sum() ?? 0;
        var total = health?.RequiredFieldTotals.Values.Sum() ?? 0;
        if (document is null || health is null || !health.IsHealthy)
        {
            return new DirectDetailResult
            {
                RequiredFieldHits = hits,
                RequiredFieldTotal = Math.Max(total, 1),
                FailureReason = $"{candidate.Url}: required template fields missing ({string.Join(", ", health?.MissingFieldNames ?? ["all"])})"
            };
        }

        if (this is RicebowlMauKerjaAdapter && candidate.ExternalJobId != document.Get("externalId"))
            return new DirectDetailResult { RequiredFieldHits = hits, RequiredFieldTotal = total,
                FailureReason = "Detail identifier differs from the observed sitemap identifier." };

        var listing = ExtractedJobMapper.ToRawListing(document, candidate, UtcNow());
        listing = listing is null ? null : PostProcess(listing, document, candidate);
        return new DirectDetailResult { Listing = listing, RequiredFieldHits = hits, RequiredFieldTotal = total };
    }

    /// <summary>A copy of this adapter with a lower (never higher) per-run request budget, for manual test runs.</summary>
    public IDirectJobSourceAdapter WithMaxRequests(int maxRequests)
    {
        var copy = (DirectSourceOptions)Options.Clone();
        copy.MaxRequestsPerRun = Math.Clamp(maxRequests, 1, Options.MaxRequestsPerRun);
        return Recreate(copy, _defaultUserAgent, _fetcher, _templates);
    }

    protected abstract TemplateDirectSourceAdapter Recreate(DirectSourceOptions options, string defaultUserAgent, IPoliteHttpFetcher fetcher, DiscoveryTemplateLibrary templates);

    /// <summary>Source-specific adjustments after the shared mapping.</summary>
    protected virtual RawJobListing PostProcess(RawJobListing listing, ExtractedDocument document, DirectSourceCandidate candidate) => listing;

    /// <summary>Phase 2F <see cref="IJobSourceAdapter"/> entry point: a full (non-incremental) crawl within the budget.</summary>
    public async IAsyncEnumerable<RawJobListing> DiscoverAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var session = new CrawlSession(SourceCode, Politeness);
        foreach (var candidate in await DiscoverCandidatesAsync(session, cancellationToken))
        {
            if (session.IsExhausted) yield break;
            DirectDetailResult detail;
            try { detail = await FetchDetailAsync(session, candidate, cancellationToken); }
            catch (CrawlBudgetExhaustedException) { yield break; }
            if (detail.Listing is not null) yield return detail.Listing;
        }
    }

    private async Task<IReadOnlyList<DirectSourceCandidate>> DiscoverFromSitemapAsync(CrawlSession session, CancellationToken cancellationToken)
    {
        var root = await FetchRequiredAsync(Options.SitemapUrl!, session, cancellationToken);
        var document = SitemapParser.Parse(root);
        var entries = new List<SitemapEntry>();
        if (document.IsIndex && this is not RicebowlMauKerjaAdapter)
        {
            foreach (var child in document.Entries.Where(x => SameOrigin(x.Location) &&
                (_childSitemapPattern is null || _childSitemapPattern.IsMatch(x.Location)))
                .Take(Math.Max(1, Options.MaxChildSitemaps)))
            {
                var parsed = SitemapParser.Parse(await FetchRequiredAsync(child.Location, session, cancellationToken));
                if (!parsed.IsIndex) entries.AddRange(parsed.Entries);
            }
        }
        else if (document.IsIndex)
        {
            var children = SelectChildren(document.Entries);
            if (children.Count == 0) throw new InvalidDataException("No eligible job sitemap children.");
            var usable = 0;
            foreach (var child in children)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var childXml = await FetchRequiredAsync(child.Location, session, cancellationToken);
                    var childDocument = SitemapParser.Parse(childXml);
                    if (childDocument.IsIndex || !childDocument.Entries.Any(IsDetail))
                        throw new InvalidDataException("No matching job URLs.");
                    entries.AddRange(childDocument.Entries);
                    usable++;
                }
                catch (CrawlBudgetExhaustedException)
                {
                    session.SitemapFailures.Add($"Partial coverage: budget exhausted at {child.Location}");
                    break;
                }
                catch (Exception ex) when (ex is System.Xml.XmlException or InvalidDataException or HttpRequestException)
                {
                    session.SitemapFailures.Add($"Partial coverage: {child.Location} ({ex.GetType().Name})");
                }
            }
            if (usable == 0) throw new InvalidDataException("No usable job sitemap children.");
        }
        else
        {
            entries.AddRange(document.Entries);
        }

        return SelectSitemapCandidates(entries);
    }

    private bool SameOrigin(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        uri.Host == new Uri(Options.SitemapUrl!).Host;

    private bool IsDetail(SitemapEntry entry) =>
        (_detailUrlPattern is null || _detailUrlPattern.IsMatch(entry.Location)) &&
        (this is not RicebowlMauKerjaAdapter || SameOrigin(entry.Location));

    private IReadOnlyList<SitemapEntry> SelectChildren(IReadOnlyList<SitemapEntry> entries)
    {
        var prefix = SourceCode == "ricebowl" ? "/rb_job" : "/mk_job";
        var eligible = new Dictionary<string, (SitemapEntry Entry, int Number)>(StringComparer.Ordinal);
        foreach (var item in entries)
        {
            if (!SameOrigin(item.Location)) continue;
            var uri = new Uri(item.Location);
            var path = uri.AbsolutePath;
            if (uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                _childSitemapPattern?.IsMatch(path) != true || !path.StartsWith(prefix, StringComparison.Ordinal) ||
                !path.EndsWith(".xml", StringComparison.Ordinal) ||
                !int.TryParse(path[prefix.Length..^4], out var number) || number < 1) continue;
            if (!eligible.TryGetValue(path, out var old) || old.Entry.LastModified is null ||
                item.LastModified > old.Entry.LastModified)
                eligible[path] = (item with { Location = uri.AbsoluteUri }, number);
        }
        var now = UtcNow();
        var dated = eligible.Values.All(x => x.Entry.LastModified <= now);
        return eligible.Values.OrderByDescending(x => dated ? x.Entry.LastModified : null)
            .ThenBy(x => x.Number).ThenBy(x => x.Entry.Location, StringComparer.Ordinal)
            .Take(Math.Clamp(Options.MaxChildSitemaps, 1, 2)).Select(x => x.Entry).ToArray();
    }

    /// <summary>Applies the detail-URL filter, the lastmod window (when informative) and newest-first ordering.</summary>
    public IReadOnlyList<DirectSourceCandidate> SelectSitemapCandidates(IReadOnlyList<SitemapEntry> entries)
    {
        var jobEntries = entries.Where(IsDetail).ToList();
        IEnumerable<SitemapEntry> selected = jobEntries;
        if (SitemapParser.HasInformativeLastModified(jobEntries, TimeSpan.FromHours(12)))
        {
            var cutoff = UtcNow().UtcDateTime.Date.AddDays(-Math.Max(0, Options.LastModifiedDays));
            selected = jobEntries
                .Where(entry => entry.LastModified is not null && entry.LastModified.Value >= cutoff)
                .OrderByDescending(entry => entry.LastModified);
        }

        var candidates = selected.Select(entry => new DirectSourceCandidate(entry.Location, ExtractExternalId(entry.Location), entry.LastModified));
        if (this is not RicebowlMauKerjaAdapter) return candidates.Take(Math.Max(1, Options.MaxCandidates)).ToList();
        return candidates
            .Where(candidate => candidate.CanonicalUrl is not null)
            .GroupBy(candidate => candidate.CanonicalUrl, StringComparer.Ordinal)
            .Select(group => group.OrderByDescending(x => x.LastModified).ThenBy(x => x.Url, StringComparer.Ordinal).First())
            .Take(Math.Clamp(Options.MaxCandidates, 1, 2000))
            .ToList();
    }

    private async Task<IReadOnlyList<DirectSourceCandidate>> DiscoverFromListPagesAsync(CrawlSession session, CancellationToken cancellationToken)
    {
        var template = _templates.Get(Options.ListTemplate!);
        var candidates = new List<DirectSourceCandidate>();
        for (var page = 1; page <= Math.Max(1, Options.ListPages); page++)
        {
            if (session.IsExhausted) break;
            var url = Options.ListUrlTemplate!.Replace("{page}", page.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            string html;
            try { html = await FetchRequiredAsync(url, session, cancellationToken); }
            catch (CrawlBudgetExhaustedException) { break; }
            var cards = ExtractListPage(template, html, out var health);
            if (page == 1 && (cards.Count == 0 || health.RequiredFieldSuccessRate < 0.8))
                throw new InvalidOperationException($"List template '{Options.ListTemplate}' may be broken: {cards.Count} cards, required-field rate {health.RequiredFieldSuccessRate:P0}.");
            if (cards.Count == 0) break;
            candidates.AddRange(cards);
            if (candidates.Count >= Options.MaxCandidates) break;
        }
        return candidates.Take(Math.Max(1, Options.MaxCandidates)).ToList();
    }

    /// <summary>Extracts candidates from one list page (no network).</summary>
    public IReadOnlyList<DirectSourceCandidate> ExtractListPage(SourceTemplate template, string html, out TemplateHealthReport health)
    {
        var extractor = new TemplateDrivenExtractor(template);
        var cards = extractor.ExtractListings(html);
        health = extractor.LastListingHealth;
        return cards
            .Where(card => !string.IsNullOrWhiteSpace(card.Url))
            .Select(card => new DirectSourceCandidate(card.Url!, card.Get("externalId") ?? ExtractExternalId(card.Url!), null)
                { CardApplicationUrl = card.Get("applicationUrl") })
            .ToList();
    }

    public string? ExtractExternalId(string url)
    {
        if (_externalIdPattern is null) return null;
        var match = _externalIdPattern.Match(url);
        return match.Success && match.Groups["id"].Success ? match.Groups["id"].Value : null;
    }

    private async Task<string> FetchRequiredAsync(string url, CrawlSession session, CancellationToken cancellationToken)
    {
        var page = await _fetcher.GetAsync(new Uri(url), session, cancellationToken);
        if (page.Classification != FetchClassification.Ok)
            throw new InvalidDataException($"Discovery page {url} could not be read: {page.Reason}.");
        return page.Body;
    }

    private static Regex? Compile(string? pattern) =>
        string.IsNullOrWhiteSpace(pattern) ? null : new Regex(pattern, RegexOptions.CultureInvariant, RegexTimeout);

    private static string? ValidateConfiguration(DirectSourceOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.DetailTemplate)) return "No detail template is configured.";
        var listMode = string.Equals(options.DiscoveryMode, DirectDiscoveryModes.List, StringComparison.OrdinalIgnoreCase);
        if (listMode && (string.IsNullOrWhiteSpace(options.ListUrlTemplate) || string.IsNullOrWhiteSpace(options.ListTemplate)))
            return "List discovery needs ListUrlTemplate and ListTemplate.";
        if (!listMode && string.IsNullOrWhiteSpace(options.SitemapUrl)) return "Sitemap discovery needs SitemapUrl.";
        return null;
    }
}

/// <summary>Hiredly Malaysia (my.hiredly.com): list pages (__NEXT_DATA__) or sitemap, detail JSON-LD + __NEXT_DATA__.</summary>
public sealed class HiredlyAdapter(DirectSourceOptions options, string defaultUserAgent, IPoliteHttpFetcher fetcher, DiscoveryTemplateLibrary templates)
    : TemplateDirectSourceAdapter("hiredly", options, defaultUserAgent, fetcher, templates)
{
    protected override TemplateDirectSourceAdapter Recreate(DirectSourceOptions options, string defaultUserAgent, IPoliteHttpFetcher fetcher, DiscoveryTemplateLibrary templates) =>
        new HiredlyAdapter(options, defaultUserAgent, fetcher, templates) { UtcNow = UtcNow };
}

/// <summary>
/// Ricebowl (English) and MauKerja (Malay) share one platform and one job database; the same class
/// serves both, distinguished by the <c>JobSource</c> code and its configuration (domain, sitemap).
/// </summary>
public sealed class RicebowlMauKerjaAdapter(string sourceCode, DirectSourceOptions options, string defaultUserAgent, IPoliteHttpFetcher fetcher, DiscoveryTemplateLibrary templates)
    : TemplateDirectSourceAdapter(sourceCode, options, defaultUserAgent, fetcher, templates)
{
    public static readonly string[] SupportedSourceCodes = ["ricebowl", "maukerja"];

    protected override TemplateDirectSourceAdapter Recreate(DirectSourceOptions options, string defaultUserAgent, IPoliteHttpFetcher fetcher, DiscoveryTemplateLibrary templates) =>
        new RicebowlMauKerjaAdapter(SourceCode, options, defaultUserAgent, fetcher, templates) { UtcNow = UtcNow };
}
