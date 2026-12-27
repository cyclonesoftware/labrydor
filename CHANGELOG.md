# Changelog

All notable changes to Labrydor core are documented in this file.

This changelog follows the spirit of Keep a Changelog, but each dated section is treated as a release instead of using an Unreleased section.

## 2026-12-27

### Added

- Added a database recovery key. An administrator creates it in **Settings**, where it is shown once. With it, `--recover-database` opens a backup of the database and its key file on another computer. Saved secrets must be entered again. The console reminds administrators until a recovery key exists.
- Added a **Users** screen, where administrators add and remove console users, set their role and reset their password.
- Added **Change password** for every signed-in user. It signs the user out everywhere else.

### Changed

- The audit log now shows a changed password as `credential.password-changed` instead of `credential.created`.

## 2026-12-26

### Added

- Encrypted the Agent database, including its write-ahead log. The Agent creates a random key on first start and stores it beside the database, protected by Windows for that computer. When the database and key do not belong together, the Agent stops and changes nothing.
- Added `AgentDatabaseReader`, which opens an Agent database read-only for tools on the same computer.

### Changed

- **Breaking:** the Agent no longer opens unencrypted databases from earlier development builds, and does not convert them. Move the old database away to start with a new one.
- A database backup can no longer be opened on another computer without a recovery key. Back up the `.key` file together with the database.
- Replaced `Microsoft.Data.Sqlite` 10.0.16 with `Microsoft.Data.Sqlite.Core` 11.0.1 and `SQLite3MC.PCLRaw.bundle` 2.8.0.
- The warning for a failed action no longer contains the file path or error text, because a service writes warnings to the Windows Event Log. Both are in an *Information* message and in the console history.

## 2026-12-25

### Added

- Added `Labrydor.Hosting`, a reusable Agent host: any .NET program can now run the complete Agent with `LabrydorAgentHost.RunAsync`. Host modules can add services, console pages, endpoints and menu links under `/console/{module ID}`, always behind console sign-in.

### Changed

- Moved the Agent's startup code from `Labrydor.Agent` to `Labrydor.Hosting`. The Agent behaves as before.

## 2026-12-24

### Fixed

- Fixed the installer script tests failing in CI after every check passed: the mocked recovery failure left exit code 5 behind.
- Fixed the MSI build, which failed on an ICE60 warning and then looked for the output in the wrong folder. CI now builds the MSI and runs the installer script tests.
- Fixed new installs having no way to sign in: with no console account or bootstrap password, the Agent generates an `admin` password in `initial-admin-password.txt`, readable only by administrators and the Agent account and deleted after the first `admin` sign-in. The sign-in screen explains where to find it.
- Fixed the Agent reporting version 1.0.0: release builds now carry the release version, and development builds report `0.1.0-dev`.
- Fixed the CI failure in `LocalApiAuthTests.AdminTokenIsAccepted`: Local API test classes no longer run in parallel, so one class cannot clear another's bootstrap credential environment variables before its host starts.

### Security

- Restricted `C:\ProgramData\Labrydor` to SYSTEM, Administrators, and the service account in the MSI and install script. It previously inherited read access for all local users, who could have copied the database and decrypted its machine-scope secrets.

### Changed

- Blurred the computer name in all documentation screenshots.
- Updated test tooling: `coverlet.collector` 10.1.1, `Microsoft.NET.Test.Sdk` 18.13.0, `xunit` 2.9.3, and `xunit.runner.visualstudio` 4.0.2.
- Updated `SSH.NET` from 2026.0.0 to 2026.0.1.
- Updated CI and release workflows to `actions/checkout@v7`, `actions/setup-dotnet@v6`, and `actions/upload-artifact@v7`.
- Configured Dependabot to keep Microsoft runtime packages on the .NET 10 major version and to group related updates.

## 2026-12-21

### Changed

- Updated `README.md` and `docs/hugo.toml` to point to `https://github.com/cyclonesoftware/labrydor`, added the hosted documentation URL (`https://labrydor.cyclonesoftwaresolutions.com`) to `README.md`, and removed the stale `NOTICE` link from the License section.

## 2026-12-20

### Added

- Added the `FileDone` (`File Done`) watch event kind for workflows and watches, enabling exclusive-access (`FileShare.None`) readiness gating for newly created or renamed files so streaming writers (such as NI TDMS/DAQmx, media captures, and file transfers) complete and close their handles before dispatch; also bound `FileReadiness:RequireExclusiveAccess` in `Labrydor.Agent`.
- Added a **Watch Triggers Reference** page in `docs/content/configuration/triggers-reference.md` documenting all 9 `Run when` triggers (including `File Done`), monitoring modes, readiness gates, and filters, and aligned the Watch Editor (`/console/watches/edit`) with the Guided Workflow Editor's trigger layout (**Run when** checkboxes and **Include/Exclude file names**).

