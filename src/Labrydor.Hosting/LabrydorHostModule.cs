using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Routing;

namespace Labrydor.Hosting;

/// <summary>
/// A feature that a program adds to the Agent it hosts. Modules are compiled in and listed in the program's code;
/// nothing is loaded from disk.
/// </summary>
/// <remarks>
/// Every module page and endpoint lives under <c>/console/{Id}</c> and requires a signed-in console user, whether or not
/// the module asks for it. Razor Pages in the module's assembly are found automatically; put them in
/// <c>Pages/Console/</c> to get the console's layout.
/// </remarks>
public abstract class LabrydorHostModule
{
    /// <summary>
    /// Unique ID, used in the module's web address: lowercase letters, digits and hyphens, starting with a letter. It
    /// cannot be the name of a built-in console page.
    /// </summary>
    public abstract string Id { get; }

    /// <summary>Links to show in the console menu.</summary>
    public virtual IReadOnlyList<ConsoleMenuLink> MenuLinks => [];

    /// <summary>Registers the module's services. Runs after the Agent has registered its own.</summary>
    public virtual void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    /// <summary>Maps endpoints relative to <c>/console/{Id}</c>.</summary>
    public virtual void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
