---
title: "Labrydor Documentation"
description: "Windows-first filesystem monitoring and durable workflow automation for single-system file operations."
---

**Labrydor** is an autonomous Windows Agent service with an in-process SQLite store, a built-in **Local Console** (`/console`), and an authenticated **Local API** (`/api/*`). It monitors local and UNC/SMB folders using USN Change Journal, `ReadDirectoryChangesW`, or polling fallback, evaluates file readiness, and executes durable workflows with crash-replay-safe attempt tokens.

{{< callout type="note" title="Single-Agent Architecture" >}}
The `Labrydor.Agent` process is the single owner and writer of the local SQLite database and hosts the Local Console and Local API in-process on `http://127.0.0.1:5075` by default.
{{< /callout >}}

## Core Capabilities

- **Multi-provider filesystem monitoring**: USN Change Journal, `ReadDirectoryChangesW` with startup snapshot catch-up, and deterministic polling fallback, with automatic continuity reconciliation.
- **Reliable event processing**: Debouncing, correlation, file-readiness evaluation (stable size and quiet period), and watch filtering.
- **Durable workflow engine**: 14 built-in actions across filesystem operations, processes/scripts, HTTP webhooks, SFTP, email, and structured logs.
- **Local operations UI**: Form-based web console with guided workflow authoring, live test confirmation, secret references (DPAPI machine-scope), history traces, health, audit, and diagnostics.