- Added a Hugo-based documentation site under `docs/` (`hugo.toml`, custom `labrydor-docs` theme matching the Local Console palette, client-side search, and `LABRYDOR-MIB.mib` download) folding in all existing markdown docs, documenting every Local Console screen with live-captured screenshots, and documenting all `appsettings.json` keys, environment variables, CLI flags, and 15 built-in workflow actions.
- Added a Network Binding section to Console Settings (`/console/settings`) allowing administrators to independently bind the Web UI (`/console`) and Local API (`/api`, `/health`) to `0.0.0.0` (all external interfaces) or `127.0.0.1` (loopback only) with configurable listen port and per-surface request filtering (schema migration 13).
- Added a self-contained `win-x64` WiX v5 MSI installer (`installer/Labrydor.Installer/`), `scripts/Build-LabrydorMsi.ps1`, and a GitHub Actions release workflow (`.github/workflows/release.yml`) that builds, tests, audits, packages the `.msi` with a `.sha256` checksum, and publishes GitHub Releases on `v*` tags.
- Added `Licensor Line of Business:` to `NOTICE` under PolyForm Shield 1.0.0 covering Labrydor filesystem monitoring, workflow automation, and enterprise fleet management.
- Added the public Labrydor logo (`assets/labrydor-logo.png`), GitHub CI/release/platform/license badges, and a Planned Enterprise Fleet Manager (Q3 2027) section to `README.md`.

### Fixed

- Fixed SFTP server identity verification: `SftpTransferActionExecutor` and `SshNetSftpTransferClient` now require `sftpHostKeyFingerprint` (SHA-256 base64 or hex) and validate the server host key in `HostKeyReceived` before authentication, failing closed (`HostKeyRejected`) on mismatch.
- Fixed HTTP outbound SSRF guard bypasses: `OutboundTargetGuard.IsNonPublic` now normalizes IPv4-mapped IPv6 addresses (`::ffff:*`) and blocks `0.0.0.0/8` and CGNAT `100.64.0.0/10`, and `HttpRequestActionExecutor` pins `SocketsHttpHandler.ConnectCallback` to the validated IP addresses to prevent DNS rebinding.
- Fixed non-atomic workflow and action dispatch persistence: `IWorkflowExecutionStore.CreateWorkflowExecutionAsync` (`SqliteWorkflowExecutionStore`) now commits the `workflow_executions` row and all `action_executions` rows in a single SQLite transaction.
- Fixed queued and retrying workflow executions reading live configuration: `WorkflowDispatcher` now persists a `definition_snapshot_json` snapshot (schema migration 12) on `workflow_executions`, and `WorkflowExecutionRunner` executes against that snapshot instead of live `EffectiveConfiguration`.
- Fixed `ReadDirectoryChangesW` watches missing files created, modified, or deleted while the Agent is stopped: `ReadDirectoryChangesScanCycle` now persists directory snapshots via `IDirectorySnapshotStore` (`ReadDirectoryChangesW` provider key) and performs a startup catch-up diff filtered by the watch's configured event kinds.

### Changed

- Updated the Hugo documentation site (`docs/`) theme header, Local Console navigation docs, and all 12 captured UI screenshots (`docs/static/images/screenshots/*.png`) to match the updated Local Console logo and grouped sidebar menu.
- Switched `core` license from PolyForm Shield 1.0.0 to **GNU Affero General Public License v3.0 (AGPL-3.0)** (`LICENSE.md`), simplified `NOTICE`, and updated the `README.md` license badge and section.
- Retargeted all projects from `net9.0` to `net10.0` (.NET 10 LTS, supported to November 2028; .NET 9 support ended 2026-11-10) and updated Microsoft packages to 10.0.16. Added `global.json` requiring a .NET 10 SDK, moved CI to .NET 10, and updated build paths and runtime prerequisites in the docs and soak harness.
- Changed the copyright holder in `NOTICE` to MP Technology Group LLC D/B/A Cyclone Software Solutions.

### Removed

- Removed SNMP polling, trap publishing, the `SendSnmpTrap` workflow action, the `Lextm.SharpSnmpLib` dependency, `Snmp` configuration/Console settings, and `LABRYDOR-MIB` / SNMP documentation (because Labrydor will not register an IANA Private Enterprise Number).

## 2026-12-19

