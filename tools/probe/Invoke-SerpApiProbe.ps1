# SerpApi verification probe.
# Reads SerpApi:ApiKey from the JobPilot.API project's .NET User Secrets, performs exactly one
# google_jobs search, saves the sanitized response as a fixture, and prints the non-secret
# metadata/quota fields needed for design. The key and any URL containing it are never printed.
[CmdletBinding()]
param(
    [string]$Query = 'software engineer',
    [string]$Location = 'Kuala Lumpur, Malaysia',
    [string]$Gl = 'my',
    [string]$Hl = 'en',
    [string]$OutputDir = (Join-Path (Get-Location) 'probe-output\serpapi\round-01'),
    [string]$UserSecretsId = '5751e3da-670b-44b7-967d-ee9ea07326ef'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

$secretsPath = Join-Path $env:APPDATA "Microsoft\UserSecrets\$UserSecretsId\secrets.json"
if (-not (Test-Path $secretsPath)) { throw "User Secrets file not found for id $UserSecretsId." }
$secrets = Get-Content $secretsPath -Raw | ConvertFrom-Json
$apiKey = $secrets.'SerpApi:ApiKey'
if ([string]::IsNullOrWhiteSpace($apiKey)) { throw 'SerpApi:ApiKey is empty in User Secrets.' }

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

function Protect-Text([string]$text, [string]$secret) {
    if ($null -eq $text) { return $text }
    $result = $text.Replace($secret, '[REDACTED]')
    $result = [regex]::Replace($result, 'api_key=[^&"''\s\\]+', 'api_key=[REDACTED]', 'IgnoreCase')
    return $result
}

$handler = New-Object System.Net.Http.HttpClientHandler
$handler.AllowAutoRedirect = $true
$handler.AutomaticDecompression = [System.Net.DecompressionMethods]::GZip -bor [System.Net.DecompressionMethods]::Deflate
$client = New-Object System.Net.Http.HttpClient($handler)
$client.Timeout = [TimeSpan]::FromSeconds(90)
[void]$client.DefaultRequestHeaders.TryAddWithoutValidation('User-Agent', 'JobPilot/0.1 SerpApiProbe')

$searchBase = 'https://serpapi.com/search?engine=google_jobs' +
    '&q=' + [uri]::EscapeDataString($Query) +
    '&location=' + [uri]::EscapeDataString($Location) +
    '&gl=' + [uri]::EscapeDataString($Gl) +
    '&hl=' + [uri]::EscapeDataString($Hl)
$searchUrl = $searchBase + '&api_key=' + [uri]::EscapeDataString($apiKey)

$status = $null
$bodyText = $null
$searchError = $null
try {
    $response = $client.GetAsync($searchUrl).GetAwaiter().GetResult()
    $status = [int]$response.StatusCode
    $bodyText = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
}
catch {
    $searchError = $_.Exception.GetType().Name
}

if ($searchError) {
    Write-Host "SerpApi search FAILED (transport): $searchError"
    exit 1
}

$sanitized = Protect-Text $bodyText $apiKey
if ($sanitized -match [regex]::Escape($apiKey)) { throw 'Could not redact the API key; refusing to save the fixture.' }
$sanitizedPath = Join-Path $OutputDir 'google_jobs-software-engineer.sanitized.json'
[System.IO.File]::WriteAllText($sanitizedPath, $sanitized, (New-Object System.Text.UTF8Encoding($false)))

Write-Host "SerpApi search HTTP status: $status"
Write-Host "Fixture saved: $sanitizedPath"
Write-Host "Key present in saved fixture: $($sanitized.Contains($apiKey))"
Write-Host ''

if ($status -ne 200) {
    Write-Host "Non-200 response body (first 600 chars, sanitized):"
    Write-Host ($sanitized.Substring(0, [Math]::Min(600, $sanitized.Length)))
    exit 2
}

$json = $sanitized | ConvertFrom-Json
Write-Host ('Top-level keys: ' + (($json.PSObject.Properties.Name) -join ', '))
Write-Host ("jobs_results count: " + @($json.jobs_results).Count)
if ($json.search_metadata) {
    Write-Host ('search_metadata keys: ' + (($json.search_metadata.PSObject.Properties.Name) -join ', '))
}
if ($json.search_parameters) {
    Write-Host ('search_parameters keys: ' + (($json.search_parameters.PSObject.Properties.Name) -join ', '))
}
if ($json.serpapi_pagination) {
    Write-Host ('serpapi_pagination keys: ' + (($json.serpapi_pagination.PSObject.Properties.Name) -join ', '))
    Write-Host ("  hasNextPageToken: " + [bool]$json.serpapi_pagination.next_page_token)
    Write-Host ("  nextPageUrl (without api key): " + ([string]$json.serpapi_pagination.next).Replace([string]$json.serpapi_pagination.next_page_token, '<token>'))
}
if ($json.error) { Write-Host ('API error: ' + ($json.error | ConvertTo-Json -Depth 4 -Compress)) }

$first = @($json.jobs_results) | Select-Object -First 1
if ($first) {
    Write-Host ('First result keys: ' + (($first.PSObject.Properties.Name) -join ', '))
    Write-Host ("First result: title='$($first.title)' company='$($first.company_name)' location='$($first.location)' via='$($first.via)' job_id='$($first.job_id)'")
    Write-Host ("share_link: $($first.share_link)")
    Write-Host ("apply_options count: " + @($first.apply_options).Count)
    foreach ($opt in @($first.apply_options)) { Write-Host ("  apply_option: title='$($opt.title)' link=$($opt.link)") }
    Write-Host ('detected_extensions: ' + ($first.detected_extensions | ConvertTo-Json -Compress))
    Write-Host ('extensions: ' + ($first.extensions | ConvertTo-Json -Compress))
    Write-Host ('job_highlights count: ' + @($first.job_highlights).Count)
    if (@($first.job_highlights).Count -gt 0) {
        Write-Host ('job_highlights[0]: ' + (@($first.job_highlights)[0] | ConvertTo-Json -Compress))
    }
    Write-Host ("description length: " + ([string]$first.description).Length)
    Write-Host ("description prefix: " + ([string]$first.description).Substring(0, [Math]::Min(300, ([string]$first.description).Length)))
}

# Account API is free (not billed). Only non-personal quota fields are saved/printed.
$accountUrl = 'https://serpapi.com/account.json?api_key=' + [uri]::EscapeDataString($apiKey)
$accountStatus = $null
$accountText = $null
try {
    $accountResponse = $client.GetAsync($accountUrl).GetAwaiter().GetResult()
    $accountStatus = [int]$accountResponse.StatusCode
    $accountText = $accountResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult()
}
catch {
    Write-Host "SerpApi account query FAILED (transport): $($_.Exception.GetType().Name)"
}
if ($accountText) {
    $accountSanitized = Protect-Text $accountText $apiKey
    $account = $accountSanitized | ConvertFrom-Json
    Write-Host ''
    Write-Host "SerpApi account HTTP status: $accountStatus"
    $quotaFields = @('plan_name','searches_per_month','plan_searches_left','total_searches_left','this_month_usage','last_hour_searches','account_rate_limit_per_hour')
    $slim = [ordered]@{}
    foreach ($field in $quotaFields) {
        $value = $account.$field
        if ($null -ne $value) { Write-Host "  $field = $value"; $slim[$field] = $value }
    }
    $slim | ConvertTo-Json | Set-Content (Join-Path $OutputDir 'account-quota.json') -Encoding UTF8
}

# Request metadata without the key.
$meta = [ordered]@{
    requestedAt = (Get-Date).ToUniversalTime().ToString('o')
    engine = 'google_jobs'
    query = $Query
    location = $Location
    gl = $Gl
    hl = $Hl
    status = $status
    jobsReturned = @($json.jobs_results).Count
    hasNextPageToken = [bool]$json.serpapi_pagination.next_page_token
}
$meta | ConvertTo-Json | Set-Content (Join-Path $OutputDir 'request-meta.json') -Encoding UTF8
$client.Dispose()
exit 0
