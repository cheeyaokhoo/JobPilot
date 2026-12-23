using System.Globalization;

namespace JobPilot.Application.Discovery.Scheduling;

/// <summary>Result of the database-backed duplicate-run check for one source.</summary>
public sealed record RunGuardDecision(bool MayRun, int StaleRunsIgnored, string? Reason);

/// <summary>
/// A fresh Running row blocks a run. An old row without ownership evidence is left untouched.
/// </summary>
public interface IDiscoveryRunGuard
{
    Task<RunGuardDecision> CheckBeforeRunAsync(string sourceCode, TimeSpan staleAfter, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>One unit of scheduled work, for example the Google Jobs channel or a direct source.</summary>
public interface IScheduledDiscoverySource
{
    string Code { get; }

    /// <summary>The JobSource code whose DiscoveryRun rows the guard inspects (google_jobs for the channel).</summary>
    string RunSourceCode { get; }

    Task<ScheduledSourceOutcome> RunAsync(CancellationToken cancellationToken);
}

public sealed record ScheduledSourceOutcome(string Code, string Status, string? Message);

/// <summary>Time abstraction for the scheduler loop so tests do not wait for real time.</summary>
public interface ISchedulerClock
{
    DateTimeOffset UtcNow { get; }
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}

public sealed class SystemSchedulerClock : ISchedulerClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        delay <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(delay, cancellationToken);
}

public sealed record DiscoveryScheduleSettings
{
    public bool Enabled { get; init; }
    public required TimeZoneInfo TimeZone { get; init; }
    public required IReadOnlyList<TimeOnly> LocalTimes { get; init; }

    /// <summary>A slot whose wake-up is later than this (machine asleep/off, or the previous run overran it) is not run.</summary>
    public TimeSpan MissedRunTolerance { get; init; } = TimeSpan.FromMinutes(10);

    public TimeSpan StaleRunAfter { get; init; } = TimeSpan.FromMinutes(180);

    public static TimeZoneInfo ResolveTimeZone(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException) when (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId))
        {
            return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
        }
    }

    public static IReadOnlyList<TimeOnly> ParseTimes(IEnumerable<string> values) =>
        values.Select(value => TimeOnly.ParseExact(value.Trim(), ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture))
            .Distinct().OrderBy(time => time).ToList();
}

public static class DiscoveryScheduleCalculator
{
    public static DateTimeOffset? PreviousSlot(DateTimeOffset now, DiscoveryScheduleSettings settings)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, settings.TimeZone).DateTime);
        foreach (var day in new[] { today, today.AddDays(-1) })
        foreach (var time in settings.LocalTimes.OrderDescending())
        {
            var local = day.ToDateTime(time, DateTimeKind.Unspecified);
            if (settings.TimeZone.IsInvalidTime(local)) continue;
            var slot = new DateTimeOffset(local, settings.TimeZone.GetUtcOffset(local)).ToUniversalTime();
            if (slot <= now) return slot;
        }
        return null;
    }

    public static DateTimeOffset? RecentSlot(DateTimeOffset now, DiscoveryScheduleSettings settings)
    {
        var previous = PreviousSlot(now, settings);
        return now - previous <= settings.MissedRunTolerance ? previous : null;
    }

    /// <summary>The first configured local time strictly after <paramref name="nowUtc"/>, as UTC.</summary>
    public static DateTimeOffset NextOccurrence(DateTimeOffset nowUtc, TimeZoneInfo timeZone, IReadOnlyList<TimeOnly> localTimes)
    {
        if (localTimes.Count == 0) throw new ArgumentException("At least one schedule time is required.", nameof(localTimes));
        var localNow = TimeZoneInfo.ConvertTime(nowUtc, timeZone);
        var today = DateOnly.FromDateTime(localNow.DateTime);
        for (var dayOffset = 0; dayOffset <= 2; dayOffset++)
        {
            var day = today.AddDays(dayOffset);
            foreach (var time in localTimes.OrderBy(value => value))
            {
                var local = day.ToDateTime(time, DateTimeKind.Unspecified);
                if (timeZone.IsInvalidTime(local)) continue;
                var candidate = new DateTimeOffset(local, timeZone.GetUtcOffset(local)).ToUniversalTime();
                if (candidate > nowUtc) return candidate;
            }
        }
        throw new InvalidOperationException("No schedule occurrence was found within two days.");
    }
}

