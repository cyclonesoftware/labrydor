namespace Labrydor.PluginSdk.Catalog;

/// <summary>Lists the extensions installed on this Agent and which capabilities each provides.</summary>
public interface IExtensionCatalog
{
    IReadOnlyList<ExtensionDescriptor> GetInstalled();

    IReadOnlyList<ExtensionDescriptor> ProvidersOf(LabrydorCapability capability);
}

/// <summary>Builds an extension catalog from the extensions registered with the host.</summary>
public sealed class LocalExtensionCatalog : IExtensionCatalog
{
    private readonly IReadOnlyList<ExtensionDescriptor> _extensions;

    public LocalExtensionCatalog(IEnumerable<ILabrydorExtension> extensions)
    {
        ArgumentNullException.ThrowIfNull(extensions);

        _extensions = extensions
            .Select(extension => new ExtensionDescriptor(extension.Metadata, extension.ProvidedCapabilities))
            .ToList();
    }

    public IReadOnlyList<ExtensionDescriptor> GetInstalled() => _extensions;

    public IReadOnlyList<ExtensionDescriptor> ProvidersOf(LabrydorCapability capability)
        => _extensions.Where(extension => extension.Capabilities.Contains(capability)).ToList();
}
