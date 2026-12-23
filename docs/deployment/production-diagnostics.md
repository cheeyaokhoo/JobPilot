# Production diagnostics for BUG-008 and BUG-011

## Publish and identify the running application

This change has no schema or API update. Keep the existing scheduler slots and workplace evidence migrations. Preserve private settings, credentials and data protection storage. Do not deploy or perform live provider checks without owner approval. Save the prior package and capture existing evidence before changing settings. Avoid deployment, log switches and restarts during active jobs and within the inclusive recovery window. A restart can trigger a previously authorized paid discovery run.

1. Stop Vite. From the repository root use the approved Release Web Deploy profile ([operator guide](monsterasp-deployment-guide.md)) or create a new folder with the command below and deploy its contents to the mapped application root. Do not enable database publishing, connection substitution or removal of extra files. Do not build again between publishing and recording the metadata.
2. Record the actual publish build ID and UTC from the generated API metadata. For Visual Studio also compare the SHA-256 of JobPilot.API.dll and JobPilot.Infrastructure.dll in the Release staging directory with the files deployed to the site. A later rebuild can replace the local metadata. A package retains its ID across restarts. A newly compiled API receives a new GUID even at the same commit. GitCommit is Unknown if no supported source revision is present.
3. Check HTTPS /api/v1/health and sign-in. Confirm event 6800 matches the published BuildId. InstanceId is new per host startup. The startup event follows role initialization, so earlier boot failures may have no event. Restore the previous package if startup fails.

```powershell
./scripts/Publish-JobPilot.ps1 -Output "$HOME/JobPilotPackages/diagnostics-$(Get-Date -Format yyyyMMddHHmmss)"
Select-String -Path backend/JobPilot.API/obj/Release/net10.0/JobPilot.API.AssemblyInfo.cs -Pattern 'BuildId|BuildUtc|InformationalVersion'
```

## Capture only during a controlled session

In MonsterASP select the website, then [Scripting → Environment variables](https://help.monsterasp.net/websites/configuration/environment-variables). Set the following category overrides. Each suffix after LogLevel__ is the exact ILogger category. The scheduler category already defaults to Information in this Production file. Keep global and HTTP logging restricted. Do not change provider switches to enable diagnostics.

```text
Logging__LogLevel__JobPilot.Infrastructure.RuntimeIdentity=Information
Logging__LogLevel__JobPilot.Infrastructure.Commute.ValidationDiagnostics=Information
Logging__LogLevel__JobPilot.Infrastructure.Discovery.Scheduling.DiscoverySchedulerService=Information
```

Use [Logs → ASP.NET Core debug](https://help.monsterasp.net/troubleshooting/logs/aspnet-core-debug-logging) only when safe to capture whole-process stdout. Enabling and disabling the switch restarts the app. Environment changes apply on startup. Warm the application and record the latest instance. Never share an entire log, web.config, browser HAR or settings screenshot. Extract only the fixed fields below. Disable stdout and restore previous overrides after the session. Check the resulting restart and effective schedule. Use existing restricted log collection if whole-process capture is unsuitable.

## Validation

After separate provider approval and budget checks, use a private test session. Save the public control under Landmark. Click Validate once. Record the POST status and run.id only, then locate event 6810 by RunId and InstanceId. If authorized, repeat once with the owner's privately entered Address. Never export either input. Each admitted validation can reserve one Geocode. Stop on denied access, unexpected spending or transport errors. Never retry automatically. GET requests and the health check do not validate locations.

One summary is emitted for each executed Validate ticket. A rejected HTTP admission has no ticket summary. ProviderRequestSent marks dispatch to HttpClient, not receipt by Google. Unknown status or precision is masked. Selection describes the number of candidates before acceptance checks. Null means unavailable. Matched, Mismatched, Missing and NotEvaluated distinguish component comparisons. PresentAreas lists available component categories. MatchedAreas lists recognized categories accepted by the corresponding matcher. ExcludedAreas identifies named-place qualifiers found only in categories outside the named-place area rule. UnmatchedTokenCount counts remaining geographic words after street parsing or rejected comma-separated area qualifiers split into words. It excludes the landmark name. Individual unlabeled qualifiers cannot always be attributed to one administrative level.

Simulated excerpts below illustrate category reporting only. They are not Production observations.

```text
OriginValidation RunId=<A> InstanceId=<I> ValidationPolicyVersion=2 LocationType=Address Outcome=Unconfirmed Rejection=AddressComponentMismatch, StreetNumberMismatch ProviderRequestSent=True ProviderStatus=OK CandidateCount=1 Selection=Single Precision=ROOFTOP PartialMatch=False HasStreetNumber=False HasRoute=True StreetNumberMatched=Missing RoadMatched=NotEvaluated LandmarkNameMatched=NotEvaluated GeographicAreaMatched=Matched UnmatchedTokenCount=0
OriginValidation RunId=<B> InstanceId=<I> ValidationPolicyVersion=2 LocationType=Landmark Outcome=Unconfirmed Rejection=IdentityMismatch, GeographicMismatch, AdministrativeAreaMismatch, LandmarkNameMismatch ProviderRequestSent=True ProviderStatus=OK CandidateCount=1 Selection=Single Precision=GEOMETRIC_CENTER PartialMatch=False HasName=True MatchedAreas=Locality ExcludedAreas=Sublocality LandmarkNameMatched=Mismatched GeographicAreaMatched=Mismatched UnmatchedTokenCount=1
```

## Scheduler

Observe the existing authorized schedule without creating a temporary slot. Check Discovery__Scheduler__Enabled, both Times__0 and Times__1 under Discovery__Scheduler, TimeZone and MissedRunToleranceMinutes. With no temporary overrides the expected times are 12:00 and 18:00 MYT and tolerance is ten minutes. Enabled defaults to false. Inspect effective values after restart. A disabled or invalid worker ends immediately even though IIS may remain healthy.

Simulated startup and recovery excerpts for a late restart on 21 December in Malaysia:

```text
Startup BuildId=<B> BuildUtc=<UTC> GitCommit=<SHA> ValidationPolicyVersion=2 SchedulerPolicyVersion=1 InstanceId=<I>
Scheduler InstanceId=<I> Enabled=True Zone=Asia/Kuala_Lumpur Times=12:00:00, 18:00:00 Tolerance=00:10:00
Scheduler InstanceId=<I> StartupUtc=2026-12-21T12:34:00.0000000+00:00 PreviousUtc=2026-12-21T10:00:00.0000000+00:00 Eligible=False Decision=OutsideRecoveryWindow
Next Discovery slot InstanceId=<I> UTC=2026-12-22T04:00:00.0000000+00:00 MYT=2026-12-22T12:00:00.0000000+08:00
```

6820 reports configuration or InvalidConfiguration. 6821 reports Disabled, OfferLatest, OutsideRecoveryWindow or NoPreviousSlot. 6822 reports the next normal time. LateWake skips an overdue timer. 6823 distinguishes Attempt, Acquired, AlreadyClaimed, DatabaseClaimFailure and AfterClaim. OfferLatest alone does not imply execution. Compare the UTC slot with the existing DiscoveryScheduleSlots row. 6824 records worker termination when the finally block runs. A hard kill may leave no shutdown event. Never delete a claim to force a rerun.
