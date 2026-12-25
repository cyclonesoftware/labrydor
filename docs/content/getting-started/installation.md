---
title: "Installation & Quick Start"
description: "Install Labrydor via the Windows MSI installer, manual publish scripts, or run from source in development."
weight: 1
---

## Windows MSI Installer (Recommended)

The recommended way to install Labrydor on Windows 10/11 or Windows Server 2019+ is the self-contained **Windows MSI installer** (no separate .NET runtime required).

1. Download `Labrydor-Agent-<version>-win-x64.msi` from GitHub Releases.
2. Run the MSI as Administrator (interactive or silent):

```powershell
msiexec /i Labrydor-Agent-0.1.0-beta.1-win-x64.msi /qn
```

**What the installer configures:**

- Installs self-contained binaries to `C:\Program Files\Labrydor\`.
- Creates `C:\ProgramData\Labrydor\data\`, accessible only to SYSTEM, Administrators, and the service account, and writes `appsettings.Production.json` pointing `Storage:DatabasePath` to `C:\ProgramData\Labrydor\data\labrydor-agent.db` (preserved across upgrades).
- Registers the `LabrydorAgent` Windows service under the least-privilege virtual account `NT SERVICE\LabrydorAgent` with automatic restart recovery, and starts the service.
- Grant `NT SERVICE\LabrydorAgent` read (and write where workflows modify files) on your watched and destination folders, then open `http://127.0.0.1:5075/console`.

### First sign-in

A new install has no console account, so the Agent generates one the first time it starts.

1. From an **elevated** PowerShell prompt, read the initial password:

```powershell
Get-Content 'C:\ProgramData\Labrydor\data\initial-admin-password.txt'
```

2. Open `http://127.0.0.1:5075/console` and sign in as `admin`.
3. Save the password. The file is deleted after the first successful `admin` sign-in.

To choose your own password, or if you lose this one, use [offline password recovery]({{< relref "/console/login" >}}#recovering-a-forgotten-admin-password).

### Building the MSI Installer Locally

```powershell
.\scripts\Build-LabrydorMsi.ps1 -Version 0.1.0-beta.1
```

This publishes `Labrydor.Agent` self-contained for `win-x64` and builds `artifacts\installer\Labrydor-Agent-0.1.0-beta.1-win-x64.msi` using WiX Toolset v5.

## Manual Publish & Service Scripts

If you prefer a framework-dependent deployment or custom service account:

```powershell
.\scripts\Publish-LabrydorAgent.ps1 -OutputDirectory 'C:\Program Files\Labrydor'
.\scripts\Install-LabrydorAgent.ps1 -BinaryPath 'C:\Program Files\Labrydor\Labrydor.Agent.exe'
```

See the [Windows Service Operations Guide]({{< relref "/operations/windows-service" >}}) for full service account, backup, and upgrade details.

## Quick Start (Development)

Requires the .NET 10 SDK. From the `core/` repository root:

```powershell
New-Item -ItemType Directory -Force .\.labrydor-dev | Out-Null
$env:Storage__DatabasePath = "$PWD\.labrydor-dev\labrydor-agent.db"
$env:LABRYDOR_BOOTSTRAP_ADMIN_TOKEN = "dev-admin-token"
$env:LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD = "dev-admin-password"
dotnet run --project src\Labrydor.Agent\Labrydor.Agent.csproj
```

Verify the health endpoints:

```powershell
Invoke-RestMethod http://127.0.0.1:5075/health
Invoke-RestMethod http://127.0.0.1:5075/api/health -Headers @{ Authorization = "Bearer dev-admin-token" }
```

Open `http://127.0.0.1:5075/console` and sign in as `admin` with your bootstrap password.
