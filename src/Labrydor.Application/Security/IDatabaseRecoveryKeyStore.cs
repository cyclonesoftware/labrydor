namespace Labrydor.Application.Security;

/// <summary>Stores what a recovery key needs to open the Agent's database on another computer.</summary>
public interface IDatabaseRecoveryKeyStore
{
    /// <summary>Whether a recovery key was created. The key itself is not stored.</summary>
    bool Exists { get; }

    /// <summary>Creates a recovery key, replacing an earlier one, and returns it. It cannot be read again.</summary>
    string Create();
}
