using System.Text.Json;
using System.Text.RegularExpressions;

namespace JobPilot.Application.Discovery.Templates;

/// <summary>
/// Generic, template-driven extractor. The extractor contains no per-source selectors: everything
/// source-specific lives in a <see cref="SourceTemplate"/> loaded by <see cref="TemplateCatalog"/>.
/// Instances are cheap but not thread-safe (they remember the health of the last extraction).
/// </summary>
public sealed class TemplateDrivenExtractor
{
    private const string UrlField = "url";
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);
    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private static readonly Regex UrlPlaceholderPattern = new(
        @"\{(?<name>[A-Za-z_][A-Za-z0-9_]*)\}",
        RegexOptions.CultureInvariant,
        RegexTimeout);

    private readonly SourceTemplate _template;

    public TemplateDrivenExtractor(SourceTemplate template)
    {
        _template = template ?? throw new ArgumentNullException(nameof(template));
    }

    /// <summary>The versioned template that drives this extractor.</summary>
    public SourceTemplate Template => _template;

    /// <summary>Required-field health of the most recent <see cref="ExtractListings"/> call.</summary>
    public TemplateHealthReport LastListingHealth { get; private set; } = TemplateHealthReport.Empty;

    /// <summary>Required-field health of the most recent <see cref="ExtractDetail"/> call, or null when no detail was extracted.</summary>
    public TemplateHealthReport? LastDetailHealth { get; private set; }

    /// <summary>
    /// Extracts search-result cards from an HTML list page. Cards come from the embedded JSON state
    /// declared by the template; when that state is missing or no longer has the expected shape, the
    /// template's HTML card selector is used as a fallback. Never throws for an ordinary structure
    /// change: it returns an empty list and a failed health report instead.
    /// </summary>
    public IReadOnlyList<ExtractedListing> ExtractListings(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        LastListingHealth = TemplateHealthReport.Empty;

        var listing = _template.Listing;
        if (listing is null || _template.DocumentType != SourceTemplateDocumentTypes.Html)
        {
            return [];
        }

        var document = HtmlDocument.Parse(html);
        var ownedDocuments = new List<JsonDocument>();
        try
        {
            var states = ResolveStates(document, html, ownedDocuments);
            var cards = ResolveCards(document, states);
            var listings = new List<ExtractedListing>(cards.Count);

            foreach (var card in cards)
            {
                var context = new EvaluationContext
                {
                    States = states,
                    CardNode = card.Html,
                    CardJson = card.Json,
                    RawText = html
                };

                var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
                foreach (var pair in listing.Fields)
                {
                    if (pair.Key is null) continue;
                    fields[pair.Key] = EvaluateField(pair.Value, context);
                }

                var url = ResolveUrl(listing, context, fields);
                listings.Add(new ExtractedListing(fields, url));
            }

            LastListingHealth = BuildHealth(
                listing.RequiredFields,
                listings,
                static (record, field) => string.Equals(field, UrlField, StringComparison.OrdinalIgnoreCase)
                    ? record.Url
                    : GetField(record.Fields, field));

            return listings;
        }
        finally
        {
            foreach (var ownedDocument in ownedDocuments)
            {
                ownedDocument.Dispose();
            }
        }
    }

    /// <summary>
    /// Extracts a single job-detail document. For <c>html</c> templates, css/attr/regex strategies run
    /// against the whole document and json strategies run against the root of a resolved embedded state
    /// (an optional <c>stateName:</c> prefix selects the state); jsonld strategies search the JSON-LD
    /// JobPosting objects. For <c>markdown</c> templates only regex and constant strategies apply.
    /// Returns null when the template has no detail rules or the input is empty.
    /// </summary>
    public ExtractedDocument? ExtractDetail(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        LastDetailHealth = null;

        var detail = _template.Detail;
        if (detail is null || string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        if (_template.DocumentType == SourceTemplateDocumentTypes.Markdown)
        {
            var markdownContext = new EvaluationContext
            {
                States = new ResolvedStates(),
                IsDetail = true,
                RawText = html
            };
            return FinishDetail(detail, ExtractDocumentFields(detail, markdownContext));
        }

        if (_template.DocumentType != SourceTemplateDocumentTypes.Html)
        {
            return null;
        }

        var document = HtmlDocument.Parse(html);
        var ownedDocuments = new List<JsonDocument>();
        try
        {
            var states = ResolveStates(document, html, ownedDocuments);
            var context = new EvaluationContext
            {
                Document = document,
                States = states,
                IsDetail = true,
                RawText = html
            };
            return FinishDetail(detail, ExtractDocumentFields(detail, context));
        }
        finally
        {
            foreach (var ownedDocument in ownedDocuments)
            {
                ownedDocument.Dispose();
            }
        }
    }

    private ExtractedDocument FinishDetail(DetailTemplate detail, ExtractedDocument document)
    {
        LastDetailHealth = BuildHealth(
            detail.RequiredFields,
            [document],
            static (record, field) => string.Equals(field, UrlField, StringComparison.OrdinalIgnoreCase)
                ? record.Url
                : GetField(record.Fields, field));
        return document;
    }

    private static ExtractedDocument ExtractDocumentFields(DetailTemplate detail, EvaluationContext context)
    {
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var pair in detail.Fields)
        {
            if (pair.Key is null) continue;
            fields[pair.Key] = EvaluateField(pair.Value, context);
        }

        string? url = null;
        if (TryGetStrategies(detail.Fields, UrlField, out var urlStrategies))
        {
            url = EvaluateField(urlStrategies, context);
        }

        // A scalar field strategy selects the first hit. Never stitch together different offices.
        if (fields.ContainsKey("streetAddress"))
        {
            var postings = context.States.JsonLdJobPostings;
            static bool Multiple(JsonElement node) => node.ValueKind == JsonValueKind.Array &&
                (node.GetArrayLength() != 1 || Multiple(node[0]));
            var locations = postings.SelectMany(p => JsonPathExpression.Parse("jobLocation").Select(p)).ToArray();
            var addresses = postings.SelectMany(p => JsonPathExpression.Parse("jobLocation.address").Select(p)).ToArray();
            if (postings.Count > 1 || locations.Length > 1 || locations.Any(Multiple) ||
                addresses.Length > 1 || addresses.Any(Multiple))
                fields["workplaceConflict"] = "true";
        }
        return new ExtractedDocument(fields, url);
    }

    private List<CardContext> ResolveCards(HtmlDocument document, ResolvedStates states)
    {
        var listing = _template.Listing!;
        var cards = new List<CardContext>();

        if (string.Equals(listing.CardsStrategy, CardStrategies.JsonArray, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(listing.CardsState) &&
            !string.IsNullOrWhiteSpace(listing.CardsJsonPath) &&
            states.States.TryGetValue(listing.CardsState, out var state))
        {
            try
            {
                foreach (var selected in JsonPathExpression.Parse(listing.CardsJsonPath).Select(state))
                {
                    if (selected.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in selected.EnumerateArray())
                        {
                            cards.Add(new CardContext { Json = item });
                        }
                    }
                    else if (selected.ValueKind == JsonValueKind.Object)
                    {
                        cards.Add(new CardContext { Json = selected });
                    }
                }
            }
            catch (FormatException)
            {
                cards.Clear();
            }
        }

        if (cards.Count == 0 && !string.IsNullOrWhiteSpace(listing.CardSelector))
        {
            foreach (var node in document.QuerySelectorAll(listing.CardSelector))
            {
                cards.Add(new CardContext { Html = node });
            }
        }

        return cards;
    }

    private static string? EvaluateField(IEnumerable<FieldStrategy?>? strategies, EvaluationContext context)
    {
        if (strategies is null) return null;

        foreach (var strategy in strategies)
        {
            if (strategy is null || string.IsNullOrWhiteSpace(strategy.Strategy)) continue;
            var normalized = NormalizeValue(TryEvaluate(strategy, context));
            if (normalized is not null) return normalized;
        }

        return null;
    }

    private static string? TryEvaluate(FieldStrategy strategy, EvaluationContext context)
    {
        try
        {
            return strategy.Strategy.Trim().ToLowerInvariant() switch
            {
                FieldStrategyKinds.Json => EvaluateJsonStrategy(strategy, context),
                FieldStrategyKinds.Css => EvaluateCssStrategy(strategy, context),
                FieldStrategyKinds.Attr => EvaluateAttributeStrategy(strategy, context),
                FieldStrategyKinds.Regex => EvaluateRegexStrategy(strategy, context),
                FieldStrategyKinds.JsonLd => EvaluateJsonLdStrategy(strategy, context),
                FieldStrategyKinds.Constant => strategy.Value,
                _ => null
            };
        }
        catch (Exception exception) when (exception is FormatException or JsonException or RegexParseException or ArgumentException)
        {
            // A broken template strategy must not abort the whole extraction; it simply yields no value.
            return null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private static string? EvaluateJsonStrategy(FieldStrategy strategy, EvaluationContext context)
    {
        if (string.IsNullOrWhiteSpace(strategy.Path)) return null;

        if (context.CardJson is { } cardJson)
        {
            return SelectJsonValue(cardJson, JsonPathExpression.Parse(strategy.Path), strategy);
        }

        if (!context.IsDetail) return null;

        var rawPath = strategy.Path.Trim();
        string? stateName = null;
        var pathText = rawPath;
        var dollarIndex = rawPath.IndexOf('$');
        var colonIndex = rawPath.IndexOf(':');
        if (colonIndex > 0 && (dollarIndex < 0 || colonIndex < dollarIndex))
        {
            stateName = rawPath[..colonIndex].Trim();
            pathText = rawPath[(colonIndex + 1)..].Trim();
        }

        if (pathText.Length == 0) return null;
        var expression = JsonPathExpression.Parse(pathText);

        if (!string.IsNullOrEmpty(stateName))
        {
            return context.States.States.TryGetValue(stateName, out var selectedState)
                ? SelectJsonValue(selectedState, expression, strategy)
                : null;
        }

        foreach (var state in context.States.States.Values)
        {
            var value = SelectJsonValue(state, expression, strategy);
            if (value is not null) return value;
        }

        return null;
    }

    private static string? EvaluateCssStrategy(FieldStrategy strategy, EvaluationContext context)
    {
        if (string.IsNullOrWhiteSpace(strategy.Selector)) return null;
        var root = ResolveHtmlRoot(context);
        if (root is null) return null;
        return ApplyPattern(strategy, CssSelector.ExtractValue(root, strategy.Selector, includeSelf: true));
    }

    private static string? EvaluateAttributeStrategy(FieldStrategy strategy, EvaluationContext context)
    {
        if (string.IsNullOrWhiteSpace(strategy.Selector) || string.IsNullOrWhiteSpace(strategy.Attribute)) return null;
        var root = ResolveHtmlRoot(context);
        if (root is null) return null;
        var node = CssSelector.QuerySelector(root, strategy.Selector, includeSelf: true);
        return node is null ? null : ApplyPattern(strategy, node.GetAttribute(strategy.Attribute));
    }

    private static string? EvaluateRegexStrategy(FieldStrategy strategy, EvaluationContext context)
    {
        if (string.IsNullOrWhiteSpace(strategy.Pattern)) return null;
        var input = context.CardJson is { } cardJson
            ? cardJson.GetRawText()
            : context.CardNode is { } cardNode
                ? cardNode.GetRawTextContent()
                : context.RawText;
        return ApplyPattern(strategy, input);
    }

    private static string? EvaluateJsonLdStrategy(FieldStrategy strategy, EvaluationContext context)
    {
        if (string.IsNullOrWhiteSpace(strategy.Path)) return null;
        var expression = JsonPathExpression.Parse(strategy.Path);
        foreach (var posting in context.States.JsonLdJobPostings)
        {
            var value = SelectJsonValue(posting, expression, strategy);
            if (value is not null) return value;
        }

        return null;
    }

    private static HtmlNode? ResolveHtmlRoot(EvaluationContext context) =>
        context.CardNode ?? (context.IsDetail ? context.Document?.Root : null);

    private static string? SelectJsonValue(JsonElement root, JsonPathExpression expression, FieldStrategy strategy)
    {
        foreach (var selected in expression.Select(root))
        {
            var value = JsonPathExpression.ToFieldValue(selected);
            var normalized = NormalizeValue(value);
            if (normalized is null) continue;
            return ApplyPattern(strategy, normalized);
        }

        return null;
    }

    private static string? ApplyPattern(FieldStrategy strategy, string? value)
    {
        var text = NormalizeValue(value);
        if (text is null) return null;
        if (string.IsNullOrWhiteSpace(strategy.Pattern)) return text;

        var regex = new Regex(strategy.Pattern, RegexOptions.None, RegexTimeout);
        var match = regex.Match(text);
        if (!match.Success) return null;
        if (strategy.Group == 0) return match.Value;

        var groupIndex = strategy.Group > 0 ? strategy.Group : 1;
        if (groupIndex < match.Groups.Count && match.Groups[groupIndex].Success)
        {
            return match.Groups[groupIndex].Value;
        }

        return match.Value;
    }

    private static string? ResolveUrl(ListingTemplate listing, EvaluationContext context, Dictionary<string, string?> fields)
    {
        if (TryGetStrategies(listing.Fields, UrlField, out var urlStrategies))
        {
            var direct = EvaluateField(urlStrategies, context);
            if (direct is not null) return direct;
        }

        return string.IsNullOrWhiteSpace(listing.UrlTemplate)
            ? null
            : ExpandUrlTemplate(listing.UrlTemplate, fields);
    }

    private static string? ExpandUrlTemplate(string template, IReadOnlyDictionary<string, string?> fields)
    {
        var unresolved = false;
        var expanded = UrlPlaceholderPattern.Replace(template, match =>
        {
            var name = match.Groups["name"].Value;
            var value = GetField(fields, name);
            if (string.IsNullOrWhiteSpace(value))
            {
                unresolved = true;
                return string.Empty;
            }

            return value.Trim();
        });

        if (unresolved) return null;
        var url = expanded.Trim();
        return url.Length == 0 ? null : url;
    }

    private ResolvedStates ResolveStates(HtmlDocument document, string rawHtml, List<JsonDocument> ownedDocuments)
    {
        var states = new ResolvedStates();
        CollectJsonLd(document, ownedDocuments, states);

        foreach (var definition in _template.EmbeddedStates)
        {
            if (definition is null || string.IsNullOrWhiteSpace(definition.Name)) continue;
            var kind = definition.Kind?.Trim();
            if (string.Equals(kind, EmbeddedStateKinds.JsAssignment, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(definition.Marker) &&
                    TryResolveAssignedJson(rawHtml, definition.Marker, ownedDocuments, out var assigned))
                {
                    states.States[definition.Name] = assigned;
                }

                continue;
            }

            if (string.Equals(kind, EmbeddedStateKinds.ScriptJsonId, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(definition.ScriptId) &&
                    TryResolveScriptJson(document, definition.ScriptId, ownedDocuments, out var scriptJson))
                {
                    states.States[definition.Name] = scriptJson;
                }

                continue;
            }

            if (string.Equals(kind, EmbeddedStateKinds.JsonLd, StringComparison.OrdinalIgnoreCase) &&
                states.JsonLdRoots.Count == 1)
            {
                states.States[definition.Name] = states.JsonLdRoots[0];
            }
        }

        return states;
    }

    private static void CollectJsonLd(HtmlDocument document, List<JsonDocument> ownedDocuments, ResolvedStates states)
    {
        foreach (var script in document.QuerySelectorAll("script"))
        {
            var type = script.GetAttribute("type");
            if (type is null || !string.Equals(type.Trim(), "application/ld+json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var body = script.GetRawTextContent().Trim();
            if (body.Length == 0) continue;

            JsonDocument json;
            try
            {
                json = JsonDocument.Parse(body, JsonOptions);
            }
            catch (JsonException)
            {
                continue;
            }

            ownedDocuments.Add(json);
            states.JsonLdRoots.Add(json.RootElement);
            CollectJobPostings(json.RootElement, states.JsonLdJobPostings);
        }
    }

    private static void CollectJobPostings(JsonElement element, List<JsonElement> target)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (IsJobPosting(element)) target.Add(element);
                foreach (var property in element.EnumerateObject())
                {
                    CollectJobPostings(property.Value, target);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    CollectJobPostings(item, target);
                }

                break;
        }
    }

    private static bool IsJobPosting(JsonElement element)
    {
        if (!element.TryGetProperty("@type", out var type)) return false;
        return type.ValueKind switch
        {
            JsonValueKind.String => IsJobPostingType(type.GetString()),
            JsonValueKind.Array => type.EnumerateArray()
                .Any(item => item.ValueKind == JsonValueKind.String && IsJobPostingType(item.GetString())),
            _ => false
        };
    }

    private static bool IsJobPostingType(string? value) =>
        string.Equals(value, "JobPosting", StringComparison.OrdinalIgnoreCase);

    private static bool TryResolveAssignedJson(
        string rawHtml,
        string marker,
        List<JsonDocument> ownedDocuments,
        out JsonElement element)
    {
        element = default;
        var searchIndex = 0;
        while (searchIndex < rawHtml.Length)
        {
            var markerIndex = rawHtml.IndexOf(marker, searchIndex, StringComparison.Ordinal);
            if (markerIndex < 0) return false;

            var position = markerIndex + marker.Length;
            while (position < rawHtml.Length && char.IsWhiteSpace(rawHtml[position])) position++;
            if (position < rawHtml.Length && rawHtml[position] is '{' or '[')
            {
                var jsonText = ExtractBalancedJson(rawHtml, position);
                if (jsonText is not null)
                {
                    try
                    {
                        var document = JsonDocument.Parse(jsonText, JsonOptions);
                        ownedDocuments.Add(document);
                        element = document.RootElement;
                        return true;
                    }
                    catch (JsonException)
                    {
                        // Fall through to the next marker occurrence.
                    }
                }
            }

            searchIndex = markerIndex + marker.Length;
        }

        return false;
    }

    private static bool TryResolveScriptJson(
        HtmlDocument document,
        string scriptId,
        List<JsonDocument> ownedDocuments,
        out JsonElement element)
    {
        element = default;
        foreach (var script in document.QuerySelectorAll("script"))
        {
            if (!string.Equals(script.GetAttribute("id"), scriptId, StringComparison.Ordinal)) continue;
            var body = script.GetRawTextContent().Trim();
            if (body.Length == 0) return false;

            try
            {
                var parsed = JsonDocument.Parse(body, JsonOptions);
                ownedDocuments.Add(parsed);
                element = parsed.RootElement;
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Returns the balanced JSON object or array starting at <paramref name="start"/>, honoring string escapes.</summary>
    private static string? ExtractBalancedJson(string text, int start)
    {
        var open = text[start];
        var close = open == '{' ? '}' : ']';
        var depth = 0;
        var inString = false;
        var escaped = false;

        for (var position = start; position < text.Length; position++)
        {
            var character = text[position];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (character == '\\')
                {
                    escaped = true;
                }
                else if (character == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (character == '"')
            {
                inString = true;
                continue;
            }

            if (character == open)
            {
                depth++;
            }
            else if (character == close)
            {
                depth--;
                if (depth == 0) return text[start..(position + 1)];
            }
        }

        return null;
    }

    private static TemplateHealthReport BuildHealth(
        IReadOnlyList<string> requiredFields,
        IReadOnlyList<ExtractedListing> records,
        Func<ExtractedListing, string, string?> getValue) =>
        BuildHealthCore(requiredFields, records, getValue);

    private static TemplateHealthReport BuildHealth(
        IReadOnlyList<string> requiredFields,
        IReadOnlyList<ExtractedDocument> records,
        Func<ExtractedDocument, string, string?> getValue) =>
        BuildHealthCore(requiredFields, records, getValue);

    private static TemplateHealthReport BuildHealthCore<T>(
        IReadOnlyList<string> requiredFields,
        IReadOnlyList<T> records,
        Func<T, string, string?> getValue)
    {
        var fields = requiredFields
            .Where(field => !string.IsNullOrWhiteSpace(field))
            .Select(field => field.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var hits = new Dictionary<string, int>(StringComparer.Ordinal);
        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        var missing = new List<string>();

        foreach (var field in fields)
        {
            var total = records.Count;
            var hit = records.Count(record => !string.IsNullOrWhiteSpace(getValue(record, field)));
            hits[field] = hit;
            totals[field] = total;
            if (records.Count == 0 || hit < total)
            {
                missing.Add(field);
            }
        }

        var totalHits = hits.Values.Sum(value => (long)value);
        var totalEvaluations = totals.Values.Sum(value => (long)value);
        var successRate = totalEvaluations > 0
            ? (double)totalHits / totalEvaluations
            : records.Count > 0 ? 1.0 : 0.0;

        return new TemplateHealthReport(
            hits,
            totals,
            missing,
            successRate,
            records.Count > 0 && missing.Count == 0,
            records.Count);
    }

    private static string? GetField(IReadOnlyDictionary<string, string?> fields, string name)
    {
        if (fields.TryGetValue(name, out var value)) return value;
        foreach (var pair in fields)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)) return pair.Value;
        }

        return null;
    }

    private static bool TryGetStrategies(
        IReadOnlyDictionary<string, FieldStrategy[]> fields,
        string name,
        out FieldStrategy[]? strategies)
    {
        if (fields.TryGetValue(name, out var value))
        {
            strategies = value;
            return true;
        }

        foreach (var pair in fields)
        {
            if (!string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)) continue;
            strategies = pair.Value;
            return true;
        }

        strategies = null;
        return false;
    }

    private static string? NormalizeValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u00a0', ' ').Trim();
        return normalized.Length == 0 ? null : normalized;
    }

    private sealed class EvaluationContext
    {
        public required ResolvedStates States { get; init; }

        public HtmlDocument? Document { get; init; }

        public HtmlNode? CardNode { get; init; }

        public JsonElement? CardJson { get; init; }

        public bool IsDetail { get; init; }

        public string RawText { get; init; } = string.Empty;
    }

    private sealed class CardContext
    {
        public JsonElement? Json { get; init; }

        public HtmlNode? Html { get; init; }
    }

    private sealed class ResolvedStates
    {
        public Dictionary<string, JsonElement> States { get; } = new(StringComparer.Ordinal);

        public List<JsonElement> JsonLdRoots { get; } = [];

        public List<JsonElement> JsonLdJobPostings { get; } = [];
    }
}
