namespace Labrydor.PluginSdk.Catalog;

/// <summary>
/// A named extension package: an installable unit that declares which capabilities it provides. An
/// extension is the coarse unit an operator installs; the providers it registers are the fine-grained
/// capability implementations.
/// </summary>
public interface ILabrydorExtension
{
    ProviderMetadata Metadata { get; }

    IReadOnlyList<LabrydorCapability> ProvidedCapabilities { get; }
}

/// <summary>A snapshot description of an installed extension.</summary>
public sealed record ExtensionDescriptor(ProviderMetadata Metadata, IReadOnlyList<LabrydorCapability> Capabilities);
