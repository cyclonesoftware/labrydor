using Labrydor.Application.Time;
using Labrydor.LocalApi.Console;

namespace Labrydor.Hosting.SampleHost;

/// <summary>Its ID starts with the other module's ID, so path checks that ignore segment ends show up.</summary>
public sealed class ToolsModule : LabrydorHostModule
{
    public override string Id => "sample-tools";

    public override IReadOnlyList<ConsoleMenuLink> MenuLinks { get; } = [new("Sample tools", "/console/sample-tools")];

    public override void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton(new ToolsRegistration(
            services.Any(service => service.ServiceType == typeof(IClock)),
            configuration["Storage:DatabasePath"]));

    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/registration", (ToolsRegistration registration) => registration);
}

public sealed record ToolsRegistration(bool AgentServicesRegisteredFirst, string? DatabasePath);
