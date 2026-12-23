# Requires the disposable, loopback-only cluster described in the deployment guide.
$ErrorActionPreference = 'Stop'
if (!$env:JOBPILOT_TEST_PG_PASSWORD -or $env:JOBPILOT_EXPECTED_DISPOSABLE_DB -or
    $env:ConnectionStrings__Default -or $env:Database__Provider) {
    throw 'Use a clean test shell with only the temporary cluster password. Do not supply application database overrides.'
}
$filter = @(
    'FullyQualifiedName~IdentityApiTests&FullyQualifiedName!~Bootstrap'
    'FullyQualifiedName~SearchProfileApiTests.SearchProfileIsPrivate'
    'FullyQualifiedName~SearchProfileApiTests.LargestSupported'
    'FullyQualifiedName~ExplorerTests'
    'FullyQualifiedName~GenericDiscoveryUsesStableSelection'
    'FullyQualifiedName~GoogleJobsPersistenceTests.GoogleIdentity'
    'FullyQualifiedName~ReopenedListingReplacesEntireSalary'
    'FullyQualifiedName~PersonalJobTests&FullyQualifiedName!~Racing_writes'
    'FullyQualifiedName~MatchingIntegrationTests.Digest'
    'FullyQualifiedName~ConcurrentReservationRestartAndMalaysiaMidnight'
    'FullyQualifiedName~DurableAttemptsRetryFallbackAndReuse'
    'FullyQualifiedName~ReuseDoesNotExtendSemanticExpiry'
    'FullyQualifiedName~DigestSimulationTests'
    'FullyQualifiedName~SettingsIsolationAndProtection'
    'FullyQualifiedName~EstimateOnlyOnInitiatingPost'
    'FullyQualifiedName~ConcurrentReservationsAndRestart'
    'FullyQualifiedName~PreviewTransientAndIndependent'
    'FullyQualifiedName~DigestCommutesUseOwned'
    'FullyQualifiedName~WorkplaceRediscovery'
    'FullyQualifiedName~StructuredWorkplace'
    'FullyQualifiedName~SafeDiagnostics'
    'FullyQualifiedName~DiscoveryUpsertsSourceIdentity'
    'FullyQualifiedName~StructuredAndTextEvidenceSurvive'
    'FullyQualifiedName~CompanyFlowTests.RealOrchestration'
) -join '|'
Push-Location (Split-Path $PSScriptRoot)
try {
    dotnet test backend/JobPilot.Tests --filter $filter
    if ($LASTEXITCODE) { throw 'PostgreSQL integration failed.' }
} finally {
    Pop-Location
}
