// Offline probe-sample analyzer (no network).
//   dotnet run --file tools/analysis/AnalyzeSamples.cs -- "<html file>" [<html file> ...]
// Finds embedded JSON state in saved list pages, prints JSON paths that contain job records,
// and prints HTML card snippets around job links so a template can be designed offline.
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

foreach (var path in args)
{
    Console.WriteLine(new string('=', 100));
    Console.WriteLine("FILE: " + path);
    var html = File.ReadAllText(path);
    Console.WriteLine($"length={html.Length}");

    // 1. JSON-LD blocks.
    var ldMatches = Regex.Matches(html, "<script[^>]*type=\"application/ld\\+json\"[^>]*>(?<json>.*?)</script>", RegexOptions.Singleline);
    Console.WriteLine($"JSON-LD blocks: {ldMatches.Count}");
    foreach (Match m in ldMatches)
    {
        var json = m.Groups["json"].Value;
        Console.WriteLine("  block size=" + json.Length);
        TryWalkJson(json, "jsonld");
    }

    // 2. Inline script assignments containing JSON state.
    var scriptMatches = Regex.Matches(html, "<script(?<attrs>[^>]*)>(?<body>[\\s\\S]{200,})?</script>", RegexOptions.Singleline);
    Console.WriteLine($"script tags with body >=200 chars: {scriptMatches.Count}");
    var seenPrefixes = new HashSet<string>();
    foreach (Match m in scriptMatches)
    {
        var attrs = m.Groups["attrs"].Value;
        var body = m.Groups["body"].Value;
        if (body.Length == 0) continue;
        string? prefix = null;
        if (body.Contains("SEEK_REDUX_DATA")) prefix = "SEEK_REDUX";
        else if (body.Contains("window._initialData")) prefix = "_initialData";
        else if (body.Contains("mosaic-provider-jobcards")) prefix = "mosaic-provider-jobcards";
        else if (body.Contains("mosaic-data")) prefix = "mosaic-data";
        else if (body.Contains("window.mosaic")) prefix = "mosaic";
        else if (body.Contains("\"jobId\"")) prefix = "jobId";
        else if (attrs.Contains("application/json")) prefix = "application-json";
        if (prefix is null || !seenPrefixes.Add(prefix)) continue;
        Console.WriteLine($"  script prefix={prefix} attrs={attrs.Trim()} bodyLen={body.Length}");
        foreach (var marker in new[] { "window.SEEK_REDUX_DATA = ", "window.SEEK_REDUX_DATA=", "window._initialData=", "window._initialData = ", "\"mosaic-provider-jobcards\"", "id=\"mosaic-data\"" })
        {
            var index = body.IndexOf(marker, StringComparison.Ordinal);
            if (index < 0) continue;
            var json = ExtractBalancedJson(body, index + marker.Length);
            if (json is not null)
            {
                Console.WriteLine($"    extracted JSON via '{marker}' size={json.Length}");
                TryWalkJson(json, prefix);
            }
            break;
        }
        var embedded = ExtractBalancedJson(body, body.IndexOf('{', StringComparison.Ordinal));
        if (embedded is not null && embedded.Length > 1000)
        {
            Console.WriteLine($"    whole script looks like JSON size={embedded.Length}");
            TryWalkJson(embedded, prefix);
        }
    }

    // 3. HTML card snippets around job links.
    var linkMatches = Regex.Matches(html, "(?<anchor><a\\b[^>]*href=\"(?<href>[^\"]*(?:job|vacanc|description)[^\"]*)\"[^>]*>)", RegexOptions.IgnoreCase);
    Console.WriteLine($"job-ish anchors: {linkMatches.Count}");
    var shown = 0;
    foreach (Match m in linkMatches)
    {
        var href = m.Groups["href"].Value;
        if (href.Contains("assets") || href.Contains(".css") || href.Contains(".js")) continue;
        var start = Math.Max(0, m.Index - 500);
        var snippet = html.Substring(start, Math.Min(1400, html.Length - start));
        Console.WriteLine("  --- card snippet around href=" + href);
        Console.WriteLine("  " + snippet.Replace("\r", " ").Replace("\n", " "));
        if (++shown >= 3) break;
    }
}

