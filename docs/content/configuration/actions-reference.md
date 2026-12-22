---
title: "Workflow Actions Reference"
description: "All 15 built-in workflow actions, their parameters, defaults, and security boundaries."
weight: 3
---

Labrydor includes 15 built-in workflow actions in `ActionParameterSchema`.

## Filesystem Actions

All filesystem actions confine paths to watch/destination roots, refuse to follow ancestor reparse points (junctions/symlinks), and prevent Zip-Slip path traversal.

| Action | Parameters (`default`) |
| --- | --- |
| **Copy file** | `source` (`{event.path}`), **Required:** `destinationDirectory`, `destinationFileName`, `overwrite` (`Fail` \| `Skip` \| `Overwrite`) |
| **Move file** | `source` (`{event.path}`), **Required:** `destinationDirectory`, `destinationFileName`, `overwrite` (`Fail` \| `Skip` \| `Overwrite`) |
| **Rename file** | `source` (`{event.path}`), **Required:** `newName`, `overwrite` (`Fail` \| `Skip` \| `Overwrite`) |
| **Delete file** *(destructive)* | **Required:** `path` (`{event.path}`) |
| **Create directory** | **Required:** `path` |
| **Zip** | **Required:** `sourceDirectory`, `destinationDirectory`, `archiveName`, `overwrite` (`Fail` \| `Skip` \| `Overwrite`) |
| **Extract zip** | **Required:** `source`, `destinationDirectory`, `overwrite` (`Fail` \| `Skip` \| `Overwrite`) |

## Process & Script Actions

| Action | Parameters (`default`) |
| --- | --- |
| **Execute process** | **Required:** `executable`, `workingDirectory`, `timeoutSeconds`, `outputLimitChars` (`4096`), `allowEventPathInterpolation` (`false`) |
| **PowerShell** | `powerShellExecutable`, **Required:** `script`, `workingDirectory`, `timeoutSeconds`, `allowEventPathInterpolation` (`false`) |
| **Command** | `shellExecutable`, **Required:** `command`, `workingDirectory`, `timeoutSeconds`, `allowEventPathInterpolation` (`false`) |

## Network, Notification & Logging Actions

Use `secret://<name>` references for all secret fields.

| Action | Parameters (`default`) |
| --- | --- |
| **HTTP request** | **Required:** `url`, `method` (`POST` \| `GET` \| `PUT` \| `PATCH` \| `DELETE` \| `HEAD` \| `OPTIONS`), `body`, `contentType`, `authorizationSecret` (`secret://`), `allowPrivateNetwork` (`false` — SSRF guard), `timeoutSeconds` |
| **SFTP transfer** | **Required:** `host`, `port` (`22`), **Required:** `username`, `passwordSecret` (`secret://`), **Required:** `hostKeyFingerprint` (SHA-256), `direction` (`upload` \| `download`), **Required:** `localPath`, **Required:** `remotePath` |
| **Send email** | **Required:** `to`, `from`, `subject`, `body`, **Required:** `smtpHost`, `smtpPort` (`587`), `smtpUseSsl` (`false`), `smtpUsername`, `smtpPasswordSecret` (`secret://`) |
| **Structured log** | `level` (`Information` \| `Trace` \| `Debug` \| `Warning` \| `Error` \| `Critical`), **Required:** `message` |
