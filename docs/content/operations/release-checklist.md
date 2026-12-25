---
title: "Release Checklist"
description: "Verification checklist for public Labrydor core release candidates."
weight: 4
---

Use this checklist before calling a public core build a local release candidate.

## Product Shape & Build

- One publishable host: `Labrydor.Agent` (Local API and console in-process), one Windows service: `LabrydorAgent`, no second process writing the Agent SQLite database.
- `dotnet build Labrydor.sln` succeeds with zero warnings (warnings are errors).
- `dotnet test Labrydor.sln` succeeds; `scripts/tests/Test-Install-LabrydorAgent.ps1` passes.
- `scripts/Build-LabrydorMsi.ps1` produces the MSI, and `/health` reports the release version.

## Manual Smoke & Packaging

- On a clean Windows host, install the MSI, sign in with the generated password, confirm a standard user cannot open `C:\ProgramData\Labrydor`, then upgrade and uninstall.
- Follow [Local Smoke Test]({{< relref "/getting-started/local-smoke-test" >}}) on a clean Windows host or fresh `.labrydor-dev` database.
- Confirm Console **Settings** displays runtime values as read-only and **Health** includes the Retention contributor.
- Stop any running `Labrydor.Agent` or `LabrydorAgent` service before rebuilding to avoid `MSB3027` output-file locks.
