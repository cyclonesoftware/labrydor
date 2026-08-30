#requires -RunAsAdministrator
<#
.SYNOPSIS
    Stops and removes the Labrydor Agent Windows service.

.DESCRIPTION
    Stops the service if running and deletes the service registration. Local durable state (the SQLite
    database and configuration under the data directory) is deliberately left untouched so an upgrade or
    reinstall preserves it. Delete the data directory manually only when you intend to discard all local
    state.

.PARAMETER ServiceName
    Service name to remove.

.EXAMPLE
    .\Uninstall-LabrydorAgent.ps1
#>
[CmdletBinding()]
param(
    [string] $ServiceName = 'LabrydorAgent'
)

$ErrorActionPreference = 'Stop'

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Host "Service '$ServiceName' is not installed."
    return
}

if ($service.Status -ne 'Stopped') {
    Stop-Service -Name $ServiceName -Force
    (Get-Service -Name $ServiceName).WaitForStatus('Stopped', '00:00:30')
}

if (Get-Command Remove-Service -ErrorAction SilentlyContinue) {
    Remove-Service -Name $ServiceName
}
else {
    & sc.exe delete $ServiceName | Out-Null
}

Write-Host "Removed service '$ServiceName'. Local data directory was left in place."
