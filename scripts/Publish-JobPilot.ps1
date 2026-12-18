[CmdletBinding()]
param([Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
$destination = [IO.Path]::GetFullPath($Output, (Get-Location).Path)
if (Test-Path -LiteralPath $destination) { throw 'Choose a new output directory.' }
$oldApi = $env:VITE_API_BASE_URL
Push-Location (Split-Path $PSScriptRoot)
try {
    dotnet restore JobPilot.slnx
    if ($LASTEXITCODE) { throw 'Restore failed' }
    $env:VITE_API_BASE_URL = '/'
    npm.cmd --prefix frontend ci
    if ($LASTEXITCODE) { throw 'Frontend restore failed' }
    npm.cmd --prefix frontend run build
    if ($LASTEXITCODE) { throw 'Frontend build failed' }
    dotnet publish backend/JobPilot.API -c Release --no-restore --self-contained false -o $destination
    if ($LASTEXITCODE) { throw 'Publish failed' }
    Copy-Item -LiteralPath frontend/dist -Destination (Join-Path $destination 'wwwroot') -Recurse
    foreach ($file in 'web.config','wwwroot/index.html','JobPilot.API.dll','appsettings.Production.json') {
        if (!(Test-Path -LiteralPath (Join-Path $destination $file))) { throw "Missing $file" }
    }
    $unexpected = Get-ChildItem -LiteralPath $destination -Recurse -Force -File | Where-Object {
        $_.Name -match '(^\.env|^secrets\.|^appsettings\.(?!json$|Production\.json$)|\.(db([-.].*)?|sqlite3?(-.*)?|bak|pfx|pem|key|log|tmp|sql|zip)$)' -or
        $_.FullName -match '[\\/](App_Data|backups|node_modules)[\\/]'
    }
    if ($unexpected) { throw 'Unexpected private or development files. Do not deploy this output.' }
    Write-Output "Deployment package $destination"
} finally {
    $env:VITE_API_BASE_URL = $oldApi
    Pop-Location
}
