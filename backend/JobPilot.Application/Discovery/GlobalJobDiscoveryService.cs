using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

public sealed class GlobalJobDiscoveryService(IJobDiscoveryRepository repository, IEnumerable<IJobSourceAdapter> adapters)
{
    public async Task<GlobalJobDiscoverySummary> DiscoverAsync(CancellationToken cancellationToken = default)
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
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                results.Add(await repository.RunSourceAsync(source, adapter, cancellationToken));
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested)
            {
                results.Add(new(source.Code, 0, 0, 0, 0, 0, 1, error.GetType().Name, DiscoveryRunStatus.Failed));
            }
        }
        return new(started, DateTimeOffset.UtcNow, results);
    }
}
