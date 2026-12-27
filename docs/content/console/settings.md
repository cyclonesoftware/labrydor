---
title: "Settings"
description: "Network binding, the database recovery key, and the runtime settings loaded at startup."
weight: 10
---

The **Settings** screen (`/console/settings`) sets the network binding, creates the database recovery key, and displays the runtime settings loaded at startup.

{{< screenshot src="images/screenshots/settings.png" alt="Labrydor Local Console Settings" caption="Settings with network binding, the recovery key, and the values loaded at startup." >}}

## Database Recovery Key

Administrators can create a key that opens a backup of the database on another computer. It needs your password and is shown once. See [Database Encryption]({{< relref "/operations/database-encryption" >}}).

## Displayed Settings

These values are **read-only** in the UI. To change them, update `appsettings.json` / `appsettings.Production.json` (or environment variables) and restart the `LabrydorAgent` service:

- **Storage**: `Storage:DatabasePath`
- **Health Thresholds**: `Health:QueueWarningPendingCount`, `Health:QueueCriticalPendingCount`, `Health:QueueWarningProcessingCount`
- **Retention Policy**: `Retention:Enabled`, `Retention:IntervalHours`, `Retention:BatchSize`, and per-table day caps (`RawEventDays`, `LogicalEventDays`, `WorkflowExecutionDays`, `ActionExecutionDays`, `AuditDays`)

See [Configuration Files (`appsettings.json`)]({{< relref "/configuration/appsettings" >}}) for the complete reference of every setting and default value.
