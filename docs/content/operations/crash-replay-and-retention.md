---
title: "Crash Replay & Data Retention"
description: "Idempotency tokens, crash recovery behavior per action type, and bounded SQLite retention."
weight: 2
---

Labrydor persists an idempotency token for every action attempt before the action effect starts. A normal retry receives a new token. If the Agent stops while an action is running, startup recovery requeues the workflow and retains the prior attempt number, token, and effect-start marker.

## Replay Guarantees

| Action | Crash-replay behavior | Remaining boundary |
| --- | --- | --- |
| **Copy** | Copies through a token-scoped temporary file; a matching final file is success on replay. | A destination changed by another actor is not treated as Labrydor's completed copy. |
| **Move / rename** | Missing source plus the intended existing target is success on replay. | Labrydor cannot prove who created the target after the crash. |
| **Delete / create directory** | Already absent / already present is success. | Naturally convergent. |
| **ZIP** | Builds a token-scoped temporary archive and publishes it to the final name; an existing final archive is success on replay. | Another actor replacing the final archive cannot be distinguished locally. |
| **Extract ZIP** | Replays partial extraction with overwrite-to-final behavior and writes a token completion marker. | Files not represented by the archive are not removed. |
| **HTTP** | Sends the stable token as `Idempotency-Key` and the attempt number as `X-Labrydor-Attempt`. | Exactly-once requires the receiver to honor the key. |
| **SFTP** | Transfers through a token-scoped temporary path and replaces the final path. | A server without atomic rename can briefly expose no final file during replacement. |
| **Email** | Adds `X-Labrydor-Idempotency-Key` to the message. | Downstream mail handling must honor the header. |
| **Structured log** | Adds `attemptToken` and `attempt` properties. | Downstream processing must deduplicate the token. |
| **Process / PowerShell / CMD** | Persists "effect started" immediately before invocation. Startup suppresses replay of that attempt and fails it visibly. | Chooses duplicate prevention over automatic replay; operators must inspect and retry intentionally. |

## Retention Policy

The Agent runs retention in-process. It deletes terminal action, workflow, logical-event, and raw-event rows child-to-parent in bounded transactions. A row with an in-flight dependent workflow is never eligible. Audit uses its own longer policy (`AuditDays: 365`, `AuditMaxRows: 500000`) and is never removed by general history settings.

After pruning, the Agent passively checkpoints the WAL. When no workflow is in flight it enables SQLite incremental auto-vacuum, reclaims `IncrementalVacuumPages`, and truncates the checkpointed WAL.
