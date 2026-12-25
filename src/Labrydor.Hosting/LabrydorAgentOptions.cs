namespace Labrydor.Hosting;

/// <summary>
/// What a program adds to the Agent it hosts. With nothing set, the Agent runs unchanged.
/// </summary>
public sealed class LabrydorAgentOptions
{
    /// <summary>Product name shown in the console menu. When null, the console shows its default text.</summary>
    public string? ProductName { get; set; }

    /// <summary>Modules to include, in the order their links appear.</summary>
    public IList<LabrydorHostModule> Modules { get; } = [];
}
