---
title: "Soak Testing"
description: "Run sustained-load and crash-recovery soak tests with Labrydor.Soak."
weight: 3
---

`tests/Labrydor.Soak` is a sustained-load harness for the Agent. It is a console program, not a unit test, so `dotnet test` builds it but never runs it.

## Running It

From the `core/` repository root:

```powershell
dotnet build Labrydor.sln -c Release
dotnet tests/Labrydor.Soak/bin/Release/net10.0/Labrydor.Soak.dll --duration-minutes=60 --files-per-second=2
```

## Options

| Option | Default | Meaning |
| --- | --- | --- |
| `--duration-minutes` | `30` | How long files are written. |
| `--files-per-second` | `2` | Steady write rate. |
| `--burst-every-minutes` / `--burst-size` | `10` / `200` | Periodic bursts on top of the steady rate (`0` disables). |
| `--kill-every-minutes` | `0` | Hard-kill and restart the Agent on this interval (`0` disables). |
| `--drain-timeout-minutes` | `30` | Longest wait for the backlog to clear after writing stops. |
| `--monitoring-mode` | `Automatic` | `Automatic`, `UsnJournal`, `ReadDirectoryChanges`, or `Polling`. |
| `--sample-seconds` | `30` | Resource sampling interval. |
| `--max-memory-growth-percent` | `50` | Working-set growth limit for runs without kills. |
| `--agent` | Release build | Path to `Labrydor.Agent.dll` or a published `Labrydor.Agent.exe`. |
| `--work-root` | `%TEMP%\LabrydorSoak\<time>` | Where folders, logs, samples, and `summary.json` go. |
| `--agent-arg` | — | Passed through to the Agent (e.g., `--agent-arg=--QueueProcessing:BatchSize=200`). |

With `--kill-every-minutes` and `ReadDirectoryChangesW`, files written while the Agent is down are left in `incoming` on restart; use `--monitoring-mode=Polling` to soak crash recovery on a provider that resumes from saved state.
