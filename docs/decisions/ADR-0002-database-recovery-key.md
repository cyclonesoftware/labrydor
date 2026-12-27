# ADR-0002 Database Recovery Key

## Status

Proposed (2026-12-27)

## Context

The key of the Agent's encrypted database is protected by DPAPI, so it only works on one computer (ADR-0001). If that computer or its Windows installation is lost, so is the database, even with a backup. The rules for this repository forbid key escrow.

## Decision

- Let an administrator create a recovery key: 160 random bits, shown once and never stored in readable form. Creating one needs the administrator's password.
- Store a second copy of the database key in the key file, encrypted with the recovery key (HKDF-SHA256 and AES-256-GCM).
- `--recover-database` opens that copy while the Agent is stopped, checks that it opens the database, and protects the key for the new computer. If anything is wrong, it changes nothing.
- Saved secrets are not recovered. They have their own DPAPI protection and are entered again.
- This is not escrow: only the administrator has the recovery key, and Labrydor sends it nowhere.

## Alternatives

- **A password chosen by the administrator:** weaker, and needs slow hashing.
- **A separate recovery file:** one more file to lose. The key file has to be backed up anyway.
- **Showing the recovery key again later:** would mean storing it.

## Consequences

- Recovery needs the database, its key file and the recovery key. A lost key file cannot be recovered.
- Anyone with all three can read the database.
- A new recovery key replaces the old one, but an old copy of the key file still accepts the old key.
