using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using JobPilot.Application.Discovery;
using JobPilot.Domain.Jobs;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Tests;

internal static class TestRepositoryPaths
{
    public static string Root
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "JobPilot.slnx"))) return directory.FullName;
                directory = directory.Parent;
            }
            throw new InvalidOperationException("Repository root (JobPilot.slnx) was not found.");
        }
    }

    public static string Fixture(params string[] segments) => Path.Combine(new[] { Root }.Concat(segments).ToArray());
}

internal sealed class StubHttpMessageHandlerFactory(Func<HttpRequestMessage, HttpResponseMessage> responder) : IHttpClientFactory
{
    public List<HttpRequestMessage> Requests { get; } = [];

    public HttpClient CreateClient(string name) =>
        new(new StubHandler(responder, Requests)) { Timeout = TimeSpan.FromSeconds(10) };

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder, List<HttpRequestMessage> requests) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requests.Add(request);
            var response = responder(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}

internal sealed class FakeGoogleJobsAdapter : IGoogleJobsSourceAdapter
{
    public string ChannelCode => SerpApiGoogleJobsAdapter.Channel;
    public bool IsOperational { get; set; } = true;
    public string? UnavailableReason { get; set; }
    public int SearchesUsed { get; set; }
    public SerpApiQuota Quota { get; set; } = new("Free Plan", 250, 249, 249, 1, 0);
    public List<RawGoogleJob> Jobs { get; } = [];
    public Exception? SearchException { get; set; }

    public Task<SerpApiQuota> GetQuotaAsync(CancellationToken cancellationToken) => Task.FromResult(Quota);

    public async IAsyncEnumerable<RawGoogleJob> DiscoverAsync(GoogleJobsRunSettings settings, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        if (SearchException is not null) throw SearchException;
        foreach (var job in Jobs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SearchesUsed++;
            yield return job;
        }
    }
}

internal sealed class RecordingGoogleJobsRepository : IGoogleJobsDiscoveryRepository
{
    public JobSource ChannelSource { get; } = new()
    {
        Id = Guid.NewGuid(),
        Code = "google_jobs",
        Name = "Google Jobs (SerpApi)",
        BaseUrl = "https://serpapi.com",
        IsEnabled = false,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };
    public int RunCalls { get; private set; }
    public string? SkippedReason { get; private set; }
    public int SearchesUsed { get; private set; }

    public Task<JobSource?> GetChannelSourceAsync(string channelCode, CancellationToken cancellationToken) => Task.FromResult<JobSource?>(ChannelSource);

    public Task<GoogleJobsChannelResult> RunChannelAsync(JobSource channelSource, IGoogleJobsSourceAdapter adapter, GoogleJobsRunSettings settings, CancellationToken cancellationToken)
    {
        RunCalls++;
        SearchesUsed = adapter.SearchesUsed;
        return Task.FromResult(new GoogleJobsChannelResult(adapter.ChannelCode, 1, 1, 0, 0, 0, 0, null, DiscoveryRunStatus.Succeeded, adapter.SearchesUsed, null));
    }

    public Task<GoogleJobsChannelResult> RecordSkippedChannelRunAsync(JobSource channelSource, string reason, CancellationToken cancellationToken)
    {
        SkippedReason = reason;
        return Task.FromResult(new GoogleJobsChannelResult(channelSource.Code, 0, 0, 0, 0, 0, 0, reason, DiscoveryRunStatus.Skipped, 0, null));
    }
}

internal sealed class FakeDetailFetcher : IJobDetailFetcher
{
    private readonly Queue<JobDetailFetchResult> _results = new();
    public List<string> RequestedUrls { get; } = [];
    public void Enqueue(params JobDetailFetchResult[] results) { foreach (var result in results) _results.Enqueue(result); }

    public Task<JobDetailFetchResult> FetchAsync(string url, CancellationToken cancellationToken)
    {
        RequestedUrls.Add(url);
        var result = _results.Count > 0 ? _results.Dequeue() : new JobDetailFetchResult(JobDetailFetchStatus.Failed, Reason: "no queued result");
        return Task.FromResult(result);
    }
}

internal sealed class RecordingDelay : IAsyncDelay
{
    public List<TimeSpan> Delays { get; } = [];
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) { Delays.Add(delay); return Task.CompletedTask; }
}

internal sealed class FakeJobDetailContentExtractor : IJobDetailContentExtractor
{
    public JobDetailExtraction Extraction { get; set; } = new("Fetched description", "RM 5,000 a month", "Full-time", null, "Kuala Lumpur", "3 days ago", null, null);
    public JobDetailExtraction Extract(string markdown, string url, DateTimeOffset nowUtc) => Extraction;
}

internal sealed class FakeEnrichmentStore : IJobStreetEnrichmentStore
{
    public JobSource Source { get; } = new()
    {
        Id = Guid.NewGuid(),
        Code = "jobstreet",
        Name = "JobStreet",
        BaseUrl = "https://my.jobstreet.com",
        IsEnabled = false,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };
    public List<EnrichmentCandidate> Candidates { get; } = [];
    public List<(EnrichmentCandidate Candidate, JobDetailExtraction Extraction, string Hash)> Applied { get; } = [];
    public List<Guid> Attempts { get; } = [];
    public (int Discovered, int Updated, int Errors, string? Summary, DiscoveryRunStatus Status)? Finished { get; private set; }
    public Guid RunId { get; private set; } = Guid.NewGuid();

    public Task<JobSource?> GetSourceAsync(string sourceCode, CancellationToken cancellationToken) => Task.FromResult<JobSource?>(Source);

    public Task<IReadOnlyList<EnrichmentCandidate>> GetCandidatesAsync(string sourceCode, int maximum, int minimumDescriptionLength, DateTimeOffset notEnrichedSince, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EnrichmentCandidate>>(Candidates.Take(maximum).ToList());

    public Task<Guid> StartRunAsync(Guid jobSourceId, CancellationToken cancellationToken) => Task.FromResult(RunId);

    public Task ApplyAsync(EnrichmentCandidate candidate, JobDetailExtraction extraction, string contentHash, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        Applied.Add((candidate, extraction, contentHash));
        return Task.CompletedTask;
    }

    public Task MarkAttemptAsync(Guid listingId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        Attempts.Add(listingId);
        return Task.CompletedTask;
    }

    public Task FinishRunAsync(Guid runId, int discovered, int updated, int errors, string? errorSummary, DiscoveryRunStatus status, CancellationToken cancellationToken)
    {
        Finished = (discovered, updated, errors, errorSummary, status);
        return Task.CompletedTask;
    }
}

internal static class SqliteDiscoveryDatabase
{
    public static async Task<(SqliteConnection Keeper, JobPilotDbContext Db)> CreateAsync()
    {
        var connectionString = $"Data Source=test-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var keeper = new SqliteConnection(connectionString);
        await keeper.OpenAsync();
        var options = new DbContextOptionsBuilder<JobPilotDbContext>()
            .UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly("JobPilot.Migrations.Sqlite"))
            .Options;
        var db = new JobPilotDbContext(options);
        await db.Database.MigrateAsync();
        return (keeper, db);
    }
}
