# Use the application's quota-guarded single search. Never export provider responses or read keys here.
[CmdletBinding()]
param(
    [string]$Query = 'software engineer',
    [string]$Location = 'Kuala Lumpur, Malaysia',
    [string]$Gl = 'my',
    [string]$Hl = 'en'
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../../backend/JobPilot.API'
if ($Query.StartsWith('-') -or $Location.StartsWith('-')) { throw 'Expected a query and location, without command switches.' }
dotnet run --project $project -- "--Discovery:GoogleJobs:Gl=$Gl" "--Discovery:GoogleJobs:Hl=$Hl" --google-jobs-smoke --query $Query --location $Location
if ($LASTEXITCODE -ne 0) { throw 'Quota-protected Google Jobs smoke run failed or was blocked.' }
