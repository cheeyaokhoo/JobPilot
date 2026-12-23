using System.Diagnostics.Metrics;

namespace JobPilot.Infrastructure.Commute;

internal enum Failure
{
    StreetNumberMismatch, RoadMismatch, PostalCodeMismatch, NeighborhoodUnconfirmed,
    AdministrativeAreaMismatch, WorkplaceAddressMissing, RouteNotFound, ProviderDenied,
    ProviderQuotaExceeded, LocalBudgetExceeded, ProviderTimeout, PersistenceFailure, ProviderUnavailable
}

internal static class CommuteDiagnostics
{
    private static readonly Meter Meter = new("JobPilot.Commute");
    private static readonly Counter<long> Failures = Meter.CreateCounter<long>("jobpilot.commute.failures");

    // Fixed categories only. No request scope, exception payload or user identifiers.
    public static void Count(Failure category) =>
        Failures.Add(1, new KeyValuePair<string, object?>("category", category.ToString()));

    public static void Record(Exception error) => Count(error switch
    {
        MapsFailure { Code: "Denied" } => Failure.ProviderDenied,
        MapsFailure { Code: "Quota" } => Failure.ProviderQuotaExceeded,
        MapsFailure { Code: "Timeout" } => Failure.ProviderTimeout,
        LimitReached => Failure.LocalBudgetExceeded,
        Microsoft.EntityFrameworkCore.DbUpdateException or System.Data.Common.DbException => Failure.PersistenceFailure,
        _ => Failure.ProviderUnavailable
    });
}
