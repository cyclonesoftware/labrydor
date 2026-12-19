# Current State

## Summary

Labrydor core has completed its initial MVP execution plan set as an integrated alpha. The core engine
and authenticated Local API foundation exist, but the project still needs local productization before
it is comfortable for normal users.

Current state:

```text
Single-system Agent with local console, smoke tests, samples, and a one-host Windows service path.
```

## Implemented Foundation

- Windows Agent host.
- SQLite durability and local migrations.
- USN Change Journal, ReadDirectoryChangesW, and polling monitoring providers.
- Continuity detection and local reconciliation.
- Event correlation, debouncing, file readiness, and watch filtering.
- Durable workflow dispatch and ordered action execution with retry and timeout behavior.
- Durable per-attempt idempotency tokens, orphan recovery, replay-safe filesystem effects, downstream
  dedupe keys, and conservative process replay suppression.
- Filesystem, process, PowerShell, CMD, ZIP, HTTP, SFTP, email, structured-log, and SNMP-trap actions.
- Local encrypted secrets, credential hashing, authorization, and audit support.
- Authenticated Local API for one local Agent, hosted in the Agent process.
- Initial Local Console under `/console` with local password sign-in, watch/workflow/secrets/history/health/diagnostics/settings views, and single-Agent scope.
- Durable staged/active configuration packages in SQLite, shared in-process by the engine and Local API.
- Agent watch session lifecycle: monitors start from active configuration, pause/resume in-process, and configuration diffs restart only changed watches (with reconciliation).
- Local health, event/workflow history, diagnostics, SNMP polling, and SNMP traps.
- Bounded history/audit retention with row caps, WAL checkpointing, idle incremental vacuum, retention
  health metrics, and read-only console policy visibility.
- Windows service install/uninstall/publish scripts and operations documentation, including a ProgramData database path on install.
- Public plugin SDK and capability/extension catalog contracts.
- Agent-host smoke tests (console sign-in, watch/workflow apply, file drop, history trace) and SNMP privileged-port guards.
- Sample recipes, local smoke-test guide, release checklist, and documented single-system limitations.

## Remaining Release Gaps

- Exactly-once delivery cannot be guaranteed for HTTP, SMTP, SNMP, SFTP, or log receivers that ignore
  the attempt idempotency token.
- Process and shell actions favor duplicate prevention over automatic replay after effect start and can
  require operator review after a crash.
- Live integration harnesses for external SFTP, SMTP, HTTP, and SNMP systems remain desirable.
- The console is form-based; runtime settings remain read-only in the UI.

See [docs/operations/limitations.md](operations/limitations.md).

## Recommended Next Step

Run sustained local and external-connector soak tests, then complete release-candidate packaging and
operator validation.

The local console talks through Local Controller/API contracts and remains scoped to this Agent.
Fleet dashboards, enrollment, central deployment, SSO, advanced RBAC, HA, licensing, and premium
connectors belong outside public core.
