using System.Text;

namespace JobPilot.Application.Discovery.Templates;

/// <summary>Node kinds produced by the hand-written HTML parser.</summary>
public enum HtmlNodeType
{
    /// <summary>The synthetic document root.</summary>
    Document,

    /// <summary>An element node.</summary>
    Element,

    /// <summary>A text node whose <see cref="HtmlNode.Text"/> holds decoded text.</summary>
    Text
}

/// <summary>
/// A minimal, dependency-free HTML DOM node. This exists only to support template extraction:
/// it is intentionally forgiving about malformed markup and does not model the full HTML5 tree
/// construction rules. Attribute names are case-insensitive.
/// </summary>
public sealed class HtmlNode
{
    private readonly List<HtmlNode> _children = [];
    private readonly Dictionary<string, string> _attributes = new(StringComparer.OrdinalIgnoreCase);

    internal HtmlNode(HtmlNodeType nodeType, string name, string? text = null)
    {
        NodeType = nodeType;
        Name = name;
        Text = text;
    }

    /// <summary>Node kind.</summary>
    public HtmlNodeType NodeType { get; }

    /// <summary>Lower-case element name for elements; <c>#document</c> or <c>#text</c> for non-elements.</summary>
    public string Name { get; }

    /// <summary>Decoded text for text nodes; null for elements and the document root.</summary>
    public string? Text { get; }

    /// <summary>Attributes in document order as a read-only, case-insensitive view.</summary>
    public IReadOnlyDictionary<string, string> Attributes => _attributes;

    /// <summary>Child nodes in document order.</summary>
    public IReadOnlyList<HtmlNode> Children => _children;

    /// <summary>Parent node; null for the document root.</summary>
    public HtmlNode? Parent { get; private set; }

    /// <summary>Parent node when it is an element, else null.</summary>
    public HtmlNode? ParentElement => Parent is { NodeType: HtmlNodeType.Element } parent ? parent : null;

    /// <summary>Attribute value, or null when the attribute is absent.</summary>
    public string? GetAttribute(string name) =>
        _attributes.TryGetValue(name, out var value) ? value : null;

    /// <summary>True when the attribute is present, even with an empty value.</summary>
    public bool HasAttribute(string name) => _attributes.ContainsKey(name);

    /// <summary>Child elements only.</summary>
    public IEnumerable<HtmlNode> ChildElements =>
        _children.Where(child => child.NodeType == HtmlNodeType.Element);

    /// <summary>Whitespace-normalized text content of this node and its descendants (tags excluded).</summary>
    public string GetTextContent() => NormalizeWhitespace(GetRawTextContent());

    /// <summary>Text content with the original whitespace and line breaks preserved (tags excluded).</summary>
    public string GetRawTextContent()
    {
        var builder = new StringBuilder();
        AppendText(builder);
        return builder.ToString();
    }

    /// <summary>This node followed by all descendant elements and text nodes, in document order.</summary>
    public IEnumerable<HtmlNode> DescendantsAndSelf()
    {
        yield return this;
        foreach (var child in _children)
        {
            foreach (var descendant in child.DescendantsAndSelf())
            {
                yield return descendant;
            }
        }
    }

    /// <summary>All descendant elements and text nodes in document order, excluding this node.</summary>
    public IEnumerable<HtmlNode> Descendants()
    {
        foreach (var child in _children)
        {
            foreach (var descendant in child.DescendantsAndSelf())
            {
                yield return descendant;
            }
        }
    }

    /// <summary>
    /// Selects elements matching a supported CSS selector. The query context element itself is
    /// included when it matches, which lets a template read attributes of the card element.
    /// </summary>
    public IReadOnlyList<HtmlNode> QuerySelectorAll(string selector) =>
        CssSelector.QuerySelectorAll(this, selector, includeSelf: true);

    /// <summary>First element matching a supported CSS selector, or null.</summary>
    public HtmlNode? QuerySelector(string selector) =>
        CssSelector.QuerySelector(this, selector, includeSelf: true);

    internal void AddChild(HtmlNode child)
    {
        child.Parent = this;
        _children.Add(child);
    }

