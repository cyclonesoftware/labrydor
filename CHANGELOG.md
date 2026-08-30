# Changelog

All notable changes to Labrydor core are documented in this file.

This changelog follows the spirit of Keep a Changelog, but each dated section is treated as a release instead of using an Unreleased section.

## 2026-08-30

### Added

- Added `docs/current-state.md` and linked it from the README so the implemented foundation and remaining normal-user productization gaps are explicit.
- Added Windows Service hosting: the Agent host now calls `AddWindowsService` (a no-op when run interactively or off Windows) so the same build runs under the Service Control Manager and routes lifetime logging to the Windows Event Log.
- Added `Install-LabrydorAgent.ps1` / `Uninstall-LabrydorAgent.ps1` scripts (automatic start, low-privilege virtual service account, restart-on-failure, data-directory creation, uninstall that preserves local state) and a Windows service operations guide under `docs/operations/` covering service account and least-privilege, data/log/config layout, logging, smoke test and troubleshooting, backup/restore, upgrade, and a production hardening checklist.
- Added `Labrydor.PluginSdk`: a standalone public extension-contracts project (no dependency on core, infrastructure, or host internals) with provider contracts for workflow actions, notifications, secret stores, local configuration, event export sinks, and health contributors, plus `ProviderMetadata` and the `LabrydorCapability` model.
- Added `ICapabilityCatalog`/`LocalCapabilityCatalog` and `IExtensionCatalog`/`LocalExtensionCatalog` that report which capabilities have registered providers and which are missing — availability is pure provider presence with no license or entitlement logic — and registered both catalogs in the Agent host so they reflect whatever plugin providers are installed.
- Added a plugin-SDK README and `Labrydor.PluginSdk.Tests` with a sample extension and compatibility tests for provider contracts, available/missing capability reporting, and the extension catalog.
- Added secure process, PowerShell, and command action executors for `ExecuteProcess`, `ExecutePowerShell`, and `ExecuteCommand`, registered in the Agent host.
- Added a shared external process launcher with structured argument passing, optional working directory and environment variables, cancellation/timeout handling that terminates process trees where practical, exit-code capture, bounded stdout/stderr capture, and result redaction for sensitive configured values.
- Added safeguards that block event-path interpolation into PowerShell/CMD script content by default, while still allowing event paths to be passed safely as structured process arguments or explicitly escaped PowerShell/CMD literals.
- Added Infrastructure tests for structured event-path arguments, blocked script interpolation, explicit PowerShell escaping, output truncation/redaction, and process timeout handling.
- Added the local security foundation: a `SecretReference` (`secret://name`) model, an `ISecretStore` with a Windows DPAPI-backed implementation that encrypts values at rest and lists names only, and a `SecretRedactor` for masking known secret values in logs, responses, exceptions, and audit diffs.
- Added local management authentication and authorization: `LocalRole` (Admin/Operator/Auditor/ReadOnly), a deny-by-default `LocalAuthorizationPolicy`, PBKDF2 token hashing, a constant-time `LocalAuthenticator` over a SQLite credential store, and a single server-side `LocalRequestAuthorizer` gate.
- Added an audited secret and credential management layer (`LocalSecretService`, `LocalCredentialService`, `LocalAuditWriter`) that records security-sensitive changes by name only and never writes secret values, plus local schema migration version 5 (`local_secrets`, `local_credentials`).
- Added network-facing action executors: an HTTP/HTTPS action with allowed-scheme enforcement, an opt-in SSRF guard that blocks private/loopback/link-local targets by default, no auto-follow of redirects, secret-reference credentials, and retryable-vs-permanent status mapping; a send-email action (SMTP) that resolves credentials from secrets and never logs them; and a write-structured-log action.
- Added an SFTP transfer action behind an `ISftpTransferClient` abstraction with path confinement and secret-based credentials, plus a concrete SSH.NET-backed transport (`SshNetSftpTransferClient`) on SSH.NET 2026.0.0 — the version that patches advisory GHSA-q939-rpr3-3284 (earlier versions were correctly blocked by NuGetAudit); the action still reports a clear unavailable result if no transport is registered.
- Added the authenticated single-Agent Local Controller API: view/validate/stage/activate configuration, list watches with paused state, pause/resume watches, view workflow and event history, view the audit log, export diagnostics, and manage secrets and credentials — every `/api` route enforced by the server-side authorizer while `/health` stays public, plus one-time admin bootstrap via `LABRYDOR_BOOTSTRAP_ADMIN_TOKEN` and local schema migration version 6 (`watch_control`).
- Added tests for secret parsing/redaction, authorization mapping, token hashing/verification, DPAPI round-trip and encryption-at-rest, credential/secret/watch-control stores, the network actions (SSRF classification, HTTP status mapping, redirect blocking, secret resolution and redaction), the local configuration/watch-control/authorizer use cases, and end-to-end Local API authentication and authorization enforcement.
- Added a local health snapshot model with contributors for runtime, durable queue pressure, watch control, reconciliation, and workflow/action counts. Overall status is the worst contributor; queue pressure is first-class (warning then critical) so operators can see an event storm before the Agent is failed.
- Added local history readers that join raw filesystem events, logical events, workflow executions, and action attempts so an admin can trace one file through the pipeline, plus Local API endpoints for recent raw/logical events, execution detail, and traces.
- Added structured correlation IDs on correlation, dispatch, and action-execution logs (`RawEventId`, `LogicalEventId`, `CorrelationId`, `WatchId`, `WorkflowExecutionId`, `ActionId`, `Path`) so log lines can be joined to local history.
- Added local SNMPv2c/v3 polling and traps behind Application interfaces: pollable node/watch/queue/workflow/action metrics, operational traps on health/queue/watch transitions, automatic workflow/action-failure traps, and a `SendSnmpTrap` workflow action. Community strings and SNMPv3 secrets are secret references and are never logged. MD5/SHA1/DES are rejected; v3 uses SHA-2 and AES.
- Added a draft LABRYDOR-MIB (placeholder enterprise OID `1.3.6.1.4.1.61123`) describing pollable scalars and trap varbinds that identify node, watch, workflow/action, path, and error.
- Added tests for health aggregation and queue-pressure thresholds, raw-to-action history traces, trap payload context, SNMP GET/GETNEXT composition, and the SendSnmpTrap action.

