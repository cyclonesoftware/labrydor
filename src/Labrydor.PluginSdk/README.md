# Labrydor Plugin SDK

`Labrydor.PluginSdk` is the stable, public set of extension contracts for the Labrydor core product. It
is a standalone project with **no dependency on Labrydor core, infrastructure, or host internals**, so
community extensions and future Enterprise modules can build against it without pulling in — or forking —
the runtime.

## What you can extend

| Capability | Contract | Purpose |
| --- | --- | --- |
| `WorkflowAction` | `Actions.IWorkflowActionProvider` | Execute a new kind of workflow action. |
| `Notification` | `Notifications.INotificationProvider` | Deliver notifications to a channel. |
| `SecretStore` | `Secrets.ISecretStoreProvider` | Store and retrieve local secrets. |
| `LocalConfiguration` | `Configuration.ILocalConfigurationProvider` | Supply local configuration. |
| `EventExport` | `Export.IEventExportSink` | Forward events to an external system. |
| `Health` | `Health.IHealthContributor` | Contribute a component to the health report. |

Every provider implements `ILabrydorProvider` and exposes `ProviderMetadata` (a stable id, a display
name, and its own version). The contracts are intentionally SDK-neutral: paths, events, and
configuration are passed as strings and dictionaries so a provider carries no dependency on Labrydor's
internal domain model.

## Capability and extension catalogs

- `Catalog.ICapabilityCatalog` reports which capabilities have at least one registered provider and which
  are **missing**. Availability is purely provider presence — it contains **no license or entitlement
  logic** and never will. `LocalCapabilityCatalog` builds this from the providers registered with the
  host.
- `Catalog.IExtensionCatalog` lists installed extensions (`ILabrydorExtension`) and the capabilities each
  declares. `LocalExtensionCatalog` builds this from the registered extensions.

## Writing an extension

1. Reference `Labrydor.PluginSdk`.
2. Implement one or more provider contracts, returning structured outcomes rather than throwing for
   expected failures, and honoring the cancellation token.
3. Optionally implement `ILabrydorExtension` to describe the package as an installable unit.
4. Register your providers with the host's dependency injection container. The capability catalog
   reflects them automatically — no core changes required.

## Compatibility

The contracts follow semantic-versioning intent: additive changes are made without breaking existing
providers. Providers should treat unknown parameters leniently and depend only on documented members.
