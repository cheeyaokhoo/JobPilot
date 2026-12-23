using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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
    public string[] Times { get; set; } = [];
    public int MissedRunToleranceMinutes { get; set; } = 10;
    public int StaleRunMinutes { get; set; } = 180;

    /// <summary>Sources in execution order with their scheduler switches.</summary>
    public List<ScheduledSourceOptions> Sources { get; set; } = [];

    public DiscoveryScheduleSettings ToSettings() => new()
    {
        Enabled = Enabled,
        TimeZone = DiscoveryScheduleSettings.ResolveTimeZone(TimeZone),
        LocalTimes = DiscoveryScheduleSettings.ParseTimes(Times.Length == 0 ? ["12:00", "18:00"] : Times),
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

    // Provider and exception messages can contain URLs, credentials or private request data.
    public static string SafeSummary(ScheduledSourceOutcome outcome)
    {
        var code = outcome.Code is "google_jobs" or "hiredly" or "ricebowl" or "maukerja" or "myfuturejobs"
            ? outcome.Code : "unknown";
        var status = outcome.Status is "Succeeded" or "PartialFailure" or "Failed" or "Cancelled" or "Skipped"
            ? outcome.Status : "unknown";
        var summary = $"{code}: status={status}";
        if (status != "Skipped") return summary;
        var reason = outcome.Message switch
        {
            "Disabled in Discovery:Scheduler:Sources." => "scheduler entry disabled",
            "Discovery:GoogleJobs:Enabled is false." => "Google Jobs disabled",
            "Google Jobs source is disabled or missing." => "channel disabled or missing",
            "The source is disabled (JobSource.IsEnabled = false)." => "database source disabled",
            "No direct adapter is registered for this source." => "adapter missing",
            DiscoveryExecution.Busy => "already running",
            _ when outcome.Message?.StartsWith("JobSource '", StringComparison.Ordinal) == true => "source missing",
            _ => "source or provider policy"
        };
        return $"{summary} ({reason})";
    }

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

public sealed class DiscoverySchedulerService(
    IServiceScopeFactory scopeFactory,
    IOptions<DiscoverySchedulerOptions> options,
    ISchedulerClock clock,
    ILogger<DiscoverySchedulerService> logger, RuntimeIdentity? identity = null) : BackgroundService
{
    private readonly Guid instance = (identity ?? new RuntimeIdentity()).InstanceId;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await RunWorker(stoppingToken); }
        finally { logger.LogInformation(6824, "Scheduler shutdown InstanceId={InstanceId}", instance); }
    }

    private async Task RunWorker(CancellationToken stoppingToken)
    {
        DiscoveryScheduleSettings settings;
        try
        {
            settings = options.Value.ToSettings();
            if (settings.LocalTimes.Count == 0) throw new InvalidOperationException();
        }
        catch (Exception error)
        {
            logger.LogError(6820, "Scheduler InstanceId={InstanceId} Decision=InvalidConfiguration Kind={Kind}", instance, error.GetType().Name);
            return;
        }

        logger.LogInformation(6820, "Scheduler InstanceId={InstanceId} Enabled={Enabled} Zone={Zone} Times={Times} Tolerance={Tolerance}",
            instance, settings.Enabled, settings.TimeZone.Id, string.Join(", ", settings.LocalTimes.Select(t => t.ToString("HH:mm:ss"))),
            settings.MissedRunTolerance);
        if (!settings.Enabled)
        {
            logger.LogInformation(6821, "Scheduler InstanceId={InstanceId} Eligible=false Decision=Disabled", instance);
            return;
        }

        var loop = new DiscoverySchedulerLoop(settings, clock);
        loop.RecoveryEvaluated += (now, previous, eligible) => logger.LogInformation(6821,
            "Scheduler InstanceId={InstanceId} StartupUtc={StartupUtc:o} PreviousUtc={PreviousUtc:o} Eligible={Eligible} Decision={Decision}",
            instance, now, previous, eligible, eligible ? "OfferLatest" : previous == null ? "NoPreviousSlot" : "OutsideRecoveryWindow");
        loop.SlotScheduled += slot => logger.LogInformation(6822, "Next Discovery slot InstanceId={InstanceId} UTC={Utc:o}, MYT={Malaysia:o}",
            instance, slot, slot.ToOffset(TimeSpan.FromHours(8)));
        loop.SlotSkipped += (slot, _) => logger.LogWarning("Scheduler InstanceId={InstanceId} Slot={Slot:o} Decision=LateWake", instance, slot);
        try
        {
            await loop.RunAsync(RunSlotAsync, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The outer finally records termination for both cancellation and failure.
        }
    }

    public async Task RunSlotAsync(DateTimeOffset slot, CancellationToken stop)
    {
        var claimed = false;
        logger.LogInformation(6823, "Scheduler InstanceId={InstanceId} Slot={Slot:o} Claim=Attempt", instance, slot);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobPilotDbContext>();
            var key = slot.UtcDateTime;
            // Commit before provider calls. A process crash leaves the claim for operator review.
            var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "DiscoveryScheduleSlots" ("SlotUtc", "ClaimedUtc", "Status", "Eligible", "Skipped")
                VALUES ({key}, {clock.UtcNow.UtcDateTime}, 'Claimed', 0, 0)
                ON CONFLICT ("SlotUtc") DO NOTHING
                """, stop);
            if (inserted == 0)
            {
                logger.LogInformation(6823, "Scheduler InstanceId={InstanceId} Slot={Slot:o} Claim=AlreadyClaimed", instance, slot);
                return;
            }

            claimed = true;
            logger.LogInformation(6823, "Scheduler InstanceId={InstanceId} Slot={Slot:o} Claim=Acquired", instance, slot);
            var status = "Failed";
            int eligible = 0, skipped = 0;
            try
            {
                var runner = scope.ServiceProvider.GetRequiredService<DiscoveryRunAllService>();
                var outcomes = await runner.RunAllAsync(null, null, stop);
                foreach (var outcome in outcomes)
                {
                    if (outcome.Status == "Skipped")
                    {
                        skipped++;
                        logger.LogInformation("Discovery {Summary}", DiscoveryRunAllService.SafeSummary(outcome));
                    }
                    else
                    {
                        eligible++;
                        if (outcome.Status != "Succeeded")
                            logger.LogWarning("Discovery {Summary}", DiscoveryRunAllService.SafeSummary(outcome));
                    }
                }
                if (eligible == 0)
                    logger.LogWarning("Discovery slot {Slot:o}: all sources skipped ({Count}).", slot, skipped);
                status = outcomes.Any(x => x.Status == "Cancelled") ? "Cancelled"
                    : eligible == 0 ? "Skipped"
                    : outcomes.All(x => x.Status is "Skipped" or "Succeeded") ? "Succeeded"
                    : outcomes.Any(x => x.Status is "Succeeded" or "PartialFailure") ? "PartialFailure" : "Failed";
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                status = "Cancelled";
                throw;
            }
            finally
            {
                var finished = clock.UtcNow.UtcDateTime;
                await db.DiscoveryScheduleSlots.Where(x => x.SlotUtc == key)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status)
                        .SetProperty(x => x.FinishedUtc, finished)
                        .SetProperty(x => x.Eligible, eligible)
                        .SetProperty(x => x.Skipped, skipped), CancellationToken.None);
                logger.LogInformation("Discovery slot {Slot:o} completed: {Status}, eligible={Eligible}, skipped={Skipped}",
                    slot, status, eligible, skipped);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            logger.LogWarning("Discovery slot {Slot:o} cancelled.", slot);
            throw;
        }
        catch (Exception error)
        {
            logger.LogError(6823, "Scheduler InstanceId={InstanceId} Slot={Slot:o} Failure={Failure} Kind={Kind}",
                instance, slot, claimed ? "AfterClaim" : "DatabaseClaimFailure", error.GetType().Name);
        }
    }

}
