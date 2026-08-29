using Labrydor.Agent;
using Labrydor.Application.Events;
using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Persistence;
using Labrydor.Application.Runtime;
using Labrydor.Application.Time;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Persistence;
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
builder.Services.AddSingleton<IMonitorContinuityReporter, NoOpMonitorContinuityReporter>();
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
