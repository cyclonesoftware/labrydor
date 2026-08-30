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
- Process, PowerShell, HTTP, SFTP, email, logging, ZIP, and SNMP actions.
- Local event, action, health, and audit history.
- Public extension contracts.

## Current Implementation State

As of 2026-08-30, the public core MVP execution plan set is complete as an integrated alpha. The
runtime engine, Local API foundation, workflow actions, local security/audit, health/history/SNMP,
Windows service operations, and public plugin SDK exist.

Before core is normal-user ready, prioritize the remaining productization gap:

- Persist active configuration in a durable source shared by `Labrydor.Agent` and `Labrydor.LocalApi`.
- Add Agent-side watch monitor lifecycle management that starts and reloads monitor sessions from
  active configuration.
- Add a local user-facing administration surface. Prefer an ASP.NET Core local web console scoped to
  one Agent over a fleet-style dashboard or desktop-only UI.
- Update samples, README, packaging, smoke tests, and release checklist material.

Do not start Enterprise fleet features in core while closing these local productization gaps.

## Architecture Rules

Maintain clear layering:

```text
Labrydor.Domain
  -> Labrydor.Application
  -> Labrydor.Infrastructure
  -> hosts such as Labrydor.Agent and Labrydor.LocalApi
```

Domain must not directly depend on ASP.NET Core, SQLite, Windows APIs, SNMP libraries, UI frameworks, or Enterprise modules.

Filesystem event handlers must do minimal work. Durable queueing, correlation, rule evaluation, workflow scheduling, and action execution should happen off notification threads.

Agents are autonomous. A valid local configuration must continue operating without any future Enterprise Controller connection.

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

Public docs belong in `docs/` and must be safe for GitHub.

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
