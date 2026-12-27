---
title: "Windows Service Operations"
description: "Install, run, harden, back up, upgrade, and troubleshoot Labrydor Agent as a Windows service."
weight: 1
---

This guide covers installing, running, hardening, backing up, and upgrading the Labrydor Agent as a single-system Windows service.

## Overview

The Labrydor Agent is a .NET worker process that monitors filesystems, evaluates watches, runs workflows, and serves local operations. The **same process** hosts the Local API and Local Console. There is one deployable and one Windows service (`LabrydorAgent`). Do not run `Labrydor.LocalApi` as a second production process against the Agent database.

It hosts itself as a Windows service through `AddWindowsService`, so the same build runs interactively (for testing) or under the Service Control Manager (SCM), routing lifetime logging to the Windows Event Log.

## Prerequisites

- Windows 10/11 or Windows Server 2019+.
- The .NET 10 runtime (for framework-dependent publishes; the MSI installer and self-contained publishes bundle it).
- Administrator rights to install the service.

## Installing

### Option A: Windows MSI Installer (Recommended)

Download `Labrydor-Agent-<version>-win-x64.msi` from the release page (or build it locally with `.\scripts\Build-LabrydorMsi.ps1 -Version 0.1.0`). Run the MSI as Administrator; it installs the self-contained Agent to `C:\Program Files\Labrydor\`, creates `C:\ProgramData\Labrydor\data\`, writes `appsettings.Production.json` (preserved on upgrades), restricts `C:\ProgramData\Labrydor\` to SYSTEM, Administrators, and `NT SERVICE\LabrydorAgent`, registers `LabrydorAgent` with automatic failure recovery, and starts the service.

### Option B: Manual Publish and Script Install

1. Publish the Agent to a program directory, for example `C:\Program Files\Labrydor\`:

```powershell
.\scripts\Publish-LabrydorAgent.ps1 -OutputDirectory 'C:\Program Files\Labrydor'
```

2. From an elevated PowerShell prompt, run the install script:

```powershell
.\scripts\Install-LabrydorAgent.ps1 -BinaryPath 'C:\Program Files\Labrydor\Labrydor.Agent.exe'
```

3. Grant the service account access to the folders you intend to watch. The script restricts the data directory to SYSTEM, Administrators, and the service account.
4. Start the service:

```powershell
Start-Service LabrydorAgent
```

To remove the service (leaving local state intact):

```powershell
.\scripts\Uninstall-LabrydorAgent.ps1
```

## Service Account and Least Privilege

By default the install script runs the service under the **virtual service account** `NT SERVICE\LabrydorAgent`. Confirm the installed logon identity before starting:

```powershell
Get-CimInstance Win32_Service -Filter "Name='LabrydorAgent'" | Select-Object Name, StartName
```

Grant the account only what it needs:

- **Data directory** (`C:\ProgramData\Labrydor`): read/write. Do not give other users read access; it holds the encrypted database and its key. Protect backups of it the same way.
- **Watched folders**: read (and write only if workflows move/delete/rename within them).
- **Workflow destinations**: read/write on the specific destination roots your workflow actions use.
- **USN Change Journal**: requires volume-management/auditing privilege; under `NT SERVICE\LabrydorAgent`, `Automatic` mode falls back cleanly to `ReadDirectoryChangesW` and then polling.
- **UNC/SMB watches**: grant the computer account share/NTFS read access, or install under a dedicated domain service account (`-Account 'DOMAIN\svc-labrydor'`).

## Local Data and Configuration Layout

```text
C:\ProgramData\Labrydor\
  data\
    labrydor-agent.db        encrypted SQLite database (events, workflows, reconciliation, secrets, credentials)
    labrydor-agent.db.key    database key, protected by Windows for this computer
    labrydor-agent.db-wal    write-ahead log (present while running)
    labrydor-agent.db-shm    shared-memory index (present while running)
  logs\                      optional file logs
  appsettings.Production.json configuration overrides
```

Keep the database on a local, reliably-flushing disk — not a network share.

## Logging and Event Log

When running as a service, host lifetime events go to the Windows Application event log under source `LabrydorAgent`:

```powershell
Get-WinEvent -ProviderName 'LabrydorAgent' -MaxEvents 50
```

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Service will not start | Event Log source `LabrydorAgent`; verify `DatabasePath` is writable by the service account. If the database cannot be opened, see [Database Encryption]({{< relref "/operations/database-encryption" >}}). |
| Database migration error | Ensure the data directory is writable and not on a network share; confirm schema version is not newer than the installed build. |
| Watches report reconciliation | Expected after a continuity gap; persistent failures usually mean the watch root is unavailable to the service account. |
| USN monitoring not used | The account may lack journal access; the Agent falls back to `ReadDirectoryChangesW`/polling. |
| Actions fail with `AccessDenied` | Grant the service account rights on the specific source/destination roots. |

## Backup, Restore, and Upgrading

Stop the service briefly, copy `labrydor-agent.db` **and** its `.key`, `-wal` and `-shm` files together, plus `appsettings.Production.json`:

```powershell
Stop-Service LabrydorAgent
Copy-Item C:\ProgramData\Labrydor\data\labrydor-agent.db* C:\Backups\Labrydor\ -Force
Start-Service LabrydorAgent
```

A backup can only be opened on the computer where it was made. See [Database Encryption]({{< relref "/operations/database-encryption" >}}).

Upgrades apply pending schema migrations forward automatically on first start. Downgrades are not supported once a newer schema migration has been applied; restore a pre-upgrade backup to roll back.
