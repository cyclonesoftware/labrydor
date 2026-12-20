# Soak Testing

`tests/Labrydor.Soak` is a sustained-load harness for the Agent. It is a console program, not a unit
test, so `dotnet test` builds it but never runs it.

## What it does

1. Starts the real Agent host (`src/Labrydor.Agent/bin/Release/net10.0/Labrydor.Agent.dll` by default)
   as a child process. Each run gets a new SQLite database, a random bootstrap admin token and a free
   loopback port.
2. Uses the Local API to stage and activate one watch on `<work-root>\incoming`. The watch's workflow
   moves each arriving file into `<work-root>\processed` with overwrite set to `Fail`.
3. Writes uniquely named files (1–64 KiB by default) at a steady rate, plus periodic bursts.
   Optionally it hard-kills and restarts the Agent on a schedule, which has the same effect on the
   Agent as a crash or power loss.
4. Records working set, private bytes, handles, threads, backlog, database size and health status
   in `samples.csv`.
5. Stops writing, waits for the backlog to drain, stops the Agent, then checks:
   - every written file was delivered exactly once and nothing is left in `incoming`;
   - no workflow execution ended `Failed` or stayed `Pending`, `Running` or `WaitingForRetry`
     (read-only database check, after the Agent has stopped);
   - the backlog drained within the drain timeout;
   - for runs without kills, working set did not grow more than the limit between the run's second
     and last quarters.
6. Writes `summary.json` and exits `0` only if every check passed.

## Running it

From the core repository root:

```powershell
dotnet build Labrydor.sln -c Release
dotnet tests/Labrydor.Soak/bin/Release/net10.0/Labrydor.Soak.dll --duration-minutes=60 --files-per-second=2
```

| Option | Default | Meaning |
| --- | --- | --- |
| `--duration-minutes` | 30 | How long files are written. |
| `--files-per-second` | 2 | Steady write rate. |
| `--burst-every-minutes` / `--burst-size` | 10 / 200 | Periodic bursts on top of the steady rate (0 disables). |
| `--kill-every-minutes` | 0 | Hard-kill and restart the Agent on this interval (0 disables). |
| `--drain-timeout-minutes` | 30 | Longest wait for the backlog to clear after writing stops. |
| `--monitoring-mode` | Automatic | `Automatic`, `UsnJournal`, `ReadDirectoryChanges` or `Polling`. |
| `--sample-seconds` | 30 | Resource sampling interval. |
| `--max-memory-growth-percent` | 50 | Working-set growth limit for runs without kills. |
| `--agent` | Release build | Path to `Labrydor.Agent.dll` or a published `Labrydor.Agent.exe`. |
| `--work-root` | `%TEMP%\LabrydorSoak\<time>` | Where folders, logs, samples and the summary go. |
| `--agent-arg` | — | Passed through to the Agent, for example `--agent-arg=--QueueProcessing:BatchSize=200`. |

Agent stdout/stderr for each launch are kept as `agent-NN.stdout.log` / `agent-NN.stderr.log` in the
work root.

## Throughput with default settings

The Agent's worker claims at most `QueueProcessing:BatchSize` raw events (default 25) every
`QueueProcessing:IntervalSeconds` (default 5). It does not loop early when a batch is full. One new file
usually produces more than one raw event, so default settings sustain only a few files per second.
A higher offered rate builds a backlog that drains after writing stops. Raise `BatchSize` or lower
`IntervalSeconds` for higher-volume watches, and soak-test the values you choose.

## Known result with kills

With `--kill-every-minutes` and a watch served by ReadDirectoryChangesW (the default service account's
provider), files written while the Agent is down are left in `incoming` and the run fails on
delivery. That reflects the restart gap described in [limitations](limitations.md), not a harness fault.
Use `--monitoring-mode=Polling` to soak crash recovery on a provider that resumes from saved state.

## Scope

A pass shows end-to-end delivery and resource stability for the rate, duration and monitoring mode
you ran, on that machine. It does not cover UNC paths, external receivers (HTTP, SMTP, SFTP, SNMP),
service-account permissions or multi-day retention. Run those separately before relying on them.
