namespace Labrydor.Infrastructure.Persistence;

/// <summary>
/// The Agent database or its key file cannot be used, and neither was changed. The message is written for an
/// administrator and never contains a key.
/// </summary>
public sealed class AgentDatabaseUnreadableException : Exception
{
    public AgentDatabaseUnreadableException(string message)
        : base(message)
    {
    }

    public AgentDatabaseUnreadableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
