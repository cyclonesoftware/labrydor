using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;

namespace Labrydor.Hosting.SampleHost;

/// <summary>
/// Has one open link and one that needs a permission. Nothing in this module checks sign-in or permissions itself.
/// </summary>
public sealed class SampleModule : LabrydorHostModule
{
    public override string Id => "sample";

    public override IReadOnlyList<ConsoleMenuLink> MenuLinks { get; } =
    [
        new("Sample home", "/console/sample"),
        new("Sample restricted", "/console/sample/restricted", LocalPermission.ViewAudit)
    ];

    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/status", () => "status");
        endpoints.MapPost("/status", () => "status posted");
        endpoints.MapGet("/anonymous-status", () => "anonymous status").AllowAnonymous();
        endpoints.MapPost("/anonymous-status", () => "anonymous status posted").AllowAnonymous();
        // JSON endpoints are separate because ASP.NET Core's cookie sign-in answers them with 401 by default.
        endpoints.MapGet("/json", () => new SampleStatus("json"));
        endpoints.MapPost("/json", (SampleStatus status) => status);
        endpoints.MapGet("/files/{**path}", (string path) => path);

        endpoints.MapGet("/restricted/data", () => "restricted data");
        endpoints.MapPost("/restricted/data", () => "restricted data posted");
        endpoints.MapGet("/restricted/json", () => new SampleStatus("restricted"));
        endpoints.MapGet("/restricted/anonymous", () => "restricted anonymous").AllowAnonymous();
        // The route does not name the restricted path, but it answers /restricted/summary.
        endpoints.MapGet("/{section}/summary", (string section) => section + " summary");
        // Similar name, but not below the restricted link's path.
        endpoints.MapGet("/restricted-notes", () => "open notes");
    }
}

public sealed record SampleStatus(string Value);
