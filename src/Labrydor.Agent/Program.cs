using Labrydor.Agent;
using Labrydor.Application.Events;
using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Runtime;
using Labrydor.Application.Time;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Time;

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

// Monitoring provider abstraction plus the polling provider, which is the deterministic
// fallback available on every path kind. USN and ReadDirectoryChangesW providers register
// their own IFilesystemMonitor implementations in later stages; automatic selection then
// prefers them over polling where supported.
builder.Services.AddSingleton<IMonitorContinuityReporter, NoOpMonitorContinuityReporter>();
builder.Services.AddSingleton<IRawFilesystemEventSink, DurableRawFilesystemEventSink>();
builder.Services.AddSingleton<IFilesystemMonitorSelector, FilesystemMonitorSelector>();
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
