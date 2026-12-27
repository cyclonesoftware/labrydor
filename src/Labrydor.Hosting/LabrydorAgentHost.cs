using System.Security.Cryptography;
using Labrydor.Agent;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Infrastructure.LocalControl;
using Labrydor.Infrastructure.Persistence;
using Labrydor.LocalApi;
using Labrydor.LocalApi.Console;

namespace Labrydor.Hosting;

/// <summary>
/// Runs a complete Labrydor Agent inside the calling program.
/// </summary>
public static class LabrydorAgentHost
{
    private const string ResetAdminPasswordArgument = "--reset-admin-password";
    private const string RecoverDatabaseArgument = "--recover-database";

    /// <summary>
    /// Runs the Agent until it is stopped and returns the process exit code. A program calls this once, as its whole
    /// <c>Program.cs</c>: <c>return await LabrydorAgentHost.RunAsync(args);</c>
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A module is set up incorrectly. The message names the module, and the Agent has not opened its database.
    /// </exception>
    public static async Task<int> RunAsync(string[] args, Action<LabrydorAgentOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        LabrydorAgentOptions options = new();
        configure?.Invoke(options);
        HostModules modules = new(options);

        bool resetAdminPassword = args.Contains(ResetAdminPasswordArgument, StringComparer.Ordinal);
        bool recoverDatabase = args.Contains(RecoverDatabaseArgument, StringComparer.Ordinal);
        if (resetAdminPassword && recoverDatabase)
        {
            Console.Error.WriteLine($"Run {RecoverDatabaseArgument} first, and then {ResetAdminPasswordArgument}.");
            return 1;
        }

        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            args.Where(arg => arg is not (ResetAdminPasswordArgument or RecoverDatabaseArgument)).ToArray());

        // Run as a Windows Service when launched by the Service Control Manager. This is a no-op when the
        // Agent is run interactively or on a non-Windows host, so the same build serves both. Running as a
        // service also routes lifetime logging to the Windows Event Log.
        builder.Services.AddWindowsService(service => service.ServiceName = "LabrydorAgent");
        AgentServices.Add(builder.Services, builder.Configuration, () => ResolveDatabasePath(builder.Configuration));
        modules.ConfigureServices(builder.Services, builder.Configuration);
        if (!recoverDatabase)
        {
            // This opens the database, which can change it. A refused recovery must leave every file as it was.
            UseSavedNetworkAddress(builder.WebHost, ResolveDatabasePath(builder.Configuration));
        }

        WebApplication app = builder.Build();
        string databasePath = ResolveDatabasePath(app.Configuration);
        modules.CheckPages(app.Services);

        // Own the database before migration, bootstrap, recovery, or monitor startup. The offline recovery
        // command follows the same rule and cannot modify a running Agent's credentials/database.
        AgentDatabaseOwnership acquiredOwnership;
        try
        {
            acquiredOwnership = AgentDatabaseOwnership.Acquire(databasePath);
        }
        catch (InvalidOperationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            await app.DisposeAsync();
            return 1;
        }

        using AgentDatabaseOwnership databaseOwnership = acquiredOwnership;
        try
        {
            if (recoverDatabase)
            {
                return await RecoverDatabaseAsync(app, databasePath);
            }

            if (resetAdminPassword)
            {
                await ResetAdminPasswordAsync(app, databasePath);
                return 0;
            }

            await LocalApiEndpoints.InitializeLocalApiAsync(app, databasePath);
        }
        catch (AgentDatabaseUnreadableException exception)
        {
            // A service has no console, so the event log needs the message too.
            app.Logger.LogCritical("{Message}", exception.Message);
            Console.Error.WriteLine(exception.Message);
            await app.DisposeAsync();
            return 1;
        }

        app.UseLabrydorNetworkBindingGuard();
        app.MapLabrydorLocalApi();
        app.MapLabrydorLocalConsole();
        modules.MapEndpoints(app);
        await app.RunAsync();
        return Environment.ExitCode;
    }

    private static string ResolveDatabasePath(IConfiguration configuration)
    {
        string configuredPath = configuration["Storage:DatabasePath"] ?? "data/labrydor-agent.db";
        return Path.IsPathRooted(configuredPath)
            ? configuredPath
            : Path.Combine(AppContext.BaseDirectory, configuredPath);
    }

    private static void UseSavedNetworkAddress(IWebHostBuilder webHost, string databasePath)
    {
        LocalNetworkBindingSettings settings = SqliteLocalNetworkSettingsStore.TryReadOrDefault(databasePath);
        if (settings.BindWebUiAllInterfaces || settings.BindApiAllInterfaces)
        {
            webHost.UseUrls($"http://0.0.0.0:{settings.ListenPort}");
        }
        else if (settings.ListenPort != 5075)
        {
            webHost.UseUrls($"http://127.0.0.1:{settings.ListenPort}");
        }
    }

    private static async Task<int> RecoverDatabaseAsync(WebApplication app, string databasePath)
    {
        await using (app)
        {
            string recoveryKey = AdminCredentialRecovery.ReadPassword("Recovery key (input hidden): ");
            try
            {
                AgentDatabaseRecovery.Recover(databasePath, recoveryKey);
            }
            catch (Exception exception) when (exception is AgentDatabaseUnreadableException or IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }

            Console.WriteLine("The database can be opened on this computer again. The recovery key stays valid.");
            await new SqliteLocalDatabaseMigrator(databasePath).MigrateAsync(CancellationToken.None);
            await app.Services.GetRequiredService<ILocalAuditWriter>().RecordAsync(
                "local-recovery", AuditActions.DatabaseRecovered, "database", null, null, CancellationToken.None);

            IReadOnlyList<string> lostSecrets = await FindUnreadableSecretsAsync(app.Services.GetRequiredService<ISecretStore>());
            Console.WriteLine(lostSecrets.Count == 0
                ? "All saved secrets can still be used."
                : "Windows on this computer cannot decrypt these saved secrets. Enter them again on the Secrets page:");
            foreach (string name in lostSecrets)
            {
                Console.WriteLine(name);
            }

            return 0;
        }
    }

    private static async Task<IReadOnlyList<string>> FindUnreadableSecretsAsync(ISecretStore secrets)
    {
        List<string> unreadable = [];
        foreach (string name in await secrets.ListNamesAsync(CancellationToken.None))
        {
            try
            {
                await secrets.GetAsync(name, CancellationToken.None);
            }
            catch (CryptographicException)
            {
                unreadable.Add(name);
            }
        }

        return unreadable;
    }

    private static async Task ResetAdminPasswordAsync(WebApplication app, string databasePath)
    {
        await using (app)
        {
            string password = AdminCredentialRecovery.ReadPassword();
            await AdminCredentialRecovery.ResetAsync(
                databasePath, app.Services.GetRequiredService<LocalCredentialService>(), password, CancellationToken.None);
            Console.WriteLine("Admin console password reset. Previous admin API credentials and console sessions are invalid.");
        }
    }
}
