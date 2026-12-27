---
title: "Database Encryption"
description: "How the Agent encrypts its database, what that protects, and what to do when the database cannot be opened."
weight: 2
---

The Agent encrypts its whole database: watches, workflows, file names, history, accounts and the audit log. It is always on and needs no setup.

## How It Works

On its first start, the Agent creates a random 256-bit key and stores it beside the database in `labrydor-agent.db.key`. Windows data protection (DPAPI) protects the key, so it only works on the computer where it was made. Only SYSTEM, Administrators and the account that created it can open the file.

The database uses the SQLCipher 4 file format (AES-256), including its write-ahead log.

{{< callout type="warn" title="Keep the key file with the database" >}}
Without `labrydor-agent.db.key`, nobody can open the database, and there is no recovery key yet. Always back up both files together.
{{< /callout >}}

## When the Database Cannot Be Opened

The Agent stops with an explanation in the Event Log and on the console. It never converts, replaces or deletes a database or key that it cannot read.

| Message | What to do |
| --- | --- |
| The key file is missing | Restore it from a backup of this computer. |
| The key file is damaged or was made on another computer | Restore the original. A backup cannot be opened on another computer. |
| The database is damaged, or the key file belongs to another database | Restore the database and key file from the same backup. |
| The Agent's account could not read the key file | Give the service account access to the file. This can happen when an administrator first ran the Agent by hand on this data folder. |
| The database is not encrypted | It was made by an earlier development build and cannot be converted. Move it away to start with a new one. |

To start again with a new database, stop the Agent and move the database, its `-wal` and `-shm` files and the key file to another folder.

## What It Does Not Protect Against

- An administrator of the computer, who can read everything the Agent can.
- Someone who has the whole disk and can recover the Windows keys from it. Use BitLocker for that.
- Data in memory, crash dumps and the Windows page file.
- Settings in `appsettings.json`, and `initial-admin-password.txt` until the first `admin` sign-in deletes it.
- Logs. *Information* messages contain file paths. A Windows service writes only warnings and errors to the Event Log by default. Those can name watched folders, and an error message can contain a path.
