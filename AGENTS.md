# Labrydor Core - AGENTS.md

## Repository Scope

This repository contains the public Labrydor core product: a Windows-first filesystem monitoring and automation platform for reliable single-system file workflows.

Core includes the public Agent runtime, Local Controller/API for one local Agent, core domain concepts, monitoring behavior, workflow execution, durable local processing, baseline audit/security behavior, public APIs, and public extension contracts.

Core must remain complete, useful, reliable, and secure in its own right. Do not add artificial limitations whose only purpose is to force adoption of Labrydor Enterprise.

## Core Product Scope

Core V1 should prioritize:

- Windows Agent service.
- Local Controller/API for one Agent.
- Local configuration and administration.
- Local and UNC/SMB watches.
- USN Change Journal monitoring.
- `ReadDirectoryChangesW` monitoring.
- Polling fallback.
- Event continuity detection and reconciliation.
- Event correlation and file readiness.
- Watch filters.
- Durable local queues and SQLite persistence.
- Workflow execution and retry handling.
- Core filesystem actions.
- Process, PowerShell, HTTP, SFTP, email, logging, and ZIP actions.
- Local event, action, health, and audit history.
- Public extension contracts.

## Current Implementation State

As of 2026-09-05, public core is a single-system Agent with durable configuration, in-process Local
API/console, watch session lifecycle, crash-replay-safe action attempts, bounded history retention,
smoke tests, samples, and a one-host Windows service publish path. The remaining public release work
is sustained soak testing, external-connector integration harnesses, packaging, and documentation
polish rather than missing engine foundations.

## Architecture Rules

Maintain clear layering:

```text
Labrydor.Domain
  -> Labrydor.Application
  -> Labrydor.Infrastructure
  -> the Agent host (owns the database; hosts the Local API/console in-process)
```

Domain must not directly depend on ASP.NET Core, SQLite, Windows APIs, SNMP libraries, UI frameworks, or Enterprise modules.

Filesystem event handlers must do minimal work. Durable queueing, correlation, rule evaluation, workflow scheduling, and action execution should happen off notification threads.

Agents are autonomous. A valid local configuration must continue operating without any future Enterprise Controller connection.

### Local host topology (single database owner)

The Agent process is the single owner and writer of the local SQLite database. The local management
surface — the Local API and the local console — is hosted **in the Agent process**, not as a separate
process writing the same database file. No other process writes the Agent database directly.

Management operations live in `Labrydor.Application` services (configuration, secrets, watch control,
history, diagnostics, health). The local console calls these services in-process, so a configuration
change is immediately visible to the running engine with no cross-process reload or file-lock
contention. A future Enterprise Controller consumes the *same* Application operations as a **remote
client over a versioned management contract**, never by writing the Agent database. Design that
management contract to be language-neutral so the controller (or a future non-.NET agent) is not
coupled to .NET serialization.

Do not reintroduce a second process that writes the Agent SQLite file. If a management client must run
out of process, it goes through the management contract, not the database.

### Secret custody (holder, not issuer; decrypt where used)

A secret is decrypted only in the process that executes the action using it — the Agent. The Agent seals
local secrets with DPAPI (machine scope) and resolves `secret://` references at action-execution time,
in-process. The local management surface (console and API) shows secret **references and metadata** —
names, which workflows use them, when they were last rotated — never secret **values**.

Labrydor is a **holder** of external credentials (SSH, third-party API, webhook, SFTP), not their issuer
and not their system of record. Those credentials are issued by their external systems and entered by an
operator; core stores working copies, and re-entry from the source system is the recovery path when a
machine is lost. Any key generation core performs (for example an SSH keypair) stays local to the Agent
that uses it; the private key never leaves that machine.

Do not build a central secret vault, key escrow, cross-machine replication, or a mesh key hierarchy in
core — those are Enterprise-tier concerns and do not belong in the public core. Core exposes neutral hooks
only: the `ISecretStoreProvider` contract in `Labrydor.PluginSdk` and desired-state secret delivery in
configuration packages, so an Enterprise implementation can supply a different store without forking core.

One exception: a recovery key for the Agent's own database, held only by the administrator, is allowed. It is
shown once, never stored in readable form, and must not recover saved credentials. See
`docs/decisions/ADR-0002-database-recovery-key.md`.

## Engineering Standards

Use standard .NET naming and organization:

- Types, methods, and properties use PascalCase.
- Locals and parameters use camelCase.
- Private fields use `_camelCase`.
- Async methods end with `Async`.
- Prefer one primary public type per file.

Use dependency injection for services and infrastructure dependencies. Avoid global mutable state and service locator patterns.

Use structured logging. Never log secrets, tokens, passwords, private keys, SNMPv3 secrets, enrollment secrets, license keys, or credential-bearing connection strings.

I/O-bound operations should be async through the call chain and support `CancellationToken` where practical.

Do not silently swallow exceptions. Handle, translate, retry, record, or propagate errors intentionally.

## Documentation

Public docs live as a Hugo site under `docs/` (`docs/hugo.toml`, `docs/content/`, `docs/static/`, `docs/themes/labrydor-docs/`) and must be safe for GitHub.

Whenever you add, modify, or remove features, Local Console UI screens/controls, configuration files/keys, environment variables, CLI flags, workflow actions, or operational behavior:

- Automatically update the corresponding Hugo documentation pages under `docs/content/` (including `console/`, `configuration/`, `getting-started/`, and `operations/`).
- If any Local Console UI screen, layout, or visible control changed (or a new screen was added), start `Labrydor.Agent` locally with realistic example data, open the Local Console in the browser, capture fresh 1280×800 screenshots, and update the matching PNGs in `docs/static/images/screenshots/`.
- Verify the Hugo site builds cleanly without errors (`cd docs && hugo --minify`) after documentation updates.

Significant architecture decisions should be captured as ADRs under `docs/decisions/` when public-safe.

Public core docs should distinguish target architecture from current implementation state. If a
normal user cannot complete an end-to-end workflow with the current host wiring, say so plainly and
document the intended path.

## Build And Test

Run from this repository root:

```powershell
dotnet build Labrydor.sln
dotnet test Labrydor.sln
```

Run relevant tests after changes. Add or update tests when behavior changes.

## Agent Constraints

Agents working in core must:

- Read this file before changing core.
- Inspect existing architecture before introducing new patterns.
- Avoid broad unrelated refactoring.
- Avoid new dependencies without justification.
- Preserve public/private boundary clarity.
- Keep public core independent from Enterprise.
