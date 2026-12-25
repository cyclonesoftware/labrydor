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
$dataPath = Join-Path $DataDirectory 'data'
New-Item -ItemType Directory -Path $dataPath -Force | Out-Null

$installDirectory = Split-Path -Parent $BinaryPath
$databasePath = Join-Path $dataPath 'labrydor-agent.db'
$productionSettings = Join-Path $installDirectory 'appsettings.Production.json'
if (-not (Test-Path -LiteralPath $productionSettings)) {
    $escapedDatabasePath = $databasePath.Replace('\', '\\')
    @"
{
  "Urls": "http://127.0.0.1:5075",
  "Storage": {
    "DatabasePath": "$escapedDatabasePath"
  }
}
"@ | Set-Content -LiteralPath $productionSettings -Encoding utf8
    Write-Host "Wrote $productionSettings with DatabasePath $databasePath"
}
else {
    Write-Host "Left existing $productionSettings in place."
}

$newServiceArgs = @{
    Name           = $ServiceName
    BinaryPathName = "`"$BinaryPath`""
    DisplayName    = 'Labrydor Agent'
    Description    = 'Labrydor filesystem monitoring and automation agent.'
    StartupType    = 'Automatic'
}

$serviceIdentity = if ($Account) { $Account } else { "NT SERVICE\$ServiceName" }
if ($Account) {
    $credential = Get-Credential -UserName $Account -Message "Password for service account $Account"
    if ($null -eq $credential) {
        throw 'Service account credentials are required; installation was cancelled.'
    }
    $serviceIdentity = $credential.UserName
}
else {
    # Explicitly select the virtual account. Omitting Credential would run as LocalSystem.
    $credential = [System.Management.Automation.PSCredential]::new(
        $serviceIdentity, [System.Security.SecureString]::new())
}
$newServiceArgs['Credential'] = $credential

New-Service @newServiceArgs | Out-Null

# Restart automatically on failure: 5s, 15s, then every 60s; reset the failure count daily.
& sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "Failed to configure service recovery (sc.exe exit code $LASTEXITCODE)."
}

# The virtual service account exists only after the service is registered. Secrets use machine-scope DPAPI,
# which any local user can decrypt, so stop inheriting ProgramData's read access for Users and allow only
# SYSTEM, Administrators, and the service account.
$acl = Get-Acl -LiteralPath $DataDirectory
$acl.SetAccessRuleProtection($true, $false)
$grants = @(
    @{ Identity = [System.Security.Principal.SecurityIdentifier]::new('S-1-5-18'); Rights = 'FullControl' },
    @{ Identity = [System.Security.Principal.SecurityIdentifier]::new('S-1-5-32-544'); Rights = 'FullControl' },
    @{ Identity = [System.Security.Principal.NTAccount]::new($serviceIdentity); Rights = 'Modify' }
)
foreach ($grant in $grants) {
    $acl.AddAccessRule([System.Security.AccessControl.FileSystemAccessRule]::new(
        $grant.Identity, $grant.Rights, 'ContainerInherit,ObjectInherit', 'None', 'Allow')) | Out-Null
}
Set-Acl -LiteralPath $DataDirectory -AclObject $acl

Write-Host "Installed service '$ServiceName'."
Write-Host "Database path: $databasePath"
Write-Host "Grant the service account read (and write where workflows require it) on watched folders."
Write-Host "Start it with: Start-Service $ServiceName"
Write-Host "Open the local console at http://127.0.0.1:5075/console"
Write-Host "Sign in as admin with the password in $(Join-Path $dataPath 'initial-admin-password.txt') (created on first start)."
