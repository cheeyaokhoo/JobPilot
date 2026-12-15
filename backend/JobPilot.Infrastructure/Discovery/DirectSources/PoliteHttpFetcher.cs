using System.Collections.Concurrent;
using System.Net;
using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;

namespace JobPilot.Infrastructure.Discovery.DirectSources;

public sealed record FetchedPage(int StatusCode, Uri RequestedUri, Uri? FinalUri, string Body, FetchClassification Classification, string? Reason);

public interface IPoliteHttpFetcher
{
    /// <summary>
    /// GETs one URL politely. Throws <see cref="SourceBlockedException"/> for 401/403/429, challenge
    /// pages and login redirects, and <see cref="CrawlBudgetExhaustedException"/> when the run budget is used.
    /// </summary>
    Task<FetchedPage> GetAsync(Uri uri, CrawlSession session, CancellationToken cancellationToken);
}

/// <summary>
/// One request at a time per host (a per-host gate shared by every run in the process), a randomized
/// gap of <see cref="CrawlPoliteness.MinimumDelaySeconds"/>–<see cref="CrawlPoliteness.MaximumDelaySeconds"/>
/// between requests to the same host, a request timeout, and up to <see cref="CrawlPoliteness.MaxTransientRetries"/>
/// retries with exponential back-off for timeouts, network errors, 408 and 5xx. No cookies are sent,
/// no proxy is used and nothing is done to evade a block: a block ends the source's run.
/// </summary>
public sealed class PoliteHttpFetcher(IHttpClientFactory httpClientFactory, IAsyncDelay delay, Func<double>? random = null) : IPoliteHttpFetcher
{
    public const string HttpClientName = "direct-crawl";
    public const string SisterClientName = "direct-crawl-sister";
    private const int MaxBodyCharacters = 40_000_000;

    private readonly ConcurrentDictionary<string, HostState> _hosts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<double> _random = random ?? Random.Shared.NextDouble;

    public async Task<FetchedPage> GetAsync(Uri uri, CrawlSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (uri.Scheme is not ("http" or "https")) throw new ArgumentException("Only HTTP(S) URLs can be fetched.", nameof(uri));
        var politeness = session.Politeness;
        var host = _hosts.GetOrAdd(uri.Host, _ => new HostState());
        await host.Gate.WaitAsync(cancellationToken);
        try
        {
            FetchedPage? last = null;
            for (var attempt = 0; attempt <= politeness.MaxTransientRetries; attempt++)
            {
                var wait = host.NextAllowedAt - DateTimeOffset.UtcNow;
                if (wait > TimeSpan.Zero) await delay.DelayAsync(wait, cancellationToken);
                session.ReserveRequest();

                last = await SendOnceAsync(uri, session, cancellationToken);
                host.NextAllowedAt = DateTimeOffset.UtcNow + NextGap(politeness);

                switch (last.Classification)
                {
                    case FetchClassification.Blocked:
                        throw new SourceBlockedException(last.Reason ?? "blocked");
                    case FetchClassification.Transient when attempt < politeness.MaxTransientRetries:
                        var backoff = TimeSpan.FromSeconds(2 * Math.Pow(2, attempt));
                        var retryAt = DateTimeOffset.UtcNow + backoff;
                        if (retryAt > host.NextAllowedAt) host.NextAllowedAt = retryAt;
                        continue;
                    default:
                        return last;
                }
            }
            return last!;
        }
        finally
        {
            host.Gate.Release();
        }
    }

    private async Task<FetchedPage> SendOnceAsync(Uri uri, CrawlSession session, CancellationToken cancellationToken)
    {
        var politeness = session.Politeness;
        var sister = session.SourceCode is "ricebowl" or "maukerja";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, politeness.TimeoutSeconds)));
        try
        {
            var client = httpClientFactory.CreateClient(sister ? SisterClientName : HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", string.IsNullOrWhiteSpace(politeness.UserAgent) ? CrawlPoliteness.DefaultUserAgent : politeness.UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            request.Headers.TryAddWithoutValidation("Accept-Language", "en-MY,en;q=0.9,ms;q=0.8");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (sister && (int)response.StatusCode is >= 300 and < 400)
                throw new SourceBlockedException("Unexpected redirect on sister source.");
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (body.Length > MaxBodyCharacters) body = body[..MaxBodyCharacters];
            var finalUri = response.RequestMessage?.RequestUri ?? uri;
            var (classification, reason) = BlockDetection.Classify((int)response.StatusCode, uri, finalUri, body);
            return new FetchedPage((int)response.StatusCode, uri, finalUri, body, classification, reason);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new FetchedPage((int)HttpStatusCode.RequestTimeout, uri, null, "", FetchClassification.Transient, $"timeout after {politeness.TimeoutSeconds}s");
        }
        catch (HttpRequestException exception)
        {
            return new FetchedPage(0, uri, null, "", FetchClassification.Transient, "network error: " + exception.Message);
        }
    }

    private TimeSpan NextGap(CrawlPoliteness politeness)
    {
        var minimum = Math.Max(0, politeness.MinimumDelaySeconds);
        var maximum = Math.Max(minimum, politeness.MaximumDelaySeconds);
        return TimeSpan.FromSeconds(minimum + (_random() * (maximum - minimum)));
    }

    private sealed class HostState
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public DateTimeOffset NextAllowedAt { get; set; } = DateTimeOffset.MinValue;
    }
}
