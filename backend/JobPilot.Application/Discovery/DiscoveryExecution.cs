using System.Collections.Concurrent;
using JobPilot.Application.Discovery.Scheduling;

namespace JobPilot.Application.Discovery;

/// <summary>One singleton per host. A lease covers one execution, including preflight and cleanup.</summary>
public sealed class DiscoveryExecution(ISchedulerClock? clock = null, TimeSpan? staleAfter = null)
{
    private readonly ConcurrentDictionary<string, Lease> active = new(StringComparer.OrdinalIgnoreCase);
    public const string Busy = "A run for this source is already in progress.";

    public IDisposable? TryEnter(string code, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var lease = new Lease(active, code);
        return active.TryAdd(code, lease) ? lease : null;
    }

    public async Task<bool> CanStartAsync(string code, IDiscoveryRunGuard? guard, CancellationToken token)
    {
        if (guard is null) return true;
        var decision = await guard.CheckBeforeRunAsync(code, staleAfter ?? TimeSpan.FromMinutes(180),
            clock?.UtcNow ?? DateTimeOffset.UtcNow, token);
        return decision.MayRun;
    }

    private sealed class Lease(ConcurrentDictionary<string, Lease> active, string code) : IDisposable
    {
        public void Dispose() => active.TryRemove(new KeyValuePair<string, Lease>(code, this));
    }
}
