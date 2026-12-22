---
title: "Watches"
description: "Configure folder watches, monitoring providers, event filters, readiness delays, and pause/resume state."
weight: 3
---

The **Watches** screen (`/console/watches`) lists all configured filesystem watches, their active monitoring provider, pause state, and bound workflow.

{{< screenshot src="images/screenshots/watches.png" alt="Labrydor Local Console Watches list" caption="Watches list showing Incoming Invoices bound to Archive Incoming Invoices." >}}

## Watch Controls

- **Create watch** (`/console/watches/new`): Opens the Watch Editor to add a new monitored directory.
- **Edit**: Opens the Watch Editor (`/console/watches/edit`) for an existing watch.
- **Pause / Resume**: Temporarily suspends or resumes event ingestion for a specific watch without deleting its configuration. Paused state is persisted in SQLite.
- **History**: Jumps directly to **History** filtered for that watch.

## Watch Editor

{{< screenshot src="images/screenshots/watch-edit.png" alt="Labrydor Local Console Watch Editor" caption="Watch Editor configuring NI DAQ Output with Run when (File Done) and expanded file filters and monitoring." >}}

### Watch Fields

| Field | Description |
| --- | --- |
| **Watch name** | Human-readable watch name. |
| **Folder path on this Agent** | Local folder or UNC/SMB share path on the Agent machine. |
| **Workflow** | The workflow to dispatch when a matching file passes readiness evaluation. |
| **Run when** | Which filesystem events trigger the watch (`File Created`, `File Modified`, `File Deleted`, `File Renamed`, `File Done`, and directory equivalents). `File Done` watches for newly created or renamed files, coalesces streaming writes, and waits for exclusive file access (`FileShare.None`) plus quiet/stability checks before dispatching. |
| **Monitoring mode** *(under File filters and monitoring)* | `Automatic` (prefers USN Change Journal for local volumes, then `ReadDirectoryChangesW`, then `Polling`), `UsnJournal`, `ReadDirectoryChanges`, or `Polling`. |
| **Filters** *(under File filters and monitoring)* | Optional filter lines (`effect|kind|pattern|comparison|threshold|timestampUtc|attribute`). Excludes are evaluated first; if any include exists, at least one include must match. |

See the [Triggers Reference]({{< relref "/configuration/triggers-reference" >}}) for every trigger kind, monitoring mode, and readiness gate.

{{< callout type="note" title="Baseline Scan Behavior" >}}
A watch's first scan establishes a baseline: files already present when monitoring starts are not emitted as `FileCreated` events. In `ReadDirectoryChangesW` mode, subsequent restarts diff against the persisted directory snapshot to catch up on changes that occurred while the Agent was stopped.
{{< /callout >}}
