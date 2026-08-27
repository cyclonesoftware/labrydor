using Labrydor.Agent;
using Labrydor.Application.Events;
using Labrydor.Application.Runtime;
using Labrydor.Application.Time;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Time;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<LabrydorRuntimeInfo>();
builder.Services.AddSingleton<IFilesystemEventHandler, NoOpFilesystemEventHandler>();
builder.Services.AddSingleton<FilesystemEventQueueProcessor>();
builder.Services.AddSingleton<IFilesystemEventStore>(serviceProvider =>
{
    IClock clock = serviceProvider.GetRequiredService<IClock>();
    string configuredPath = builder.Configuration["Storage:DatabasePath"] ?? "data/labrydor-agent.db";
    string databasePath = Path.IsPathRooted(configuredPath)
        ? configuredPath
        : Path.Combine(AppContext.BaseDirectory, configuredPath);

    return new SqliteFilesystemEventStore(databasePath, clock);
});
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
