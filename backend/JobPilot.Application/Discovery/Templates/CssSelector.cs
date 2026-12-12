using System.Text;

namespace JobPilot.Application.Discovery.Templates;

/// <summary>
/// Minimal CSS selector engine for template extraction. Supported syntax: type selectors,
/// <c>#id</c>, <c>.class</c>, <c>[attr]</c>, <c>[attr=value]</c>, <c>[attr="value"]</c>, the universal
/// selector <c>*</c>, comma groups, the descendant combinator (whitespace) and the child combinator
/// (<c>&gt;</c>). An optional <c>::text</c> or <c>::attr(name)</c> suffix selects the extracted value.
/// Pseudo-classes, pseudo-elements and combinators such as <c>+</c> and <c>~</c> are not supported.
/// </summary>
internal static class CssSelector
{
    /// <summary>Selects all elements under <paramref name="root"/> that match <paramref name="selectorText"/>.</summary>
    public static IReadOnlyList<HtmlNode> QuerySelectorAll(HtmlNode root, string selectorText, bool includeSelf)
    {
        var selector = Parse(selectorText);
        var results = new List<HtmlNode>();
        foreach (var node in EnumerateElements(root, includeSelf))
        {
            if (Matches(node, selector))
            {
                results.Add(node);
            }
        }

        return results;
    }

