---
title: "Secrets"
description: "Manage DPAPI-encrypted credential references (secret://name) without exposing secret values."
weight: 6
---

The **Secrets** screen (`/console/secrets`) manages named credentials used by network and notification actions (HTTP authorization headers, SFTP passwords, and SMTP passwords).

{{< screenshot src="images/screenshots/secrets.png" alt="Labrydor Local Console Secrets" caption="Secrets page displaying stored secret references and metadata (never secret values)." >}}

## Security Model

- **Holder, not issuer**: Labrydor stores working copies of external credentials entered by an operator.
- **Windows DPAPI (machine scope)**: Secret values are encrypted at rest using Windows DPAPI (`DataProtectionScope.LocalMachine`) in the Agent's SQLite database. The database itself is encrypted too. Machine scope means any process on the computer that can read the data folder could decrypt them, so keep the data folder restricted to SYSTEM, Administrators, and the service account. The MSI and install script set this up.
- **Decrypt only at execution time**: Secret values are never displayed in the Local Console, returned by the Local API, included in browser drafts, or written to logs or action results.
- **Reference syntax**: In workflow actions, reference a stored secret by name using `secret://<name>` (for example, `secret://webhook-api-key`).

{{< callout type="warn" title="Cross-Machine Backup Limitation" >}}
A database backup can only be opened on the computer where it was made, so secrets cannot be restored on another computer. Set up the new computer and enter the secret values again. See [Database Encryption]({{< relref "/operations/database-encryption" >}}).
{{< /callout >}}