### Changed

- Updated the README Local API description and smoke-test instructions now that local API authentication exists.
- Removed stale SFTP deferred-transport comments now that the SSH.NET-backed SFTP transport is registered.
- Updated core `AGENTS.md` guidance to reflect the completed MVP plan set and the next local productization priorities.

## 2026-08-29

### Added

- Added the `ReadDirectoryChangesW` monitoring provider in `Labrydor.Platform.Windows` for Windows local and UNC/SMB paths.
- Added native directory notification reading with a 64 KB-safe buffer cap for network watches, `FILE_NOTIFY_INFORMATION` parsing, rename old/new pair coalescing, and provider-neutral raw filesystem event translation.
- Added continuity handling so buffer overflows and `ERROR_NOTIFY_ENUM_DIR` report lost continuity for reconciliation, while unavailable paths and network interruptions report degraded continuity.
- Registered the ReadDirectoryChangesW provider in the Agent host between USN and polling so automatic local monitoring prefers USN then ReadDirectoryChangesW then polling, and UNC monitoring prefers ReadDirectoryChangesW then polling.
- Added deterministic ReadDirectoryChangesW tests for event translation, rename pairing, buffer overflow/lost continuity, network interruption/degraded continuity, provider selection support, an opt-in native local smoke test gated by `LABRYDOR_RUN_RDCW_INTEGRATION=1`, and an opt-in UNC smoke harness gated by `LABRYDOR_RUN_RDCW_UNC_INTEGRATION=1` plus `LABRYDOR_RDCW_UNC_PATH`.
- Added event continuity and reconciliation: a durable per-watch reconciliation state machine (`ReconciliationStatus`, `WatchReconciliationState`, `IWatchReconciliationStateStore`) so a continuity gap detected before a crash is still reconciled after restart.
- Added `ReconciliationMonitorContinuityReporter`, which replaces the no-op continuity reporter in the Agent host so a lost or degraded continuity report durably marks the affected watch as needing reconciliation; a later continuous report never clears the requirement on its own.
- Added a bounded, cancellation-aware reconciliation inventory scanner (`IDirectoryInventoryScanner`, `FilesystemDirectoryInventoryScanner`) reusing the shared directory scanner, and a per-watch reconciliation baseline store (`IReconciliationInventoryStore`, `SqliteReconciliationInventoryStore`).
- Added `WatchReconciler`, which inventories the watch root, compares it against the baseline, and enqueues recovered create/modify/delete/rename events through the existing raw-event sink; a missing or bounded root fails the reconciliation (the watch stays unhealthy with a reason) rather than being marked healthy against an incomplete view.
- Added `WatchReconciliationCoordinator` and a configuration-backed target resolver that reconcile every outstanding watch on Agent startup and each processing pass, so reconciliation survives restarts and retries once an unavailable root returns.
- Added local schema migration version 3 with `watch_reconciliation_state` and `reconciliation_inventory` tables, and `Watch.MarkReconciled`/`Watch.MarkReconciliationFailed` domain transitions that only allow a watch to leave reconciliation into healthy or failed.
- Added deterministic and end-to-end reconciliation tests covering journal-wrap and notification-overflow continuity gaps, missing/bounded directories, incompatible baselines, recovered-event generation over a real filesystem, restart-during-reconciliation recovery, and the mid-run concurrent-request state transitions.
- Added event correlation and file readiness: raw queue events now flow through `FilesystemEventCorrelationHandler` into durable logical filesystem events instead of the previous no-op handler.
- Added configurable debounce/readiness options, correlation IDs, pending logical-event coalescing, and durable raw-event source links so duplicate raw notifications can share one logical event while preserving traceability.
- Added `FileReadinessEvaluator`, `LogicalFilesystemEventReadinessProcessor`, and the filesystem readiness probe for initial delay, stable size, quiet modification, minimum age, and optional exclusive-access checks before logical events become ready.
- Added local schema migration version 4 with logical-event correlation/readiness metadata and the `logical_filesystem_event_sources` table.
- Wired the Agent loop to promote due logical events to ready on each processing pass, so pending readiness survives process restart.
- Added Application and SQLite tests for raw-to-logical correlation, duplicate coalescing, rename previous-path preservation, large-file/stable-size readiness, exclusive-access deferral, readiness restart recovery, due readiness queries, and source raw-event persistence.
- Added watch filtering: a domain filter model (`WatchFilter` with wildcard, extension, path, regex, size, age, timestamp, and attribute kinds) on `WatchDefinition`, plus an include/exclude evaluator with exclude precedence.
- Added regex-timeout safety, a non-backtracking glob matcher, a path canonicalization helper for the filtering trust boundary, and case-insensitive Windows matching; filter evaluation returns a structured decision so excluded and errored events are visible and never silently dropped.
- Added watch-filter validation to the configuration validators (required patterns, valid regex, comparison/threshold, timestamp, and attribute operands).
- Added the durable workflow engine: `WorkflowDispatcher` converts eligible logical events into workflow executions using the watch filters as the eligibility gate (excluded events become `Filtered`, filter errors fail the event visibly), and dispatch is idempotent so a crash cannot create a duplicate execution.
- Added `WorkflowExecutionRunner`, which runs a workflow's actions in order with a per-action timeout, exponential-backoff retries, structured per-action results, and durable progress so a restart resumes at the first unfinished action.
- Added controlled concurrency (agent-wide degree of parallelism plus per-action-kind caps via `KeyedConcurrencyLimiter`) so an event storm cannot spawn unbounded actions, plus the action executor contract (`IWorkflowActionExecutor`, `WorkflowActionContext`, `WorkflowActionResult`) and registry.
- Added workflow store queries for runnable executions (pending, running, or due-for-retry) and logical-event dispatch queries/transitions, and per-action parameters on `WorkflowActionDefinition`.
- Added safe core filesystem action executors — copy, move, rename, delete, create directory, zip, and extract zip — that confine every path to the watch/destination roots, canonicalize away path traversal, refuse to follow reparse points (symlinks/junctions), prevent zip-slip on extraction, honor fail/skip/overwrite conflict policies, and return structured, auditable result codes.
- Registered watch filtering, the workflow dispatcher/runner, and all filesystem action executors in the Agent host, and wired the Agent loop to dispatch and advance workflows on each processing pass.
- Added tests for filter matching/precedence/regex-timeout, dispatch eligibility and idempotency, ordered execution with retry/timeout/restart-resume, concurrency limiting, and end-to-end filesystem actions including root-escape and zip-slip prevention over temporary directories.

