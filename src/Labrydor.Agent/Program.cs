using Labrydor.Agent;
using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Persistence;
using Labrydor.Application.Reconciliation;
using Labrydor.Application.Runtime;
using Labrydor.Application.Time;
using Labrydor.Domain.Configuration;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Reconciliation;
using Labrydor.Infrastructure.Time;
using Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;
using Labrydor.Platform.Windows.Monitoring.Usn;

var builder = Host.CreateApplicationBuilder(args);

string ResolveDatabasePath()
{
    string configuredPath = builder.Configuration["Storage:DatabasePath"] ?? "data/labrydor-agent.db";
    return Path.IsPathRooted(configuredPath)
        ? configuredPath
        : Path.Combine(AppContext.BaseDirectory, configuredPath);
}

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<LabrydorRuntimeInfo>();
builder.Services.AddSingleton<IFilesystemEventHandler, NoOpFilesystemEventHandler>();
builder.Services.AddSingleton<FilesystemEventQueueProcessor>();

// Monitoring provider abstraction plus the local Windows native providers and deterministic
// polling fallback. Automatic selection prefers USN, then ReadDirectoryChangesW, then polling
// for local paths, and skips USN for UNC paths.
// Continuity gaps flow into the reconciliation state machine: a lost or degraded continuity report
// durably marks the affected watch as needing reconciliation before it can be treated as healthy.
builder.Services.AddSingleton<IWatchReconciliationStateStore>(_ =>
    new SqliteWatchReconciliationStateStore(ResolveDatabasePath()));
builder.Services.AddSingleton<IReconciliationInventoryStore>(_ =>
    new SqliteReconciliationInventoryStore(ResolveDatabasePath()));
builder.Services.AddSingleton<IDirectoryInventoryScanner, FilesystemDirectoryInventoryScanner>();
builder.Services.AddSingleton(new ReconciliationOptions());
builder.Services.AddSingleton<IMonitorContinuityReporter, ReconciliationMonitorContinuityReporter>();
builder.Services.AddSingleton<IWatchReconciler, WatchReconciler>();
builder.Services.AddSingleton<IReconciliationTargetResolver, ConfigurationReconciliationTargetResolver>();
builder.Services.AddSingleton<WatchReconciliationCoordinator>();

// Local configuration surface backing reconciliation target resolution. Standalone Agents operate
// under local management authority; a future Enterprise integration composes the same contract.
builder.Services.AddSingleton<IManagementAuthorityProvider>(_ =>
    new StaticManagementAuthorityProvider(ManagementAuthority.Local));
builder.Services.AddSingleton<Labrydor.Application.Configuration.IConfigurationSource>(
    _ => new InMemoryConfigurationSource());
builder.Services.AddSingleton<IEffectiveConfigurationReader, EffectiveConfigurationReader>();

builder.Services.AddSingleton<IRawFilesystemEventSink, DurableRawFilesystemEventSink>();
builder.Services.AddSingleton<IFilesystemMonitorSelector, FilesystemMonitorSelector>();
builder.Services.AddSingleton<ICheckpointStore>(_ => new SqliteCheckpointStore(ResolveDatabasePath()));
builder.Services.AddSingleton(new UsnJournalMonitorOptions());
builder.Services.AddSingleton<IUsnJournalReader, WindowsUsnJournalReader>();
builder.Services.AddSingleton<IFilesystemMonitor, UsnJournalFilesystemMonitor>();
builder.Services.AddSingleton(new ReadDirectoryChangesMonitorOptions());
builder.Services.AddSingleton<IReadDirectoryChangesReaderFactory, WindowsReadDirectoryChangesReaderFactory>();
builder.Services.AddSingleton<IFilesystemMonitor, ReadDirectoryChangesFilesystemMonitor>();
builder.Services.AddSingleton(new PollingMonitorOptions());
builder.Services.AddSingleton<IDirectorySnapshotStore>(_ => new SqlitePollingSnapshotStore(ResolveDatabasePath()));
builder.Services.AddSingleton<IFilesystemMonitor, PollingFilesystemMonitor>();
builder.Services.AddSingleton<IFilesystemEventStore>(serviceProvider =>
{
    IClock clock = serviceProvider.GetRequiredService<IClock>();
    return new SqliteFilesystemEventStore(ResolveDatabasePath(), clock);
});
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
