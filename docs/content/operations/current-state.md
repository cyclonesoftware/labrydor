---
title: "Current Implementation State"
description: "Summary of implemented capabilities and remaining release work in Labrydor Core."
weight: 6
---

Labrydor Core is a single-system Windows Agent with durable SQLite configuration, in-process Local Console and Local API, watch session lifecycle management, crash-replay-safe action attempts, bounded history retention, smoke tests, samples, and a WiX MSI + Windows service publish path.

## Implemented Foundation

- Windows Agent host with USN Change Journal, `ReadDirectoryChangesW`, and polling monitoring providers
- Continuity detection and local reconciliation
- Event correlation, debouncing, file readiness, and watch filtering
- Durable workflow dispatch and 15 built-in actions with retry, timeout, and idempotency tokens
- Encrypted database, DPAPI machine-scope secrets, PBKDF2-SHA256 credentials, authorization, and audit trail
- Local Console (`/console`) and authenticated Local API (`/api/*`)
- Bounded history/audit retention with WAL checkpointing and incremental vacuum
- Public `Labrydor.PluginSdk` contracts

## Remaining Release Work

- Sustained soak testing and live external-connector integration harnesses (SFTP, SMTP, HTTP)
- Signed release-candidate packaging and operator validation