/// <summary>
/// Runs every scheduled source in order. Each source is guarded (skip fresh Running rows) and isolated: a failure is recorded and the next source still runs.
/// </summary>
public sealed class ScheduledDiscoveryRunner(IDiscoveryRunGuard guard)
{
    public async Task<IReadOnlyList<ScheduledSourceOutcome>> RunAllAsync(
        IReadOnlyList<IScheduledDiscoverySource> sources, TimeSpan staleRunAfter, Func<DateTimeOffset> utcNow, CancellationToken cancellationToken)
    {
        var outcomes = new List<ScheduledSourceOutcome>();
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var decision = await guard.CheckBeforeRunAsync(source.RunSourceCode, staleRunAfter, utcNow(), cancellationToken);
                if (!decision.MayRun)
                {
                    outcomes.Add(new(source.Code, "Skipped", decision.Reason));
                    continue;
                }
                var outcome = await source.RunAsync(cancellationToken);
                outcomes.Add(decision.StaleRunsIgnored > 0
                    ? outcome with { Message = $"Ignored {decision.StaleRunsIgnored} stale Running record(s) without changing ownership or status. {outcome.Message}".Trim() }
                    : outcome);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                outcomes.Add(new(source.Code, "Cancelled", null));
                throw;
            }
            catch (Exception exception)
            {
                outcomes.Add(new(source.Code, "Failed", exception.Message));
            }
        }
        return outcomes;
    }
}

/// <summary>
/// Offer at most one recent slot on startup. The host must claim it before running sources.
/// </summary>
public sealed class DiscoverySchedulerLoop(DiscoveryScheduleSettings settings, ISchedulerClock clock)
{
    public event Action<DateTimeOffset, string>? SlotSkipped;
    public event Action<DateTimeOffset>? SlotScheduled;
    public event Action<DateTimeOffset, DateTimeOffset?, bool>? RecoveryEvaluated;

    public async Task RunAsync(Func<DateTimeOffset, CancellationToken, Task> runSlot, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return;
        cancellationToken.ThrowIfCancellationRequested();
        var startup = clock.UtcNow;
        var lastSlot = DiscoveryScheduleCalculator.RecentSlot(startup, settings);
        RecoveryEvaluated?.Invoke(startup, DiscoveryScheduleCalculator.PreviousSlot(startup, settings), lastSlot.HasValue);
        if (lastSlot is { } recent)
            await runSlot(recent, cancellationToken);
        while (!cancellationToken.IsCancellationRequested)
        {
            var now = clock.UtcNow;
            // A timer can fire marginally early; never pick the slot that was just handled again.
            var after = lastSlot is { } handled && handled >= now ? handled : now;
            var slot = DiscoveryScheduleCalculator.NextOccurrence(after, settings.TimeZone, settings.LocalTimes);
            lastSlot = slot;
            SlotScheduled?.Invoke(slot);
            await clock.DelayAsync(slot - now, cancellationToken);
            // Early timer wake-ups must not consume the slot or start discovery early.
            while (clock.UtcNow < slot)
                await clock.DelayAsync(slot - clock.UtcNow, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var woke = clock.UtcNow;
            if (woke - slot > settings.MissedRunTolerance)
            {
                SlotSkipped?.Invoke(slot, $"woke {(woke - slot).TotalMinutes:0} min after the slot; missed runs are not caught up");
                continue;
            }
            await runSlot(slot, cancellationToken);
        }
    }
}
