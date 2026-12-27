---
title: "Dashboard"
description: "Overview of Agent health, active configuration version, watch counts, and recent workflow executions."
weight: 2
---

The **Dashboard** (`/console`) is the landing screen after signing in. It gives an immediate operational snapshot of the single local Agent.

{{< screenshot src="images/screenshots/dashboard.png" alt="Labrydor Local Console Dashboard" caption="Dashboard showing Agent Health, active configuration version, watches summary, and recent workflow executions." >}}

## Screen Elements

- **Top bar**: Displays the `Single Agent` scope badge, the local machine name, the signed-in user and role, and the **Change password** and **Sign out** buttons.
- **Summary cards**:
  - **Agent Health**: Current overall health status (`Healthy`, `Warning`, `Degraded`, `Failed`, etc.) with a link to detailed health contributors.
  - **Active Configuration**: Current active configuration version number and counts of configured watches and workflows.
  - **Event Queue**: Pending, processing, and failed event counts.
- **Recent Workflow Executions**: Table of the latest workflow runs showing the workflow ID/name, triggering file path, status (`Succeeded`, `Failed`, `WaitingForRetry`, `Running`), and timestamp, with direct links into **History** traces.
