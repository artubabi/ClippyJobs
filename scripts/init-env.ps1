#Requires -Version 7
# Prepares .env for docker compose: copies .env.example when .env is missing and fills every
# empty secret (database passwords, RS256 key, recruiter login and password hash, agent client
# secret, agent and MCP service keys). Values that are already set are never overwritten.
# Needs: PowerShell 7+ and Docker (the password hash comes from the IdP image, so no local .NET SDK).
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$envFile = Join-Path $root '.env'

function Protect-EnvFile {
    # The file holds secrets: owner only (chmod 600 on Linux/macOS, ACL of the current user on Windows).
    if ($IsWindows) {
        $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
        & icacls $envFile /inheritance:r /grant:r "${me}:(R,W)" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "icacls failed for $envFile" }
    } else {
        & chmod 600 $envFile
        if ($LASTEXITCODE -ne 0) { throw "chmod failed for $envFile" }
    }
}

if (-not (Test-Path $envFile)) {
    Copy-Item (Join-Path $root '.env.example') $envFile
    Write-Host 'Created .env from .env.example'
}
Protect-EnvFile

function Get-Random-Hex([int]$Bytes) {
    [System.Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes($Bytes)).ToLowerInvariant()
}

function Get-EnvValue([string]$Key) {
    $line = Get-Content $envFile | Where-Object { $_ -like "$Key=*" } | Select-Object -Last 1
    if ($null -eq $line) { return '' }
    return $line.Substring($Key.Length + 1)
}

# Runs a native command, throws with its full output on a non-zero exit code and returns the last
# output line. Nothing is returned (and so nothing is written to .env) when the command fails.
function Invoke-Native([string]$What, [scriptblock]$Command) {
    $output = & $Command 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) {
        throw "$What failed (exit code $LASTEXITCODE):`n$($output -join "`n")"
    }
    return ($output | Select-Object -Last 1)
}

function Set-IfEmpty([string]$Key, [scriptblock]$Generator) {
    if ((Get-EnvValue $Key) -ne '') {
        Write-Host "Kept existing $Key"
        return
    }
    $value = & $Generator
    if ([string]::IsNullOrWhiteSpace($value)) { throw "No value generated for $Key" }
    $lines = @(Get-Content $envFile)
    $found = $false
    $lines = $lines | ForEach-Object {
        if ($_ -like "$Key=*") { $found = $true; "$Key=$value" } else { $_ }
    }
    if (-not $found) { $lines += "$Key=$value" }
    Set-Content -Path $envFile -Value $lines
    Write-Host "Generated $Key"
}

# The hash comes from the IdP image (same code as the IdP). The password is visible in the process
# list while this runs (demo only).
function Get-PasswordHash([string]$Password) {
    $null = Invoke-Native 'docker build of the IdP image' {
        docker build -q -f (Join-Path $root 'ClippyJobsApi/Dockerfile.idp') -t clippyjobs-idp (Join-Path $root 'ClippyJobsApi')
    }
    Invoke-Native 'docker run of the IdP hash command' { docker run --rm clippyjobs-idp hash $Password }
}

Set-IfEmpty 'MSSQL_SA_PASSWORD' { "Cj$(Get-Random-Hex 12)Aa1" }
Set-IfEmpty 'API_DB_PASSWORD' { "Cj$(Get-Random-Hex 12)Aa1" }
Set-IfEmpty 'IDP_DB_PASSWORD' { "Cj$(Get-Random-Hex 12)Aa1" }
Set-IfEmpty 'IDP_SIGNING_KEY_PEM' {
    $rsa = [System.Security.Cryptography.RSA]::Create(2048)
    try { $rsa.ExportPkcs8PrivateKeyPem().ReplaceLineEndings('\n') } finally { $rsa.Dispose() }
}
Set-IfEmpty 'RECRUITER_LOGIN' { 'recruiter' }

# The plain password and its hash must match. A hash without a known plain password (a hand-made
# .env) is kept, but then nobody can print the password: the user has to clear both to regenerate.
if ((Get-EnvValue 'RECRUITER_PASSWORD') -eq '' -and (Get-EnvValue 'RECRUITER_PASSWORD_HASH') -eq '') {
    Set-IfEmpty 'RECRUITER_PASSWORD' { "$(Get-Random-Hex 8)Aa1" }
} elseif ((Get-EnvValue 'RECRUITER_PASSWORD') -eq '') {
    Write-Host 'Kept existing RECRUITER_PASSWORD_HASH, RECRUITER_PASSWORD is empty (plain password unknown)'
} else {
    Write-Host 'Kept existing RECRUITER_PASSWORD'
}
if ((Get-EnvValue 'RECRUITER_PASSWORD') -ne '') {
    Set-IfEmpty 'RECRUITER_PASSWORD_HASH' { Get-PasswordHash (Get-EnvValue 'RECRUITER_PASSWORD') }
}
Set-IfEmpty 'AGENT_CLIENT_ID' { 'clippyjobs-agent' }
Set-IfEmpty 'AGENT_CLIENT_SECRET' { Get-Random-Hex 24 }
Set-IfEmpty 'AGENT_SERVICE_API_KEY' { Get-Random-Hex 32 }
Set-IfEmpty 'MCP_SERVICE_API_KEY' { Get-Random-Hex 32 }
Set-IfEmpty 'API_IDP_CLIENT_SECRET' { Get-Random-Hex 32 }
Set-IfEmpty 'MCP_IDP_CLIENT_SECRET' { Get-Random-Hex 32 }

Write-Host ''
if ((Get-EnvValue 'RECRUITER_PASSWORD') -ne '') {
    Write-Host "Recruiter sign-in: $(Get-EnvValue 'RECRUITER_LOGIN') / $(Get-EnvValue 'RECRUITER_PASSWORD')"
} else {
    Write-Host 'Recruiter sign-in: unknown password. RECRUITER_PASSWORD_HASH is set but RECRUITER_PASSWORD is empty.'
    Write-Host 'Clear both in .env and run this script again to generate a matching pair.'
}
if ((Get-EnvValue 'ANTHROPIC_API_KEY') -eq '') {
    Write-Host 'ANTHROPIC_API_KEY is empty: the system starts, but screening runs and the fairness audit are refused.'
}
