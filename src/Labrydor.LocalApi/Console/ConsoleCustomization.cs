using Labrydor.Application.Security;

namespace Labrydor.LocalApi.Console;

/// <summary>The part of the console that belongs to one host module: <c>/console/{Id}</c> and everything below it.</summary>
public sealed record ConsoleModuleArea(string Id, IReadOnlyList<ConsoleMenuLink> Links)
{
    public PathString Path => $"/console/{Id}";
}

/// <summary>
/// What the program hosting the Agent changes in the console. Not registered when it changes nothing.
/// </summary>
public sealed class ConsoleCustomization(string? productName, IReadOnlyList<ConsoleModuleArea> areas)
{
    public string? ProductName { get; } = productName;

    public IReadOnlyList<ConsoleModuleArea> Areas { get; } = areas;

    /// <summary>Menu links this user may open.</summary>
    public IEnumerable<ConsoleMenuLink> LinksFor(LocalPrincipal? principal, LocalRequestAuthorizer authorizer)
    {
        return Areas.SelectMany(area => area.Links)
            .Where(link => link.RequiredPermission is not { } permission
                || authorizer.Authorize(principal, permission).IsAuthorized);
    }

    /// <summary>The link for the current page: the one with the longest path that contains it.</summary>
    public ConsoleMenuLink? ActiveLink(PathString path)
    {
        return Areas.SelectMany(area => area.Links)
            .Where(link => path.StartsWithSegments(link.Path))
            .MaxBy(link => link.Path.Length);
    }

    /// <summary>Permissions needed for a path: those of every link whose path contains it.</summary>
    internal IEnumerable<LocalPermission> PermissionsFor(PathString path)
    {
        return Areas.SelectMany(area => area.Links)
            .Where(link => path.StartsWithSegments(link.Path))
            .Select(link => link.RequiredPermission)
            .OfType<LocalPermission>();
    }
}
