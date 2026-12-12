<#
.SYNOPSIS
    Polite, sequential probe fetcher for JobPilot source discovery.

.DESCRIPTION
    Fetches a list of URLs one at a time with a randomized delay between requests
    to the same source, saves the raw response body and response metadata under
    probe-output/{source}/round-{round}/, and appends one JSON record per request
    to probe-output/{source}/requests.jsonl.

    Safety rules enforced here:
      - at most -MaxRequests requests per invocation (default 30),
      - no concurrency: one request is awaited before the next one starts,
      - 3-6 second randomized delay between requests (configurable),
      - clear failure when a response looks like a block page.

    Run this script unconfined (danger-full-access): the DSH sandbox token cannot
    use Windows TLS, so all HTTPS requests fail inside the sandbox.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][int]$Round,
    [string[]]$Urls = @(),
    [string]$UrlFile = '',
    [string]$OutputRoot = (Join-Path (Get-Location) 'probe-output'),
    [int]$MaxRequests = 30,
    [int]$MinDelaySec = 3,
    [int]$MaxDelaySec = 6,
    [string]$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36',
    [string]$AcceptLanguage = 'en-MY,en;q=0.9'
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Net.Http

if ($UrlFile -ne '') {
    $Urls = @(Get-Content -Path $UrlFile | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' -and -not $_.StartsWith('#') })
}
if ($Urls.Count -eq 0) { throw 'No URLs supplied. Pass -Urls or -UrlFile.' }
foreach ($url in $Urls) {
    $parsed = $null
    if (-not [System.Uri]::TryCreate($url, [System.UriKind]::Absolute, [ref]$parsed) -or $parsed.Scheme -notin @('http', 'https')) {
        throw "Not an absolute HTTP(S) URL: '$url'"
    }
}

$sourceDir = Join-Path $OutputRoot $Source
$roundDir = Join-Path $sourceDir ('round-{0:D2}' -f $Round)
New-Item -ItemType Directory -Force -Path $roundDir | Out-Null
$requestLog = Join-Path $sourceDir 'requests.jsonl'

$handler = New-Object System.Net.Http.HttpClientHandler
$handler.AllowAutoRedirect = $true
$handler.AutomaticDecompression = [System.Net.DecompressionMethods]::GZip -bor [System.Net.DecompressionMethods]::Deflate
$client = New-Object System.Net.Http.HttpClient($handler)
$client.Timeout = [TimeSpan]::FromSeconds(40)
[void]$client.DefaultRequestHeaders.TryAddWithoutValidation('User-Agent', $UserAgent)
[void]$client.DefaultRequestHeaders.TryAddWithoutValidation('Accept', 'text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8')
[void]$client.DefaultRequestHeaders.TryAddWithoutValidation('Accept-Language', $AcceptLanguage)
[void]$client.DefaultRequestHeaders.TryAddWithoutValidation('Cache-Control', 'no-cache')

function Get-Slug([string]$url) {
    $slug = $url -replace '^[a-z]+://', '' -replace '[^A-Za-z0-9._-]+', '-'
    $slug = $slug.Trim('-')
    if ($slug.Length -gt 90) { $slug = $slug.Substring(0, 90) }
    return $slug
}

function Get-BlockSignals([string]$text, [string]$contentType) {
    $signals = New-Object System.Collections.Generic.List[string]
    if ($text -match 'Just a moment\.\.\.' ) { $signals.Add('cloudflare-just-a-moment') }
    if ($text -match 'cf-chl|cf_chl_opt|__cf_chl' ) { $signals.Add('cloudflare-challenge') }
    if ($text -match '(?i)captcha') { $signals.Add('captcha-mention') }
    if ($text -match '(?i)verify you are (a )?human') { $signals.Add('verify-human') }
    if ($text -match '(?i)access denied') { $signals.Add('access-denied-text') }
    if ($text -match '(?i)enable javascript and cookies to continue') { $signals.Add('js-cookie-required') }
    if ($text -match '(?i)unusual traffic') { $signals.Add('unusual-traffic') }
    if ($contentType -match '(?i)application/(problem\+)?json' -and $text -match '(?i)"error"') { $signals.Add('json-error') }
    return $signals
}

$results = New-Object System.Collections.Generic.List[object]
$existingRequests = @()
$summaryPath = Join-Path $roundDir 'summary.json'
if (Test-Path $summaryPath) {
    $previous = Get-Content -Path $summaryPath -Raw | ConvertFrom-Json
    $existingRequests = @($previous.requests)
    Write-Host ("Resuming round {0}: {1} request(s) already recorded." -f $Round, $existingRequests.Count)
}
$index = $existingRequests.Count
foreach ($url in $Urls) {
    if ($index -ge $MaxRequests) {
        Write-Host "STOP: per-round request limit ($MaxRequests) reached before '$url'."
        break
    }
    $index++
    $number = '{0:D3}' -f $index
    $slug = Get-Slug $url
    $baseName = "$number-$slug"
    $htmlPath = Join-Path $roundDir "$baseName.html"
    $metaPath = Join-Path $roundDir "$baseName.json"
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $record = [ordered]@{
        source      = $Source
        round       = $Round
        sequence    = $index
        requestedAt = (Get-Date).ToUniversalTime().ToString('o')
        url         = $url
        finalUrl    = $null
        statusCode  = $null
        contentType = $null
        server      = $null
        bodyBytes   = 0
        elapsedMs   = 0
        error       = $null
        blockSignals = @()
        responseHeaders = @{}
        savedFile   = $null
    }

    try {
        $response = $client.GetAsync($url).GetAwaiter().GetResult()
        $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
        $sw.Stop()
        $contentType = ''
        if ($response.Content.Headers.ContentType) { $contentType = $response.Content.Headers.ContentType.ToString() }
        $server = ''
        if ($response.Headers.Contains('Server')) { $server = ($response.Headers.GetValues('Server') -join ', ') }
        $headers = [ordered]@{}
        foreach ($header in $response.Headers) { $headers[$header.Key] = ($header.Value -join ', ') }
        foreach ($header in $response.Content.Headers) { $headers[$header.Key] = ($header.Value -join ', ') }
        $text = [System.Text.Encoding]::UTF8.GetString($bytes)
        [System.IO.File]::WriteAllBytes($htmlPath, $bytes)
        $record.finalUrl = $response.RequestMessage.RequestUri.AbsoluteUri
        $record.statusCode = [int]$response.StatusCode
        $record.contentType = $contentType
        $record.server = $server
        $record.bodyBytes = $bytes.Length
        $record.elapsedMs = [int]$sw.ElapsedMilliseconds
        $record.blockSignals = @(Get-BlockSignals $text $contentType)
        if ($headers.Contains('cf-mitigated')) { $record.blockSignals = @($record.blockSignals) + 'cf-mitigated' }
        $record.responseHeaders = $headers
        $record.savedFile = $htmlPath
        Write-Host ("[{0}] {1} {2} status={3} bytes={4} ms={5} signals={6}" -f $number, $Source, $url, $record.statusCode, $bytes.Length, $record.elapsedMs, ($record.blockSignals -join ','))
    }
    catch {
        $sw.Stop()
        $record.elapsedMs = [int]$sw.ElapsedMilliseconds
        $record.error = $_.Exception.Message
        Write-Host ("[{0}] {1} {2} ERROR={3}" -f $number, $Source, $url, $record.error)
    }

    $recordJson = $record | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($metaPath, $recordJson, (New-Object System.Text.UTF8Encoding($false)))
    Add-Content -Path $requestLog -Value ($recordJson -replace "`r?`n", ' ') -Encoding UTF8
    $results.Add([pscustomobject]$record)

    # Polite-fetch rule: a 403/429 or a challenge/captcha/login page ends the source's run immediately.
    $isBlocked = $false
    if ($record.statusCode -in @(403, 429)) { $isBlocked = $true }
    if (@($record.blockSignals).Count -gt 0) { $isBlocked = $true }
    if ($isBlocked) {
        Write-Host ("STOP: block detected for {0} (status={1}, signals={2}); the source run ends here and no further requests are made." -f $Source, $record.statusCode, (@($record.blockSignals) -join ','))
        break
    }

    if ($index -lt $Urls.Count -and $index -lt $MaxRequests) {
        $delay = Get-Random -Minimum $MinDelaySec -Maximum ($MaxDelaySec + 1)
        Write-Host "  waiting $delay s before the next request..."
        Start-Sleep -Seconds $delay
    }
}

$summaryPath = Join-Path $roundDir 'summary.json'
$allRequests = New-Object System.Collections.ArrayList
foreach ($item in $existingRequests) { [void]$allRequests.Add($item) }
foreach ($item in $results) { [void]$allRequests.Add($item) }
@{
    source = $Source
    round = $Round
    generatedAt = (Get-Date).ToUniversalTime().ToString('o')
    userAgent = $UserAgent
    requestCount = $allRequests.Count
    minimumDelaySeconds = $MinDelaySec
    maximumDelaySeconds = $MaxDelaySec
    requests = @($allRequests)
} | ConvertTo-Json -Depth 6 | Set-Content -Path $summaryPath -Encoding UTF8

$blocked = @($results | Where-Object { $_.statusCode -in @(403, 429) -or ($_.blockSignals -and @($_.blockSignals).Count -gt 0) })
Write-Host ''
Write-Host ("SUMMARY source={0} round={1} newRequests={2} totalRequests={3} blockedOrSuspicious={4}" -f $Source, $Round, $results.Count, $allRequests.Count, $blocked.Count)
Write-Host "Saved under: $roundDir"
$client.Dispose()
if ($blocked.Count -gt 0) { exit 2 }
exit 0
