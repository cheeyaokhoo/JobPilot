using JobPilot.Domain.Jobs;

namespace JobPilot.Application.Discovery;

/// <summary>
/// Runs the Google Jobs discovery channel once: checks quota, enumerates SerpApi results and hands
/// them to the repository, which attributes every application link to its real JobSource.
/// </summary>
public sealed class GoogleJobsDiscoveryService(
    IGoogleJobsDiscoveryRepository repository,
    IGoogleJobsSourceAdapter adapter,
    GoogleJobsRunSettings settings)
{
    private static readonly SemaphoreSlim RunGate = new(1, 1);

    public async Task<GoogleJobsChannelResult> RunAsync(CancellationToken cancellationToken = default)
    {
        await RunGate.WaitAsync(cancellationToken);
        try
        {
            if (!adapter.IsOperational)
            {
                var source = await repository.GetChannelSourceAsync(adapter.ChannelCode, cancellationToken);
                if (source is null)
                    return new(adapter.ChannelCode, 0, 0, 0, 0, 0, 1, adapter.UnavailableReason ?? "The Google Jobs channel is not configured.", DiscoveryRunStatus.Failed, 0, null);
                return await repository.RecordSkippedChannelRunAsync(source, adapter.UnavailableReason ?? "The Google Jobs channel is not operational.", cancellationToken);
            }

            var channelSource = await repository.GetChannelSourceAsync(adapter.ChannelCode, cancellationToken)
                ?? throw new InvalidOperationException($"The '{adapter.ChannelCode}' JobSource row is missing; apply the latest migrations.");

            SerpApiQuota? quota = null;
            string? quotaFailure = null;
            try
            {
                quota = await adapter.GetQuotaAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                quotaFailure = exception.Message;
            }

            if (quota is not null && quota.IsBelowStopThreshold(settings.ConfiguredMonthlyQuota, settings.QuotaStopThresholdPercent))
            {
                var remaining = quota.TotalSearchesLeft?.ToString() ?? "unknown";
                var total = (quota.SearchesPerMonth ?? settings.ConfiguredMonthlyQuota).ToString();
                return await repository.RecordSkippedChannelRunAsync(
                    channelSource,
                    $"SerpApi monthly quota stop threshold reached: {remaining} of {total} searches left (automatic runs stop after {settings.QuotaStopThresholdPercent:0.#}% of the monthly quota is used).",
                    cancellationToken);
            }

            if (quota is null)
            {
                return await repository.RecordSkippedChannelRunAsync(
                    channelSource,
                    "SerpApi account quota could not be verified; automatic runs are stopped until it can be checked. " + quotaFailure,
                    cancellationToken);
            }

            var result = await repository.RunChannelAsync(channelSource, adapter, settings, cancellationToken);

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
        finally
        {
            RunGate.Release();
        }
    }
}