### Added

- Added the PolyForm Shield License 1.0.0 (`LICENSE.md`), the required copyright notice (`NOTICE`), and a License section in the README. Core is source-available: free to use, modify and share, but not to provide a competing product.
- Added a NuGet dependency advisory gate: restore audits direct and transitive packages and, with warnings as errors, fails on moderate or higher advisories (unreachable advisory data stays a warning for offline builds).
- Added a GitHub Actions CI workflow (Windows: restore with audit, Release build, tests, explicit transitive vulnerability report, weekly scheduled re-check) and Dependabot updates for NuGet packages and Actions.
- Added the `Labrydor.Soak` sustained-load harness, which drives the real Agent with steady and burst file streams and optional hard kills, samples resource use, and verifies exactly-once delivery, terminal workflow states and memory trend. Added the soak-testing operator guide.

### Fixed

- Fixed filesystem actions treating `{event.path}`, `{event.previousPath}` and `{watch.root}` as literal text. The console pre-fills `source={event.path}`, so guided Copy, Move and Rename steps failed with `SourceMissing`. Path parameters now expand these tokens and still pass root-confinement and reparse-point checks.
- Fixed Delete file ignoring its configured `path` parameter and deleting the triggering file instead.
- Fixed PowerShell command injection when event-path interpolation is enabled: PowerShell treats typographic quotes (U+2018–U+201B) as string delimiters, so a crafted file name could escape the quoted literal. Tokens now become references to reserved `LABRYDOR_*` environment variables, so the path never enters the script text.
- Fixed CMD actions corrupting every command that contains double quotes (including all interpolated paths) because .NET argument escaping is not understood by `cmd.exe`. The command line is now passed verbatim, and interpolated paths expand from environment variables inside quotes.
- Fixed workflows running for event kinds the watch did not select. Reconciliation and polling rescans report every change (including deletes); dispatch now filters by the watch's event kinds, so moving a file out of a `FileCreated` watch no longer starts a second, failing workflow.
- Fixed automatic monitor selection choosing the USN journal when the account cannot open it. The default virtual service account is denied, which made every watch report Degraded and run a full rescan on every worker cycle. USN now probes access when a watch starts, so automatic selection falls back to ReadDirectoryChangesW as documented.
- Fixed stopping a ReadDirectoryChangesW session hanging until the next change in the folder (service stop, watch pause or edit). The pending read is now cancelled before the handle closes.
- Ignored `.labrydor-dev/` runtime state so the local database and logs cannot be committed by accident.

## 2026-09-27

### Added

- Added guided workflow setup with folder triggers, action-specific forms, reorder/duplicate/remove controls, browser-local drafts, field validation, explicit real-test confirmation, and review before activation.
- Bound activation to the exact validated draft and current configuration version; preserved action identifiers, custom parameters, existing watch settings, filters, and ownership. Added watch history links and a guided workflow operator guide.
- Added 12 authoring and HTTP regression cases covering preservation, invalid fields, watch creation, stale versions, review tampering, role enforcement, and real-test effects; updated the Agent smoke test to use guided activation.

## 2026-09-26

### Added

- Added an offline `--reset-admin-password` Agent command with hidden terminal input or standard input, audited credential replacement, revocation of prior admin API tokens and console sessions, and a recovery regression test.

### Fixed

- Excluded LocalApi library application settings from build/publish output so the Agent owns host configuration and Windows publishing no longer fails with duplicate files.
- Explicitly selected the virtual service account during default installation, matched directory ACLs to the actual selected credentials, and rejected cancelled credential prompts and failed recovery configuration.
- Revalidated console sessions against current credentials on every request. Credential deletion, password rotation, and role changes reject old cookies; existing cookies without a credential revision require a new sign-in. Added eight security regression cases and installer account-selection checks.

## 2026-09-05

### Added

