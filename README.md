# Labrydor

Labrydor is a Windows-first filesystem monitoring and automation platform for reliable single-system file workflows.

The repository is organized around the public single-system Agent and Local Controller architecture:

- `src/Labrydor.Domain` contains Labrydor concepts and invariants.
- `src/Labrydor.Application` contains host-agnostic application services.
- `src/Labrydor.Infrastructure` contains infrastructure implementations behind application interfaces.
- `src/Labrydor.Agent` hosts the local Agent runtime and, in the same process, the authenticated Local API for that Agent.
- `src/Labrydor.LocalApi` contains the Local API endpoint map and remains a test/development host. Production traffic is served by the Agent. ADR-0003 allows a public Local Controller for one Agent, while fleet management belongs to Labrydor Enterprise.
- `tests/Labrydor.Domain.Tests` covers domain invariants.

## Product and Architecture Notes

- [Current state](docs/current-state.md)
- [Local smoke test](docs/operations/local-smoke-test.md)
- [Release checklist](docs/operations/release-checklist.md)
- [Current limitations](docs/operations/limitations.md)
- [Crash replay and retention](docs/operations/crash-replay-and-retention.md)
- [Windows service operations](docs/operations/windows-service.md)
- [Samples](samples/README.md)
- [Draft LABRYDOR-MIB](docs/mibs/LABRYDOR-MIB.md) for local SNMP polling and traps

## Build

```powershell
dotnet build Labrydor.sln
```

## Test

```powershell
dotnet test Labrydor.sln
```

## Run Agent

The Agent owns the local SQLite database and hosts the Local API in-process (default
`http://127.0.0.1:5075`). Do not run `Labrydor.LocalApi` as a second production process against the
same database file.

```powershell
New-Item -ItemType Directory -Force .\.labrydor-dev | Out-Null
$env:Storage__DatabasePath = "$PWD\.labrydor-dev\labrydor-agent.db"
$env:LABRYDOR_BOOTSTRAP_ADMIN_TOKEN = "dev-admin-token"
$env:LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD = "dev-admin-password"
dotnet run --project src\Labrydor.Agent\Labrydor.Agent.csproj
```

Then verify the public health endpoint and authenticated operational health endpoint:

```powershell
Invoke-RestMethod http://localhost:5075/health
Invoke-RestMethod http://localhost:5075/api/health -Headers @{ Authorization = "Bearer dev-admin-token" }
```

Open the local console at `http://127.0.0.1:5075/console` and sign in as `admin` with the bootstrap
password. The console is served by the Agent process and manages only that local Agent. Follow the
[local smoke test](docs/operations/local-smoke-test.md) or the [incoming-log sample](samples/incoming-log/README.md)
to configure a watch, drop a file, and confirm the history trace.

## Publish and install (one host, one service)

```powershell
.\scripts\Publish-LabrydorAgent.ps1 -OutputDirectory 'C:\Program Files\Labrydor'
.\scripts\Install-LabrydorAgent.ps1 -BinaryPath 'C:\Program Files\Labrydor\Labrydor.Agent.exe'
```

The install script writes `appsettings.Production.json` so the database lives under
`C:\ProgramData\Labrydor\data\`, not under Program Files. See
[Windows service operations](docs/operations/windows-service.md).

## Current limitations

Core is a usable single-system Agent with a local console, smoke tests, and a publish/service path.
Read [limitations](docs/operations/limitations.md) before production use: secrets are DPAPI
machine-scoped, SNMP is off by default, external exactly-once behavior depends on receivers honoring
idempotency tokens, process replay is deliberately suppressed after effect start, and retained history
expires under the configured policy.

## License

Labrydor is source-available under the [PolyForm Shield License 1.0.0](LICENSE.md). You may use,
modify, and share it freely, including inside your business, but you may not use it to provide a
product that competes with Labrydor or with any product the licensor provides using it. The license
has no time-based conversion. Keep the [NOTICE](NOTICE) file with any copy you distribute.
