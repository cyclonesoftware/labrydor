# Labrydor Agent — Windows Service Operations Guide

This guide covers installing, running, hardening, backing up, and upgrading the Labrydor Agent as a
single-system Windows service. It applies to the public Labrydor core product.

## Overview

The Labrydor Agent is a .NET worker process that monitors filesystems, evaluates watches, runs
workflows, and serves local operations. The **same process** hosts the Local API and Local Console.
There is one deployable and one Windows service. Do not run `Labrydor.LocalApi` as a second
production process against the Agent database.

It hosts itself as a Windows service through `AddWindowsService`, so the same build runs
interactively (for testing) or under the Service Control Manager (SCM). When run as a service it
reports the service name `LabrydorAgent` and routes lifetime logging to the Windows Event Log.

The Agent is autonomous: with a valid local configuration it keeps monitoring and processing without
any external controller.

## Prerequisites

- Windows 10/11 or Windows Server 2019+.
- The .NET runtime matching the build (self-contained publishes bundle it; framework-dependent
  publishes require the .NET 10 runtime).
- Administrator rights to install the service.

## Installing

1. Publish the Agent (one host) to a program directory, for example `C:\Program Files\Labrydor\`:

   ```powershell
   .\scripts\Publish-LabrydorAgent.ps1 -OutputDirectory 'C:\Program Files\Labrydor'
   ```

2. From an elevated PowerShell prompt, run the install script:

   ```powershell
   .\scripts\Install-LabrydorAgent.ps1 -BinaryPath 'C:\Program Files\Labrydor\Labrydor.Agent.exe'
   ```

   This registers an automatically-starting service, creates the data directory
   (`C:\ProgramData\Labrydor` by default), writes `appsettings.Production.json` next to the binary so
   `Storage:DatabasePath` is `C:\ProgramData\Labrydor\data\labrydor-agent.db`, grants the service
   account Modify on that directory, and configures automatic restart on failure.
3. Grant the service account access to the data directory and the folders you intend to watch (see
   [Service account and least privilege](#service-account-and-least-privilege)).
4. Start the service:

   ```powershell
   Start-Service LabrydorAgent
   ```

To remove the service (leaving local state intact):

```powershell
.\scripts\Uninstall-LabrydorAgent.ps1
```

## Service account and least privilege

By default the install script runs the service under the **virtual service account**
`NT SERVICE\LabrydorAgent`, which the SCM provisions automatically from the service name. This is the
recommended low-privilege identity because it has no interactive logon, no network identity by
default, and a scoped profile.

Confirm the installed logon identity before starting the service:

```powershell
Get-CimInstance Win32_Service -Filter "Name='LabrydorAgent'" | Select-Object Name, StartName
```

The default `StartName` must be `NT SERVICE\LabrydorAgent`. Older install scripts could register
LocalSystem despite documenting the virtual account. Replacing program files does not change an
existing service identity; stop and uninstall that registration, then reinstall with the corrected
script and the same data directory. The uninstall script preserves local data. Recheck watched-folder
and destination permissions under the new identity before starting it.

Grant the account only what it needs:

- **Data directory** (`C:\ProgramData\Labrydor`): read/write. The SQLite database and runtime state
  live here.
- **Watched folders**: read (and write only if workflows move/delete/rename within them).
- **Workflow destinations**: read/write on the specific destination roots your workflow actions use.
- **Nothing else.** Do not grant local administrator. The Agent needs no elevation for filesystem
  monitoring, polling, or `ReadDirectoryChangesW`.

Notes on specific capabilities:

- **USN Change Journal** monitoring reads the volume change journal. Reading the journal on a local
  NTFS/ReFS volume typically requires the account to be a member of a group with the *Manage auditing
  and security log* or backup privileges, or to run with a suitably privileged service account. If the
  USN provider cannot open the journal under a least-privilege account, the Agent automatically falls
  back to `ReadDirectoryChangesW` and then polling, so monitoring continues.
- **UNC/SMB watches** require a network-capable identity. The virtual service account authenticates to
  the network as the computer account; grant the *computer account* share/NTFS read access, or use a
  dedicated domain service account with least-privilege share rights.
- **SFTP/HTTP/email actions** need outbound network access only; no inbound firewall rule is required
  for those.
- **SNMP** is disabled by default. Enable it only if needed and restrict the listener with the host
  firewall.

To run under a dedicated domain account instead of the virtual account:

```powershell
.\scripts\Install-LabrydorAgent.ps1 -BinaryPath '...\Labrydor.Agent.exe' -Account 'DOMAIN\svc-labrydor'
```

## Local data, log, and configuration layout

Recommended production layout under `C:\ProgramData\Labrydor\`:

```text
C:\ProgramData\Labrydor\
  data\
    labrydor-agent.db        SQLite database (events, workflows, reconciliation, secrets, credentials)
    labrydor-agent.db-wal    write-ahead log (present while running)
    labrydor-agent.db-shm    shared-memory index (present while running)
  logs\                      optional file logs, if a file logger is configured
  appsettings.Production.json optional configuration overrides
