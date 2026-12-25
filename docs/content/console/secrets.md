---
title: "Secrets"
description: "Manage DPAPI-encrypted credential references (secret://name) without exposing secret values."
weight: 6
---

The **Secrets** screen (`/console/secrets`) manages named credentials used by network and notification actions (HTTP authorization headers, SFTP passwords, and SMTP passwords).

{{< screenshot src="images/screenshots/secrets.png" alt="Labrydor Local Console Secrets" caption="Secrets page displaying stored secret references and metadata (never secret values)." >}}

## Security Model

- **Holder, not issuer**: Labrydor stores working copies of external credentials entered by an operator.
- **Windows DPAPI (machine scope)**: Secret values are encrypted at rest using Windows DPAPI (`DataProtectionScope.LocalMachine`) in the Agent's SQLite database. Machine scope means any process on the computer that can read the database could decrypt them, so keep the data folder restricted to SYSTEM, Administrators, and the service account. The MSI and install script set this up.
- **Decrypt only at execution time**: Secret values are never displayed in the Local Console, returned by the Local API, included in browser drafts, or written to logs or action results.
- **Reference syntax**: In workflow actions, reference a stored secret by name using `secret://<name>` (for example, `secret://webhook-api-key`).

{{< callout type="warn" title="Cross-Machine Backup Limitation" >}}
Because secrets are encrypted with machine-scope DPAPI, restoring a SQLite database backup onto a different Windows machine will preserve credential *hashes* and secret *metadata*, but cannot decrypt secret *values*. Re-enter secret values on the Secrets page after a cross-machine restore.
{{< /callout >}}
