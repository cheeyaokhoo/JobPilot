using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public sealed class GlobalJobDiscoveryService(IJobDiscoveryRepository repository, IEnumerable<IJobSourceAdapter> adapters)
{
    private static readonly SemaphoreSlim RunGate = new(1, 1);

    public async Task<GlobalJobDiscoverySummary> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        await RunGate.WaitAsync(cancellationToken);
        try
        {
            var started = DateTimeOffset.UtcNow;
            var byCode = adapters.ToDictionary(adapter => adapter.SourceCode, StringComparer.OrdinalIgnoreCase);
            var results = new List<JobDiscoverySourceResult>();
            foreach (var source in await repository.GetEnabledSourcesAsync(cancellationToken))
            {
                if (!byCode.TryGetValue(source.Code, out var adapter))
                {
                    results.Add(new(source.Code, 0, 0, 0, 0, 0, 1, "No adapter is registered for this enabled source.", DiscoveryRunStatus.Failed));
                    continue;
                }
                results.Add(await repository.RunSourceAsync(source, adapter, cancellationToken));
            }
            return new(started, DateTimeOffset.UtcNow, results);
        }
        finally { RunGate.Release(); }
    }
}
