using System.Diagnostics;
using Labrydor.Hosting.MisplacedPageModule;
using Labrydor.Hosting.SampleHost;
using Labrydor.LocalApi.Console;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Labrydor.Hosting.Tests;

/// <summary>Starts the sample host's modules plus one more, which most tests set up incorrectly.</summary>
public sealed class ModuleSetupTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly TestDirectory _directory = new();

    // Shows that the failures below come from the module and not from how these tests start the host.
    [Fact]
    public async Task CorrectModuleStarts()
    {
        TestModule module = new("extra-2", "/console/extra-2", "/console/extra-2/details");

        Assert.Equal(0, await RunAsync(module));
        Assert.True(File.Exists(_directory.DatabasePath));
    }

    [Fact]
    public async Task DuplicateIdIsRejected() => await AssertRejectedAsync(new TestModule("sample-tools"));

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Extra")]
    [InlineData("SAMPLE")]
    [InlineData("1extra")]
    [InlineData("-extra")]
    [InlineData("extra_one")]
    [InlineData("extra one")]
    [InlineData("extra.one")]
    [InlineData("extra/one")]
    [InlineData("../extra")]
    [InlineData("{extra}")]
    [InlineData("éxtra")]
    [InlineData("extra\n")]
    public async Task MalformedIdIsRejected(string id) => await AssertRejectedAsync(new TestModule(id));

    [Theory]
    [InlineData("login")]
    [InlineData("logout")]
    [InlineData("denied")]
    [InlineData("workflows")]
    [InlineData("watches")]
    [InlineData("secrets")]
    [InlineData("history")]
    [InlineData("health")]
    [InlineData("audit")]
    [InlineData("diagnostics")]
    [InlineData("settings")]
    public async Task BuiltInPageNameIsRejectedAsAnId(string id) => await AssertRejectedAsync(new TestModule(id));

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("/console")]
    [InlineData("/console/")]
    [InlineData("/console/history")]
    [InlineData("/console/sample")]
    [InlineData("/console/extrax")]
    [InlineData("/console/extra-one")]
    [InlineData("/api/extra")]
    [InlineData("/extra")]
    [InlineData("extra")]
    [InlineData("console/extra")]
    [InlineData("/console/extra/..")]
    [InlineData("/console/extra/../settings")]
    [InlineData("/console/extra/%2e%2e/settings")]
    [InlineData("/console/extra\\..\\settings")]
    [InlineData("//example.com/console/extra")]
    [InlineData("https://example.com/console/extra")]
    [InlineData("http://localhost/console/extra")]
    [InlineData("javascript:alert('/console/extra')")]
    public async Task LinkOutsideTheModulesPathIsRejected(string path)
        => await AssertRejectedAsync(new TestModule("extra", "/console/extra", path));

    [Fact]
    public async Task RazorPageOutsideTheModulesPathIsRejected() => await AssertRejectedAsync(new AnnexModule());

    public void Dispose() => _directory.Dispose();

    private async Task AssertRejectedAsync(LabrydorHostModule module)
    {
        InvalidOperationException exception =
            await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(module));

        Assert.Contains(module.Id.Trim(), exception.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(_directory.DatabasePath), "The database was created.");
        Assert.False(File.Exists(_directory.DatabasePath + ".owner.lock"), "The database was opened.");
    }

    private async Task<int> RunAsync(LabrydorHostModule module)
    {
        string[] args =
        [
            // Without this the host takes its name, and so its pages and static files, from the test runner.
            "--applicationName=" + typeof(Program).Assembly.GetName().Name,
            "--contentRoot=" + AppContext.BaseDirectory,
            "--Storage:DatabasePath=" + _directory.DatabasePath,
            "--LocalConsole:BootstrapAdminPassword=setup-test-password",
            "--Urls=http://127.0.0.1:0"
        ];

        using HostStopper stopper = new();
        Task<int> run = Task.Run(() => LabrydorAgentHost.RunAsync(args, options =>
        {
            options.Modules.Add(new SampleModule());
            options.Modules.Add(new ToolsModule());
            options.Modules.Add(module);
        }));

        return await run.WaitAsync(Timeout);
    }

    private sealed class TestModule(string id, params string[] linkPaths) : LabrydorHostModule
    {
        public override string Id => id;

        public override IReadOnlyList<ConsoleMenuLink> MenuLinks { get; } =
            [.. linkPaths.Select(path => new ConsoleMenuLink("Extra", path))];
    }

    /// <summary>
    /// Stops any host as soon as it has started, so <see cref="LabrydorAgentHost.RunAsync"/> returns. It listens for the
    /// event that .NET raises when a host is built, because the caller of RunAsync never gets the host itself.
    /// </summary>
    private sealed class HostStopper : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly List<IDisposable> _subscriptions = [];
        private IHostApplicationLifetime? _lifetime;

        public HostStopper() => _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == "Microsoft.Extensions.Hosting")
            {
                _subscriptions.Add(value.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value is { Key: "HostBuilt", Value: IHost host })
            {
                _lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
                _lifetime.ApplicationStarted.Register(_lifetime.StopApplication);
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void Dispose()
        {
            _subscriptions.ForEach(subscription => subscription.Dispose());
            try
            {
                _lifetime?.StopApplication();
            }
            catch (ObjectDisposedException)
            {
                // The host has already stopped.
            }
        }
    }
}
