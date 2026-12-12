using System.Globalization;
using System.Text.Json;

namespace JobPilot.Application.Discovery.Templates;

/// <summary>
/// Minimal JSON path engine for template extraction. Supported syntax: <c>$</c> (root, optional),
/// <c>.property</c>, <c>[index]</c>, <c>['property']</c>, and <c>[*]</c> wildcards. A property step
/// also maps transparently across arrays (so <c>jobLocation.address.addressLocality</c> works when
/// <c>jobLocation</c> is an array of objects). This is not a general JSONPath implementation.
/// </summary>
internal sealed class JsonPathExpression
{
    private readonly IReadOnlyList<JsonPathToken> _tokens;

    private JsonPathExpression(IReadOnlyList<JsonPathToken> tokens) => _tokens = tokens;

    public static JsonPathExpression Parse(string? path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var text = path.Trim();
        if (text[0] != '$' && text[0] != '[')
        {
            // Bare relative paths are allowed for readability: "title" is "$.title".
            text = "$." + text;
        }

        var tokens = new List<JsonPathToken>();
        var position = 0;

        if (text[position] == '$') position++;

        while (position < text.Length)
        {
            var character = text[position];
            if (character == '.')
            {
                position++;
                var start = position;
                while (position < text.Length && text[position] is not ('.' or '['))
                {
                    position++;
                }

                if (position == start) throw new FormatException($"JSON path '{path}' has an empty property name.");
                tokens.Add(JsonPathToken.ForProperty(text[start..position]));
                continue;
            }

            if (character == '[')
            {
                var close = text.IndexOf(']', position + 1);
                if (close < 0) throw new FormatException($"JSON path '{path}' has an unterminated bracket.");
                var content = text[(position + 1)..close].Trim();
                if (content.Length == 0) throw new FormatException($"JSON path '{path}' has an empty bracket.");

                if (content == "*")
                {
                    tokens.Add(JsonPathToken.ForWildcard());
                }
                else if (content[0] is '"' or '\'')
                {
                    if (content.Length < 2 || content[^1] != content[0])
                    {
                        throw new FormatException($"JSON path '{path}' has an unterminated quoted property.");
                    }

                    tokens.Add(JsonPathToken.ForProperty(content[1..^1]));
                }
                else if (int.TryParse(content, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0)
                {
                    tokens.Add(JsonPathToken.ForIndex(index));
                }
                else
                {
                    throw new FormatException($"JSON path '{path}' has an invalid array index '{content}'.");
                }

                position = close + 1;
                continue;
            }

            throw new FormatException($"JSON path '{path}' has unexpected syntax at '{text[position..]}'.");
        }

        return new JsonPathExpression(tokens);
    }

    /// <summary>All values selected by the path, in document order.</summary>
    public IReadOnlyList<JsonElement> Select(JsonElement root)
    {
        var current = new List<JsonElement> { root };
        foreach (var token in _tokens)
        {
            var next = new List<JsonElement>();
            foreach (var element in current)
            {
                ApplyToken(token, element, next);
            }

            current = next;
            if (current.Count == 0) break;
        }

        return current;
    }

    private static void ApplyToken(JsonPathToken token, JsonElement element, List<JsonElement> results)
    {
        switch (token.Kind)
        {
            case JsonPathTokenKind.Property:
                if (element.ValueKind == JsonValueKind.Object)
                {
                    if (element.TryGetProperty(token.PropertyName!, out var property)) results.Add(property);
                }
                else if (element.ValueKind == JsonValueKind.Array)
                {
                    // Property steps are transparent across arrays so JSON-LD array shapes remain addressable.
                    foreach (var item in element.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty(token.PropertyName!, out var itemProperty))
                        {
                            results.Add(itemProperty);
                        }
                    }
                }

                break;

            case JsonPathTokenKind.Index:
                if (element.ValueKind == JsonValueKind.Array)
                {
                    var arrayLength = element.GetArrayLength();
                    if (token.Index < arrayLength)
                    {
                        results.Add(element[token.Index]);
                    }
                }

                break;

            case JsonPathTokenKind.Wildcard:
                if (element.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in element.EnumerateArray()) results.Add(item);
                }
                else if (element.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in element.EnumerateObject()) results.Add(property.Value);
                }

                break;
        }
    }

    /// <summary>Converts a scalar JSON value to the trimmed field value the extractor reports.</summary>
    public static string? ToFieldValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null
    };

    private enum JsonPathTokenKind
    {
        Property,
        Index,
        Wildcard
    }

    private sealed record JsonPathToken(JsonPathTokenKind Kind, string? PropertyName, int Index)
    {
        public static JsonPathToken ForProperty(string name) => new(JsonPathTokenKind.Property, name, 0);

        public static JsonPathToken ForIndex(int index) => new(JsonPathTokenKind.Index, null, index);

        public static JsonPathToken ForWildcard() => new(JsonPathTokenKind.Wildcard, null, 0);
    }
}
