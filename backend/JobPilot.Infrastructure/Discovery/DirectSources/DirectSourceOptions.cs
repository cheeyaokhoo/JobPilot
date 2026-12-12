using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Application.Discovery.Templates;
using Microsoft.Extensions.Options;

namespace JobPilot.Infrastructure.Discovery.DirectSources;

/// <summary>Configuration section <c>Discovery:DirectSources</c>.</summary>
public sealed class DirectCrawlOptions
{
    public int RecentlySeenDays { get; set; } = 3;
    public double MinimumTemplateHealthPercent { get; set; } = 80;
    public int MinimumPagesForHealthCheck { get; set; } = 3;
    public string UserAgent { get; set; } = CrawlPoliteness.DefaultUserAgent;
    public Dictionary<string, DirectSourceOptions> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public DirectSourceRunSettings ToRunSettings() => new()
    {
        RecentlySeenDays = RecentlySeenDays,
        MinimumTemplateHealthPercent = MinimumTemplateHealthPercent,
        MinimumPagesForHealthCheck = MinimumPagesForHealthCheck
    };
}

public static class DirectDiscoveryModes
{
    public const string Sitemap = "sitemap";
    public const string List = "list";
}

/// <summary>Per-source crawl configuration (<c>Discovery:DirectSources:Sources:{code}</c>).</summary>
public sealed class DirectSourceOptions : ICloneable
{
    public object Clone() => MemberwiseClone();

    /// <summary><c>sitemap</c> (preferred) or <c>list</c> (paged list pages).</summary>
    public string DiscoveryMode { get; set; } = DirectDiscoveryModes.Sitemap;

    /// <summary>Sitemap index or URL set to start from.</summary>
    public string? SitemapUrl { get; set; }

    /// <summary>Regex selecting the child sitemaps of an index that list job pages.</summary>
    public string? ChildSitemapPattern { get; set; }

    /// <summary>How many matching child sitemaps to read per run (the first is the newest for Ricebowl/MauKerja).</summary>
    public int MaxChildSitemaps { get; set; } = 1;

    /// <summary>When lastmod is informative, only URLs modified within this many days are candidates.</summary>
    public int LastModifiedDays { get; set; } = 2;

    /// <summary>List page URL with a <c>{page}</c> placeholder (list mode).</summary>
    public string? ListUrlTemplate { get; set; }
    public int ListPages { get; set; } = 3;
    public string? ListTemplate { get; set; }
    public string DetailTemplate { get; set; } = "";

    /// <summary>Regex every job detail URL must match; sitemap entries that do not match are ignored.</summary>
    public string? DetailUrlPattern { get; set; }

    /// <summary>Regex with a named group <c>id</c> extracting the external id from a detail URL.</summary>
    public string? ExternalIdPattern { get; set; }

    public int MaxCandidates { get; set; } = 2000;
    public string[] SharedIdentitySources { get; set; } = [];
    public bool MatchLegacySlugExternalIds { get; set; }

    public double MinimumDelaySeconds { get; set; } = 3;
    public double MaximumDelaySeconds { get; set; } = 6;
    public int MaxRequestsPerRun { get; set; } = 150;
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxTransientRetries { get; set; } = 2;
    public string? UserAgent { get; set; }

    public CrawlPoliteness ToPoliteness(string defaultUserAgent) => new()
    {
        MinimumDelaySeconds = MinimumDelaySeconds,
        MaximumDelaySeconds = MaximumDelaySeconds,
        MaxRequestsPerRun = MaxRequestsPerRun,
        TimeoutSeconds = TimeoutSeconds,
        MaxTransientRetries = MaxTransientRetries,
        UserAgent = string.IsNullOrWhiteSpace(UserAgent) ? defaultUserAgent : UserAgent
    };
}

/// <summary>Loads the versioned templates once from <c>Discovery:Templates:Directory</c>.</summary>
public sealed class DiscoveryTemplateLibrary
{
    private readonly Lazy<IReadOnlyDictionary<string, SourceTemplate>> _templates;

    public DiscoveryTemplateLibrary(IOptions<TemplateOptions> options)
        : this(ResolveDirectory(options.Value.Directory)) { }

    public DiscoveryTemplateLibrary(string directory) =>
        _templates = new Lazy<IReadOnlyDictionary<string, SourceTemplate>>(() => TemplateCatalog.LoadFromDirectory(directory));

    public SourceTemplate Get(string name) =>
        _templates.Value.TryGetValue(name, out var template)
            ? template
            : throw new InvalidOperationException($"Extraction template '{name}' was not found.");

    private static string ResolveDirectory(string configured) =>
        Path.IsPathRooted(configured) ? configured : Path.Combine(AppContext.BaseDirectory, configured);
}
