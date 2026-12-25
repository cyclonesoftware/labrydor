using System.Reflection;
using System.Text.RegularExpressions;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Labrydor.Hosting;

/// <summary>
/// Checks a program's modules and adds them to the Agent. Setup mistakes stop the program at startup, where its author
/// sees them, instead of exposing a page.
/// </summary>
internal sealed partial class HostModules
{
    private const string RazorPageKind = "mvc.1.0.razor-page";

    private static readonly Assembly ConsoleAssembly = typeof(LocalConsoleExtensions).Assembly;

    private readonly LabrydorAgentOptions _options;
    private readonly IReadOnlyList<LabrydorHostModule> _modules;

    public HostModules(LabrydorAgentOptions options)
    {
        _options = options;
        _modules = [.. options.Modules];
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (LabrydorHostModule module in _modules)
        {
            if (module.Id is null || !IdPattern().IsMatch(module.Id))
            {
                throw Invalid(module, "its ID must start with a letter and use only lowercase letters, digits and hyphens.");
            }

            if (!ids.Add(module.Id))
            {
                throw Invalid(module, "another module has the same ID.");
            }

            foreach (ConsoleMenuLink link in module.MenuLinks)
            {
                if (string.IsNullOrWhiteSpace(link.Title) || link.Path is null || !IsLinkPath(module, link.Path))
                {
                    throw Invalid(module, $"menu link '{link.Title}' ({link.Path}) needs a title and a path at or below {PathOf(module)}, without /index at the end.");
                }
            }
        }
    }

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        if (_modules.Count == 0 && _options.ProductName is null)
        {
            return;
        }

        services.AddSingleton(new ConsoleCustomization(
            _options.ProductName,
            [.. _modules.Select(module => new ConsoleModuleArea(module.Id, [.. module.MenuLinks]))]));

        IMvcCoreBuilder mvc = services.AddMvcCore();
        foreach (Assembly assembly in _modules.Select(module => module.GetType().Assembly).Distinct())
        {
            // The program's own assembly is usually found already; adding it twice would duplicate its pages.
            string? name = assembly.GetName().Name;
            if (!mvc.PartManager.ApplicationParts.Any(part => part is AssemblyPart && part.Name == name))
            {
                mvc.AddApplicationPart(assembly);
            }
        }

        foreach (LabrydorHostModule module in _modules)
        {
            module.ConfigureServices(services, configuration);
        }
    }

    /// <summary>Checks the modules' Razor Pages, which are only known once the program is built.</summary>
    public void CheckPages(IServiceProvider services)
    {
        if (_modules.Count == 0)
        {
            return;
        }

        // View imports only matter while compiling, so they cannot affect another file.
        (string Path, bool IsPage, Assembly Assembly)[] files = [.. services.GetRequiredService<ApplicationPartManager>()
            .ApplicationParts.OfType<CompiledRazorAssemblyPart>()
            .SelectMany(part => ((IRazorCompiledItemProvider)part).CompiledItems
                .Select(item => (item.Identifier, item.Kind == RazorPageKind, part.Assembly)))
            .Where(file => !file.Identifier.EndsWith("/_ViewImports.cshtml", StringComparison.OrdinalIgnoreCase))];
        CheckFiles(files);

        ILookup<string, Assembly> owners =
            files.ToLookup(file => file.Path, file => file.Assembly, StringComparer.OrdinalIgnoreCase);

        foreach (PageActionDescriptor page in services.GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items.OfType<PageActionDescriptor>())
        {
            string route = "/" + page.AttributeRouteInfo?.Template;
            Assembly? owner = owners[page.RelativePath].FirstOrDefault();
            if (owner == ConsoleAssembly)
            {
                if (_modules.FirstOrDefault(module => IsWithin(module, route)) is { } clash)
                {
                    throw Invalid(clash, $"its ID is already used by the built-in page {route}.");
                }
            }
            else if (!_modules.Any(module => module.GetType().Assembly == owner && IsWithin(module, route)))
            {
                throw Invalid(owner, $"page {page.RelativePath} has the address {route}, which is not below the path of a module in the same assembly.");
            }
        }
    }

    private void CheckFiles((string Path, bool IsPage, Assembly Assembly)[] files)
    {
        foreach (var copies in files.GroupBy(file => file.Path, StringComparer.OrdinalIgnoreCase))
        {
            Assembly[] assemblies = [.. copies.Select(file => file.Assembly).Distinct()];
            if (assemblies.Length > 1)
            {
                throw Invalid(assemblies.Last(assembly => assembly != ConsoleAssembly),
                    $"its file {copies.Key} has the same path as a file in another assembly, and would replace it. Move or rename it.");
            }
        }

        foreach ((string path, bool isPage, Assembly assembly) in files)
        {
            if (assembly != ConsoleAssembly && !isPage && SharedFolderPattern().IsMatch(path))
            {
                throw Invalid(assembly, $"its file {path} would also affect built-in pages. Move it to the module's own folder.");
            }
        }
    }

    public void MapEndpoints(WebApplication app)
    {
        foreach (LabrydorHostModule module in _modules)
        {
            // The API description is public, so module endpoints stay out of it.
            module.MapEndpoints(app.MapGroup(PathOf(module)).RequireAuthorization().ExcludeFromDescription());
        }
    }

    private static string PathOf(LabrydorHostModule module)
    {
        return $"/console/{module.Id}";
    }

    private static bool IsWithin(LabrydorHostModule module, string route)
    {
        return new PathString(route).StartsWithSegments(PathOf(module));
    }

    private static bool IsLinkPath(LabrydorHostModule module, string path)
    {
        // A page named Index also answers at its folder's address, where the link's permission would not apply.
        return LinkPathPattern().IsMatch(path) && !path.EndsWith("/index", StringComparison.OrdinalIgnoreCase)
            && (path == PathOf(module) || path.StartsWith(PathOf(module) + "/", StringComparison.Ordinal));
    }

    private static InvalidOperationException Invalid(LabrydorHostModule module, string problem)
    {
        return new InvalidOperationException($"Host module '{module.Id}' ({module.GetType().FullName}) is not valid: {problem}");
    }

    private InvalidOperationException Invalid(Assembly? assembly, string problem)
    {
        return _modules.FirstOrDefault(module => module.GetType().Assembly == assembly) is { } module
            ? Invalid(module, problem)
            : new InvalidOperationException($"Assembly '{assembly?.GetName().Name}', which contains no host module, is not valid: {problem}");
    }

    [GeneratedRegex(@"\A[a-z][a-z0-9-]*\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\A(/[A-Za-z0-9_-]+)+\z")]
    private static partial Regex LinkPathPattern();

    /// <summary>Files directly in the folders where built-in pages look for their layout and start files.</summary>
    [GeneratedRegex(@"\A(/Pages(/Console)?)?/[^/]+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SharedFolderPattern();
}
