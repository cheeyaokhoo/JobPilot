using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

/// <summary>
/// Runs the Google Jobs discovery channel once: checks quota, enumerates SerpApi results and hands
/// them to the repository, which attributes every application link to its real JobSource.
/// </summary>
public sealed class GoogleJobsDiscoveryService(
    IGoogleJobsDiscoveryRepository repository,
    IGoogleJobsSourceAdapter adapter,
    GoogleJobsRunSettings settings, DiscoveryExecution? execution = null)
{
    private readonly DiscoveryExecution _execution = execution ?? new();

    public async Task<GoogleJobsChannelResult> RunAsync(CancellationToken cancellationToken = default)
    {
        using var lease = _execution.TryEnter(adapter.ChannelCode, cancellationToken);
        if (lease is null || !await _execution.CanStartAsync(adapter.ChannelCode, repository as Scheduling.IDiscoveryRunGuard, cancellationToken))
            return new(adapter.ChannelCode, 0, 0, 0, 0, 0, 0, DiscoveryExecution.Busy, DiscoveryRunStatus.Skipped, 0, null);

        if (!adapter.IsOperational)
        {
            var source = await repository.GetChannelSourceAsync(adapter.ChannelCode, cancellationToken);
            if (source is null)
                return new(adapter.ChannelCode, 0, 0, 0, 0, 0, 1, adapter.UnavailableReason ?? "The Google Jobs channel is not configured.", DiscoveryRunStatus.Failed, 0, null);
            return await repository.RecordSkippedChannelRunAsync(source, adapter.UnavailableReason ?? "The Google Jobs channel is not operational.", cancellationToken);
        }

        var channelSource = await repository.GetChannelSourceAsync(adapter.ChannelCode, cancellationToken)
            ?? throw new InvalidOperationException($"The '{adapter.ChannelCode}' JobSource row is missing; apply the latest migrations.");

        SerpApiQuota? quota;
        try
        {
            quota = await adapter.GetQuotaAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            return await repository.RecordSkippedChannelRunAsync(channelSource, error is InvalidDataException
                ? "Invalid SerpApi account quota response." : "SerpApi account quota unavailable.", cancellationToken);
        }

        var budget = SearchBudget.Evaluate(quota, settings);
        if (budget.Limit == 0)
            return await repository.RecordSkippedChannelRunAsync(channelSource, budget.Reason, cancellationToken);

        var result = await repository.RunChannelAsync(channelSource, adapter,
            settings with { AccountSnapshot = quota }, cancellationToken);

        // Account API calls are not billed; refresh the remaining quota for the run report.
        try
        {
            result = result with { Quota = await adapter.GetQuotaAsync(cancellationToken) };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            result = result with { Quota = quota };
        }

        return result;
    }
}
