---
title: "Single-System Limitations"
description: "Explicit scope and operational boundaries of Labrydor Core."
weight: 5
---

Labrydor Core is a complete local Agent. These are real constraints of the single-system design:

- **One Agent, one machine**: The Local Console and Local API manage only the Agent process that serves them. There is no fleet inventory, enrollment, central policy, or remote deployment.
- **Unsigned beta MSI installer**: Binaries and the `win-x64` WiX MSI installer are currently unsigned.
- **DPAPI machine-scope secrets**: A SQLite backup restored onto a different machine cannot decrypt secret values; re-enter secrets after a cross-machine restore.
- **Read-only runtime settings**: Settings shown on **Settings** are read-only in the UI; change them in `appsettings.json` / `appsettings.Production.json` and restart.
- **HTTPS for non-localhost access**: Default binding is `http://127.0.0.1:5075`. Do not expose the console on the network without TLS.
- **Crash-replay boundaries**: External receivers (HTTP, SMTP, SFTP, logs) must honor the attempt idempotency token for exactly-once delivery. Process/PowerShell/CMD actions suppress automatic replay after effect start.
- **First-scan baseline**: Files already in a watched folder when monitoring first starts are not emitted as `FileCreated` events.
- **Windows-first**: The local secret store requires Windows DPAPI.
