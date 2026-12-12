namespace JobPilot.Application.Discovery.Templates;

/// <summary>
/// Versioned, source-agnostic extraction definition loaded from a hosted JSON template file.
/// The template is data, not code: the same <see cref="TemplateDrivenExtractor"/> engine runs every
/// source, and only the template changes when a site's markup changes. Templates are deserialized
/// with camelCase, case-insensitive JSON binding (see <see cref="TemplateCatalog"/>).
/// </summary>
public sealed class SourceTemplate
{
    /// <summary>Stable source code, for example <c>jobstreet</c>. Must match the discovery source.</summary>
    public string SourceCode { get; set; } = string.Empty;

    /// <summary>Monotonic template revision; bump it whenever the extraction rules change.</summary>
    public int TemplateVersion { get; set; } = 1;

    /// <summary>When this template revision was authored or last verified.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Either <see cref="SourceTemplateDocumentTypes.Html"/> or <see cref="SourceTemplateDocumentTypes.Markdown"/>.</summary>
    public string DocumentType { get; set; } = SourceTemplateDocumentTypes.Html;

    /// <summary>Human-readable provenance, verification scope, and known limitations.</summary>
    public string? Notes { get; set; }

    /// <summary>Offline samples this revision was checked against (repository-relative paths or labels).</summary>
    public string[] VerifiedAgainstSamples { get; set; } = [];

    /// <summary>Embedded JSON payloads that the HTML document ships to the browser.</summary>
    public EmbeddedStateDefinition[] EmbeddedStates { get; set; } = [];

    /// <summary>Search/list-page extraction rules. Null when this template only extracts detail documents.</summary>
    public ListingTemplate? Listing { get; set; }

    /// <summary>Job-detail extraction rules. Null when no detail extraction is configured.</summary>
    public DetailTemplate? Detail { get; set; }
}

/// <summary>Supported document types for a template.</summary>
public static class SourceTemplateDocumentTypes
{
    public const string Html = "html";
    public const string Markdown = "markdown";
}

/// <summary>Supported card-discovery strategies for a listing template.</summary>
public static class CardStrategies
{
    /// <summary>Cards are items of a JSON array found in an embedded state.</summary>
    public const string JsonArray = "jsonArray";

    /// <summary>Cards are HTML elements matched by <see cref="ListingTemplate.CardSelector"/>.</summary>
    public const string Css = "css";
}

/// <summary>Supported embedded-state kinds.</summary>
public static class EmbeddedStateKinds
{
    /// <summary>A JavaScript assignment whose right-hand side is a JSON value, for example <c>window.X = {...}</c>.</summary>
    public const string JsAssignment = "jsAssignment";

    /// <summary>JSON in a <c>&lt;script id="..."&gt;</c> element.</summary>
    public const string ScriptJsonId = "scriptJsonId";

    /// <summary>Schema.org JSON-LD blocks; <c>@graph</c> entries and nested JobPosting objects are exposed to the jsonld strategy.</summary>
    public const string JsonLd = "jsonLd";
}

/// <summary>Supported field-extraction strategy kinds.</summary>
public static class FieldStrategyKinds
{
    /// <summary>Minimal JSON path relative to the active JSON context (card or detail state selected by path prefix).</summary>
    public const string Json = "json";

    /// <summary>HTML element matched by <see cref="FieldStrategy.Selector"/>; the value is the normalized text.</summary>
    public const string Css = "css";

    /// <summary>HTML attribute value from the element matched by <see cref="FieldStrategy.Selector"/>.</summary>
    public const string Attr = "attr";

    /// <summary>Regular expression applied to the card/document text; group defaults to 1.</summary>
    public const string Regex = "regex";

    /// <summary>Schema.org JobPosting JSON-LD field.</summary>
    public const string JsonLd = "jsonld";

    /// <summary>Fixed values from <see cref="FieldStrategy.Value"/>, mainly for synthetic/source labels.</summary>
    public const string Constant = "constant";
}

