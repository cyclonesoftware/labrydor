---
title: "Health"
description: "Real-time health contributors for runtime, queue pressure, reconciliation, watches, workflows, and retention."
weight: 7
---

The **Health** screen (`/console/health`) reports the overall Agent health status and breaks it down across all registered health contributors.

{{< screenshot src="images/screenshots/health.png" alt="Labrydor Local Console Health" caption="Health screen displaying contributor statuses and queue/retention metrics." >}}

## Health Contributors

| Contributor | What It Monitors |
| --- | --- |
| **Runtime** | Agent host uptime, version, and process status. |
| **Queue** | Pending, processing, and failed raw event counts compared against `Health:QueueWarningPendingCount`, `Health:QueueCriticalPendingCount`, and `Health:QueueWarningProcessingCount`. |
| **Reconciliation** | Watches pending or in reconciliation, or watches whose reconciliation failed after a continuity gap. |
| **WatchControl** | Count of configured vs. operator-paused watches. |
| **WatchSession** | Active monitoring session state and provider fallback/startup errors. |
| **Workflow** | Running, failed, and waiting-for-retry workflow execution counts. |
| **Retention** | Database size (bytes), WAL size (bytes), table row counts, oldest terminal-row ages, and last retention/vacuum run status. |

An unauthenticated summary is also exposed at `GET /health`, and full contributor details are available at `GET /api/health` (authenticated).
