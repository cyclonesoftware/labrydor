namespace Labrydor.Infrastructure.Persistence;

/// <summary>
/// Process-lifetime ownership of an Agent database. The persistent sidecar contains no data; the OS
/// closes the exclusive handle even after process death, so a stale file never prevents recovery.
/// </summary>
public sealed class AgentDatabaseOwnership : IDisposable
{
    private readonly FileStream _handle;

    private AgentDatabaseOwnership(FileStream handle) => _handle = handle;

    public static AgentDatabaseOwnership Acquire(string databasePath)
    {
        string fullPath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        try
        {
            return new AgentDatabaseOwnership(new FileStream(fullPath + ".owner.lock",
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException("Cannot acquire exclusive Agent database ownership. " +
                "Stop the other Agent or recovery command using this database before retrying.", exception);
        }
    }

    public void Dispose() => _handle.Dispose();
}