- Added durable action-attempt idempotency tokens and effect-start timestamps to workflow history, with startup recovery that requeues orphaned running workflows while preserving the active attempt identity.
- Added crash-replay strategies across core actions: convergent filesystem effects, token-scoped copy/ZIP/SFTP staging, HTTP `Idempotency-Key`, SMTP and structured-log token metadata, an SNMP token varbind, and visible suppression of already-started process/shell attempts.
- Added schema migrations 10 and 11 for action attempt state, retention maintenance state, and prune indexes.
- Added configurable age and row-cap retention for raw events, logical events, workflows, actions, and independently governed audit history; pruning runs child-to-parent in bounded batches and preserves in-flight chains.
- Added WAL checkpointing, idle incremental vacuum, retention table/age/database-size health metrics, read-only console retention settings, and audited warnings when audit retention is lowered.
- Added crash-injection, token lifecycle, orphan recovery, filesystem replay, bounded prune, referential safety, row-cap, audit separation, and vacuum tests.
- Added Agent-host smoke tests that sign in to the Local Console, apply a watch and `WriteStructuredLog` workflow, drop a file, and assert the durable event, logical event, succeeded workflow, action result, and history trace in the same process.
- Added sample recipes (`samples/incoming-log`, `samples/copy-on-arrival`), a local smoke-test guide, a local release checklist, documented single-system limitations, and `scripts/Publish-LabrydorAgent.ps1` for the one-host deployable.
- Added `Snmp:AllowPrivilegedPort` (default false) so the SNMP listener does not bind UDP ports below 1024, including 161, unless the operator explicitly allows it.
- Added schema migration version 9 so API tokens and console passwords may share a name (both bootstrap as `admin`) without overwriting each other.

- Added the first single-Agent Local Console under `/console`, served by the Agent/Local API host with Razor Pages, local password sign-in, secure session cookies, anti-forgery-protected forms, navigation for Dashboard, Watches, Workflows, History, Secrets, Health, Audit, Diagnostics, and Settings, plus clear local-machine scope.
- Added console-backed watch create/edit/apply, pause/resume, folder access testing, and live sample-path filter evaluation using the real `WatchFilterEvaluator`; local configuration apply now stages and activates atomically with optimistic active-version checks.
- Added console secret management that lists only secret names, stores/replaces/deletes values without rendering saved values, and exposes `secret://name` references for workflow action forms.
- Added a schema-driven workflow editor for ordered action steps, safe defaults and warnings for risky action parameters, destructive/overwrite confirmation checks, inline secret capture, and one-file workflow test runs through the registered action executors.
- Added queryable, paged history APIs in the Application/persistence layer for raw events, logical events, and workflow executions with watch/status/path/time filters, then used them from the console history page.
- Added schema migration version 8 for credential kinds and history indexes so API bearer tokens and console password credentials remain distinct.
- Added `WatchSessionManager` so the Agent starts one monitor session per active watch, diffs configuration by watch id and monitor shape, and only starts, stops, or restarts the watches that actually changed.
- Configuration-driven session restarts report lost continuity so Plan 7 reconciliation covers the gap between stop and start. Operator pause/resume uses the session pause API in-process and does not restart unrelated watches.
- Missing watch roots and provider-selection failures become health findings (`WatchRootUnavailable`, `WatchProviderUnavailable`) instead of crashing the Agent loop.
- Wired activation and pause/resume through the Local API into the session manager, and added a watch-session health contributor.
- Added deterministic fake-provider tests for start/pause/diff/restart/reconciliation, plus polling-provider tests that enqueue a real file create from a temporary directory.

### Changed

- Updated operations/current-state documentation with the honest per-action replay guarantee boundary and the default 30-day history / 365-day audit retention policy.
- Fixed Local Console styling when hosted by the Agent by giving console static assets a stable `/_content/Labrydor.LocalApi` base path, mapping .NET static-asset endpoints, and smoke-testing the stylesheet response.
- Console session cookies use `LabrydorConsole` with `CookieSecurePolicy.SameAsRequest` so HTTP localhost (`http://127.0.0.1:5075`) can sign in. `__Host-` cookies require Secure and blocked that default path.
- `Install-LabrydorAgent.ps1` writes `appsettings.Production.json` next to the published binary with a ProgramData database path and grants the service account Modify on the data directory.
- The Agent host binds event-correlation, file-readiness, and polling intervals from configuration so smoke tests can run without multi-second delays.

## 2026-09-04

### Added

- Added a durable SQLite `IConfigurationSource` that persists staged and active configuration packages (not only version metadata) using the same camelCase document shape as the Local API request body, with format version 1 and local schema migration 7 (`configuration_packages`).
- Hosted the Local API in the Agent process so one process owns the local database writer, WAL readers, and migrator. An activated configuration is visible to the running engine immediately through the shared in-process source.
- Added round-trip tests for value-object wrappers, kind-dependent watch filters, and action parameter maps; SQLite restart, out-of-order promotion, and rollback-preservation tests; and Local API tests that stage/activate then recover the package after a host restart.

### Changed

- Replaced the in-memory configuration source in `Labrydor.Agent` and `Labrydor.LocalApi` with the durable SQLite source. `Labrydor.LocalApi` remains a test/development host; production Local API traffic is served by the Agent on `http://127.0.0.1:5075`.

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