```

Point the Agent at this location by setting the database path in configuration:

```json
{
  "Storage": {
    "DatabasePath": "C:\\ProgramData\\Labrydor\\data\\labrydor-agent.db"
  }
}
```

A relative `DatabasePath` is resolved against the application base directory; an absolute path (as
above) is used as-is. Keep the database on a local, reliably-flushing disk — not a network share.

## Logging configuration

- **Event Log**: when running as a service, host lifetime events go to the Windows Application event
  log under source `LabrydorAgent`. Inspect with:

  ```powershell
  Get-WinEvent -ProviderName 'LabrydorAgent' -MaxEvents 50
  ```

- **Level**: adjust `Logging:LogLevel:Default` in `appsettings.json` (or an environment-specific
  override). Use `Information` in production and `Debug` only for short troubleshooting windows.
- **Structured logs**: the Agent emits correlation-scoped structured logs (watch, workflow, execution,
  action, correlation id). Route them to a file or a collector by adding a logging provider in your
  deployment; never log secret values — the Agent already redacts known secrets from action results.

## Smoke test

After installing and starting the service:

1. Confirm the service is running:

   ```powershell
   Get-Service LabrydorAgent
   ```

2. Confirm startup in the event log (look for the "Labrydor Agent … started" information event):

   ```powershell
   Get-WinEvent -ProviderName 'LabrydorAgent' -MaxEvents 20
   ```

3. Confirm the database was created and migrated at `C:\ProgramData\Labrydor\data\labrydor-agent.db`
   (or your configured `DatabasePath`).
4. Confirm `GET /health` returns healthy, then open `http://127.0.0.1:5075/console`. Every `/api`
   route requires authentication. Follow [local-smoke-test.md](local-smoke-test.md) to configure a
   watch, drop a file, and verify history.

Known limitations, including DPAPI machine-scope for secrets, are listed in
[limitations.md](limitations.md).

## Troubleshooting

### Recover a forgotten local admin password

Stop the Windows service (or the interactive Agent) first. In a local terminal with access to the
Agent data directory, run the published Agent with the **same database path**:

```powershell
$env:Storage__DatabasePath = 'C:\ProgramData\Labrydor\data\labrydor-agent.db'
& 'C:\Program Files\Labrydor\Labrydor.Agent.exe' --reset-admin-password
```

Enter a new password at the hidden prompt. Recovery runs inside the Agent without starting its
listeners or workflow workers, resets the `admin` console password, revokes that account's API tokens
and prior console sessions, and records the operation in audit history. Other accounts, configuration,
workflows, history, and stored secrets are preserved. Restart the service and sign in as `admin`.
For automation, supply the password on standard input; do not put it in command arguments or settings.
This command requires access to an existing database and must not run alongside another Agent using it.

| Symptom | Check |
| --- | --- |
| Service will not start | Event Log source `LabrydorAgent`; verify `DatabasePath` is writable by the service account. |
| Database migration error | Ensure the data directory is writable and not on a network share; confirm the schema version is not newer than the installed build. |
| Watches report reconciliation | Expected after a continuity gap; the Agent reconciles automatically. Persistent failures usually mean the watch root is unavailable to the service account. |
| USN monitoring not used | The account may lack journal access; the Agent falls back to `ReadDirectoryChangesW`/polling. Grant journal access or accept the fallback. |
| Actions fail with `AccessDenied` | Grant the service account rights on the specific source/destination roots. |

## Backup and restore

Local durable state is the SQLite database and any configuration overrides.

**Backup** (while the service is running, using SQLite's online backup semantics):

- Prefer stopping the service briefly, then copy `labrydor-agent.db` **and** its `-wal` and `-shm`
  sidecar files together, or run a checkpoint first. Copying only the `.db` while the WAL is active can
  miss committed data.

  ```powershell
  Stop-Service LabrydorAgent
  Copy-Item C:\ProgramData\Labrydor\data\labrydor-agent.db* C:\Backups\Labrydor\ -Force
  Start-Service LabrydorAgent
  ```

- Also back up any `appsettings.Production.json` overrides.

**Restore**:

1. Stop the service.
2. Replace the `labrydor-agent.db` (and sidecars) with the backup copies.
3. Start the service. The Agent runs migrations forward if the backup is from an older schema; it
   refuses to run a database whose schema is newer than the installed build.

Secrets are encrypted at rest with Windows DPAPI under the **machine** key, so a database backup
restored on a *different* machine cannot decrypt its secrets — re-enter secrets after a cross-machine
restore. Local credential hashes restore normally.

## Upgrading

Upgrades must not destroy local durable state.

1. Back up the database (above).
2. Stop the service:

   ```powershell
   Stop-Service LabrydorAgent
   ```

3. Replace the program files with the new build (leave the data directory untouched).
4. Start the service. On first start the new build applies any pending schema migrations forward in a
   transaction; existing events, workflows, reconciliation state, secrets, and credentials are
   preserved.
5. Verify with the [smoke test](#smoke-test).

Downgrades are not supported once a newer schema migration has been applied: the Agent refuses to run
against a database whose schema version is newer than the build. Restore a pre-upgrade backup to roll
back.

## Production hardening checklist

- [ ] Run under the low-privilege virtual service account or a dedicated least-privilege domain
      account — never local administrator.
- [ ] Grant filesystem rights only on the data directory, watched folders, and specific workflow
      destination roots.
- [ ] Keep the SQLite database on a local disk; back it up on a schedule.
- [ ] Store all action credentials as secret references (`secret://name`), never inline in
      configuration; secrets are encrypted at rest with DPAPI.
- [ ] Provision Local API credentials with the least role required (ReadOnly/Auditor/Operator/Admin);
      rotate the bootstrap admin token after first use.
- [ ] Serve the Local API over HTTPS only, bound to localhost or a trusted management interface;
      every `/api` route requires authentication.
- [ ] Leave SNMP disabled unless required; when enabled, restrict the listener with the host firewall
      and use SNMPv3 with authentication and privacy.
- [ ] Set logging to `Information`; avoid `Debug` in steady state.
- [ ] Confirm automatic service recovery is configured (the install script sets restart-on-failure).
