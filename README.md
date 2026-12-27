<p align="center">
  <img src="assets/labrydor-logo.png" alt="Labrydor" width="360" />
</p>

<h1 align="center">Labrydor</h1>

<p align="center">
  <a href="https://github.com/cyclonesoftware/labrydor/actions/workflows/ci.yml"><img src="https://github.com/cyclonesoftware/labrydor/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <a href="https://github.com/cyclonesoftware/labrydor/releases"><img src="https://img.shields.io/github/v/release/cyclonesoftware/labrydor?include_prereleases&label=release" alt="Release" /></a>
  <a href="https://labrydor.cyclonesoftwaresolutions.com"><img src="https://img.shields.io/badge/docs-labrydor.cyclonesoftwaresolutions.com-0b6b68" alt="Docs" /></a>
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4" alt=".NET 10.0" />
  <img src="https://img.shields.io/badge/platform-Windows-0078D6" alt="Windows" />
  <a href="LICENSE.md"><img src="https://img.shields.io/badge/license-AGPL--3.0-blue" alt="AGPL-3.0" /></a>
</p>

**Labrydor** is a Windows-first filesystem monitoring and workflow automation platform built for reliable, durable, single-system file operations. It runs as an autonomous Windows service with an in-process SQLite store, local web console, and authenticated Local API.

---

## Features

- **Multi-Provider Filesystem Monitoring**
  - **USN Change Journal** for high-throughput local NTFS/ReFS volumes (automatically probes volume-open privileges and falls back cleanly if denied).
  - **`ReadDirectoryChangesW`** for local and UNC/SMB shares, with persisted directory snapshots for startup catch-up across service restarts.
  - **Polling fallback** for deterministic scanning on any path.
  - **Continuity & Reconciliation:** Detects missed events or journal/buffer overflows and reconciles directory state automatically.
- **Reliable Event Processing & Durable Workflows**
  - Debouncing, event correlation, file-readiness evaluation (stable size / quiet period), and watch filtering.
  - Single-writer SQLite persistence with atomic workflow/action dispatch, dispatch-time definition snapshots, crash-replay-safe attempt tokens, retry backoff, and bounded history/audit retention.
- **Built-in Workflow Actions**
  - **Filesystem:** Copy, Move, Rename, Delete, Create Directory, Zip, and Extract Zip — confined to watch/destination roots with ancestor reparse-point (junction/symlink) and Zip-Slip protection.
  - **Automation & Scripts:** Execute Process, PowerShell, and CMD actions with safe environment-variable path passing (`LABRYDOR_EVENT_PATH`) and process replay suppression.
  - **Network & Notifications:** HTTP/HTTPS webhooks (SSRF guard + IP pinning to prevent DNS rebinding), SFTP upload/download (with required SHA-256 host-key verification), SMTP Email, and Structured Logging.
- **Security & Local Operations**
  - In-process **Local Console** (`/console`) with guided workflow authoring, live test confirmation, watch control, history traces, health, diagnostics, and audit views.
  - Authenticated **Local API** (`/api/*`) with PBKDF2-SHA256 credential hashing and role-based permissions.
  - **Encrypted database** (AES-256) with a key protected by Windows. See [database encryption](docs/content/operations/database-encryption.md).
  - **Windows DPAPI** (machine-scope) encrypted secret storage using `secret://` references that are decrypted only at action-execution time and redacted from logs and results.
- **Extensible Architecture**
  - Public `Labrydor.PluginSdk` contracts for custom actions, monitors, and secret store providers.

---

## Installation (Windows MSI Installer)

The recommended way to install Labrydor on Windows 10/11 or Windows Server 2019+ is the self-contained **Windows MSI installer** (no separate .NET runtime required).

