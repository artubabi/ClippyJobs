#Requires -Version 7
# Prepares .env for docker compose: copies .env.example when .env is missing and fills every
# empty secret (database passwords, RS256 key, agent client secret, agent and MCP
# service keys). Values that are already set are never overwritten.
# Needs: PowerShell 7+.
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

Set-IfEmpty 'MSSQL_SA_PASSWORD' { "Cj$(Get-Random-Hex 12)Aa1" }
Set-IfEmpty 'API_DB_PASSWORD' { "Cj$(Get-Random-Hex 12)Aa1" }
Set-IfEmpty 'IDP_DB_PASSWORD' { "Cj$(Get-Random-Hex 12)Aa1" }
Set-IfEmpty 'IDP_SIGNING_KEY_PEM' {
    $rsa = [System.Security.Cryptography.RSA]::Create(2048)
    try { $rsa.ExportPkcs8PrivateKeyPem().ReplaceLineEndings('\n') } finally { $rsa.Dispose() }
}
Set-IfEmpty 'AGENT_CLIENT_ID' { 'clippyjobs-agent' }
Set-IfEmpty 'AGENT_CLIENT_SECRET' { Get-Random-Hex 24 }
Set-IfEmpty 'AGENT_SERVICE_API_KEY' { Get-Random-Hex 32 }
Set-IfEmpty 'MCP_SERVICE_API_KEY' { Get-Random-Hex 32 }
Set-IfEmpty 'API_IDP_CLIENT_SECRET' { Get-Random-Hex 32 }
Set-IfEmpty 'MCP_IDP_CLIENT_SECRET' { Get-Random-Hex 32 }

Write-Host ''
Write-Host 'Demo sign-ins: recruiter / recruiter, auditor / auditor'
if ((Get-EnvValue 'ANTHROPIC_API_KEY') -eq '') {
    Write-Host 'ANTHROPIC_API_KEY is empty: the system starts, but screening runs and the fairness audit are refused.'
}
