using Labrydor.Application.Security;

namespace Labrydor.Infrastructure.Persistence;

/// <summary>Creates and uses the recovery key of one Agent database.</summary>
public sealed class AgentDatabaseRecovery(string databasePath) : IDatabaseRecoveryKeyStore
{
    private readonly Lock _lock = new();

    public bool Exists
    {
        get
        {
            try
            {
                return AgentDatabaseKeyFile.HasRecoveryKey(databasePath);
            }
            catch (AgentDatabaseUnreadableException)
            {
                // The running Agent has the key in memory, but nobody could recover from this file.
                return false;
            }
        }
    }

    public string Create()
    {
        lock (_lock)
        {
            DatabaseRecoveryKey recoveryKey = DatabaseRecoveryKey.Create();
            AgentDatabaseKeyFile.SetRecoveryKey(databasePath, recoveryKey);
            return recoveryKey.Format();
        }
    }

    /// <summary>Makes a database from another computer usable on this one. Only call this while owning the database.</summary>
    /// <exception cref="AgentDatabaseUnreadableException">Recovery is not possible. Nothing was changed.</exception>
    public static void Recover(string databasePath, string recoveryKey)
        => AgentDatabaseEncryption.Recover(databasePath, DatabaseRecoveryKey.TryParse(recoveryKey));
}
