using Labrydor.Hosting;
using Labrydor.Hosting.SampleHost;

return await LabrydorAgentHost.RunAsync(args, options =>
{
    options.ProductName = SampleProduct.Name;
    options.Modules.Add(new SampleModule());
    options.Modules.Add(new ToolsModule());
});

/// <summary>Exposes the sample host to the test project.</summary>
public partial class Program;
