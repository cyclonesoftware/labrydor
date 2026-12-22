---
title: "Settings"
description: "Read-only view of runtime host settings from appsettings.json, environment variables, and retention policy."
weight: 10
---

The **Settings** screen (`/console/settings`) displays the Agent's effective runtime settings loaded at startup.

{{< screenshot src="images/screenshots/settings.png" alt="Labrydor Local Console Settings" caption="Read-only Settings view displaying Storage, Health, and Retention configuration." >}}

## Displayed Settings

All values on this screen are **read-only** in the UI. To change them, update `appsettings.json` / `appsettings.Production.json` (or environment variables) and restart the `LabrydorAgent` service:

- **Storage**: `Storage:DatabasePath`
- **Health Thresholds**: `Health:QueueWarningPendingCount`, `Health:QueueCriticalPendingCount`, `Health:QueueWarningProcessingCount`
- **Retention Policy**: `Retention:Enabled`, `Retention:IntervalHours`, `Retention:BatchSize`, and per-table day caps (`RawEventDays`, `LogicalEventDays`, `WorkflowExecutionDays`, `ActionExecutionDays`, `AuditDays`)

See [Configuration Files (`appsettings.json`)]({{< relref "/configuration/appsettings" >}}) for the complete reference of every setting and default value.
