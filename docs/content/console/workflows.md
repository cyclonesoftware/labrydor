---
title: "Workflows"
description: "Author, validate, test, and activate ordered multi-step workflows with guided setup and event path interpolation."
weight: 4
---

The **Workflows** screen (`/console/workflows`) lists all configured workflows, their action count, attached watches, and links to run history.

{{< screenshot src="images/screenshots/workflows.png" alt="Labrydor Local Console Workflows list" caption="Workflows list showing the active Archive Incoming Invoices workflow." >}}

## Guided Workflow Setup

Open **Workflows → Create workflow** (`/console/workflows/new`) or **Edit** (`/console/workflows/edit`) to use the four-step guided workflow editor. Admins and operators can author and test workflows; read-only users can inspect them.

{{< screenshot src="images/screenshots/workflow-edit.png" alt="Labrydor Local Console Workflow Editor" caption="Guided Workflow Editor configuring a new folder watch trigger with Run when (File Done) and wildcard file filters." >}}

### 1. Trigger
Name the workflow and create a folder watch, attach an existing watch, or retain current attachments. Folder paths refer to the Agent machine. A new watch defaults to `FileCreated` and `Automatic` monitoring; choose `File Done` when an external tool (such as National Instruments DAQ/TDMS, OBS, or SFTP) creates a file early and streams to it while holding it open until finished. Optional include/exclude wildcards accept one pattern per line. Selecting an existing watch preserves its events, monitoring mode, and filters, but replaces its workflow link when you activate.

See the [Triggers Reference]({{< relref "/configuration/triggers-reference" >}}) for every trigger kind, monitoring mode, and readiness gate.

### 2. Actions
Select an action type from the 15 built-in actions and fill in its fields. Actions execute from top to bottom. Use the arrows to reorder, or duplicate/remove a card. Existing action identifiers and custom parameters survive editing. Additional options support connector-specific parameters and multiline values without delimiter escaping. Store credentials on the [Secrets]({{< relref "/console/secrets" >}}) page and enter `secret://name` references; the editor never retrieves saved secret values.

See the [Actions Reference]({{< relref "/configuration/actions-reference" >}}) for every action type and parameter.

### 3. Check & Test
- **Validate**: Checks required fields, option types, references, and configuration structure. Validation does not verify external services, credentials, or filesystem permissions.
- **Run real test** (optional): Executes the sequence with a synthetic `FileCreated` event. Use a disposable file inside the selected watch root and safe destinations. Tests bypass watch filters and execute real actions (including file changes, commands, or outbound messages), stop on failure, and do not activate the draft or add an execution to history. A checked confirmation is required for every test.

### 4. Review & Activate
Inspect the ordered actions, their settings, and affected watches. Confirm and select **Activate workflow** to apply immediately. Validation is tied to the exact draft; editing any field requires another validation. Activation rejects stale configuration versions rather than silently overwriting concurrent changes. Editing a shared workflow changes its sequence for every watch attached to it.

## Browser Drafts

**Save draft in this browser** stores one draft for the current workflow (or one new-workflow draft) under your local console account and site address in browser storage. It does not activate or save configuration on the Agent. After reloading, choose **Restore draft** (or **Review against current configuration** if another change was activated in the meantime).

{{< callout type="warn" title="Never Store Raw Credentials in Drafts" >}}
Do not place raw credentials in scripts, URLs, custom parameters, or other fields, as these become part of the browser draft and configuration. Always use `secret://name` references.
{{< /callout >}}

## Event Paths in Script Actions

Prefer passing `{event.path}` to **Execute process** as a structured argument. **PowerShell** and **Command** actions reject path tokens unless **Allow event path interpolation** is turned on. When enabled, the Agent sets environment variables for the child process and replaces each token with a safe variable reference instead of pasting raw paths into script text:

| Token | Environment Variable | PowerShell Replacement | CMD Replacement |
| --- | --- | --- | --- |
| `{event.path}` | `LABRYDOR_EVENT_PATH` | `${env:LABRYDOR_EVENT_PATH}` | `"%LABRYDOR_EVENT_PATH%"` |
| `{event.previousPath}` | `LABRYDOR_EVENT_PREVIOUS_PATH` | `${env:LABRYDOR_EVENT_PREVIOUS_PATH}` (`$null` when absent) | `"%LABRYDOR_EVENT_PREVIOUS_PATH%"` (`""` when absent) |
| `{watch.root}` | `LABRYDOR_WATCH_ROOT` | `${env:LABRYDOR_WATCH_ROOT}` | `"%LABRYDOR_WATCH_ROOT%"` |

Write CMD tokens without surrounding quotes because the replacement supplies them (e.g., `copy /Y {event.path} "D:\Outbox"`). PowerShell tokens also work inside double-quoted strings (e.g., `"{event.path}.bak"`).