    internal void SetAttribute(string name, string value) => _attributes[name] = value;

    internal void AppendText(StringBuilder builder)
    {
        if (NodeType == HtmlNodeType.Text)
        {
            builder.Append(Text);
            return;
        }

        foreach (var child in _children)
        {
            child.AppendText(builder);
        }
    }

    private static string NormalizeWhitespace(string raw)
    {
        if (raw.Length == 0) return raw;

        var builder = new StringBuilder(raw.Length);
        var pendingSpace = false;
        foreach (var character in raw)
        {
            if (char.IsWhiteSpace(character))
            {
                if (builder.Length > 0) pendingSpace = true;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}

/// <summary>A parsed HTML document. Instances are immutable after parsing.</summary>
public sealed class HtmlDocument
{
    private HtmlDocument(HtmlNode root) => Root = root;

    /// <summary>Synthetic document root; its children are the parsed top-level nodes.</summary>
    public HtmlNode Root { get; }

    /// <summary>Parses HTML with a forgiving, hand-written parser (no external dependency).</summary>
    public static HtmlDocument Parse(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        return new HtmlDocument(HtmlParser.ParseRoot(html));
    }

    /// <summary>
    /// Selects elements matching a supported CSS selector. The document root itself is never a match.
    /// </summary>
    public IReadOnlyList<HtmlNode> QuerySelectorAll(string selector) =>
        CssSelector.QuerySelectorAll(Root, selector, includeSelf: false);

    /// <summary>First element matching a supported CSS selector, or null.</summary>
    public HtmlNode? QuerySelector(string selector) =>
        CssSelector.QuerySelector(Root, selector, includeSelf: false);
}

/// <summary>
/// Forgiving HTML parser used by the template extractor. It handles void elements, comments,
/// doctypes, script/style raw text, quoted/unquoted attributes, and common malformed markup
/// (stray end tags are ignored, unclosed elements are implicitly closed at end of input).
/// </summary>
internal static class HtmlParser
{
    private static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"
    };

    // Raw-text and RCDATA elements: everything up to the matching end tag is character data, not markup.
    private static readonly HashSet<string> RawTextElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "textarea", "title"
    };

    private static readonly HashSet<string> EntityDecodedRawTextElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "textarea", "title"
    };

    public static HtmlNode ParseRoot(string html)
    {
        var root = new HtmlNode(HtmlNodeType.Document, "#document");
        var stack = new List<HtmlNode> { root };
        var text = new StringBuilder();
        var index = 0;

        void FlushText()
        {
            if (text.Length == 0) return;
            var decoded = HtmlEntities.Decode(text.ToString());
            if (decoded.Length > 0)
            {
                stack[^1].AddChild(new HtmlNode(HtmlNodeType.Text, "#text", decoded));
            }

            text.Clear();
        }

        while (index < html.Length)
        {
            var character = html[index];
            if (character != '<')
            {
                var nextTag = html.IndexOf('<', index);
                if (nextTag < 0)
                {
                    text.Append(html, index, html.Length - index);
                    index = html.Length;
                }
                else
                {
                    text.Append(html, index, nextTag - index);
                    index = nextTag;
                }

                continue;
            }

            if (index + 1 >= html.Length)
            {
                text.Append('<');
                index++;
                continue;
            }

            var next = html[index + 1];
            if (next == '!')
            {
                FlushText();
                index = SkipMarkupDeclaration(html, index);
                continue;
            }

            if (next == '?')
            {
                FlushText();
                var end = html.IndexOf('>', index + 2);
                index = end < 0 ? html.Length : end + 1;
                continue;
            }

            if (next == '/')
            {
                FlushText();
                var end = html.IndexOf('>', index + 2);
                if (end < 0)
                {
                    index = html.Length;
                    continue;
                }

                var endName = html[(index + 2)..end].Trim();
                var nameEnd = endName.IndexOfAny([' ', '\t', '\r', '\n', '/']);
                var closingName = nameEnd < 0 ? endName : endName[..nameEnd];
                if (closingName.Length > 0)
                {
                    CloseElement(stack, closingName);
                }

                index = end + 1;
                continue;
            }

            if (!IsTagNameStart(next))
            {
                text.Append('<');
                index++;
                continue;
            }

            if (!TryParseStartTag(html, index, out var tagName, out var tagEnd, out var selfClosing))
            {
                text.Append('<');
                index++;
                continue;
            }

            FlushText();
            var element = new HtmlNode(HtmlNodeType.Element, tagName);
            foreach (var attribute in TryParseAttributes(html, index, tagName.Length))
            {
                element.SetAttribute(attribute.Name, attribute.Value);
            }

            stack[^1].AddChild(element);
            index = tagEnd;

            if (selfClosing || VoidElements.Contains(tagName))
            {
                continue;
            }

            if (RawTextElements.Contains(tagName))
            {
                var closing = html.IndexOf("</" + tagName, index, StringComparison.OrdinalIgnoreCase);
                if (closing < 0)
                {
                    var raw = html[index..];
                    if (raw.Length > 0)
                    {
                        element.AddChild(new HtmlNode(
                            HtmlNodeType.Text,
                            "#text",
                            EntityDecodedRawTextElements.Contains(tagName) ? HtmlEntities.Decode(raw) : raw));
                    }

                    index = html.Length;
                    continue;
                }

                var rawText = html[index..closing];
                if (rawText.Length > 0)
                {
                    element.AddChild(new HtmlNode(
                        HtmlNodeType.Text,
                        "#text",
                        EntityDecodedRawTextElements.Contains(tagName) ? HtmlEntities.Decode(rawText) : rawText));
                }

                var closingEnd = html.IndexOf('>', closing);
                index = closingEnd < 0 ? html.Length : closingEnd + 1;
                continue;
            }

            stack.Add(element);
        }

        FlushText();
        return root;
    }

