---
title: "Configuration Files (appsettings.json)"
description: "Complete reference for appsettings.json, appsettings.Development.json, and appsettings.Production.json."
weight: 1
---

Labrydor Agent uses standard .NET configuration layering:

1. `appsettings.json` (base defaults in the application directory)
2. `appsettings.<Environment>.json` (e.g., `appsettings.Production.json` written by the MSI/install script, or `appsettings.Development.json`)
3. Environment variables (using `__` as section separator, e.g., `Storage__DatabasePath`)
4. Command-line arguments (e.g., `--QueueProcessing:BatchSize=200`)

## Default `appsettings.json`

```json
{
  "Urls": "http://127.0.0.1:5075",
  "Storage": {
    "DatabasePath": "data/labrydor-agent.db"
  },
  "QueueProcessing": {
    "BatchSize": 25,
    "IntervalSeconds": 5
  },
  "Health": {
    "QueueWarningPendingCount": 100,
    "QueueCriticalPendingCount": 1000,
    "QueueWarningProcessingCount": 50
  },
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
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.Hosting.Lifetime": "Information"
    }
  }
}
```

## Host & Storage

| Key | Default | Description |
| --- | --- | --- |
| `Urls` | `http://127.0.0.1:5075` | Kestrel HTTP/HTTPS listen URL(s) for the Local Console and Local API. |
| `AllowedHosts` | `*` | Allowed HTTP `Host` header values. |
| `Storage:DatabasePath` | `data/labrydor-agent.db` | Path to the encrypted SQLite database. Its key is stored beside it with `.key` added to the name. Relative paths resolve against `AppContext.BaseDirectory`. Production installs set `C:\ProgramData\Labrydor\data\labrydor-agent.db` in `appsettings.Production.json`. |
| `LocalConsole:BootstrapAdminPassword` | *(unset)* | Optional initial password for `admin` console account when no console password exists in the database. Prefer `LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD`. |

## Queue, Correlation, Readiness & Polling

| Key | Default | Description |
| --- | --- | --- |
| `QueueProcessing:BatchSize` | `25` | Maximum raw filesystem events claimed per worker cycle (positive integer). |
| `QueueProcessing:IntervalSeconds` | `5` | Worker polling interval in seconds for claiming raw events (positive integer). |
| `EventCorrelation:DebounceMilliseconds` | `1000` | Debounce window for grouping raw notifications into logical events (non-negative integer). |
| `EventCorrelation:ReadinessRetryMilliseconds` | `1000` | Retry interval when a file is not yet ready (positive integer). |
| `FileReadiness:InitialDelayMilliseconds` | `1000` | Initial delay before probing a new/modified file (non-negative integer). |
| `FileReadiness:StableSizeIntervalMilliseconds` | `1000` | Interval across which file size must remain unchanged (non-negative integer). |
| `FileReadiness:QuietPeriodMilliseconds` | `1000` | Quiet period after last write before readiness succeeds (non-negative integer). |
| `Polling:IntervalMilliseconds` | `5000` | Scan interval for watches using the `Polling` monitoring provider (positive integer). |

## Health Thresholds

| Key | Default | Description |
| --- | --- | --- |
| `Health:QueueWarningPendingCount` | `100` | Pending raw event count that raises `Warning` queue pressure. |
| `Health:QueueCriticalPendingCount` | `1000` | Pending raw event count that raises `Critical` queue pressure. |
| `Health:QueueWarningProcessingCount` | `50` | In-flight processing raw event count that raises `Warning` queue pressure. |

## Retention

A `MaxRows` value of `0` disables that table's row cap while keeping age retention active.

| Key | Default | Description |
| --- | --- | --- |
| `Retention:Enabled` | `true` | Enables background retention pruning and WAL checkpoint/vacuum. |
| `Retention:InitialDelayMinutes` | `10` | Delay after Agent startup before the first retention pass. |
| `Retention:IntervalHours` | `6` | Interval between retention passes. |
| `Retention:BatchSize` | `500` | Rows deleted per transaction batch. |
| `Retention:MaxBatchesPerRun` | `20` | Maximum batches executed per retention run. |
| `Retention:BatchDelayMilliseconds` | `25` | Pause between batches to avoid starving active workflows. |
| `Retention:RawEventDays` / `RawEventMaxRows` | `30` / `1000000` | Age and row limits for raw filesystem events. |
| `Retention:LogicalEventDays` / `LogicalEventMaxRows` | `30` / `500000` | Age and row limits for logical events. |
| `Retention:WorkflowExecutionDays` / `WorkflowExecutionMaxRows` | `30` / `250000` | Age and row limits for workflow executions. |
| `Retention:ActionExecutionDays` / `ActionExecutionMaxRows` | `30` / `1000000` | Age and row limits for action attempts. |
| `Retention:AuditDays` / `AuditMaxRows` | `365` / `500000` | Separate age and row limits for audit events. Lowering `AuditDays` is audited. |
| `Retention:IncrementalVacuumPages` | `2000` | Pages reclaimed during idle incremental auto-vacuum. |
