# Sample: log each arriving file

This is the smallest useful Local Console recipe: watch a folder with polling, run a
`WriteStructuredLog` workflow when a file is created, and confirm the history trace.

Do not copy these paths blindly. Create the folders on the machine that runs the Agent, then
enter those paths in the console.

## Folders

```powershell
New-Item -ItemType Directory -Force C:\LabrydorSamples\Incoming | Out-Null
```

## Workflow

In **Workflows → New workflow**:

- Name: `Log arrival`
- Ordered steps:

```text
1|Log arrival|WriteStructuredLog|false|message=file arrived
```

Apply changes.

## Watch

In **Watches → New watch**:

- Name: `Incoming`
- Root path: `C:\LabrydorSamples\Incoming`
- Monitoring mode: `Polling`
- Event kinds: `FileCreated`
- Workflow: `Log arrival`

Apply changes. The first poll is a baseline and does not emit creates for files already in the folder.

## Prove it

1. Drop `C:\LabrydorSamples\Incoming\order.csv`.
2. Open **History** and switch the view to workflow executions. The execution should be `Succeeded`.
3. Open the matching trace from the API if you have an admin token:

```powershell
Invoke-RestMethod http://127.0.0.1:5075/api/history/events/raw -Headers @{ Authorization = "Bearer <token>" }
```

This recipe is also the automated smoke path in `tests/Labrydor.Agent.Tests`.
