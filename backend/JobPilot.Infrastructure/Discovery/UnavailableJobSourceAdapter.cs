using System.Runtime.CompilerServices;
using JobPilot.Application.Discovery;

namespace JobPilot.Infrastructure.Discovery;

public sealed class UnavailableJobSourceAdapter(string sourceCode, string reason) : IJobSourceAdapter
{
    public string SourceCode { get; } = sourceCode;
    public bool IsOperational => false;
    public string? UnavailableReason { get; } = reason;

    public async IAsyncEnumerable<RawJobListing> DiscoverAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        cancellationToken.ThrowIfCancellationRequested();
        yield break;
    }
}
