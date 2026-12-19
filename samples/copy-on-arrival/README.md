# Sample: copy each arriving file

Watch an incoming folder and copy new files into a destination directory. `CopyFile` is a real
filesystem effect; keep overwrite at `Fail` unless you intend to replace existing files.

## Folders

```powershell
New-Item -ItemType Directory -Force C:\LabrydorSamples\Incoming | Out-Null
New-Item -ItemType Directory -Force C:\LabrydorSamples\Processed | Out-Null
```

Grant the Agent service account read on `Incoming` and modify on `Processed`.

## Workflow

In **Workflows → New workflow**:

- Name: `Copy arrival`
- Ordered steps:

```text
1|Copy arrival|CopyFile|false|source={event.path};destinationDirectory=C:\LabrydorSamples\Processed;overwrite=Fail
```

Apply changes. The confirm column stays `false` because overwrite is `Fail`. Changing overwrite to
`Overwrite` or `OverwriteIfNewer` requires `true` in that column.

## Watch

In **Watches → New watch**:

- Name: `Incoming copy`
- Root path: `C:\LabrydorSamples\Incoming`
- Monitoring mode: `Automatic` (or `Polling` on a USB/UNC path that cannot use USN)
- Event kinds: `FileCreated`
- Workflow: `Copy arrival`

Optional filter, one line, to accept only CSV files:

```text
Include|Extension|.csv||||
```

## Prove it

1. Drop a CSV into `C:\LabrydorSamples\Incoming`.
2. Confirm a copy appears under `C:\LabrydorSamples\Processed`.
3. Confirm **History** shows a succeeded workflow and action.

Crash-replay of a copy can duplicate the file until action-effect idempotency lands. See
[limitations](../../docs/operations/limitations.md).
