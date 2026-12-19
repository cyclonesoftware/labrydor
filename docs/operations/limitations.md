# Current Single-System Limitations

Labrydor core is a complete local Agent. These are real constraints, not edition teases.

## Scope

- **One Agent, one machine.** The Local Console and Local API manage only the Agent process that
  serves them. There is no fleet inventory, enrollment, central policy, or remote deployment.
- **No Enterprise Controller in this repository.** Centralized governance, SSO, advanced RBAC,
  HA controller election, licensing, and premium connectors belong in Labrydor Enterprise.
- **No signed commercial installer.** Packaging is `dotnet publish` plus the Windows service
  scripts.

## Secrets

- Local secrets are encrypted at rest with **Windows DPAPI, machine scope**. A database backup
  restored onto a different machine cannot decrypt those values. Re-enter secrets after a
  cross-machine restore. Credential *hashes* restore; secret *values* do not.

## Console and settings

- The console is a form-based operations UI, not a visual workflow designer.
- Runtime settings shown on **Settings** (database path, health thresholds, SNMP) are
  **read-only** unless they already flow through durable configuration. Change them in
  `appsettings.json` / `appsettings.Production.json` and restart.
- Default console binding is `http://127.0.0.1:5075`. Session cookies are HTTP-only and
  SameSite=Strict; they are marked Secure only when the request is HTTPS. Do not expose the
  console on the network without TLS.
- Console sessions are checked against current credentials on every request. Removing a credential,
  rotating its console password, or changing its role requires a new sign-in. Upgrading from builds
  without session revision checks also requires existing console users to sign in again.

## SNMP

- SNMP polling is **off by default**. The default listen port is 161, which is privileged.
  The Agent will not bind UDP ports below 1024 unless `Snmp:AllowPrivilegedPort` is true and
  the process is allowed to bind that port.

## Workflow crash-replay

- Action attempts have durable idempotency tokens and startup recovery. Local filesystem actions
  converge on their intended final state; HTTP, email, SNMP, SFTP, and structured logs propagate the
  token for downstream deduplication. Exactly-once still depends on the receiver honoring that token.
- Process, PowerShell, and command actions are not replayed automatically after their durable
  effect-start marker. This prevents a blind duplicate but can omit an effect if the Agent dies between
  writing that marker and creating the process. See
  [crash-replay-and-retention.md](crash-replay-and-retention.md).

## History retention

- Retention is enabled by default: general event/execution history is 30 days and audit is 365 days,
  with separate row caps. In-flight chains are preserved. Operators with longer investigation or
  compliance requirements must raise these settings or export records before expiration.

## Monitoring

- USN Change Journal needs an account that can open the volume (an administrator or an account
  with the volume-management privilege). The default virtual service account cannot. In
  `Automatic` mode the Agent checks this when the watch starts and falls back to
  `ReadDirectoryChangesW`, then polling. An explicit `UsnJournal` watch fails to start instead.
- A watch's first scan is a baseline: files already in the folder when monitoring starts are not
  emitted as creates. This includes files dropped between activating a configuration and the
  watch session starting (up to one worker interval).
- `ReadDirectoryChangesW` (the provider the default service account uses for local folders) keeps no
  resume point. Files that arrive while the Agent is stopped, restarting or crashed are **not**
  detected after it starts again; they stay in the folder unprocessed. USN (with a privileged
  account) and polling resume from persisted state. Until restart catch-up lands, use `Polling`
  for watches that must not miss files across restarts, or reprocess leftovers manually.

## Platform

- The local secret store requires Windows DPAPI. The public Agent is Windows-first.
