---
title: "Audit"
description: "Tamper-evident local audit trail for sign-ins, configuration activations, secret changes, and password resets."
weight: 8
---

The **Audit** screen (`/console/audit`) displays the local audit log of administrative and security-relevant operations performed on the Agent.

{{< screenshot src="images/screenshots/audit.png" alt="Labrydor Local Console Audit log" caption="Audit log showing configuration activations, secret updates, and operator actions." >}}

## What Is Recorded

- Console sign-ins, sign-outs, and failed authentication attempts
- Staged and activated configuration changes (with version numbers and actor)
- Watch pause and resume operations
- Secret creation, rotation, and deletion (metadata only — never values)
- Added and removed users, and changes to their role or password
- Creating a database recovery key, and using one (`--recover-database`)
- Admin password resets (`--reset-admin-password`)
- Lowering `Retention:AuditDays`

{{< callout type="note" title="Separate Audit Retention" >}}
Audit records use their own retention policy (`Retention:AuditDays`, default `365` days; `Retention:AuditMaxRows`, default `500000`) and are never pruned by general event/workflow history retention settings.
{{< /callout >}}
