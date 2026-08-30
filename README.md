# Labrydor

Labrydor is a Windows-first filesystem monitoring and automation platform for reliable single-system file workflows.

The repository is organized around the public single-system Agent and Local Controller architecture:

- `src/Labrydor.Domain` contains Labrydor concepts and invariants.
- `src/Labrydor.Application` contains host-agnostic application services.
- `src/Labrydor.Infrastructure` contains infrastructure implementations behind application interfaces.
- `src/Labrydor.Agent` hosts local agent runtime behavior.
- `src/Labrydor.LocalApi` contains the authenticated Local API surface for one local Agent. ADR-0003 allows a public Local Controller for one Agent, while fleet management belongs to Labrydor Enterprise.
- `tests/Labrydor.Domain.Tests` covers domain invariants.

## Product and Architecture Notes

- [Feature and edition map](docs/product/feature-and-edition-map.md)
- [Core architecture](docs/architecture/core-architecture.md)
- [Current state](docs/current-state.md)
- [Controller composition](docs/architecture/controller-composition.md)
- [Architecture decisions](docs/decisions)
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

```powershell
dotnet run --project src\Labrydor.Agent\Labrydor.Agent.csproj
```

## Run Local API

For a local smoke test, use a fresh development database and a one-time bootstrap token:

```powershell
New-Item -ItemType Directory -Force .\.labrydor-dev | Out-Null
$env:Storage__DatabasePath = "$PWD\.labrydor-dev\labrydor-agent.db"
$env:LABRYDOR_BOOTSTRAP_ADMIN_TOKEN = "dev-admin-token"
dotnet run --project src\Labrydor.LocalApi\Labrydor.LocalApi.csproj --urls "http://localhost:5075"
```

Then verify the public health endpoint and authenticated operational health endpoint:

```powershell
Invoke-RestMethod http://localhost:5075/health
Invoke-RestMethod http://localhost:5075/api/health -Headers @{ Authorization = "Bearer dev-admin-token" }
```

## Current Productization Gap

Core currently has the engine and authenticated Local API foundation, but still needs the final
normal-user local configuration path: durable configuration shared by the Agent and Local API,
Agent-side watch monitor lifecycle management from active configuration, and a local console or CLI.
Until that work is complete, API configuration endpoints describe the intended control surface but do
not yet provide a polished end-to-end user workflow experience.
