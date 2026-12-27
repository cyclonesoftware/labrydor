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
Without `labrydor-agent.db.key`, nobody can open the database, not even with a recovery key. Always back up both files together.
{{< /callout >}}

## Recovery Key

On its own, the database only opens on the computer where it was made. A recovery key lets you open it on another computer, or on the same one after Windows was reinstalled. The console reminds administrators until one exists.

1. Go to **Settings > Database Recovery Key**, enter your password and choose **Create recovery key**.
2. Save the key somewhere other than this computer and its backups, for example in a password manager. It is shown once.
3. Back up the database and its key file together **after** creating the recovery key. An older copy of the key file does not accept it.

{{< callout type="warn" title="Protect the recovery key" >}}
Anyone with the recovery key and a copy of both files can read the database. Creating a new key replaces the old one, but an old copy of the key file still opens with the old key.
{{< /callout >}}

### Recovering

Install the Agent on the new computer, stop it, and put the database, its `-wal` file if there is one, and the key file in the data folder. Then run this from an elevated prompt:

```powershell
Stop-Service LabrydorAgent
$env:Storage__DatabasePath = 'C:\ProgramData\Labrydor\data\labrydor-agent.db'
& 'C:\Program Files\Labrydor\Labrydor.Agent.exe' --recover-database
Start-Service LabrydorAgent
```

The command asks for the recovery key and prepares the key file for this computer. If the key is wrong, nothing is changed. Watches, workflows, history and users are kept, and the recovery key stays valid.

**Saved secrets do not come back.** Windows protects them separately for the old computer. The command lists the ones to enter again on the **Secrets** page.

If the Agent runs under your own service account instead of `NT SERVICE\LabrydorAgent`, give that account access to the key file afterwards.

## When the Database Cannot Be Opened

The Agent stops with an explanation in the Event Log and on the console. It never converts, replaces or deletes a database or key that it cannot read.

| Message | What to do |
| --- | --- |
| The key file is missing | Restore it from a backup of this computer. |
| The key file is damaged or was made on another computer | Use the recovery key, or restore the original file. |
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
