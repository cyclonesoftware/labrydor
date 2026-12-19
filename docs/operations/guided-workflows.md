# Guided Workflow Setup

Open **Workflows → Create workflow** in the Local Console. Admins and operators can author and test
workflows; read-only users can inspect them.

1. **Trigger** — name the workflow and create a folder watch, attach an existing watch, or retain
   current attachments. Folder paths refer to the Agent machine. A new watch defaults to FileCreated
   and Automatic monitoring; optional include/exclude wildcards accept one pattern per line.
   Selecting an existing watch preserves its events, monitoring mode, and filters, but replaces its
   workflow link when you activate.
2. **Actions** — select an action type and fill in its fields. Actions execute from top to bottom.
   Use the arrows to reorder, or duplicate/remove a card. Existing action identifiers and custom
   parameters survive editing. Additional options support connector-specific parameters and multiline
   values without delimiter escaping. Store credentials on the Secrets page and enter `secret://name`
   references; the editor does not retrieve saved secret values.
3. **Check & test** — validate required fields, option types, references, and configuration structure.
   Validation does not verify external services, credentials, or filesystem permissions.
   An optional **Run real test** executes the sequence with a synthetic FileCreated event. Use a
   disposable file inside the selected watch root and safe destinations. With retained attachments,
   the first attached watch is used. Tests bypass watch filters and execute real actions, including
   file changes, commands, or outbound messages. They stop on failure and do not activate the draft
   or add an execution to history. Results show action outcomes and codes; external response bodies
   are omitted. A checked confirmation is required for every test.
4. **Review** — inspect the ordered actions, their settings, and affected watches. Confirm and select
   **Activate workflow** to apply immediately. Validation is tied to the exact draft; editing any
   field requires another validation. A real test is optional. A failed test should be investigated
   before activation. The workflow list links to each watch's run history; check Health for watch
   startup problems, then drop a file to verify normal monitored execution.

**Save draft in this browser** stores one draft for the current workflow (or one new-workflow draft)
under your local console account and site address. It does not activate or save configuration on the
Agent. Drafts do not follow you to another browser, device, or address, and disappear when browser
storage is cleared. Save before opening another page. Do not place raw credentials in scripts,
URLs, custom parameters, or other fields, as these become part of the browser draft and configuration.

After reloading, choose **Restore draft**. If another configuration was activated, explicitly choose
**Review against current configuration**, inspect the watches/actions, and validate again. Activation
rejects stale versions rather than silently overwriting concurrent changes. Editing a shared workflow
changes its sequence for every watch attached to it; the review lists those watches.

## Event paths in script actions

Prefer passing `{event.path}` to **Run process** as a structured argument. PowerShell and CMD actions
reject path tokens unless **Allow event path interpolation** is turned on. When it is on, the Agent
does not paste the path into the script text. It sets these environment variables for the process and
replaces each token with a reference to them:

| Token | Variable | PowerShell becomes | CMD becomes |
| --- | --- | --- | --- |
| `{event.path}` | `LABRYDOR_EVENT_PATH` | `${env:LABRYDOR_EVENT_PATH}` | `"%LABRYDOR_EVENT_PATH%"` |
| `{event.previousPath}` | `LABRYDOR_EVENT_PREVIOUS_PATH` | `${env:LABRYDOR_EVENT_PREVIOUS_PATH}` (`$null` when absent) | `"%LABRYDOR_EVENT_PREVIOUS_PATH%"` (`""` when absent) |
| `{watch.root}` | `LABRYDOR_WATCH_ROOT` | `${env:LABRYDOR_WATCH_ROOT}` | `"%LABRYDOR_WATCH_ROOT%"` |

A file name therefore cannot change the script's syntax. Write CMD tokens without surrounding quotes,
because the replacement supplies them, for example `copy /Y {event.path} "D:\Outbox"`. PowerShell
tokens also work inside double-quoted strings, so `"{event.path}.bak"` yields the path followed by
`.bak`.