static void TryWalkJson(string json, string label)
{
    JsonDocument document;
    try { document = JsonDocument.Parse(json); }
    catch (Exception ex) { Console.WriteLine($"    JSON parse failed ({label}): {ex.GetType().Name}"); return; }
    using (document)
    {
        var hits = new List<(string Path, JsonElement Element, int Count)>();
        Walk(document.RootElement, "$", hits, 0);
        Console.WriteLine($"    JSON paths with job records ({label}): {hits.Count}");
        foreach (var (jsonPath, element, count) in hits.Take(6))
        {
            Console.WriteLine($"      PATH {jsonPath} count={count}");
            var first = count > 0 && element.ValueKind == JsonValueKind.Array ? element[0] : element;
            if (first.ValueKind == JsonValueKind.Object)
            {
                var keys = first.EnumerateObject().Select(p => p.Name).ToArray();
                Console.WriteLine("        keys: " + string.Join(", ", keys.Take(45)));
                foreach (var key in new[] { "title", "jobTitle", "companyName", "company", "jobId", "id", "jobKey", "sources", "locations", "location", "salaryLabel", "salary", "listingDateDisplay", "postedAt", "description", "abstract", "teaser" })
                {
                    if (first.TryGetProperty(key, out var value))
                    {
                        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
                        if (!string.IsNullOrEmpty(text))
                            Console.WriteLine($"        {key} = {Truncate(text, 220)}");
                    }
                }
            }
        }
    }
}

static void Walk(JsonElement element, string path, List<(string, JsonElement, int)> hits, int depth)
{
    if (depth > 12) return;
    switch (element.ValueKind)
    {
        case JsonValueKind.Object:
            var propertyNames = element.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (propertyNames.Contains("jobId") || propertyNames.Contains("jobKey") || propertyNames.Contains("job_id") || propertyNames.Contains("jk") || propertyNames.Contains("jobTitle"))
            {
                hits.Add((path, element, 1));
            }
            foreach (var property in element.EnumerateObject())
                Walk(property.Value, path + "." + property.Name, hits, depth + 1);
            break;
        case JsonValueKind.Array:
            var length = element.GetArrayLength();
            if (length > 0)
            {
                var first = element[0];
                if (first.ValueKind == JsonValueKind.Object)
                {
                    var names = first.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    if (names.Contains("jobId") || names.Contains("jobKey") || names.Contains("job_id") || names.Contains("jk") || names.Contains("jobTitle"))
                        hits.Add((path, element, length));
                }
                // Walk only first few array items to bound output.
                for (var i = 0; i < Math.Min(length, 3); i++)
                    Walk(element[i], path + "[" + i + "]", hits, depth + 1);
            }
            break;
    }
}

static string? ExtractBalancedJson(string text, int startIndex)
{
    if (startIndex < 0 || startIndex >= text.Length) return null;
    var open = text[startIndex];
    if (open != '{' && open != '[') return null;
    var close = open == '{' ? '}' : ']';
    var depth = 0;
    var inString = false;
    var escaped = false;
    for (var i = startIndex; i < text.Length; i++)
    {
        var c = text[i];
        if (inString)
        {
            if (escaped) { escaped = false; continue; }
            if (c == '\\') { escaped = true; continue; }
            if (c == '"') inString = false;
            continue;
        }
        if (c == '"') { inString = true; continue; }
        if (c == open) depth++;
        else if (c == close)
        {
            depth--;
            if (depth == 0) return text.Substring(startIndex, i - startIndex + 1);
        }
    }
    return null;
}

static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "…";
