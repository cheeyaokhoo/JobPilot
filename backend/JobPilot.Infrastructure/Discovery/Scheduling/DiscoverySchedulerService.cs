using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Application.Discovery.Scheduling;
using JobPilot.Domain.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobPilot.Infrastructure.Discovery.Scheduling;

/// <summary>Configuration section <c>Discovery:Scheduler</c>. The master switch is off by default.</summary>
public sealed class DiscoverySchedulerOptions
{
    public bool Enabled { get; set; }
    public string TimeZone { get; set; } = "Asia/Kuala_Lumpur";
    public string[] Times { get; set; } = ["12:00", "18:00"];
    public int MissedRunToleranceMinutes { get; set; } = 10;
    public int StaleRunMinutes { get; set; } = 180;

    /// <summary>Sources in execution order with their scheduler switches.</summary>
    public List<ScheduledSourceOptions> Sources { get; set; } = [];

    public DiscoveryScheduleSettings ToSettings() => new()
    {
        Enabled = Enabled,
        TimeZone = DiscoveryScheduleSettings.ResolveTimeZone(TimeZone),
        LocalTimes = DiscoveryScheduleSettings.ParseTimes(Times),
        MissedRunTolerance = TimeSpan.FromMinutes(Math.Max(1, MissedRunToleranceMinutes)),
        StaleRunAfter = TimeSpan.FromMinutes(Math.Max(10, StaleRunMinutes))
    };
}

