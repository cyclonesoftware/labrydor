# Labrydor Hosting

`Labrydor.Hosting` runs a complete Labrydor Agent inside your own .NET program. `Labrydor.Agent` is the smallest example:

```csharp
using Labrydor.Hosting;

return await LabrydorAgentHost.RunAsync(args);
```

Your program must use `Microsoft.NET.Sdk.Web` and needs its own `appsettings.json`; start from the one in
`src/Labrydor.Agent`. Only one program can use a database at a time.

Labrydor is licensed under AGPL-3.0, and so is a program that includes it.

## Host modules

A host module adds services, console pages, endpoints and menu links. Modules are compiled into the program; nothing is
loaded from disk. To add workflow actions, secret stores or notifications instead, use `Labrydor.PluginSdk`.

```csharp
using Labrydor.Application.Security;
using Labrydor.Hosting;
using Labrydor.LocalApi.Console;

return await LabrydorAgentHost.RunAsync(args, options =>
{
    options.ProductName = "Contoso File Agent";
    options.Modules.Add(new ReportsModule());
});

internal sealed class ReportsModule : LabrydorHostModule
{
    public override string Id => "reports";

    public override IReadOnlyList<ConsoleMenuLink> MenuLinks =>
        [new("Reports", "/console/reports", LocalPermission.ViewHistory)];

    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/export", () => Results.Text("...")); // GET /console/reports/export
    }
}
```

Put the page itself in `Pages/Console/Reports/Index.cshtml` with a plain `@page` line. It gets the console's layout. Pages must
be in the same assembly as their module, and shared views in the module's own folder.

- **Addresses:** everything a module adds must be under `/console/{module ID}`.
- **Sign-in:** always required there, even if a page allows anonymous access.
- **Permissions:** a link's permission also protects its address and everything below it. If you give a page more addresses,
  check permissions in the page itself.
- **Forms:** Razor Pages check for forged requests automatically. Endpoints that change something must do so themselves.
- **Static files:** put them in `wwwroot/console/{module ID}` to require sign-in. Files elsewhere in `wwwroot` are public.
  Rebuild after changing one.
- **Mistakes:** a duplicate ID, an address outside the module's own path, or a view that would change another page stops the
  program at startup with an error that names the module.
- **Background services:** by default, .NET stops the whole program when a background service fails. Catch and log errors
  so that a module cannot stop file processing.
