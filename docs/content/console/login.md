---
title: "Sign In & Authentication"
description: "Local Console sign-in screen, session cookies, roles, and offline admin password recovery."
weight: 1
---

Navigate to `http://127.0.0.1:5075/console` (or `/console/login`) to sign in to the Local Console.

{{< screenshot src="images/screenshots/login.png" alt="Labrydor Local Console sign-in screen" caption="The Local Console sign-in screen at /console/login." >}}

## Features

- **Local credential store**: Console passwords are hashed with PBKDF2-SHA256 and stored in the Agent's SQLite database.
- **Initial admin**: When the database has no console account, the Agent creates `admin` with a random password and writes it to `initial-admin-password.txt` beside the database. Only administrators and the Agent account can read the file, and it is deleted after the first successful `admin` sign-in. To supply the password yourself, set `LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD` (or `LocalConsole:BootstrapAdminPassword`) before the first start; no file is written.
- **Session validation**: Session cookies are `HttpOnly` and `SameSite=Strict` (marked `Secure` on HTTPS requests). Every request validates the session against the current credential revision — rotating a password, changing a role, or removing a credential immediately invalidates prior sessions.
- **Role-based access**: What a user can do depends on their role. See [Users]({{< relref "/console/users" >}}). Anything else shows the Access Denied screen (`/console/denied`).

{{< screenshot src="images/screenshots/login-first-run.png" alt="Sign-in screen on a new install with the first sign-in hint" caption="On a new install, the sign-in screen explains where to find the initial password." >}}

## Changing Your Password

Choose **Change password** at the top of any screen. Enter your current password and a new one of at least 12 characters. You stay signed in here and are signed out everywhere else.

{{< screenshot src="images/screenshots/password.png" alt="Change Password screen" caption="Every user can change their own password." >}}

## Recovering a Forgotten Admin Password

If you forget your password, another administrator can set a new one under **Users**. If nobody can sign in as an administrator, stop the Agent and run the offline recovery command from an elevated prompt against the same `Storage:DatabasePath`:

```powershell
Stop-Service LabrydorAgent
$env:Storage__DatabasePath = 'C:\ProgramData\Labrydor\data\labrydor-agent.db'
& 'C:\Program Files\Labrydor\Labrydor.Agent.exe' --reset-admin-password
Start-Service LabrydorAgent
```

This resets the `admin` console password, revokes prior `admin` API tokens and console sessions, and records the reset in the audit log.
