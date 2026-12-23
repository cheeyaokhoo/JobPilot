using Microsoft.Extensions.Logging;

namespace JobPilot.Infrastructure.Commute;

internal enum Comparison { NotEvaluated, Matched, Mismatched, Missing, Unsupported }
[Flags]
internal enum AreaKind { None = 0, Locality = 1, Admin1 = 2, Admin2 = 4, Neighborhood = 8, Sublocality = 16 }
[Flags]
internal enum Rejection
{
    None = 0, NoCandidates = 1, MultipleCandidates = 2, IdentityMismatch = 4,
    GeographicMismatch = 8, UnsupportedLocationType = 16, InsufficientPrecision = 32,
    AddressComponentMismatch = 64, StreetNumberMismatch = 128, RoadMismatch = 256,
    PostalCodeMismatch = 512, NeighborhoodUnconfirmed = 1024, AdministrativeAreaMismatch = 2048,
    PartialMatch = 4096, InvalidPlaceId = 8192, CountryMismatch = 16384, LandmarkNameMismatch = 32768,
    LocalBudgetExceeded = 65536, ProviderDenied = 131072, ProviderQuotaExceeded = 262144,
    ProviderTimeout = 524288, ProviderUnavailable = 1048576, PersistenceFailure = 2097152,
    Cancelled = 4194304, Disabled = 8388608, Other = 16777216,
    LandmarkNameMissing = 33554432, StreetNumberMissing = 67108864, RoadMissing = 134217728,
    PostalCodeMissing = 268435456, BuildingNameMissing = 536870912, BuildingNameMismatch = 1073741824
}

// Only one worker scope sees this object. Never retain provider JSON, input strings or exception messages.
public sealed class ValidationDiagnostics(ILogger<ValidationDiagnostics> logger, RuntimeIdentity identity)
{
    internal bool Active, Sent, PlacesAttempted;
    internal string Kind = "NotEvaluated", Provider = "NotEvaluated", Precision = "NotEvaluated";
    internal int? Candidates, Unmatched;
    internal bool? Partial, Country, PlaceId, HasNumber, HasRoute, HasPostcode, HasName;
    internal AreaKind? Present;
    internal AreaKind Matched, Excluded;
    internal Comparison Number, Road, Postcode, Name, Geography;
    internal Rejection Reasons;

    internal static Comparison Check(bool present, bool matched) =>
        !present ? Comparison.Missing : matched ? Comparison.Matched : Comparison.Mismatched;

    internal void Error(Exception error)
    {
        Reasons |= error switch
        {
            LimitReached => Rejection.LocalBudgetExceeded,
            MapsFailure { Code: "Denied" } => Rejection.ProviderDenied,
            MapsFailure { Code: "Quota" } => Rejection.ProviderQuotaExceeded,
            MapsFailure { Code: "Timeout" } => Rejection.ProviderTimeout,
            MapsFailure { Code: "Disabled" } => Rejection.Disabled,
            OperationCanceledException => Rejection.Cancelled,
            Microsoft.EntityFrameworkCore.DbUpdateException or System.Data.Common.DbException => Rejection.PersistenceFailure,
            _ => Rejection.ProviderUnavailable
        };
        if (Sent && Provider == "NotEvaluated")
            Provider = error is MapsFailure { Code: "Timeout" } ? "Timeout" : "TransportFailure";
    }

    private Comparison Area(AreaKind group)
    {
        if (!Present.HasValue) return Comparison.NotEvaluated;
        if ((Matched & group) != 0) return Comparison.Matched;
        if ((Excluded & group) != 0) return Comparison.Unsupported;
        if ((Present.Value & group) == 0) return Comparison.Missing;
        // Unlabelled input cannot establish which individual field was wrong.
        return Comparison.NotEvaluated;
    }

    internal void Write(Guid run, string? outcome)
    {
        var selection = Candidates switch { null => "NotEvaluated", 0 => "None", 1 => "Single", _ => "Multiple" };
        var result = outcome is "Valid" or "Unconfirmed" or "Unavailable" or "BudgetExceeded" ? outcome :
            Reasons.HasFlag(Rejection.Cancelled) ? "Cancelled" : "Failed";
        logger.LogInformation(6810,
            "OriginValidation RunId={RunId} InstanceId={InstanceId} ValidationPolicyVersion={ValidationPolicyVersion} " +
            "LocationType={LocationType} Outcome={Outcome} Rejection={Rejection} ProviderRequestSent={ProviderRequestSent} " +
            "ProviderStatus={ProviderStatus} CandidateCount={CandidateCount} Selection={Selection} Precision={Precision} PartialMatch={PartialMatch} " +
            "CountryAccepted={CountryAccepted} PlaceIdValid={PlaceIdValid} HasStreetNumber={HasStreetNumber} HasRoute={HasRoute} " +
            "HasPostalCode={HasPostalCode} HasName={HasName} PresentAreas={PresentAreas} MatchedAreas={MatchedAreas} " +
            "ExcludedAreas={ExcludedAreas} NeighborhoodMatched={NeighborhoodMatched} LocalityMatched={LocalityMatched} AdminMatched={AdminMatched} " +
            "StreetNumberMatched={StreetNumberMatched} RoadMatched={RoadMatched} PostalCodeMatched={PostalCodeMatched} " +
            "LandmarkNameMatched={LandmarkNameMatched} GeographicAreaMatched={GeographicAreaMatched} UnmatchedTokenCount={UnmatchedTokenCount} PlacesAttempted={PlacesAttempted}",
            run, identity.InstanceId, RuntimeIdentity.ValidationPolicyVersion, Kind, result, Reasons, Sent,
            Provider, Candidates, selection, Precision, Partial, Country, PlaceId, HasNumber, HasRoute,
            HasPostcode, HasName, Present, Matched, Excluded, Area(AreaKind.Neighborhood | AreaKind.Sublocality),
            Area(AreaKind.Locality), Area(AreaKind.Admin1 | AreaKind.Admin2), Number, Road, Postcode, Name, Geography, Unmatched, PlacesAttempted);
    }
}
