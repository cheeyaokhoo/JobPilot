using System.Net;
using System.Text;
using System.Text.Json;
using JobPilot.Application.Discovery;
using Microsoft.Extensions.Options;

namespace JobPilot.Infrastructure.Discovery;

/// <summary>
/// Calls the DeepSeek Fetch API (POST /v1/tools/fetch) from a normal IHttpClientFactory client.
/// DeepSeek performs the outbound page request; this client only talks to api.deepseek.com and the
/// bearer key is never logged. The API returns title + Markdown content on success.
/// </summary>
public sealed class DeepSeekFetchClient(IHttpClientFactory httpClientFactory, IOptions<DeepSeekOptions> options) : IJobDetailFetcher
{
    private const string HttpClientName = "deepseek";
    private readonly DeepSeekOptions _options = options.Value;

    public async Task<JobDetailFetchResult> FetchAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo))
            return new(JobDetailFetchStatus.NotFound, Reason: "URL is not a valid public HTTP(S) URL.");
        if (url.Length > 8192)
            return new(JobDetailFetchStatus.NotFound, Reason: "URL exceeds the DeepSeek Fetch limit.");

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return new(JobDetailFetchStatus.Failed, Reason: "DeepSeek:ApiKey is not configured (User Secrets or environment variable).");

        using var client = httpClientFactory.CreateClient(HttpClientName);
        client.Timeout = TimeSpan.FromSeconds(Math.Max(10, _options.TimeoutSeconds));
        var endpoint = _options.BaseUrl.TrimEnd('/') + _options.FetchPath;
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _options.ApiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(new { url }), Encoding.UTF8, "application/json");

        HttpStatusCode status;
        string body;
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            status = response.StatusCode;
            body = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new(JobDetailFetchStatus.Failed, Reason: "DeepSeek Fetch transport error: " + SecretRedaction.Redact(exception.GetType().Name, _options.ApiKey));
        }

        switch (status)
        {
            case HttpStatusCode.Forbidden:
                return new(JobDetailFetchStatus.Blocked, Reason: "DeepSeek Fetch rejected the target page by its security policy (HTTP 403).");
            case HttpStatusCode.NotFound:
                return new(JobDetailFetchStatus.NotFound, Reason: "DeepSeek Fetch could not retrieve usable content (HTTP 404; target unavailable, blocked by site policy, or no extractable content).");
            case HttpStatusCode.PaymentRequired:
                return new(JobDetailFetchStatus.Failed, Reason: "DeepSeek account has insufficient balance (HTTP 402).");
            case HttpStatusCode.Unauthorized:
                return new(JobDetailFetchStatus.Failed, Reason: "DeepSeek API key is missing or invalid (HTTP 401).");
            case HttpStatusCode.TooManyRequests:
                return new(JobDetailFetchStatus.RateLimited, Reason: "DeepSeek Fetch QPS limit exceeded (HTTP 429); the run stops without retrying.");
        }

        if (!responseIsSuccess(status))
            return new(JobDetailFetchStatus.Failed, Reason: $"DeepSeek Fetch failed with HTTP {(int)status}.");

        try
        {
            using var document = JsonDocument.Parse(body);
            var title = document.RootElement.TryGetProperty("title", out var titleElement) && titleElement.ValueKind == JsonValueKind.String
                ? titleElement.GetString()
                : null;
            var content = document.RootElement.TryGetProperty("content", out var contentElement) && contentElement.ValueKind == JsonValueKind.String
                ? contentElement.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(content))
                return new(JobDetailFetchStatus.NotFound, PageTitle: title, Reason: "DeepSeek Fetch returned no Markdown content.");
            if (LooksLikeChallenge(title) || LooksLikeChallenge(content))
                return new(JobDetailFetchStatus.Blocked, PageTitle: title, Reason: "The fetched page looks like a Cloudflare/bot challenge page, not job content.");
            return new(JobDetailFetchStatus.Success, content, title);
        }
        catch (JsonException)
        {
            return new(JobDetailFetchStatus.Failed, Reason: "DeepSeek Fetch response could not be parsed.");
        }
    }

    private static bool LooksLikeChallenge(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return text.Contains("Just a moment", StringComparison.OrdinalIgnoreCase)
            || text.Contains("verify you are human", StringComparison.OrdinalIgnoreCase)
            || text.Contains("additional verification required", StringComparison.OrdinalIgnoreCase)
            || text.Contains("enable javascript and cookies", StringComparison.OrdinalIgnoreCase)
            || text.Contains("cf-chl", StringComparison.OrdinalIgnoreCase);
    }

    private static bool responseIsSuccess(HttpStatusCode status) => (int)status >= 200 && (int)status < 300;
}

/// <summary>Default politeness delay used between DeepSeek Fetch requests.</summary>
public sealed class TaskAsyncDelay : IAsyncDelay
{
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
}
