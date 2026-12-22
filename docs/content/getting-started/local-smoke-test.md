---
title: "Local Smoke Test"
description: "Verify the Agent host, Local Console sign-in, watch/workflow configuration, and file-drop history trace."
weight: 2
---

This is the normal-user path for one Windows host: one Agent process owns the database and serves the Local API and Local Console. Do not run `Labrydor.LocalApi` against the same database file.

Automated coverage lives in `tests/Labrydor.Agent.Tests` (`WebApplicationFactory` against the Agent host, console form posts, file drop, history trace).

## 1. Fresh database and bootstrap

From the `core/` repository root:

```powershell
New-Item -ItemType Directory -Force .\.labrydor-dev | Out-Null
$env:Storage__DatabasePath = "$PWD\.labrydor-dev\labrydor-agent.db"
$env:LABRYDOR_BOOTSTRAP_ADMIN_TOKEN = "dev-admin-token"
$env:LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD = "dev-admin-password"
dotnet run --project src\Labrydor.Agent\Labrydor.Agent.csproj
```

The Agent listens on `http://127.0.0.1:5075` by default.

For a Windows service install, the database belongs under `C:\ProgramData\Labrydor\data\` (the install script writes `appsettings.Production.json` next to the published binary). Relative `Storage:DatabasePath` values resolve against the application base directory, which under Program Files is the wrong place for writable state.

## 2. Sign in

Open `http://127.0.0.1:5075/console` and sign in as `admin` with the bootstrap password. Rotate that password after first use. The public `GET /health` endpoint does not require auth; everything under `/api` does.

```powershell
Invoke-RestMethod http://127.0.0.1:5075/health
Invoke-RestMethod http://127.0.0.1:5075/api/health -Headers @{ Authorization = "Bearer dev-admin-token" }
```

## 3. Folders, workflow, watch

1. Create an incoming folder the Agent account can read.
2. Follow [Workflows]({{< relref "/console/workflows" >}}) to create a Structured log action with a message. Select **Keep current watches / attach later** if creating the watch separately below.
3. Create a **Polling** watch on that folder for `FileCreated`, bound to the workflow.
4. Wait a moment so polling can take a baseline snapshot.

## 4. Drop a file and verify the trace

Drop a file into the watch root. Then:

- Console **History** → **Workflow executions** should show `Succeeded`.
- Authenticated `GET /api/history/events/raw` should list the path.
- `GET /api/history/trace/raw/{id}` should include the logical event, succeeded workflow, and succeeded action.

Expected chain:

```text
raw filesystem event → logical event → workflow execution → action result → history trace
```

## 5. Service-style database location

If you installed with `scripts/Install-LabrydorAgent.ps1`, confirm:

- `C:\ProgramData\Labrydor\data\labrydor-agent.db` exists after first start.
- The service account has Modify on `C:\ProgramData\Labrydor`.
- Event Log source `LabrydorAgent` recorded a start.
- `http://127.0.0.1:5075/console` still serves this Agent only.

## Automated equivalent

```powershell
cd core
dotnet test tests\Labrydor.Agent.Tests\Labrydor.Agent.Tests.csproj
```

That suite uses a temporary database and exercises the full in-process pipeline.
