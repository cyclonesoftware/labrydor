<#
.SYNOPSIS
    Publishes the single Labrydor Agent host (runtime + Local API/console) for Windows.

.DESCRIPTION
    There is one deployable and one Windows service. The Agent process owns the local SQLite
    database and serves the Local API and Local Console in-process. Do not publish or run
    Labrydor.LocalApi as a second production process against the same database.

.PARAMETER OutputDirectory
    Directory that receives the published files.

.PARAMETER Runtime
    Runtime identifier. Defaults to win-x64.

.PARAMETER SelfContained
    Bundle the .NET runtime with the Agent. Framework-dependent is the default.

.EXAMPLE
    .\scripts\Publish-LabrydorAgent.ps1 -OutputDirectory 'C:\Program Files\Labrydor'
#>
[CmdletBinding()]
param(
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\agent'),
    [string] $Runtime = 'win-x64',
    [switch] $SelfContained
)

$ErrorActionPreference = 'Stop'

$coreRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $coreRoot 'src\Labrydor.Agent\Labrydor.Agent.csproj'

if (-not (Test-Path -LiteralPath $project)) {
    throw "Agent project not found: $project"
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$publishArgs = @(
    'publish', $project,
    '-c', 'Release',
    '-r', $Runtime,
    '-o', $OutputDirectory,
    '--self-contained', $(if ($SelfContained) { 'true' } else { 'false' })
)

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

Write-Host "Published Labrydor Agent to $OutputDirectory"
Write-Host "Install as a Windows service with scripts\Install-LabrydorAgent.ps1"
