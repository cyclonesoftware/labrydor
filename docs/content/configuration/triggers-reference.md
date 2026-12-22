---
title: "Watch Triggers Reference"
description: "All 9 built-in watch trigger event kinds, monitoring modes, file readiness gates, and wildcard filters."
weight: 4
---

Labrydor watches evaluate filesystem events defined in `FilesystemEventKind`, monitor folders with a selected `WatchMonitoringMode`, and gate workflow dispatch on readiness and watch filters.

## File Triggers (`Run when`)

| Trigger | Enum Value | Behavior |
| --- | --- | --- |
| **File Created** | `FileCreated` | Triggers when a new file appears in the watched folder and passes readiness checks (initial delay, quiet period, and size stability). |
| **File Modified** | `FileModified` | Triggers when an existing file is modified and passes readiness checks. Rapid writes to the same file are coalesced while pending. |
| **File Deleted** | `FileDeleted` | Triggers when a file is deleted from the watched folder. |
| **File Renamed** | `FileRenamed` | Triggers when a file is renamed within or into the watched folder and passes readiness checks. |
| **File Done** | `FileDone` | Designed for streaming writers (e.g., National Instruments TDMS/DAQmx, OBS/FFmpeg, SFTP/SCP, instrument loggers) that create a file early and hold it open until finished. Tracks newly created (`FileCreated`) and renamed (`FileRenamed`) files, coalesces intermediate writes (`FileModified`), and requires exclusive file access (`FileShare.None`) plus quiet and size-stability checks before dispatching. Standalone `FileModified` events on pre-existing files are not dispatched unless `FileModified` is also selected. |

## Directory Triggers (`Run when`)

| Trigger | Enum Value | Behavior |
| --- | --- | --- |
| **Directory Created** | `DirectoryCreated` | Triggers when a new subdirectory is created in the watched folder. |
| **Directory Modified** | `DirectoryModified` | Triggers when a subdirectory's metadata or contents change. |
| **Directory Deleted** | `DirectoryDeleted` | Triggers when a subdirectory is removed. |
| **Directory Renamed** | `DirectoryRenamed` | Triggers when a subdirectory is renamed. |

## Monitoring Modes

| Mode | Enum Value | Best For |
| --- | --- | --- |
| **Automatic (recommended)** | `Automatic` | Selects **USN Journal** on local NTFS volumes, **ReadDirectoryChanges** on UNC/SMB shares or non-USN volumes, and **Polling** when native watchers are unavailable. |
| **USN Journal** | `UsnJournal` | Local NTFS volumes; tracks journal checkpoints across Agent restarts for continuity. |
| **ReadDirectoryChanges** | `ReadDirectoryChanges` | Local or UNC/SMB folders; persists directory snapshots to catch up on changes across restarts. |
| **Polling** | `Polling` | Network shares or filesystems without change-notification support; diffs periodic directory snapshots. |

## File Readiness & Filters

- **Readiness gates:** Before a `FileCreated`, `FileModified`, or `FileRenamed` event dispatches a workflow, [`FileReadinessEvaluator`]({{< relref "/configuration/appsettings" >}}) checks `InitialDelayMilliseconds` (default `1000` ms), `QuietPeriodMilliseconds` (default `1000` ms), and `StableSizeIntervalMilliseconds` (default `1000` ms). When **File Done** is selected (or `FileReadiness:RequireExclusiveAccess` is `true`), the Agent also probes for exclusive access (`FileShare.None`) and defers dispatch until the writer closes its handle.
- **Watch filters:** Include and exclude wildcard patterns (or advanced filters such as `Extension`, `SizeBytes`, `AgeSeconds`, `Regex`, and `Attribute`) are evaluated at dispatch time. Excludes run first (e.g., `*.tdms_index` or `*.tmp`). If any include filter is present, at least one include must match.
