// JobPilot probe helper: uses the same .NET 10 HttpClient transport as the planned
// production adapter, so the block result is not an artefact of Windows PowerShell 5.1.
// Run unconfined (the DSH sandbox token cannot use Windows TLS), one domain at a time:
//   dotnet run --file tools/probe/HttpProbe.cs -- <source> <output-dir> <url> [<url> ...]
#:property JsonSerializerIsReflectionEnabledByDefault=true
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

const string UserAgent =
    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

if (args.Length < 3)
{
    Console.Error.WriteLine("Usage: dotnet run --file tools/probe/HttpProbe.cs -- <source> <output-dir> <url> [<url> ...]");
    return 1;
}

var source = args[0];
var outputDir = args[1];
var urls = args.Skip(2).ToArray();
var minDelayMs = 4000;
var maxDelayMs = 6000;
var random = new Random();
Directory.CreateDirectory(outputDir);

using var handler = new HttpClientHandler
{
    AllowAutoRedirect = true,
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
};
using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(40) };
client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-MY,en;q=0.9");
client.DefaultRequestHeaders.TryAddWithoutValidation("Cache-Control", "no-cache");

var blocked = false;
for (var index = 0; index < urls.Length; index++)
{
    var url = urls[index];
    var number = (index + 1).ToString("D3");
    var stopwatch = Stopwatch.StartNew();
    var record = new Dictionary<string, object?>
    {
        ["source"] = source,
        ["transport"] = "dotnet-10-httpclient",
        ["sequence"] = index + 1,
        ["requestedAt"] = DateTimeOffset.UtcNow.ToString("o"),
        ["url"] = url
    };
    try
    {
        using var response = await client.GetAsync(url);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        stopwatch.Stop();
        var html = System.Text.Encoding.UTF8.GetString(bytes);
        var signals = GetBlockSignals(html);
        foreach (var header in response.Headers) record[$"h:{header.Key}"] = string.Join(", ", header.Value);
        foreach (var header in response.Content.Headers) record[$"h:{header.Key}"] = string.Join(", ", header.Value);
        record["statusCode"] = (int)response.StatusCode;
        record["finalUrl"] = response.RequestMessage?.RequestUri?.AbsoluteUri;
        record["bodyBytes"] = bytes.Length;
        record["elapsedMs"] = stopwatch.ElapsedMilliseconds;
        record["blockSignals"] = signals;
        var bodyFile = Path.Combine(outputDir, $"{number}-{Slug(url)}.html");
        var metaFile = Path.Combine(outputDir, $"{number}-{Slug(url)}.json");
        await File.WriteAllBytesAsync(bodyFile, bytes);
        record["savedFile"] = bodyFile;
        await File.WriteAllTextAsync(metaFile, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"[{number}] {source} {url} status={(int)response.StatusCode} bytes={bytes.Length} signals={string.Join(",", signals)}");
        if ((int)response.StatusCode is 403 or 429 || signals.Count > 0)
        {
            blocked = true;
            Console.WriteLine("STOP: block detected; end of this source run, no further requests.");
            break;
        }
    }
    catch (Exception exception)
    {
        stopwatch.Stop();
        record["error"] = exception.Message;
        record["elapsedMs"] = stopwatch.ElapsedMilliseconds;
        Console.WriteLine($"[{number}] {source} {url} ERROR={exception.Message}");
    }

    if (index < urls.Length - 1 && !blocked)
    {
        var delay = random.Next(minDelayMs, maxDelayMs + 1);
        Console.WriteLine($"waiting {delay} ms ...");
        await Task.Delay(delay);
    }
}

return blocked ? 2 : 0;

static List<string> GetBlockSignals(string text)
{
    var signals = new List<string>();
    if (text.Contains("Just a moment...", StringComparison.Ordinal)) signals.Add("cloudflare-just-a-moment");
    if (text.Contains("cf-chl", StringComparison.OrdinalIgnoreCase) || text.Contains("__cf_chl", StringComparison.OrdinalIgnoreCase)) signals.Add("cloudflare-challenge");
    if (text.Contains("captcha", StringComparison.OrdinalIgnoreCase)) signals.Add("captcha-mention");
    if (text.Contains("verify you are human", StringComparison.OrdinalIgnoreCase) || text.Contains("Additional Verification Required", StringComparison.Ordinal)) signals.Add("verify-human");
    if (text.Contains("Enable JavaScript and cookies to continue", StringComparison.OrdinalIgnoreCase)) signals.Add("js-cookie-required");
    if (text.Contains("unusual traffic", StringComparison.OrdinalIgnoreCase)) signals.Add("unusual-traffic");
    return signals;
}

static string Slug(string url)
{
    var builder = new StringBuilder();
    foreach (var character in url.Replace("https://", "", StringComparison.Ordinal).Replace("http://", "", StringComparison.Ordinal))
        builder.Append(char.IsLetterOrDigit(character) || character is '.' or '_' or '-' ? character : '-');
    var slug = builder.ToString().Trim('-');
    return slug.Length > 90 ? slug[..90] : slug;
}