    private static void CloseElement(List<HtmlNode> stack, string closingName)
    {
        for (var position = stack.Count - 1; position >= 1; position--)
        {
            if (!string.Equals(stack[position].Name, closingName, StringComparison.OrdinalIgnoreCase)) continue;
            stack.RemoveRange(position, stack.Count - position);
            return;
        }
    }

    private static bool TryParseStartTag(string html, int start, out string tagName, out int tagEnd, out bool selfClosing)
    {
        tagName = string.Empty;
        tagEnd = start;
        selfClosing = false;
        var position = start + 1;
        var nameStart = position;
        while (position < html.Length && IsTagNameCharacter(html[position]))
        {
            position++;
        }

        if (position == nameStart) return false;

        tagName = html[nameStart..position].ToLowerInvariant();
        var (attributesEnd, isSelfClosing) = FindTagEnd(html, position);
        tagEnd = attributesEnd;
        selfClosing = isSelfClosing;
        return true;
    }

    private static (int End, bool SelfClosing) FindTagEnd(string html, int position)
    {
        while (position < html.Length)
        {
            var character = html[position];
            if (character == '>') return (position + 1, false);
            if (character == '/')
            {
                if (position + 1 < html.Length && html[position + 1] == '>') return (position + 2, true);
                position++;
                continue;
            }

            if (character is '"' or '\'')
            {
                var quote = character;
                position++;
                while (position < html.Length && html[position] != quote)
                {
                    position++;
                }

                if (position < html.Length) position++;
                continue;
            }

            position++;
        }

        return (html.Length, false);
    }

    private static IEnumerable<(string Name, string Value)> TryParseAttributes(string html, int tagStart, int tagNameLength)
    {
        var position = tagStart + 1 + tagNameLength;
        while (position < html.Length)
        {
            while (position < html.Length && char.IsWhiteSpace(html[position])) position++;
            if (position >= html.Length) yield break;

            var character = html[position];
            if (character == '>') yield break;
            if (character == '/')
            {
                if (position + 1 < html.Length && html[position + 1] == '>') yield break;
                position++;
                continue;
            }

            var nameStart = position;
            while (position < html.Length && !char.IsWhiteSpace(html[position]) &&
                   html[position] is not ('=' or '>' or '/' or '<'))
            {
                position++;
            }

            if (position == nameStart)
            {
                position++;
                continue;
            }

            var name = html[nameStart..position];
            while (position < html.Length && char.IsWhiteSpace(html[position])) position++;

            var value = string.Empty;
            if (position < html.Length && html[position] == '=')
            {
                position++;
                while (position < html.Length && char.IsWhiteSpace(html[position])) position++;
                if (position < html.Length && html[position] is '"' or '\'')
                {
                    var quote = html[position];
                    position++;
                    var valueStart = position;
                    while (position < html.Length && html[position] != quote) position++;
                    value = html[valueStart..position];
                    if (position < html.Length) position++;
                }
                else
                {
                    var valueStart = position;
                    while (position < html.Length && !char.IsWhiteSpace(html[position]) && html[position] != '>') position++;
                    value = html[valueStart..position];
                }
            }

            yield return (name, HtmlEntities.Decode(value));
        }
    }

