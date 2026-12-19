# Crash Replay and Data Retention

Labrydor persists an idempotency token for every action attempt before the action effect starts. A
normal retry receives a new token. If the Agent stops while an action is running, startup recovery
requeues the workflow and retains the prior attempt number, token, and effect-start marker.

## Replay guarantees

| Action | Crash-replay behavior | Remaining boundary |
|---|---|---|
| Copy | Copies through a token-scoped temporary file; a matching final file is success on replay. | A destination changed by another actor is not treated as Labrydor's completed copy. |
| Move / rename | Missing source plus the intended existing target is success on replay. | Labrydor cannot prove who created the target after the crash. |
| Delete / create directory | Already absent / already present is success. | These operations are naturally convergent. |
| ZIP | Builds a token-scoped temporary archive and publishes it to the final name; an existing final archive is success on replay. | Another actor replacing the final archive cannot be distinguished locally. |
| Extract ZIP | Replays partial extraction with overwrite-to-final behavior and writes a token completion marker. | Files not represented by the archive are not removed. |
| HTTP | Sends the stable token as `Idempotency-Key` and the attempt number as `X-Labrydor-Attempt`. | Exactly-once requires the receiver to honor the key. Receivers that ignore it remain at-least-once. |
| SFTP | Transfers through a token-scoped temporary path and replaces the final path. | A server without atomic rename can briefly expose no final file during replacement. |
| Email | Adds `X-Labrydor-Idempotency-Key` to the message. | SMTP does not standardize deduplication; downstream mail handling must honor the header. |
| SNMP trap | Adds the token as a dedicated trap varbind. | The trap receiver must suppress duplicate tokens. |
| Structured log | Adds `attemptToken` and `attempt` properties. | A log sink may contain repeated entries unless downstream processing deduplicates the token. |
| Process / PowerShell / command | Persists “effect started” immediately before invocation. Startup suppresses replay of that attempt and fails it visibly. | This chooses duplicate prevention over automatic replay. A crash between the marker and process creation can omit an effect; operators must inspect and retry intentionally. |

Tokens and effect timestamps are visible in action history. They are correlation identifiers, not
credentials, and may be passed to downstream deduplication systems.

## Retention policy

The Agent runs retention in-process. It deletes terminal action, workflow, logical-event, and raw-event
rows child-to-parent in bounded transactions. A row with an in-flight dependent workflow is never
eligible. Audit uses its own longer policy and is never removed by a general history setting.

Defaults in `appsettings.json`:

```json
{
  "Retention": {
    "Enabled": true,
    "InitialDelayMinutes": 10,
    "IntervalHours": 6,
    "BatchSize": 500,
    "MaxBatchesPerRun": 20,
    "BatchDelayMilliseconds": 25,
    "RawEventDays": 30,
    "RawEventMaxRows": 1000000,
    "LogicalEventDays": 30,
    "LogicalEventMaxRows": 500000,
    "WorkflowExecutionDays": 30,
    "WorkflowExecutionMaxRows": 250000,
    "ActionExecutionDays": 30,
    "ActionExecutionMaxRows": 1000000,
    "AuditDays": 365,
    "AuditMaxRows": 500000,
    "IncrementalVacuumPages": 2000
  }
}
```

A maximum row value of `0` disables that row cap; age retention remains active. Lowering
`Retention:AuditDays` is logged and written to the local audit trail. The Settings console displays
the effective policy read-only.

After pruning, the Agent passively checkpoints the WAL. When no workflow is in flight it enables
SQLite incremental auto-vacuum (a one-time full `VACUUM` for an existing database), reclaims the
configured number of pages, and truncates the checkpointed WAL. Retention health exposes table counts,
oldest terminal-row ages, database bytes, and WAL bytes.
