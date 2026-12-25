<#
.SYNOPSIS
    Builds a self-contained Windows MSI installer for Labrydor Agent.

.DESCRIPTION
    Publishes Labrydor.Agent as a self-contained win-x64 binary, writes a default
    appsettings.Production.json pointing Storage:DatabasePath at C:\ProgramData\Labrydor\data\,
    and builds installer\Labrydor.Installer\Labrydor.Installer.wixproj into a signed-ready .msi.

.PARAMETER Version
    Release version, optionally with a "v" prefix or pre-release suffix (for example "0.1.0-beta.1").
    The Agent reports the full version; the MSI itself uses the numeric part. Defaults to "0.1.0".

.PARAMETER OutputDirectory
    Directory that receives the final .msi file. Defaults to core\artifacts\installer.

.PARAMETER Runtime
    Runtime identifier. Defaults to win-x64.

.EXAMPLE
    .\scripts\Build-LabrydorMsi.ps1 -Version 0.1.0
#>
[CmdletBinding()]
param(
    [string] $Version = '0.1.0',
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\installer'),
    [string] $Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'

# Strip any pre-release suffix (e.g. "0.1.0-beta.1" -> "0.1.0") because MSI ProductVersion must be numeric.
$Version = $Version -replace '^v', ''
$msiVersion = $Version -replace '-.*$', ''
if ($msiVersion -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
    throw "MSI version '$Version' (normalized '$msiVersion') must start with major.minor.patch."
}

$coreRoot = Split-Path -Parent $PSScriptRoot
$agentProject = Join-Path $coreRoot 'src\Labrydor.Agent\Labrydor.Agent.csproj'
$wixProject = Join-Path $coreRoot 'installer\Labrydor.Installer\Labrydor.Installer.wixproj'
$stagingDir = Join-Path $coreRoot 'artifacts\msi-staging'

if (Test-Path -LiteralPath $stagingDir) {
    Remove-Item -LiteralPath $stagingDir -Recurse -Force
}
New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

& dotnet publish $agentProject `
    -c Release `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    "-p:Version=$Version" `
    -o $stagingDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

$productionSettings = Join-Path $stagingDir 'appsettings.Production.json'
@'
{
  "Urls": "http://127.0.0.1:5075",
  "Storage": {
    "DatabasePath": "C:\\ProgramData\\Labrydor\\data\\labrydor-agent.db"
  }
}
'@ | Set-Content -LiteralPath $productionSettings -Encoding utf8

# Ensure trailing slash for WiX DefineConstants MSBuild property.
$publishDirProp = $stagingDir.TrimEnd('\') + '\'
& dotnet build $wixProject `
    -c Release `
    "-p:PublishDir=$publishDirProp" `
    "-p:ProductVersion=$msiVersion"
if ($LASTEXITCODE -ne 0) {
    throw "WiX MSI build failed with exit code $LASTEXITCODE."
}

$builtMsi = Join-Path $coreRoot 'installer\Labrydor.Installer\bin\x64\Release\Labrydor-Agent.msi'
if (-not (Test-Path -LiteralPath $builtMsi)) {
    throw "MSI build succeeded but '$builtMsi' was not found."
}

$targetName = "Labrydor-Agent-$Version-$Runtime.msi"
$destination = Join-Path $OutputDirectory $targetName
Copy-Item -LiteralPath $builtMsi -Destination $destination -Force

Write-Host "Built MSI installer: $destination"
