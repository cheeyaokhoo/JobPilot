using System.Globalization;
using System.Xml;

namespace JobPilot.Application.Discovery.DirectSources;

public sealed record SitemapEntry(string Location, DateTimeOffset? LastModified);

/// <summary>A parsed sitemap: either a sitemap index (child sitemaps) or a URL set (pages).</summary>
public sealed record SitemapDocument(bool IsIndex, IReadOnlyList<SitemapEntry> Entries);

/// <summary>
/// Streaming parser for sitemaps.org XML (urlset and sitemapindex). DTDs are prohibited and external
/// resources are never resolved. Only <c>loc</c> and <c>lastmod</c> are read.
/// </summary>
public static class SitemapParser
{
    public static SitemapDocument Parse(string xml, int maxEntries = 100_000)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true
        };
        var entries = new List<SitemapEntry>();
        var isIndex = false;
        string? location = null;
        DateTimeOffset? lastModified = null;
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        reader.Read();
        while (!reader.EOF)
        {
            // ReadElementContentAsString already moves to the next node, so it must not be followed by Read().
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "loc")
            {
                location = reader.ReadElementContentAsString().Trim();
                continue;
            }
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "lastmod")
            {
                lastModified = ParseLastModified(reader.ReadElementContentAsString());
                continue;
            }
            if (reader.NodeType == XmlNodeType.Element)
            {
                if (reader.LocalName == "sitemapindex") isIndex = true;
                if (reader.LocalName is "url" or "sitemap")
                {
                    location = null;
                    lastModified = null;
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName is "url" or "sitemap")
            {
                if (!string.IsNullOrWhiteSpace(location)) entries.Add(new SitemapEntry(location, lastModified));
                if (entries.Count >= maxEntries) break;
            }
            reader.Read();
        }
        return new SitemapDocument(isIndex, entries);
    }

    /// <summary>W3C datetime forms used by sitemaps: date only (UTC midnight) or full timestamp.</summary>
    public static DateTimeOffset? ParseLastModified(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim();
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            return parsed;
        return null;
    }

    /// <summary>
    /// True when lastmod values carry a recency signal. A sitemap whose every lastmod falls within
    /// <paramref name="minimumSpread"/> is a generation timestamp (Hiredly stamps all 6,000+ URLs with
    /// the same minute), so filtering by it would be meaningless.
    /// </summary>
    public static bool HasInformativeLastModified(IReadOnlyList<SitemapEntry> entries, TimeSpan minimumSpread)
    {
        var values = entries.Where(entry => entry.LastModified is not null).Select(entry => entry.LastModified!.Value).ToList();
        if (values.Count < 2) return false;
        return values.Max() - values.Min() >= minimumSpread;
    }
}
