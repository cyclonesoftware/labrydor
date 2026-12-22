---
title: "Sign In & Authentication"
description: "Local Console sign-in screen, session cookies, roles, and offline admin password recovery."
weight: 1
---

Navigate to `http://127.0.0.1:5075/console` (or `/console/login`) to sign in to the Local Console.

{{< screenshot src="images/screenshots/login.png" alt="Labrydor Local Console sign-in screen" caption="The Local Console sign-in screen at /console/login." >}}

## Features

- **Local credential store**: Console passwords are hashed with PBKDF2-SHA256 and stored in the Agent's SQLite database.
- **Bootstrap admin**: On a fresh database, set `LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD` (or `LocalConsole:BootstrapAdminPassword`) to provision the initial `admin` console account. Rotate the password after first use.
- **Session validation**: Session cookies are `HttpOnly` and `SameSite=Strict` (marked `Secure` on HTTPS requests). Every request validates the session against the current credential revision — rotating a password, changing a role, or removing a credential immediately invalidates prior sessions.
- **Role-based access**:
  - **Admin / Operator**: Can create, edit, and activate watches, workflows, and secrets, and pause/resume watches.
  - **ReadOnly / Auditor**: Can inspect configuration, history, health, audit, and diagnostics without modifying state. Unauthorized actions display the Access Denied screen (`/console/denied`).

## Recovering a Forgotten Admin Password

If you lose the `admin` console password, stop the Agent and run the offline recovery command against the same `Storage:DatabasePath`:

```powershell
$env:Storage__DatabasePath = 'C:\ProgramData\Labrydor\data\labrydor-agent.db'
& 'C:\Program Files\Labrydor\Labrydor.Agent.exe' --reset-admin-password
```

This resets the `admin` console password, revokes prior `admin` API tokens and console sessions, and records the reset in the audit log.
