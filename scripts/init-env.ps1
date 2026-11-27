# Prepares .env for docker compose: copies .env.example when .env is missing and fills every
# empty secret (database passwords, RS256 key, recruiter login and password hash, agent client
# secret and service key). Values that are already set are never overwritten.
# Needs: PowerShell 7+ and the .NET SDK from global.json (RSA key and password hash come from .NET).
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$envFile = Join-Path $root '.env'

if (-not (Test-Path $envFile)) {
    Copy-Item (Join-Path $root '.env.example') $envFile
    Write-Host 'Created .env from .env.example'
}

function Get-Random-Hex([int]$Bytes) {
    -join ((1..$Bytes) | ForEach-Object { '{0:x2}' -f (Get-Random -Maximum 256) })
}

function Get-EnvValue([string]$Key) {
    $line = Get-Content $envFile | Where-Object { $_ -like "$Key=*" } | Select-Object -Last 1
    if ($null -eq $line) { return '' }
    return $line.Substring($Key.Length + 1)
}

function Set-IfEmpty([string]$Key, [scriptblock]$Generator) {
    if ((Get-EnvValue $Key) -ne '') {
        Write-Host "Kept existing $Key"
        return
    }
    $value = & $Generator
    $lines = @(Get-Content $envFile)
    $found = $false
    $lines = $lines | ForEach-Object {
        if ($_ -like "$Key=*") { $found = $true; "$Key=$value" } else { $_ }
    }
    if (-not $found) { $lines += "$Key=$value" }
    Set-Content -Path $envFile -Value $lines
    Write-Host "Generated $Key"
}

$idp = 'ClippyJobsApi/src/ClippyJobs.IdentityProvider.Api'

Set-IfEmpty 'MSSQL_SA_PASSWORD' { "Cj$(Get-Random-Hex 12)Aa1" }
Set-IfEmpty 'IDP_DB_PASSWORD' { "Cj$(Get-Random-Hex 12)Aa1" }
Set-IfEmpty 'IDP_SIGNING_KEY_PEM' {
    (& dotnet run --project (Join-Path $root $idp) -- generate-key | Select-Object -Last 1)
}
Set-IfEmpty 'RECRUITER_LOGIN' { 'recruiter' }
Set-IfEmpty 'RECRUITER_PASSWORD' { "$(Get-Random-Hex 8)Aa1" }
Set-IfEmpty 'RECRUITER_PASSWORD_HASH' {
    (& dotnet run --project (Join-Path $root $idp) -- hash (Get-EnvValue 'RECRUITER_PASSWORD') | Select-Object -Last 1)
}
Set-IfEmpty 'AGENT_CLIENT_ID' { 'clippyjobs-agent' }
Set-IfEmpty 'AGENT_CLIENT_SECRET' { Get-Random-Hex 24 }
Set-IfEmpty 'AGENT_SERVICE_API_KEY' { Get-Random-Hex 32 }

Write-Host ''
Write-Host "Recruiter sign-in: $(Get-EnvValue 'RECRUITER_LOGIN') / $(Get-EnvValue 'RECRUITER_PASSWORD')"
if ((Get-EnvValue 'ANTHROPIC_API_KEY') -eq '') {
    Write-Host 'ANTHROPIC_API_KEY is empty: the system starts, but screening runs and the fairness audit are refused.'
}
