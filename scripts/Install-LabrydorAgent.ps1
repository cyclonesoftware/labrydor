#requires -RunAsAdministrator
<#
.SYNOPSIS
    Installs the Labrydor Agent as a Windows service.

.DESCRIPTION
    Registers the Labrydor Agent executable as an automatically-starting Windows service and creates
    the local data directory. By default the service runs under the low-privilege virtual account
    "NT SERVICE\LabrydorAgent", which the Service Control Manager provisions automatically from the
    service name. Grant that account only the filesystem rights it needs (see the operations guide).

.PARAMETER BinaryPath
    Full path to Labrydor.Agent.exe (the published Agent host).

.PARAMETER ServiceName
    Service name. Must stay "LabrydorAgent" to match the ServiceName the host reports.

.PARAMETER DataDirectory
    Local data directory for the SQLite database and runtime state.

.PARAMETER Account
    Optional service account (for example "DOMAIN\svc-labrydor"). Defaults to the virtual service
    account. When set, you are prompted for the password.

.EXAMPLE
    .\Install-LabrydorAgent.ps1 -BinaryPath 'C:\Program Files\Labrydor\Labrydor.Agent.exe'
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $BinaryPath,

    [string] $ServiceName = 'LabrydorAgent',

    [string] $DataDirectory = 'C:\ProgramData\Labrydor',

    [string] $Account
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $BinaryPath)) {
    throw "Agent binary not found: $BinaryPath"
}

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    throw "Service '$ServiceName' already exists. Uninstall it first with Uninstall-LabrydorAgent.ps1."
}

# Create the local data directory (database, logs, config overrides) if missing.
New-Item -ItemType Directory -Path $DataDirectory -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $DataDirectory 'data') -Force | Out-Null

$newServiceArgs = @{
    Name           = $ServiceName
    BinaryPathName = "`"$BinaryPath`""
    DisplayName    = 'Labrydor Agent'
    Description    = 'Labrydor filesystem monitoring and automation agent.'
    StartupType    = 'Automatic'
}

if ($Account) {
    $credential = Get-Credential -UserName $Account -Message "Password for service account $Account"
    $newServiceArgs['Credential'] = $credential
}

New-Service @newServiceArgs | Out-Null

# Restart automatically on failure: 5s, 15s, then every 60s; reset the failure count daily.
& sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null

Write-Host "Installed service '$ServiceName'."
Write-Host "Grant the service account read/write on the watched folders and on: $DataDirectory"
Write-Host "Start it with: Start-Service $ServiceName"
