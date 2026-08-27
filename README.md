# Labrydor

Labrydor is a Windows-first filesystem monitoring and automation platform for reliable single-system file workflows.

The repository is organized around the public single-system Agent and Local Controller architecture:

- `src/Labrydor.Domain` contains Labrydor concepts and invariants.
- `src/Labrydor.Application` contains host-agnostic application services.
- `src/Labrydor.Infrastructure` contains infrastructure implementations behind application interfaces.
- `src/Labrydor.Agent` hosts local agent runtime behavior.
- `src/Labrydor.LocalApi` contains an early development-only local API surface for one local Agent. ADR-0003 allows a public Local Controller for one Agent, while fleet management belongs to Labrydor Enterprise.
- `tests/Labrydor.Domain.Tests` covers domain invariants.

## Product and Architecture Notes

- [Feature and edition map](docs/product/feature-and-edition-map.md)
- [Core architecture](docs/architecture/core-architecture.md)
- [Controller composition](docs/architecture/controller-composition.md)
- [Architecture decisions](docs/decisions)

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

The Local API is development-only until local management authentication is implemented. It must remain scoped to one local Agent.
