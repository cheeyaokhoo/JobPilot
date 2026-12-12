# DeepSeek Fetch verification probe.
# Reads DeepSeek:ApiKey from the JobPilot.API project's .NET User Secrets, fetches URLs
# sequentially with a randomized 3-6 s delay, saves sanitized responses as probe fixtures,
# and prints status/title/content-size/heading lines. The API key is never printed or saved.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$UrlFile,
    [string]$OutputDir = (Join-Path (Get-Location) 'probe-output\deepseek\round-01'),
    [int]$MaxRequests = 10,
    [int]$MinDelaySec = 3,
    [int]$MaxDelaySec = 6,
    [string]$UserSecretsId = '5751e3da-670b-44b7-967d-ee9ea07326ef'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

$secretsPath = Join-Path $env:APPDATA "Microsoft\UserSecrets\$UserSecretsId\secrets.json"
if (-not (Test-Path $secretsPath)) { throw "User Secrets file not found for id $UserSecretsId." }
$apiKey = (Get-Content $secretsPath -Raw | ConvertFrom-Json).'DeepSeek:ApiKey'
if ([string]::IsNullOrWhiteSpace($apiKey)) { throw 'DeepSeek:ApiKey is empty in User Secrets.' }

$urls = @(Get-Content $UrlFile | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' -and -not $_.StartsWith('#') })
if ($urls.Count -eq 0) { throw "No URLs in $UrlFile" }
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

function Protect-Text([string]$text, [string]$secret) {
    if ($null -eq $text) { return $text }
    return $text.Replace($secret, '[REDACTED]')
}
function Get-Slug([string]$url) {
    $slug = $url -replace '^[a-z]+://', '' -replace '[^A-Za-z0-9._-]+', '-'
    if ($slug.Length -gt 80) { $slug = $slug.Substring(0, 80) }
    return $slug.Trim('-')
}

$handler = New-Object System.Net.Http.HttpClientHandler
$handler.AutomaticDecompression = [System.Net.DecompressionMethods]::GZip -bor [System.Net.DecompressionMethods]::Deflate
$client = New-Object System.Net.Http.HttpClient($handler)
$client.Timeout = [TimeSpan]::FromSeconds(90)
[void]$client.DefaultRequestHeaders.TryAddWithoutValidation('User-Agent', 'JobPilot/0.1 DeepSeekFetchProbe')

$results = New-Object System.Collections.Generic.List[object]
$index = 0
foreach ($url in $urls) {
    if ($index -ge $MaxRequests) { break }
    $index++
    $number = '{0:D3}' -f $index
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $record = [ordered]@{ sequence = $index; url = $url; status = $null; title = $null; contentLength = 0; error = $null; elapsedMs = 0; savedFile = $null }
    try {
        $payload = @{ url = $url } | ConvertTo-Json -Compress
        $content = New-Object System.Net.Http.StringContent($payload, [System.Text.Encoding]::UTF8, 'application/json')
        $request = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::Post, 'https://api.deepseek.com/v1/tools/fetch')
        $request.Headers.TryAddWithoutValidation('Authorization', 'Bearer ' + $apiKey) | Out-Null
        $request.Content = $content
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        $sw.Stop()
        $record.status = [int]$response.StatusCode
        $record.elapsedMs = [int]$sw.ElapsedMilliseconds
        $sanitized = Protect-Text $body $apiKey
        if ($record.status -eq 200) {
            $parsed = $sanitized | ConvertFrom-Json
            $record.title = $parsed.title
            $record.contentLength = ([string]$parsed.content).Length
            $saved = [ordered]@{ url = $url; status = 200; title = $parsed.title; content = $parsed.content; fetchedAt = (Get-Date).ToUniversalTime().ToString('o') }
        } else {
            $saved = [ordered]@{ url = $url; status = $record.status; errorBody = $sanitized }
        }
        $file = Join-Path $OutputDir ("$number-" + (Get-Slug $url) + '.json')
        $saved | ConvertTo-Json -Depth 8 | Set-Content $file -Encoding UTF8
        $record.savedFile = $file
        Write-Host ("[{0}] status={1} title='{2}' contentLen={3} ms={4}" -f $number, $record.status, $record.title, $record.contentLength, $record.elapsedMs)
        if ($record.status -eq 200) {
            $md = [string]$parsed.content
            $headings = [regex]::Matches($md, '(?m)^#{1,3} .+$') | Select-Object -First 12 | ForEach-Object { $_.Value }
            Write-Host ('    headings: ' + ($headings -join ' | '))
            $preview = $md.Substring(0, [Math]::Min(500, $md.Length)).Replace("`r", ' ').Replace("`n", ' ')
            Write-Host ('    preview: ' + $preview)
        } else {
            Write-Host ('    body: ' + $sanitized.Substring(0, [Math]::Min(300, $sanitized.Length)))
        }
    }
    catch {
        $sw.Stop()
        $record.elapsedMs = [int]$sw.ElapsedMilliseconds
        $record.error = $_.Exception.GetType().Name
        Write-Host ("[{0}] TRANSPORT ERROR {1}" -f $number, $record.error)
    }
    $results.Add([pscustomobject]$record)
    if ($index -lt $urls.Count -and $index -lt $MaxRequests) {
        $delay = Get-Random -Minimum $MinDelaySec -Maximum ($MaxDelaySec + 1)
        Write-Host "  waiting $delay s..."
        Start-Sleep -Seconds $delay
    }
}

$summaryRequests = New-Object System.Collections.ArrayList
foreach ($item in $results) { [void]$summaryRequests.Add($item) }
@{
    generatedAt = (Get-Date).ToUniversalTime().ToString('o')
    endpoint = 'https://api.deepseek.com/v1/tools/fetch'
    requestCount = $summaryRequests.Count
    results = @($summaryRequests)
} | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $OutputDir 'summary.json') -Encoding UTF8
$client.Dispose()
Write-Host "Saved under $OutputDir"
