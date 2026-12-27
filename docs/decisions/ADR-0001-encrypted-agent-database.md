# ADR-0001 Encrypted Agent Database

## Status

Proposed (2026-12-26)

## Context

The Agent's database holds file names, workflows, history and the audit log. Only saved secrets in it were encrypted, so a copied file, for example from a backup, exposed the rest. SQLite does not encrypt its own files.

## Decision

- Encrypt every Agent database. There is no setting to turn it off.
- Use SQLite3 Multiple Ciphers (`SQLite3MC.PCLRaw.bundle`, MIT) with `Microsoft.Data.Sqlite.Core`, writing the SQLCipher 4 file format.
- Create a random 256-bit key per database. Store it beside the database, protected by DPAPI for the machine, with a restricted access list.
- Stop when the database and key do not belong together, and change nothing.

## Alternatives

- **ChaCha20-Poly1305, the library's own format:** faster, but no other program can read it.
- **SQLCipher's commercial packages:** paid. The shared file format keeps a later move possible.
- **A key protected for the service account only:** would break offline password recovery, which an administrator runs under their own account.
- **TPM protection:** clearing the TPM or moving a virtual machine would lock people out. It can be added later, because the key file has a version number.

## Consequences

- A database can only be opened on the computer where it was made, unless a recovery key exists (ADR-0002).
- Database-heavy work is slower. The Agent spends most of its time waiting on files and its own work cycle.
- The SQLite engine now comes from a smaller project, so its releases need watching for security fixes.
- The Agent needs Windows to open its database, as it already did for saved secrets.
