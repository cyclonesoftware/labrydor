# Current State

## Summary

Labrydor core has completed its initial MVP execution plan set as an integrated alpha. The core engine
and authenticated Local API foundation exist, but the project still needs local productization before
it is comfortable for normal users.

Current state:

```text
Feature-complete single-system engine foundation; normal-user local configuration path pending.
```

## Implemented Foundation

- Windows Agent host.
- SQLite durability and local migrations.
- USN Change Journal, ReadDirectoryChangesW, and polling monitoring providers.
- Continuity detection and local reconciliation.
- Event correlation, debouncing, file readiness, and watch filtering.
- Durable workflow dispatch and ordered action execution with retry and timeout behavior.
- Filesystem, process, PowerShell, CMD, ZIP, HTTP, SFTP, email, structured-log, and SNMP-trap actions.
- Local encrypted secrets, credential hashing, authorization, and audit support.
- Authenticated Local API for one local Agent.
- Local health, event/workflow history, diagnostics, SNMP polling, and SNMP traps.
- Windows service install/uninstall scripts and operations documentation.
- Public plugin SDK and capability/extension catalog contracts.

## Not Yet Normal-User Complete

- Active configuration is not yet persisted in a durable source shared by `Labrydor.Agent` and
  `Labrydor.LocalApi`.
- The Agent host still needs watch monitor lifecycle management that starts and reloads monitor
  sessions from active configuration.
- There is no local web console, desktop UI, or CLI yet.
- Samples, packaging, smoke tests, and release checklist material still need a hardening pass.

## Recommended Next Step

Build the local productization layer before expanding scope:

1. Durable shared configuration source.
2. Agent-side watch session lifecycle manager.
3. Local ASP.NET Core console scoped to one Agent.
4. Release smoke tests and packaging/docs cleanup.

The local console should talk through Local Controller/API contracts and remain scoped to this Agent.
Fleet dashboards, enrollment, central deployment, SSO, advanced RBAC, HA, licensing, and premium
connectors belong outside public core.