1. Download `Labrydor-Agent-<version>-win-x64.msi` (and optional `.sha256`) from [GitHub Releases](https://github.com/cyclonesoftware/labrydor/releases).
2. Run the MSI as Administrator (interactive or silent):

   ```powershell
   msiexec /i Labrydor-Agent-0.1.0-beta.1-win-x64.msi /qn
   ```

**What the installer configures:**

- Installs self-contained binaries to `C:\Program Files\Labrydor\`.
- Creates `C:\ProgramData\Labrydor\data\`, accessible only to SYSTEM, Administrators, and the service account, and writes `appsettings.Production.json` pointing `Storage:DatabasePath` to `C:\ProgramData\Labrydor\data\labrydor-agent.db` (preserved across upgrades).
- Registers the `LabrydorAgent` Windows service under the least-privilege virtual account `NT SERVICE\LabrydorAgent` with automatic restart recovery, and starts the service.
- Grant `NT SERVICE\LabrydorAgent` read (and write where workflows modify files) on your watched and destination folders, then open `http://127.0.0.1:5075/console`.
- Generates an initial `admin` password on first start. Read it from an elevated prompt in `C:\ProgramData\Labrydor\data\initial-admin-password.txt`; the file is deleted after you first sign in.

### Building the MSI Installer Locally

```powershell
.\scripts\Build-LabrydorMsi.ps1 -Version 0.1.0-beta.1
```

This publishes `Labrydor.Agent` self-contained for `win-x64` and builds `artifacts\installer\Labrydor-Agent-0.1.0-beta.1-win-x64.msi` using WiX Toolset v5.

### Alternative: Manual Publish & Service Scripts

If you prefer a framework-dependent deployment or custom service account:

```powershell
.\scripts\Publish-LabrydorAgent.ps1 -OutputDirectory 'C:\Program Files\Labrydor'
.\scripts\Install-LabrydorAgent.ps1 -BinaryPath 'C:\Program Files\Labrydor\Labrydor.Agent.exe'
```

See [Windows service operations](docs/content/operations/windows-service.md) for full service account, backup, and upgrade details.

---

## Quick Start (Development)

The Agent owns the local SQLite database and hosts the Local API and console in-process (default `http://127.0.0.1:5075`). Do not run `Labrydor.LocalApi` as a second production process against the same database file.

```powershell
New-Item -ItemType Directory -Force .\.labrydor-dev | Out-Null
$env:Storage__DatabasePath = "$PWD\.labrydor-dev\labrydor-agent.db"
$env:LABRYDOR_BOOTSTRAP_ADMIN_TOKEN = "dev-admin-token"
$env:LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD = "dev-admin-password"
dotnet run --project src\Labrydor.Agent\Labrydor.Agent.csproj
```

Verify the health endpoints:

```powershell
Invoke-RestMethod http://localhost:5075/health
Invoke-RestMethod http://localhost:5075/api/health -Headers @{ Authorization = "Bearer dev-admin-token" }
```

Open `http://127.0.0.1:5075/console` and sign in as `admin` with your bootstrap password. Follow the [local smoke test](docs/content/getting-started/local-smoke-test.md) or [incoming-log sample](samples/incoming-log/README.md) to configure a watch, drop a file, and inspect the history trace.

---

## Build & Test

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (see `global.json`).

```powershell
dotnet build Labrydor.sln -c Release
dotnet test Labrydor.sln -c Release
```

---

## Repository Layout

- `src/Labrydor.Domain` — Core domain concepts and invariants.
- `src/Labrydor.Application` — Host-agnostic application services and workflow engine.
- `src/Labrydor.Infrastructure` — SQLite persistence, action executors, DPAPI secrets, and polling.
- `src/Labrydor.Platform.Windows` — Windows USN Change Journal and `ReadDirectoryChangesW` monitors.
- `src/Labrydor.LocalApi` — Local API endpoints and Razor Pages Local Console.
- `src/Labrydor.Hosting` — Reusable Agent host: runs the Agent inside any program, with optional host modules ([guide](src/Labrydor.Hosting/README.md)).
- `src/Labrydor.Agent` — Single deployable Windows Service / console host.
- `src/Labrydor.PluginSdk` — Public extension and catalog contracts.
- `installer/Labrydor.Installer` — WiX v5 MSI installer project.
- `scripts/` — Publish, service install/uninstall, and MSI build scripts.
- `tests/` — Domain, Application, Infrastructure, LocalApi, PluginSdk, Agent smoke, and Soak tests.

---

## Documentation

Full documentation is hosted at **[labrydor.cyclonesoftwaresolutions.com](https://labrydor.cyclonesoftwaresolutions.com)**.

The documentation is built with Hugo under `docs/`. Preview it locally with:

```powershell
cd docs
hugo server
```

- [Documentation Home](docs/content/_index.md)
- [Installation & Quick Start](docs/content/getting-started/installation.md)
- [Local Console UI](docs/content/console/_index.md)
- [Configuration Files (`appsettings.json`)](docs/content/configuration/appsettings.md)
- [Environment Variables & CLI Flags](docs/content/configuration/environment-variables.md)
- [Workflow Actions Reference](docs/content/configuration/actions-reference.md)
- [Windows service operations](docs/content/operations/windows-service.md)
- [Local smoke test](docs/content/getting-started/local-smoke-test.md)
- [Crash replay and retention](docs/content/operations/crash-replay-and-retention.md)
- [Soak testing](docs/content/operations/soak-testing.md)
- [Current limitations](docs/content/operations/limitations.md)
- [Release checklist](docs/content/operations/release-checklist.md)
- [Current state](docs/content/operations/current-state.md)
- [Samples](samples/README.md)

---

## Current Limitations

Labrydor Core is a single-system Agent. Read [limitations](docs/content/operations/limitations.md) before production use:

- Opening the encrypted database on another computer needs a recovery key, which you create in Settings. Saved secrets must then be entered again.
- External exactly-once delivery for HTTP, SMTP, SFTP, and log actions depends on receivers honoring the attempt idempotency token.
- Process, PowerShell, and CMD actions suppress automatic replay after effect start to avoid blind duplicates.
- History and audit records expire according to the configured retention policy.

---

## Planned: Labrydor Enterprise (Fleet Manager)

> **Status:** Planned — **not released yet** (targeted for **Q3 2027**).

Labrydor Core is a complete, autonomous single-system Agent. For organizations managing many machines, **Labrydor Enterprise Fleet Manager** is planned to add centralized fleet inventory, secure agent enrollment, central configuration rollout and drift detection, SSO/advanced RBAC, high-availability controller failover, and enterprise connectors.

For more information and updates, visit [cyclonesoftwaresolutions.com/projects/labydorenterprise](https://cyclonesoftwaresolutions.com/projects/labydorenterprise).

---

## License

Labrydor is open-source software licensed under the [GNU Affero General Public License v3.0 (AGPL-3.0)](LICENSE.md). You are free to use, modify, and distribute it under the terms of the AGPL-3.0, provided that any distributed or network-accessible derivative works are also made available under the AGPL-3.0.
