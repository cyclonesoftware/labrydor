---
title: "Diagnostics"
description: "Inspect active configuration snapshots, registered capabilities, and plugin extension status."
weight: 9
---

The **Diagnostics** screen (`/console/diagnostics`) provides a read-only inspection view of the Agent's effective configuration, runtime capabilities, and registered extensions.

{{< screenshot src="images/screenshots/diagnostics.png" alt="Labrydor Local Console Diagnostics" caption="Diagnostics screen showing effective configuration and runtime capability status." >}}

## Contents

- **Effective Configuration**: The active configuration package version, management authority (`Local`), and serialized watch/workflow definitions.
- **Capabilities & Extensions**: Lists built-in and `Labrydor.PluginSdk` capabilities registered with the host (monitoring providers, action executors, secret store providers).
- **Platform & Host Info**: Machine name, OS platform, .NET runtime, and database ownership status.
