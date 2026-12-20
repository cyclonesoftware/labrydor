# Local Core Release Checklist

Use this before calling a public core build a local release candidate. Labrydor core is a
single-system Agent. Fleet, SSO, HA, licensing, and a commercial installer are out of scope.

## Product shape

- [ ] One publishable host: `Labrydor.Agent` (Local API and console in-process).
- [ ] One Windows service: `LabrydorAgent`.
- [ ] No second process writes the Agent SQLite database.
- [ ] `scripts/Publish-LabrydorAgent.ps1` produces the deployable.
- [ ] Published settings match the Agent's settings; the published console and its stylesheet load.
- [ ] `scripts/Install-LabrydorAgent.ps1` points `Storage:DatabasePath` at ProgramData and grants
      the service account Modify on that directory.
- [ ] A default clean-host installation reports `NT SERVICE\LabrydorAgent` as its actual service
      logon identity (see the Windows service guide), and starts successfully under that account.

## Build and test

- [ ] `dotnet build Labrydor.sln` succeeds with zero warnings (warnings are errors).
- [ ] `dotnet test Labrydor.sln` succeeds.
- [ ] `scripts/tests/Test-Install-LabrydorAgent.ps1` passes account-selection and failure-path checks
      without administrator rights. This does not replace the real clean-host install check.
- [ ] Console tests reject sessions after credential removal, password rotation, and role changes.
- [ ] Agent host smoke tests pass (`Labrydor.Agent.Tests`): console sign-in, watch/workflow apply,
      file drop, durable event, workflow, action, history trace.
- [ ] SNMP tests do not bind UDP 161. `Snmp:Enabled` is false by default.
      `Snmp:AllowPrivilegedPort` is false by default.

## Manual smoke

- [ ] Follow [local-smoke-test.md](local-smoke-test.md) on a clean Windows host or a fresh
      `.labrydor-dev` database.
- [ ] Follow [samples/incoming-log](../../samples/incoming-log/README.md).
- [ ] Optional: [samples/copy-on-arrival](../../samples/copy-on-arrival/README.md).
- [ ] Console settings page shows runtime values as read-only.
- [ ] Console settings shows the effective retention policy; health includes the retention component.
- [ ] Crash-injection tests prove stable replay tokens and process replay suppression.
- [ ] Retention tests prove bounded batches, row caps, in-flight preservation, audit separation,
      checkpointing, and incremental vacuum state.

## Honesty

- [ ] [limitations.md](limitations.md) is current, including DPAPI machine-scope, single-Agent
      scope, SNMP off by default, receiver-dependent deduplication, process replay suppression, and
      configured history expiration.
- [ ] README describes the Agent-hosted console path, not a two-process Local API.
- [ ] Operations guide still matches the published service name, data directory, and backup steps.

## Packaging

- [ ] Framework-dependent vs self-contained choice is documented for the operator.
- [ ] No signed commercial installer is claimed.
- [ ] No Enterprise Controller, fleet dashboard, or SaaS endpoint is included or implied.

## Known test-suite hazards

The historical `dotnet test` hang was consistent with the SNMP listener binding privileged port
161 without elevation. Mitigations now in tree:

- SNMP disabled by default and in Agent smoke tests.
- `SharpSnmpAgent` refuses ports below 1024 unless `Snmp:AllowPrivilegedPort` is true.
- Agent smoke tests disable xUnit parallelization inside that assembly.
- Temporary SQLite directories are deleted best-effort; a locked `-wal` file on teardown is
  ignored rather than retried forever.

If a hang still reproduces, capture: whether SNMP was enabled, the listen port, whether the
process is elevated, and whether two hosts share one `Storage:DatabasePath`.

A second concrete failure is file locking: a leftover `dotnet run` Agent (`bin\Debug\net10.0\Labrydor.Agent.exe`)
holds `Labrydor.LocalApi.dll` and `Labrydor.Agent.dll`, so `dotnet build` / `dotnet test` retry copy
for ~10 seconds then fail with MSB3027. Stop the debug process (or the `LabrydorAgent` service)
before rebuilding. This is not a test-suite hang; it is an output-file lock.
