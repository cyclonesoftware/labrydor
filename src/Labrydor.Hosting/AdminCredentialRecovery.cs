using System.Text;
using Labrydor.Application.Security;
using Labrydor.Infrastructure.Persistence;
using Labrydor.LocalApi.Console;

namespace Labrydor.Agent;

/// <summary>Offline recovery runs inside the Agent, before listeners or workflow workers start.</summary>
internal static class AdminCredentialRecovery
{
    internal static async Task ResetAsync(
        string databasePath, LocalCredentialService credentials, string password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        if (!File.Exists(databasePath))
        {
            throw new InvalidOperationException("Recovery requires an existing Agent database. Check Storage:DatabasePath.");
        }

        await new SqliteLocalDatabaseMigrator(databasePath).MigrateAsync(cancellationToken).ConfigureAwait(false);
        await credentials.RemoveAsync("admin", "local-recovery", cancellationToken).ConfigureAwait(false);
        await credentials.SetConsolePasswordAsync("admin", password, LocalRole.Admin, "local-recovery", cancellationToken)
            .ConfigureAwait(false);
        new InitialAdminPasswordFile(databasePath).Delete();
    }

    internal static string ReadPassword(string prompt = "New admin password (input hidden): ")
    {
        // Automation supplies stdin so the secret never appears in process arguments or config files.
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine() ?? string.Empty;
        }

        Console.Write(prompt);
        StringBuilder password = new();
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return password.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0) { password.Length--; }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
            }
        }
    }
}
