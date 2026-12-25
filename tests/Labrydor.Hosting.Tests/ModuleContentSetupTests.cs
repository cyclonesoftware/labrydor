using Labrydor.Hosting.SampleHost;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// The Web SDK writes this into a program that references a Razor Pages library. It only has an effect when this
// assembly is named as the program, as in PageOfAnUnrelatedLibraryIsReportedByLibrary.
[assembly: ApplicationPart("Labrydor.Hosting.PageLibrary")]

namespace Labrydor.Hosting.Tests;

/// <summary>Which views, pages and link paths a module may bring.</summary>
public sealed class ModuleContentSetupTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static readonly string SampleProgramName = typeof(Program).Assembly.GetName().Name!;

    private readonly TestDirectory _directory = new();

    [Theory]
    [InlineData("/Pages/Console/_ViewStart.cshtml")]
    [InlineData("/Pages/Console/_Layout.cshtml")]
    [InlineData("/Pages/Console/_Box.cshtml")]
    [InlineData("/Pages/_Layout.cshtml")]
    [InlineData("/Pages/_Box.cshtml")]
    [InlineData("/Pages/_ViewStart.cshtml")]
    [InlineData("/Pages/Shared/_Layout.cshtml")]
    [InlineData("/pages/shared/_layout.cshtml")]
    [InlineData("/Pages/Console/History.cshtml")]
    public async Task ViewThatWouldAffectTheConsoleIsRejected(string viewPath)
        => await AssertRejectedAsync("extra", EmittedModule.Create("extra", viewPath));

    [Fact]
    public async Task ViewsInTheModulesOwnFolderAreAllowed()
        => Assert.Equal(0, await RunAsync(SampleProgramName, EmittedModule.Create(
            "extra", "/Pages/Console/Extra/_ViewStart.cshtml", "/Pages/Console/Extra/_Box.cshtml")));

    [Fact]
    public async Task SameViewPathInTwoModuleLibrariesIsRejected()
    {
        const string viewPath = "/Pages/Shared/_Box.cshtml";

        // Either module may be named.
        await AssertRejectedAsync("box-", EmittedModule.Create("box-one", viewPath), EmittedModule.Create("box-two", viewPath));
    }

    [Theory]
    [InlineData("/Pages/_ViewImports.cshtml")]
    [InlineData("/Pages/Console/_ViewImports.cshtml")]
    public async Task SameViewImportsPathInTwoModuleLibrariesIsAllowed(string viewPath)
        => Assert.Equal(0, await RunAsync(
            SampleProgramName, EmittedModule.Create("first", viewPath), EmittedModule.Create("second", viewPath)));

    [Theory]
    [InlineData("/console/extra/index")]
    [InlineData("/console/extra/Index")]
    [InlineData("/console/extra/reports/INDEX")]
    public async Task LinkToAnIndexAddressIsRejected(string path)
        => await AssertRejectedAsync("extra", new LinkModule("extra", path));

    [Fact]
    public async Task LinkThatOnlyStartsWithIndexIsAllowed()
        => Assert.Equal(0, await RunAsync(SampleProgramName, new LinkModule("extra", "/console/extra/index-cards")));

    [Fact]
    public async Task PageOfAnUnrelatedLibraryIsReportedByLibrary()
    {
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunAsync(typeof(ModuleContentSetupTests).Assembly.GetName().Name!, new LinkModule("bystander", "/console/bystander")));

        Assert.Contains("Labrydor.Hosting.PageLibrary", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("bystander", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(StopWhenStartedModule.ModuleId, exception.Message, StringComparison.Ordinal);
        AssertDatabaseNotOpened();
    }

    public void Dispose() => _directory.Dispose();

    private async Task AssertRejectedAsync(string expectedText, params LabrydorHostModule[] modules)
    {
        InvalidOperationException exception =
            await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(SampleProgramName, modules));

        Assert.Contains(expectedText, exception.Message, StringComparison.OrdinalIgnoreCase);
        AssertDatabaseNotOpened();
    }

    private void AssertDatabaseNotOpened()
    {
        Assert.False(File.Exists(_directory.DatabasePath), "The database was created.");
        Assert.False(File.Exists(_directory.DatabasePath + ".owner.lock"), "The database was opened.");
    }

    /// <summary>Runs a host that stops as soon as it has started, so a wrongly accepted module returns 0.</summary>
    private async Task<int> RunAsync(string programName, params LabrydorHostModule[] modules)
    {
        string[] args =
        [
            "--applicationName=" + programName,
            "--contentRoot=" + AppContext.BaseDirectory,
            "--Storage:DatabasePath=" + _directory.DatabasePath,
            "--LocalConsole:BootstrapAdminPassword=setup-test-password",
            "--Urls=http://127.0.0.1:0"
        ];
        bool isSampleProgram = programName == SampleProgramName;

        Task<int> run = Task.Run(() => LabrydorAgentHost.RunAsync(args, options =>
        {
            if (isSampleProgram)
            {
                // The sample program's own pages need their modules.
                options.Modules.Add(new SampleModule());
                options.Modules.Add(new ToolsModule());
            }

            options.Modules.Add(new StopWhenStartedModule());
            foreach (LabrydorHostModule module in modules)
            {
                options.Modules.Add(module);
            }
        }));

        return await run.WaitAsync(Timeout);
    }

    private sealed class LinkModule(string id, string linkPath) : LabrydorHostModule
    {
        public override string Id => id;

        public override IReadOnlyList<ConsoleMenuLink> MenuLinks { get; } = [new("Extra", linkPath)];
    }

    private sealed class StopWhenStartedModule : LabrydorHostModule
    {
        public const string ModuleId = "stop-when-started";

        public override string Id => ModuleId;

        public override void ConfigureServices(IServiceCollection services, IConfiguration configuration)
            => services.AddHostedService<StopWhenStarted>();
    }

    private sealed class StopWhenStarted(IHostApplicationLifetime lifetime) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            lifetime.ApplicationStarted.Register(lifetime.StopApplication);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