/// <summary>A named JSON payload embedded in the document, resolved before fields are extracted.</summary>
public sealed class EmbeddedStateDefinition
{
    /// <summary>State name referenced by <see cref="ListingTemplate.CardsState"/> and detail json paths.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>One of the <see cref="EmbeddedStateKinds"/> constants.</summary>
    public string Kind { get; set; } = EmbeddedStateKinds.JsAssignment;

    /// <summary>For <see cref="EmbeddedStateKinds.JsAssignment"/>: the textual marker preceding the JSON value.</summary>
    public string? Marker { get; set; }

    /// <summary>For <see cref="EmbeddedStateKinds.ScriptJsonId"/>: the id of the JSON script element.</summary>
    public string? ScriptId { get; set; }
}

/// <summary>Search/list-page card and field rules.</summary>
public sealed class ListingTemplate
{
    /// <summary>One of the <see cref="CardStrategies"/> constants.</summary>
    public string CardsStrategy { get; set; } = CardStrategies.Css;

    /// <summary>For <see cref="CardStrategies.JsonArray"/>: name of the embedded state that holds the cards.</summary>
    public string? CardsState { get; set; }

    /// <summary>For <see cref="CardStrategies.JsonArray"/>: minimal JSON path to the array of card objects.</summary>
    public string? CardsJsonPath { get; set; }

    /// <summary>
    /// HTML card selector. Required for <see cref="CardStrategies.Css"/>; for
    /// <see cref="CardStrategies.JsonArray"/> it is the fallback card source used when the embedded
    /// state is missing or no longer has the expected JSON shape.
    /// </summary>
    public string? CardSelector { get; set; }

    /// <summary>Field name to ordered fallback strategies. First non-empty value wins.</summary>
    public Dictionary<string, FieldStrategy[]> Fields { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Fields that must be present on every card for the extraction to be considered healthy.</summary>
    public string[] RequiredFields { get; set; } = [];

    /// <summary>URL pattern with <c>{fieldName}</c> placeholders, for example <c>https://host/job/{externalId}</c>.</summary>
    public string? UrlTemplate { get; set; }

    /// <summary>True when these rules were checked against real list pages from the source (not only a hand-made excerpt).</summary>
    public bool Verified { get; set; }
}

/// <summary>Job-detail extraction rules.</summary>
public sealed class DetailTemplate
{
    /// <summary>Field name to ordered fallback strategies. First non-empty value wins.</summary>
    public Dictionary<string, FieldStrategy[]> Fields { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Fields that should be present for a detail extraction to be considered healthy.</summary>
    public string[] RequiredFields { get; set; } = [];

    /// <summary>False when the rules were authored from markup inspection but not verified against a saved detail sample.</summary>
    public bool Verified { get; set; }
}

/// <summary>One extraction attempt for one field. Strategies are tried in array order and the first non-empty value wins.</summary>
public sealed class FieldStrategy
{
    /// <summary>One of the <see cref="FieldStrategyKinds"/> constants.</summary>
    public string Strategy { get; set; } = FieldStrategyKinds.Css;

    /// <summary>Minimal JSON path for <see cref="FieldStrategyKinds.Json"/> (and for jsonld, relative to the JobPosting object).</summary>
    public string? Path { get; set; }

    /// <summary>CSS selector for <see cref="FieldStrategyKinds.Css"/> and <see cref="FieldStrategyKinds.Attr"/>.</summary>
    public string? Selector { get; set; }

    /// <summary>Attribute name for <see cref="FieldStrategyKinds.Attr"/>.</summary>
    public string? Attribute { get; set; }

    /// <summary>
    /// Optional regular expression applied to the strategy's raw value. For
    /// <see cref="FieldStrategyKinds.Regex"/> it selects a substring from the card or document text.
    /// </summary>
    public string? Pattern { get; set; }

    /// <summary>Fixed value for <see cref="FieldStrategyKinds.Constant"/>.</summary>
    public string? Value { get; set; }

    /// <summary>Capture group used with <see cref="Pattern"/>; 1 is the first group and 0 the whole match.</summary>
    public int Group { get; set; } = 1;
}
