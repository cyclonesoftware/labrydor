---
title: "History"
description: "Inspect raw filesystem events, correlated logical events, workflow executions, and action attempt traces."
weight: 5
---

The **History** screen (`/console/history`) provides end-to-end observability from the initial filesystem notification to individual action attempt outcomes.

{{< screenshot src="images/screenshots/history.png" alt="Labrydor Local Console History" caption="History view showing processed FileCreated and FileModified events for invoice-2026-12-001.txt." >}}

## Execution Chain

Every monitored change follows a durable trace chain stored in SQLite:

```text
Raw filesystem event → Logical event → Workflow execution → Action attempt(s)
```

- **Raw Events**: Individual notifications from USN Change Journal, `ReadDirectoryChangesW`, or Polling, with processing status (`Pending`, `Processing`, `Processed`, `Failed`).
- **Logical Events**: Debounced and correlated events that passed file-readiness evaluation and watch filtering.
- **Workflow Executions**: Dispatched workflow runs with status (`Pending`, `Running`, `WaitingForRetry`, `Succeeded`, `Failed`) and execution timestamps.
- **Action Attempts**: Ordered action results, including the durable `attemptToken` (idempotency key), attempt number, duration, and redacted result or error message.

History records are automatically bounded by the configured [Retention Policy]({{< relref "/operations/crash-replay-and-retention" >}}).
