---
title: "Environment Variables & CLI Flags"
description: "Environment variables for bootstrapping, configuration overrides, script actions, and CLI recovery."
weight: 2
---

## Bootstrap & Host Environment Variables

| Variable | Purpose |
| --- | --- |
| `Storage__DatabasePath` | Overrides `Storage:DatabasePath` (e.g., `$PWD\.labrydor-dev\labrydor-agent.db`). |
| `LABRYDOR_BOOTSTRAP_ADMIN_TOKEN` | Provisions the initial `admin` Local API Bearer token on a database with no existing API tokens. |
| `LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD` | Provisions the initial `admin` Local Console password on a database with no existing console passwords. When unset, the Agent generates one in `initial-admin-password.txt` beside the database. |
| `DOTNET_ENVIRONMENT` / `ASPNETCORE_ENVIRONMENT` | Selects the environment-specific config file (`Development`, `Production`). |

Any `appsettings.json` key can also be overridden with an environment variable by replacing `:` with `__` (double underscore), such as `Retention__Enabled=false` or `QueueProcessing__BatchSize=100`.

## Script Action Environment Variables

When **PowerShell** or **Command** actions enable **Allow event path interpolation**, Labrydor passes event paths to the child process via environment variables rather than raw string substitution:

| Variable | Contents |
| --- | --- |
| `LABRYDOR_EVENT_PATH` | Full path of the triggering file. |
| `LABRYDOR_EVENT_PREVIOUS_PATH` | Previous path for rename events (empty/null when absent). |
| `LABRYDOR_WATCH_ROOT` | Root directory of the watch that emitted the event. |

## Command-Line Flags

| Flag | Description |
| --- | --- |
| `--recover-database` | Makes a database from another computer usable on this one. Prompts for the recovery key (or reads it from standard input), records an audit entry, lists the saved secrets to enter again, and exits. Stop the Agent service first. See [Database Encryption]({{< relref "/operations/database-encryption" >}}). |
| `--reset-admin-password` | Offline recovery mode. Prompts for a new `admin` console password (or reads from standard input), updates the credential hash, revokes `admin` API tokens and console sessions, records an audit entry, and exits without starting monitors or listeners. Stop the Agent service first. |