    private static int SkipMarkupDeclaration(string html, int start)
    {
        if (html.AsSpan(start).StartsWith("<!--", StringComparison.Ordinal))
        {
            var end = html.IndexOf("-->", start + 4, StringComparison.Ordinal);
            return end < 0 ? html.Length : end + 3;
        }

        if (html.AsSpan(start).StartsWith("<![CDATA[", StringComparison.Ordinal))
        {
            var end = html.IndexOf("]]>", start + 9, StringComparison.Ordinal);
            return end < 0 ? html.Length : end + 3;
        }

        var close = html.IndexOf('>', start + 2);
        return close < 0 ? html.Length : close + 1;
    }

    private static bool IsTagNameStart(char character) =>
        char.IsAsciiLetter(character) || character is ':' or '_';

    private static bool IsTagNameCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or ':' or '.';
}

/// <summary>Decodes the HTML entities that appear in job-board markup without pulling in a dependency.</summary>
internal static class HtmlEntities
{
    private static readonly Dictionary<string, string> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["amp"] = "&",
        ["lt"] = "<",
        ["gt"] = ">",
        ["quot"] = "\"",
        ["apos"] = "'",
        ["nbsp"] = "\u00a0",
        ["ndash"] = "\u2013",
        ["mdash"] = "\u2014",
        ["hellip"] = "\u2026",
        ["lsquo"] = "\u2018",
        ["rsquo"] = "\u2019",
        ["ldquo"] = "\u201c",
        ["rdquo"] = "\u201d",
        ["bull"] = "\u2022",
        ["middot"] = "\u00b7",
        ["copy"] = "\u00a9",
        ["reg"] = "\u00ae",
        ["trade"] = "\u2122",
        ["euro"] = "\u20ac",
        ["pound"] = "\u00a3",
        ["yen"] = "\u00a5",
        ["cent"] = "\u00a2",
        ["deg"] = "\u00b0",
        ["plusmn"] = "\u00b1"
    };

    public static string Decode(string text)
    {
        if (text.IndexOf('&') < 0) return text;

        var builder = new StringBuilder(text.Length);
        var position = 0;
        while (position < text.Length)
        {
            var character = text[position];
            if (character != '&')
            {
                builder.Append(character);
                position++;
                continue;
            }

            var semicolon = text.IndexOf(';', position + 1);
            if (semicolon < 0 || semicolon - position > 10)
            {
                builder.Append('&');
                position++;
                continue;
            }

            var entity = text[(position + 1)..semicolon];
            if (entity.Length == 0)
            {
                builder.Append('&');
                position++;
                continue;
            }

            if (entity[0] == '#')
            {
                var isHex = entity.Length > 1 && (entity[1] is 'x' or 'X');
                var digits = isHex ? entity[2..] : entity[1..];
                var parsed = isHex
                    ? int.TryParse(digits, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var code)
                    : int.TryParse(digits, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out code);
                if (parsed && code is >= 0 and <= 0x10FFFF)
                {
                    builder.Append(char.ConvertFromUtf32(code));
                    position = semicolon + 1;
                    continue;
                }
            }
            else if (Named.TryGetValue(entity, out var namedValue))
            {
                builder.Append(namedValue);
                position = semicolon + 1;
                continue;
            }

            builder.Append('&');
            position++;
        }

        return builder.ToString();
    }
}