## 2026-08-28

### Added

- Added `Labrydor.Platform.Windows` as the public Windows platform boundary for native filesystem monitoring integrations.
- Added the USN Change Journal monitoring provider with Windows interop for querying and reading the journal, NTFS/ReFS local-volume gating, durable checkpoint persistence through the existing checkpoint store, restart replay from the saved USN, and journal identity/wrap loss detection that reports lost continuity for reconciliation.
- Added USN event translation into provider-neutral raw filesystem changes and Agent host registration so automatic local monitoring can select USN before the polling fallback.
- Added deterministic USN tests for baseline checkpointing, restart replay, journal identity change, journal wrap/loss detection, provider UNC rejection, and an opt-in Windows journal smoke test gated by `LABRYDOR_RUN_USN_INTEGRATION=1`.

## 2026-08-27

### Added

- Added the Agent-side monitoring provider abstraction so local and UNC paths can be watched without leaking Windows-specific APIs into Domain or Application.
- Added `IFilesystemMonitor` (a provider for one monitoring mode) and `IFilesystemMonitorSession` (a per-watch running monitor with pause, resume, stop, disposal, and a health snapshot).
- Added `IFilesystemMonitorSelector` and `FilesystemMonitorSelector`, which pick a provider from the requested mode and path kind: explicit modes must be served exactly, and automatic selection prefers USN then ReadDirectoryChangesW then polling for local paths, and skips USN for network (UNC) paths.
- Added `MonitorTarget` (a provider-neutral watch description with `MonitorTarget.ForWatch`) and `MonitorPathClassifier` for local vs UNC classification.
- Added the raw-event ingestion surface: `RawFilesystemChange`, `IRawFilesystemEventSink`, the `RawFilesystemEventAdapter`, and `DurableRawFilesystemEventSink`, which normalizes raw provider changes into the durable raw-event queue so notification handlers only enqueue and report continuity.
- Added continuity and health contracts: `MonitorContinuityStatus`, `MonitorContinuityReport`, `MonitorSessionState`, `MonitorHealthSnapshot`, `IMonitorContinuityReporter`, and the placeholder `NoOpMonitorContinuityReporter`.
- Added `MonitorProviderNotFoundException` for selection failures.
- Wired the monitoring selector, raw-event sink, and continuity reporter into the Agent host so future providers depend only on the public contracts.
- Added Application tests for path classification, provider selection (explicit, automatic local/UNC, fallback, and no-provider failures), durable-sink adaptation and continuity forwarding, and the session lifecycle including cancellation and continuity-failure propagation.
- Added the polling monitor provider (`PollingFilesystemMonitor`) — the first concrete `IFilesystemMonitor`, a deterministic fallback that works on any path kind so the full pipeline can be exercised before Windows-native providers exist.
- Added the directory snapshot model (`DirectorySnapshot`, `DirectorySnapshotEntry`) with a format version, a pure snapshot diff engine (`DirectorySnapshotDiffer`) that detects create/modify/delete and conservatively infers file renames, and `PollingMonitorOptions` for interval, recursion, and a bounded scan cap.
- Added durable snapshot persistence: `IDirectorySnapshotStore` with a `DirectorySnapshotLoad` result that distinguishes a cold start (not found) from lost state (incompatible), a SQLite implementation (`SqlitePollingSnapshotStore`), and a `monitoring_snapshots` schema migration (local database schema version 2).
- Added the polling cycle engine (`PollingScanCycle`) and its session wrapper (`PollingFilesystemMonitorSession`) with a bounded, cancellable directory scan; a missing prior snapshot establishes a baseline, while an incompatible snapshot rebuilds the baseline and reports lost continuity so reconciliation runs rather than silently succeeding.
- Registered the polling provider, snapshot store, and options in the Agent host so automatic selection can use polling.
- Added tests using temporary directories covering create/modify/delete detection, checkpoint preservation across a simulated restart, incompatible-snapshot reconciliation, missing-root and bounded-scan degraded continuity, snapshot store round-trip/overwrite/clear/incompatibility, and the polling session lifecycle.
