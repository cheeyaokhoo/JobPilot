// JobPilot Phase 2G polite probe. One request at a time to a single domain, randomized delay,
// hard request cap per round, honest configurable User-Agent, stop on 403/429/challenge/login.
// No proxy, no cookie injection, no fingerprint spoofing, no CAPTCHA handling.
//   dotnet run --file tools/probe/PoliteProbe.cs -- <source> <round-dir> <min-delay-s> <max-delay-s> <max-requests> <url> [<url> ...]
// Environment: PROBE_USER_AGENT overrides the default identifier; PROBE_START_SEQ continues a round (appends to summary.json).
#:property JsonSerializerIsReflectionEnabledByDefault=true
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

if (args.Length < 6)
{
    Console.Error.WriteLine("Usage: <source> <round-dir> <min-delay-s> <max-delay-s> <max-requests> <url> [<url> ...]");
    return 1;
}

var source = args[0];
var outputDir = args[1];
var minDelayMs = (int)(double.Parse(args[2]) * 1000);
var maxDelayMs = (int)(double.Parse(args[3]) * 1000);
var maxRequests = int.Parse(args[4]);
var urls = args.Skip(5).Take(maxRequests).ToArray();
if (args.Length - 5 > maxRequests) Console.WriteLine($"NOTE: {args.Length - 5 - maxRequests} URL(s) dropped by the per-round cap of {maxRequests}.");
var userAgent = Environment.GetEnvironmentVariable("PROBE_USER_AGENT") ?? "JobPilot/0.1 (personal job discovery; low-frequency; contact via repository owner)";
var startSequence = int.TryParse(Environment.GetEnvironmentVariable("PROBE_START_SEQ"), out var seq) ? seq : 1;
var random = new Random();
Directory.CreateDirectory(outputDir);
var logFile = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputDir))!, "requests.jsonl");

using var handler = new HttpClientHandler
{
    AllowAutoRedirect = true,
    MaxAutomaticRedirections = 5,
    UseCookies = false,
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
};
using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(40) };
client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,application/json;q=0.8,*/*;q=0.7");
client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-MY,en;q=0.9,ms;q=0.8");

var summary = new List<Dictionary<string, object?>>();
var blocked = false;
for (var index = 0; index < urls.Length; index++)
{
    var url = urls[index];
    var number = (index + startSequence).ToString("D3");
    var stopwatch = Stopwatch.StartNew();
    var record = new Dictionary<string, object?>
    {
        ["source"] = source,
        ["transport"] = "dotnet-10-httpclient",
        ["userAgent"] = userAgent,
        ["sequence"] = index + startSequence,
        ["requestedAt"] = DateTimeOffset.UtcNow.ToString("o"),
        ["url"] = url
    };
    try
    {
        using var response = await client.GetAsync(url);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        stopwatch.Stop();
        var text = Encoding.UTF8.GetString(bytes);
        var finalUrl = response.RequestMessage?.RequestUri?.AbsoluteUri;
        var (strong, weak) = GetSignals(text, finalUrl);
        record["statusCode"] = (int)response.StatusCode;
        record["finalUrl"] = finalUrl;
        record["contentType"] = response.Content.Headers.ContentType?.ToString();
        record["server"] = string.Join(", ", response.Headers.TryGetValues("Server", out var s) ? s : []);
        record["cfMitigated"] = response.Headers.TryGetValues("cf-mitigated", out var m) ? string.Join(",", m) : null;
        record["bodyBytes"] = bytes.Length;
        record["elapsedMs"] = stopwatch.ElapsedMilliseconds;
        record["blockSignals"] = strong;
        record["weakSignals"] = weak;
        var extension = (response.Content.Headers.ContentType?.MediaType ?? "") switch
        {
            var t when t.Contains("json") => ".json",
            var t when t.Contains("xml") => ".xml",
            var t when t.Contains("text/plain") => ".txt",
            _ => ".html"
        };
        var bodyFile = Path.Combine(outputDir, $"{number}-{Slug(url)}{extension}");
        await File.WriteAllBytesAsync(bodyFile, bytes);
        record["savedFile"] = Path.GetFileName(bodyFile);
        Console.WriteLine($"[{number}] {url} status={(int)response.StatusCode} bytes={bytes.Length} type={record["contentType"]} final={finalUrl} block={string.Join(",", strong)} weak={string.Join(",", weak)}");
        if ((int)response.StatusCode is 401 or 403 or 429 || strong.Count > 0)
        {
            blocked = true;
            Console.WriteLine("STOP: block/login detected; no further requests to this source in this round.");
        }
    }
    catch (Exception exception)
    {
        stopwatch.Stop();
        record["error"] = exception.GetType().Name + ": " + exception.Message;
        record["elapsedMs"] = stopwatch.ElapsedMilliseconds;
        Console.WriteLine($"[{number}] {url} ERROR={exception.Message}");
    }
    summary.Add(record);
    await File.AppendAllTextAsync(logFile, JsonSerializer.Serialize(record) + Environment.NewLine);
    if (blocked) break;
    if (index < urls.Length - 1)
    {
        var delay = random.Next(minDelayMs, maxDelayMs + 1);
        await Task.Delay(delay);
    }
}

var summaryFile = Path.Combine(outputDir, "summary.json");
var previous = startSequence > 1 && File.Exists(summaryFile) ? JsonSerializer.Deserialize<List<Dictionary<string, object?>>>(File.ReadAllText(summaryFile)) ?? [] : [];
previous.AddRange(summary);
await File.WriteAllTextAsync(summaryFile, JsonSerializer.Serialize(previous, new JsonSerializerOptions { WriteIndented = true }));
return blocked ? 2 : 0;

static (List<string> Strong, List<string> Weak) GetSignals(string text, string? finalUrl)
{
    var strong = new List<string>();
    var weak = new List<string>();
    if (text.Contains("Just a moment...", StringComparison.Ordinal)) strong.Add("cloudflare-just-a-moment");
    if (text.Contains("cf-chl-", StringComparison.OrdinalIgnoreCase) || text.Contains("__cf_chl_", StringComparison.OrdinalIgnoreCase)) strong.Add("cloudflare-challenge");
    if (text.Contains("Attention Required! | Cloudflare", StringComparison.Ordinal)) strong.Add("cloudflare-attention");
    if (text.Contains("verify you are human", StringComparison.OrdinalIgnoreCase) || text.Contains("Additional Verification Required", StringComparison.Ordinal)) strong.Add("verify-human");
    if (text.Contains("Enable JavaScript and cookies to continue", StringComparison.OrdinalIgnoreCase)) strong.Add("js-cookie-required");
    if (finalUrl is not null && (finalUrl.Contains("/login", StringComparison.OrdinalIgnoreCase) || finalUrl.Contains("/sign-in", StringComparison.OrdinalIgnoreCase) || finalUrl.Contains("/signin", StringComparison.OrdinalIgnoreCase))) strong.Add("login-redirect");
    if (text.Contains("captcha", StringComparison.OrdinalIgnoreCase)) weak.Add("captcha-mention");
    if (text.Contains("unusual traffic", StringComparison.OrdinalIgnoreCase)) weak.Add("unusual-traffic");
    return (strong, weak);
}

static string Slug(string url)
{
    var builder = new StringBuilder();
    foreach (var character in url.Replace("https://", "", StringComparison.Ordinal).Replace("http://", "", StringComparison.Ordinal))
        builder.Append(char.IsLetterOrDigit(character) || character is '.' or '_' or '-' ? character : '-');
    var slug = builder.ToString().Trim('-');
    return slug.Length > 90 ? slug[..90] : slug;
}
