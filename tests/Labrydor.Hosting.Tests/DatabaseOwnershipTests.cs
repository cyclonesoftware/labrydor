using System.Net;

namespace Labrydor.Hosting.Tests;

public sealed class DatabaseOwnershipTests : IDisposable
{
    private const string OldPassword = "old-admin-password";
    private const string NewPassword = "new-admin-password";
    private const string DatabaseInUseMessage =
        "Cannot acquire exclusive Agent database ownership. "
        + "Stop the other Agent or recovery command using this database before retrying.";

    private readonly TestDirectory _directory = new();

    [Fact]
    public async Task SecondAgentOnTheSameDatabaseExitsWithAnError()
        => await AssertSecondHostIsRefusedAsync(HostProcess.AgentProgram);

    [Fact]
    public async Task SecondSampleHostOnTheSameDatabaseExitsWithAnError()
        => await AssertSecondHostIsRefusedAsync(HostProcess.SampleProgram);

    [Fact]
    public async Task ResetAdminPasswordReplacesThePassword()
    {
        using (HostProcess agent = StartAgent())
        {
            using HttpClient client = await agent.ConnectAsync();
            Assert.True(await ConsoleSession.TrySignInAsync(client, "admin", OldPassword));
            await agent.StopAsync();
        }

        using (HostProcess reset = StartReset())
        {
            await reset.WaitForExitAsync();
            Assert.True(reset.ExitCode == 0, reset.Error);
            Assert.Contains("Admin console password reset.", reset.Output, StringComparison.Ordinal);
        }

        using HostProcess restarted = StartAgent();
        using HttpClient restartedClient = await restarted.ConnectAsync();
        Assert.False(await ConsoleSession.TrySignInAsync(restartedClient, "admin", OldPassword));
        Assert.True(await ConsoleSession.TrySignInAsync(restartedClient, "admin", NewPassword));
    }

    [Fact]
    public async Task ResetAdminPasswordIsRefusedWhileTheAgentRuns()
    {
        using HostProcess agent = StartAgent();
        using HttpClient client = await agent.ConnectAsync();

        using HostProcess reset = StartReset();
        await AssertRefusedAsync(reset);

        Assert.True(await ConsoleSession.TrySignInAsync(client, "admin", OldPassword));
    }

    public void Dispose() => _directory.Dispose();

    private async Task AssertSecondHostIsRefusedAsync(string program)
    {
        using HostProcess first = HostProcess.Start(program, _directory.DatabasePath);
        using HttpClient client = await first.ConnectAsync();

        using HostProcess second = HostProcess.Start(program, _directory.DatabasePath);
        await AssertRefusedAsync(second);

        using HttpResponseMessage health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    private static async Task AssertRefusedAsync(HostProcess process)
    {
        await process.WaitForExitAsync();
        Assert.Equal(1, process.ExitCode);
        Assert.Equal(DatabaseInUseMessage, process.Error.Trim());
    }

    private HostProcess StartAgent()
        => HostProcess.Start(HostProcess.AgentProgram, _directory.DatabasePath,
            arguments: "--LocalConsole:BootstrapAdminPassword=" + OldPassword);

    private HostProcess StartReset()
        => HostProcess.Start(HostProcess.AgentProgram, _directory.DatabasePath, NewPassword, "--reset-admin-password");
}