public sealed class ScheduledSourceOptions
{
    public string Code { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

/// <summary>Builds the ordered list of scheduled sources and runs them through the guarded runner.</summary>
public sealed class DiscoveryRunAllService(IServiceProvider services, IOptions<DiscoverySchedulerOptions> options, ISchedulerClock? clock = null)
{
    public const string GoogleJobsCode = "google_jobs";

    /// <summary>Runs all scheduler-enabled sources (or <paramref name="onlyCodes"/>) in order, isolated and guarded.</summary>
    public async Task<IReadOnlyList<ScheduledSourceOutcome>> RunAllAsync(IReadOnlyCollection<string>? onlyCodes, int? maxRequestsOverride, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var sources = new List<IScheduledDiscoverySource>();
        var outcomes = new List<ScheduledSourceOutcome>();
        foreach (var configured in settings.Sources.DistinctBy(source => source.Code, StringComparer.OrdinalIgnoreCase))
        {
            if (onlyCodes is { Count: > 0 } && !onlyCodes.Contains(configured.Code, StringComparer.OrdinalIgnoreCase)) continue;
            if (!configured.Enabled)
            {
                outcomes.Add(new(configured.Code, "Skipped", "Disabled in Discovery:Scheduler:Sources."));
                continue;
            }
            sources.Add(Create(configured.Code, maxRequestsOverride));
        }

        var runner = new ScheduledDiscoveryRunner(services.GetRequiredService<IDiscoveryRunGuard>());
        outcomes.AddRange(await runner.RunAllAsync(sources, TimeSpan.FromMinutes(Math.Max(10, settings.StaleRunMinutes)), () => clock?.UtcNow ?? DateTimeOffset.UtcNow, cancellationToken));
        return outcomes;
    }

    private IScheduledDiscoverySource Create(string code, int? maxRequestsOverride)
    {
        if (string.Equals(code, GoogleJobsCode, StringComparison.OrdinalIgnoreCase))
            return new GoogleJobsScheduledSource(services);
        var adapter = services.GetServices<IDirectJobSourceAdapter>().FirstOrDefault(item => string.Equals(item.SourceCode, code, StringComparison.OrdinalIgnoreCase));
        return new DirectScheduledSource(code, adapter, services, maxRequestsOverride);
    }

    private sealed class GoogleJobsScheduledSource(IServiceProvider services) : IScheduledDiscoverySource
    {
        public string Code => GoogleJobsCode;
        public string RunSourceCode => GoogleJobsCode;

        public async Task<ScheduledSourceOutcome> RunAsync(CancellationToken cancellationToken)
        {
            if (!services.GetRequiredService<IOptions<GoogleJobsOptions>>().Value.Enabled)
                return new(Code, "Skipped", "Discovery:GoogleJobs:Enabled is false.");
            var channel = await services.GetRequiredService<IGoogleJobsDiscoveryRepository>()
                .GetChannelSourceAsync(Code, cancellationToken);
            if (channel?.IsEnabled != true) return new(Code, "Skipped", "Google Jobs source is disabled or missing.");
            var result = await services.GetRequiredService<GoogleJobsDiscoveryService>().RunAsync(cancellationToken);
            return new(Code, result.Status.ToString(),
                $"discovered={result.JobsDiscovered} created={result.JobsCreated} updated={result.JobsUpdated} duplicates={result.DuplicatesDetected} skipped={result.JobsSkipped} searches={result.SearchesUsed} {result.ErrorSummary}".Trim());
        }
    }

    private sealed class DirectScheduledSource(string code, IDirectJobSourceAdapter? adapter, IServiceProvider services, int? maxRequestsOverride) : IScheduledDiscoverySource
    {
        public string Code => code;
        public string RunSourceCode => code;

        public async Task<ScheduledSourceOutcome> RunAsync(CancellationToken cancellationToken)
        {
            var repository = services.GetRequiredService<IDirectSourceDiscoveryRepository>();
            var source = await repository.GetSourceAsync(code, cancellationToken);
            if (source is null) return new(code, "Failed", "The JobSource row does not exist.");
            if (!source.IsEnabled) return new(code, "Skipped", "The source is disabled (JobSource.IsEnabled = false).");
            if (adapter is null) return new(code, "Skipped", "No direct adapter is registered for this source.");

            var effective = maxRequestsOverride is { } limit && adapter is ITemplateBudgetOverride overridable
                ? overridable.WithMaxRequests(limit)
                : adapter;
            var service = services.GetRequiredService<DirectSourceDiscoveryService>();
            var result = await service.RunAsync(effective, cancellationToken: cancellationToken);
            return new(code, result.Status.ToString(),
                $"candidates={result.Candidates} incrementalSkipped={result.IncrementalSkipped} detailsFetched={result.DetailsFetched} created={result.Created} updated={result.Updated} duplicates={result.Duplicates} skipped={result.Skipped} errors={result.Errors} requests={result.Requests} templateHealth={(result.TemplateHealthPercent is { } health ? health.ToString("0.#") + "%" : "n/a")} {result.ErrorSummary}".Trim());
        }
    }
}

/// <summary>Lets the manual command lower a source's request budget for a test run.</summary>
public interface ITemplateBudgetOverride
{
    IDirectJobSourceAdapter WithMaxRequests(int maxRequests);
}

/// <summary>
/// Hosted scheduler. Idle unless <c>Discovery:Scheduler:Enabled</c> is true; then it runs all
/// scheduled sources at each configured local time (default 12:00 and 18:00 Asia/Kuala_Lumpur),
/// sequentially, never catching up a missed slot.
/// </summary>
public sealed class DiscoverySchedulerService(
    IServiceScopeFactory scopeFactory,
    IOptions<DiscoverySchedulerOptions> options,
    ISchedulerClock clock,
    ILogger<DiscoverySchedulerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DiscoveryScheduleSettings settings;
        try
        {
            settings = options.Value.ToSettings();
        }
        catch (Exception exception)
        {
            logger.LogError("Discovery scheduler configuration is invalid; the scheduler is not started: {Message}", exception.Message);
            return;
        }

        if (!settings.Enabled)
        {
            logger.LogInformation("Discovery scheduler is disabled (Discovery:Scheduler:Enabled = false).");
            return;
        }

        logger.LogInformation("Discovery scheduler enabled: {Times} {TimeZone}.", string.Join(", ", settings.LocalTimes), settings.TimeZone.Id);
        var loop = new DiscoverySchedulerLoop(settings, clock);
        loop.SlotSkipped += (slot, reason) => logger.LogWarning("Discovery slot {Slot:o} skipped: {Reason}.", slot, reason);
        try
        {
            await loop.RunAsync(async (slot, cancellationToken) =>
            {
                logger.LogInformation("Discovery slot {Slot:o} started.", slot);
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var outcomes = await scope.ServiceProvider.GetRequiredService<DiscoveryRunAllService>().RunAllAsync(null, null, cancellationToken);
                    foreach (var outcome in outcomes)
                        logger.LogInformation("Discovery {Source}: {Status} {Message}", outcome.Code, outcome.Status, outcome.Message);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // One bad slot must not stop the scheduler; the next slot runs as usual.
                    logger.LogError("Discovery slot {Slot:o} failed: {Message}", slot, exception.Message);
                }
            }, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
