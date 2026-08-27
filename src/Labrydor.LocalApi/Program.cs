using Labrydor.Application.Runtime;
using Labrydor.Application.Time;
using Labrydor.Domain.Nodes;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Time;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<LabrydorRuntimeInfo>();
builder.Services.AddOpenApi();

if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "Labrydor Local API is currently development-only until local management authentication is implemented.");
}

var app = builder.Build();

app.MapOpenApi();

app.UseHttpsRedirection();

app.MapGet("/health", (LabrydorRuntimeInfo runtimeInfo) =>
    runtimeInfo.CreateSnapshot(
        Environment.MachineName,
        NodeComponent.LocalController,
        OperationalStatus.Healthy))
    .WithName("GetHealth");

app.MapGet("/api/system/statuses", () => new SystemStatusesResponse(
    Enum.GetNames<OperationalStatus>(),
    Enum.GetNames<WatchState>()))
    .WithName("GetSystemStatuses");

app.Run();

internal sealed record SystemStatusesResponse(
    IReadOnlyCollection<string> NodeStatuses,
    IReadOnlyCollection<string> WatchStates);
