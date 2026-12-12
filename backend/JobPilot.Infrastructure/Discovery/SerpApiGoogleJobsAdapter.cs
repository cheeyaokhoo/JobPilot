using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using JobPilot.Application.Discovery;
using Microsoft.Extensions.Options;

namespace JobPilot.Infrastructure.Discovery;

/// <summary>
/// SerpApi Google Jobs discovery adapter. SerpApi is only a discovery channel: the adapter returns
/// postings with their application links and lets the repository attribute each link to its real
/// JobSource. The API key travels in the query string, so no exception message or log line may
/// contain the request URL; every message is passed through <see cref="SecretRedaction"/>.
/// </summary>
public sealed class SerpApiGoogleJobsAdapter(
    IHttpClientFactory httpClientFactory,
    IOptions<SerpApiOptions> options) : IGoogleJobsSourceAdapter
{
    /// <summary>JobSource code of the discovery channel, seeded as <c>google_jobs</c>.</summary>
    public const string Channel = "google_jobs";

    /// <summary>Value stored on listings as <c>DiscoveryChannel</c>; records that SerpApi/Google Jobs discovered them.</summary>
    public const string DiscoveryChannelName = "serpapi_google_jobs";

    private const string HttpClientName = "serpapi";

    private readonly SerpApiOptions _options = options.Value;
    private volatile int _searchesUsed;

    public string ChannelCode => Channel;
    public bool IsOperational => !string.IsNullOrWhiteSpace(_options.ApiKey);
    public string? UnavailableReason => IsOperational ? null : "SerpApi:ApiKey is not configured (User Secrets or environment variable).";
    public int SearchesUsed => _searchesUsed;

    public async Task<SerpApiQuota> GetQuotaAsync(CancellationToken cancellationToken)
    {
        if (!IsOperational) throw new InvalidOperationException(UnavailableReason);
        var url = $"{_options.BaseUrl.TrimEnd('/')}/account.json?api_key={Uri.EscapeDataString(_options.ApiKey!)}";
        try
        {
            using var client = CreateClient();
            using var response = await client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new SourceBlockedException($"SerpApi account quota request failed with HTTP {(int)response.StatusCode}.");
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return new SerpApiQuota(
                ReadString(root, "plan_name"),
                ReadInt(root, "searches_per_month"),
                ReadInt(root, "plan_searches_left"),
                ReadInt(root, "total_searches_left"),
                ReadInt(root, "this_month_usage"),
                ReadInt(root, "last_hour_searches"));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (SourceBlockedException)
        {
            throw;
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("SerpApi account response could not be parsed.");
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException("SerpApi account quota request failed: " + SecretRedaction.Redact(exception.GetType().Name, _options.ApiKey));
        }
    }

    public async IAsyncEnumerable<RawGoogleJob> DiscoverAsync(
        GoogleJobsRunSettings settings,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!IsOperational) throw new InvalidOperationException(UnavailableReason);
        _searchesUsed = 0;
        using var client = CreateClient();

        var keywords = settings.Keywords.Where(keyword => !string.IsNullOrWhiteSpace(keyword)).Select(keyword => keyword.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var keyword in keywords)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? nextPageToken = null;
            var pages = Math.Max(1, settings.PagesPerKeyword);
            for (var page = 0; page < pages; page++)
            {
                if (_searchesUsed >= settings.MaxSearchesPerRun) yield break;

                var responseJson = await SearchAsync(client, settings, keyword, nextPageToken, cancellationToken);
                _searchesUsed++;

                foreach (var job in ParseJobs(responseJson))
                    yield return job;

                nextPageToken = responseJson.RootElement.TryGetProperty("serpapi_pagination", out var pagination)
                    && pagination.TryGetProperty("next_page_token", out var token)
                    && token.ValueKind == JsonValueKind.String
                    ? token.GetString()
                    : null;
                if (nextPageToken is null) break;
            }
        }
    }

    private async Task<JsonDocument> SearchAsync(HttpClient client, GoogleJobsRunSettings settings, string keyword, string? nextPageToken, CancellationToken cancellationToken)
    {
        var query = new List<string>
        {
            "engine=" + Uri.EscapeDataString(_options.Engine),
            "q=" + Uri.EscapeDataString(keyword),
            "location=" + Uri.EscapeDataString(settings.Location),
            "gl=" + Uri.EscapeDataString(settings.Gl),
            "hl=" + Uri.EscapeDataString(settings.Hl),
            "api_key=" + Uri.EscapeDataString(_options.ApiKey!)
        };
        if (!string.IsNullOrWhiteSpace(nextPageToken))
            query.Add("next_page_token=" + Uri.EscapeDataString(nextPageToken));
        var url = $"{_options.BaseUrl.TrimEnd('/')}/search?" + string.Join('&', query);

        var attempts = 0;
        while (true)
        {
            attempts++;
            HttpStatusCode? status = null;
            string? body = null;
            try
            {
                using var response = await client.GetAsync(url, cancellationToken);
                status = response.StatusCode;
                body = await response.Content.ReadAsStringAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException)
            {
                if (attempts > Math.Max(0, _options.MaxTransientRetries))
                    throw new SourceBlockedException("SerpApi search request failed (network error); see report for terminal output.");
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempts)), cancellationToken);
                continue;
            }

            if (status is HttpStatusCode.TooManyRequests)
                throw new SourceBlockedException("SerpApi returned HTTP 429 (rate limit or monthly quota exhausted); the run stopped without retrying.");

            if (status is HttpStatusCode.Unauthorized or HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden)
                throw new SourceBlockedException($"SerpApi rejected the request with HTTP {(int)status}; check the API key and plan.");

            if ((int)status >= 500 && attempts <= Math.Max(0, _options.MaxTransientRetries))
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempts)), cancellationToken);
                continue;
            }

            if ((int)status < 200 || (int)status >= 300)
                throw new SourceBlockedException($"SerpApi search request failed with HTTP {(int)status}.");

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(body!);
            }
            catch (JsonException)
            {
                throw new InvalidOperationException("SerpApi search response could not be parsed.");
            }

            if (document.RootElement.TryGetProperty("error", out var error))
            {
                var message = SecretRedaction.Redact(ReadString(error, "message") ?? "SerpApi returned an error.", _options.ApiKey);
                document.Dispose();
                throw new SourceBlockedException("SerpApi error: " + message);
            }
            return document;
        }
    }

    private HttpClient CreateClient()
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        client.Timeout = TimeSpan.FromSeconds(Math.Max(10, _options.TimeoutSeconds));
        return client;
    }

    private IEnumerable<RawGoogleJob> ParseJobs(JsonDocument document)
    {
        if (!document.RootElement.TryGetProperty("jobs_results", out var jobs) || jobs.ValueKind != JsonValueKind.Array)
            yield break;

        foreach (var job in jobs.EnumerateArray())
        {
            var title = ReadString(job, "job_title") ?? ReadString(job, "title");
            var company = ReadString(job, "company_name");
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(company)) continue;

            var description = BuildDescription(job);
            var detected = job.TryGetProperty("detected_extensions", out var extensions) ? extensions : default;
            var salary = detected.ValueKind == JsonValueKind.Object ? ReadString(detected, "salary") : null;
            var schedule = detected.ValueKind == JsonValueKind.Object ? ReadString(detected, "schedule_type") : null;
            var remote = detected.ValueKind == JsonValueKind.Object && detected.TryGetProperty("work_from_home", out var wfh) && wfh.ValueKind == JsonValueKind.True;
            var postedText = detected.ValueKind == JsonValueKind.Object ? ReadString(detected, "posted_at") : null;
            var jobId = ReadString(job, "job_id");
            var now = DateTimeOffset.UtcNow;

            var links = new List<GoogleJobApplicationLink>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (job.TryGetProperty("apply_options", out var applyOptions) && applyOptions.ValueKind == JsonValueKind.Array)
            {
                foreach (var option in applyOptions.EnumerateArray())
                {
                    var link = ReadString(option, "link");
                    AddLink(links, seen, link, ReadString(option, "title"));
                }
            }
            if (links.Count == 0)
                AddLink(links, seen, ReadString(job, "source_link"), ReadString(job, "via"));

            yield return new RawGoogleJob
            {
                Title = title.Trim(),
                CompanyName = company.Trim(),
                Location = ReadString(job, "location"),
                Description = description,
                SalaryText = salary,
                EmploymentType = schedule,
                WorkArrangement = remote ? "Remote" : null,
                PostedText = postedText,
                PublishedAt = RelativePostedAtParser.Parse(postedText, now),
                Via = ReadString(job, "via"),
                SourceLink = ReadString(job, "source_link"),
                GoogleJobId = jobId,
                ShareLink = ReadString(job, "share_link"),
                ApplicationLinks = links
            };
        }
    }

    private static void AddLink(List<GoogleJobApplicationLink> links, HashSet<string> seen, string? url, string? title)
    {
        var normalized = JobSourceUrlMapper.NormalizeApplicationUrl(url);
        if (normalized is null) return;
        var sourceCode = JobSourceUrlMapper.ResolveSourceCode(normalized.AbsoluteUri);
        var externalId = JobSourceUrlMapper.ExtractExternalJobId(normalized, sourceCode);
        var key = externalId is not null ? sourceCode + "|" + externalId : sourceCode + "|" + normalized.AbsoluteUri;
        if (!seen.Add(key)) return;
        links.Add(new GoogleJobApplicationLink
        {
            Url = normalized.AbsoluteUri,
            Title = NullIfWhiteSpace(title),
            SourceCode = sourceCode,
            ExternalJobId = externalId
        });
    }

    private static string? BuildDescription(JsonElement job)
    {
        var description = ReadString(job, "description");
        if (!job.TryGetProperty("job_highlights", out var highlights) || highlights.ValueKind != JsonValueKind.Array)
            return description;

        var builder = new System.Text.StringBuilder(description ?? string.Empty);
        foreach (var highlight in highlights.EnumerateArray())
        {
            var heading = ReadString(highlight, "title");
            if (!string.IsNullOrWhiteSpace(heading) && builder.Length > 0) builder.Append("\n\n").Append(heading);
            else if (!string.IsNullOrWhiteSpace(heading)) builder.Append(heading);
            if (!highlight.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String) continue;
                builder.Append("\n- ").Append(item.GetString());
            }
        }
        var merged = builder.ToString().Trim();
        return merged.Length == 0 ? null : merged;
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? ReadInt(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.TryGetInt32(out var number)
            ? number
            : null;

    private static string? NullIfWhiteSpace(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