    /// <summary>Selects the first element under <paramref name="root"/> that matches <paramref name="selectorText"/>.</summary>
    public static HtmlNode? QuerySelector(HtmlNode root, string selectorText, bool includeSelf)
    {
        var selector = Parse(selectorText);
        foreach (var node in EnumerateElements(root, includeSelf))
        {
            if (Matches(node, selector))
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>
    /// Extracts the value selected by a css field strategy: the <c>::attr(name)</c> attribute when that
    /// suffix is present, otherwise the whitespace-normalized text content. Returns null when nothing matches.
    /// </summary>
    public static string? ExtractValue(HtmlNode root, string selectorText, bool includeSelf)
    {
        var selector = Parse(selectorText);
        foreach (var node in EnumerateElements(root, includeSelf))
        {
            if (!Matches(node, selector)) continue;
            if (selector.Extraction == CssExtractionKind.Attribute)
            {
                return node.GetAttribute(selector.ExtractionAttribute!);
            }

            return node.GetTextContent();
        }

        return null;
    }

    private static IEnumerable<HtmlNode> EnumerateElements(HtmlNode root, bool includeSelf)
    {
        if (root.NodeType == HtmlNodeType.Document)
        {
            foreach (var descendant in root.Descendants())
            {
                if (descendant.NodeType == HtmlNodeType.Element) yield return descendant;
            }

            yield break;
        }

        if (includeSelf && root.NodeType == HtmlNodeType.Element) yield return root;
        foreach (var descendant in root.Descendants())
        {
            if (descendant.NodeType == HtmlNodeType.Element) yield return descendant;
        }
    }

    private static bool Matches(HtmlNode node, CssSelectorDefinition selector) =>
        selector.ComplexSelectors.Any(complex => MatchesComplex(node, complex, complex.Steps.Count - 1));

    private static bool MatchesComplex(HtmlNode node, CssComplexSelector complex, int stepIndex)
    {
        var step = complex.Steps[stepIndex];
        if (!MatchesCompound(node, step.Compound)) return false;
        if (stepIndex == 0) return true;

        if (step.Combinator == CssCombinator.Child)
        {
            var parent = node.ParentElement;
            return parent is not null && MatchesComplex(parent, complex, stepIndex - 1);
        }

        for (var ancestor = node.ParentElement; ancestor is not null; ancestor = ancestor.ParentElement)
        {
            if (MatchesComplex(ancestor, complex, stepIndex - 1)) return true;
        }

        return false;
    }

    private static bool MatchesCompound(HtmlNode node, CssCompoundSelector compound)
    {
        if (compound.IsUniversal && compound.TagName is null && compound.Id is null &&
            compound.Classes.Count == 0 && compound.Attributes.Count == 0)
        {
            return true;
        }

        if (compound.TagName is not null &&
            !string.Equals(node.Name, compound.TagName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (compound.Id is not null &&
            !string.Equals(node.GetAttribute("id"), compound.Id, StringComparison.Ordinal))
        {
            return false;
        }

        if (compound.Classes.Count > 0)
        {
            var classAttribute = node.GetAttribute("class");
            if (classAttribute is null) return false;
            var classes = classAttribute.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            foreach (var required in compound.Classes)
            {
                if (!classes.Contains(required, StringComparer.Ordinal)) return false;
            }
        }

        foreach (var attribute in compound.Attributes)
        {
            if (!node.HasAttribute(attribute.Name)) return false;
            if (attribute.Value is null) continue;
            if (!string.Equals(node.GetAttribute(attribute.Name), attribute.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static CssSelectorDefinition Parse(string selectorText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selectorText);

        var text = selectorText.Trim();
        var extraction = CssExtractionKind.None;
        string? extractionAttribute = null;

        var suffix = FindExtractionSuffix(text, out var suffixLength);
        if (suffix is not null)
        {
            text = text[..^suffixLength].TrimEnd();
            if (text.Length == 0) throw new FormatException($"CSS selector '{selectorText}' has no selector before its extraction suffix.");
        }

        if (suffix is not null && suffix.Equals("::text", StringComparison.OrdinalIgnoreCase))
        {
            extraction = CssExtractionKind.Text;
        }
        else if (suffix is not null)
        {
            extraction = CssExtractionKind.Attribute;
            extractionAttribute = suffix["::attr(".Length..^1].Trim();
            if (extractionAttribute.Length == 0)
            {
                throw new FormatException($"CSS selector '{selectorText}' has an empty ::attr() suffix.");
            }
        }

        var complexSelectors = SplitTopLevel(text, ',')
            .Select(part => ParseComplex(part.Trim()))
            .ToList();

        if (complexSelectors.Count == 0)
        {
            throw new FormatException($"CSS selector '{selectorText}' is empty.");
        }

        return new CssSelectorDefinition(complexSelectors, extraction, extractionAttribute);
    }

    private static string? FindExtractionSuffix(string text, out int suffixLength)
    {
        suffixLength = 0;
        var attributeOpen = text.LastIndexOf("::attr(", StringComparison.OrdinalIgnoreCase);
        if (attributeOpen >= 0 && text.EndsWith(")", StringComparison.Ordinal))
        {
            // Only treat the suffix as valid when it closes after the opening parenthesis and contains no nested ')'.
            var content = text[(attributeOpen + "::attr(".Length)..^1];
            if (!content.Contains(')'))
            {
                suffixLength = text.Length - attributeOpen;
                return text[attributeOpen..];
            }
        }

        if (text.EndsWith("::text", StringComparison.OrdinalIgnoreCase))
        {
            suffixLength = "::text".Length;
            return "::text";
        }

        return null;
    }

    private static IReadOnlyList<string> SplitTopLevel(string text, char separator)
    {
        var parts = new List<string>();
        var builder = new StringBuilder();
        var bracketDepth = 0;
        char quote = '\0';

        foreach (var character in text)
        {
            if (quote != '\0')
            {
                builder.Append(character);
                if (character == quote) quote = '\0';
                continue;
            }

            switch (character)
            {
                case '"':
                case '\'':
                    quote = character;
                    builder.Append(character);
                    break;
                case '[':
                    bracketDepth++;
                    builder.Append(character);
                    break;
                case ']':
                    bracketDepth = Math.Max(0, bracketDepth - 1);
                    builder.Append(character);
                    break;
                default:
                    if (character == separator && bracketDepth == 0)
                    {
                        parts.Add(builder.ToString());
                        builder.Clear();
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        if (builder.Length > 0) parts.Add(builder.ToString());
        return parts;
    }

    private static CssComplexSelector ParseComplex(string text)
    {
        var steps = new List<CssSelectorStep>();
        var position = 0;
        var combinator = CssCombinator.Descendant;
        var awaitingCompound = false;

        while (position < text.Length)
        {
            while (position < text.Length && char.IsWhiteSpace(text[position]))
            {
                position++;
            }

            if (position >= text.Length) break;

            if (text[position] == '>')
            {
                combinator = CssCombinator.Child;
                awaitingCompound = true;
                position++;
                continue;
            }

            var compoundStart = position;
            var bracketDepth = 0;
            char quote = '\0';
            while (position < text.Length)
            {
                var character = text[position];
                if (quote != '\0')
                {
                    if (character == quote) quote = '\0';
                    position++;
                    continue;
                }

                switch (character)
                {
                    case '"':
                    case '\'':
                        quote = character;
                        position++;
                        continue;
                    case '[':
                        bracketDepth++;
                        position++;
                        continue;
                    case ']':
                        bracketDepth = Math.Max(0, bracketDepth - 1);
                        position++;
                        continue;
                }

                if (bracketDepth == 0 && (char.IsWhiteSpace(character) || character == '>')) break;
                position++;
            }

            var compoundText = text[compoundStart..position];
            if (compoundText.Length == 0)
            {
                throw new FormatException($"CSS selector '{text}' has an empty compound selector.");
            }

            steps.Add(new CssSelectorStep(steps.Count == 0 ? CssCombinator.Descendant : combinator, ParseCompound(compoundText)));
            combinator = CssCombinator.Descendant;
            awaitingCompound = false;
        }

        if (steps.Count == 0) throw new FormatException($"CSS selector '{text}' is empty.");
        if (awaitingCompound)
        {
            throw new FormatException($"CSS selector '{text}' ends with a dangling combinator.");
        }

        return new CssComplexSelector(steps);
    }

    private static CssCompoundSelector ParseCompound(string text)
    {
        var tagName = (string?)null;
        var id = (string?)null;
        var isUniversal = false;
        var classes = new List<string>();
        var attributes = new List<CssAttributePredicate>();
        var position = 0;

        while (position < text.Length)
        {
            var character = text[position];
            if (character == '*')
            {
                isUniversal = true;
                position++;
                continue;
            }

            if (character == '#')
            {
                position++;
                var start = position;
                while (position < text.Length && IsIdentifierCharacter(text[position])) position++;
                if (position == start) throw new FormatException($"CSS selector '{text}' has an empty id.");
                id = text[start..position];
                continue;
            }

            if (character == '.')
            {
                position++;
                var start = position;
                while (position < text.Length && IsIdentifierCharacter(text[position])) position++;
                if (position == start) throw new FormatException($"CSS selector '{text}' has an empty class name.");
                classes.Add(text[start..position]);
                continue;
            }

            if (character == '[')
            {
                var close = FindAttributeClose(text, position);
                if (close < 0) throw new FormatException($"CSS selector '{text}' has an unterminated attribute selector.");
                attributes.Add(ParseAttributePredicate(text[(position + 1)..close]));
                position = close + 1;
                continue;
            }

            if (char.IsAsciiLetter(character) || character is '_' or ':')
            {
                var start = position;
                while (position < text.Length && (char.IsAsciiLetterOrDigit(text[position]) || text[position] is '-' or '_' or ':'))
                {
                    position++;
                }

                if (tagName is not null || id is not null || classes.Count > 0 || attributes.Count > 0 || isUniversal)
                {
                    throw new FormatException($"CSS selector '{text}' has an unexpected type selector.");
                }

                tagName = text[start..position].ToLowerInvariant();
                continue;
            }

            throw new FormatException($"CSS selector '{text}' contains unsupported syntax at '{text[position..]}'.");
        }

        return new CssCompoundSelector(tagName, id, isUniversal, classes, attributes);
    }

    private static int FindAttributeClose(string text, int openIndex)
    {
        char quote = '\0';
        for (var position = openIndex + 1; position < text.Length; position++)
        {
            var character = text[position];
            if (quote != '\0')
            {
                if (character == quote) quote = '\0';
                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }

            if (character == ']') return position;
        }

        return -1;
    }

    private static CssAttributePredicate ParseAttributePredicate(string content)
    {
        var text = content.Trim();
        if (text.Length == 0) throw new FormatException("CSS attribute selector is empty.");

        char quote = '\0';
        for (var position = 0; position < text.Length; position++)
        {
            var character = text[position];
            if (quote != '\0')
            {
                if (character == quote) quote = '\0';
                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }

            if (character != '=') continue;

            var name = text[..position].Trim();
            var value = text[(position + 1)..].Trim();
            if (name.Length == 0) throw new FormatException("CSS attribute selector has an empty name.");
            if (value.Length >= 2 && value[0] is '"' or '\'' && value[^1] == value[0])
            {
                value = value[1..^1];
            }

            return new CssAttributePredicate(name, value);
        }

        return new CssAttributePredicate(text, null);
    }

    private static bool IsIdentifierCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_';
}

/// <summary>How the matched element is converted into a field value.</summary>
internal enum CssExtractionKind
{
    None,
    Text,
    Attribute
}

internal enum CssCombinator
{
    Descendant,
    Child
}

internal sealed record CssSelectorDefinition(
    IReadOnlyList<CssComplexSelector> ComplexSelectors,
    CssExtractionKind Extraction,
    string? ExtractionAttribute);

internal sealed record CssComplexSelector(IReadOnlyList<CssSelectorStep> Steps);

internal sealed record CssSelectorStep(CssCombinator Combinator, CssCompoundSelector Compound);

internal sealed record CssCompoundSelector(
    string? TagName,
    string? Id,
    bool IsUniversal,
    IReadOnlyList<string> Classes,
    IReadOnlyList<CssAttributePredicate> Attributes);

internal sealed record CssAttributePredicate(string Name, string? Value);
