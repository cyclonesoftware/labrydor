---
title: "Users"
description: "Add and remove console users, set their role, and reset their password."
weight: 11
---

The **Users** screen (`/console/users`) manages the people who can sign in to the Local Console. Only administrators can open it.

{{< screenshot src="images/screenshots/users.png" alt="Labrydor Local Console Users screen" caption="Users, their roles, and the form to add another." >}}

## Roles

| Role | Can do |
| --- | --- |
| **Admin** | Everything, including users, secrets and the database recovery key. |
| **Operator** | Edit, pause and resume watches and workflows. Cannot open users, secrets or the audit log. |
| **Auditor** | View everything except secrets and users, including the audit log. Changes nothing. |
| **ReadOnly** | View health, history and configuration. |

## Managing Users

- **Add a user** with a name, a role and a password of at least 12 characters. Users can change their own password after signing in.
- **Changing a role or setting a password** signs the user out.
- **Removing a user** signs them out and also removes any API token with the same name. Changing a role does not change such a token.
- **You cannot change or remove yourself** here, so there is always an administrator left. Use **Change password** for your own password.

Every change is recorded in the [audit log]({{< relref "/console/audit" >}}).
