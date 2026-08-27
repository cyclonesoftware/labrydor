namespace Labrydor.Infrastructure.Persistence;

public sealed class LocalDatabaseMigrationException : Exception
{
    public LocalDatabaseMigrationException(string message)
        : base(message)
    {
    }

    public LocalDatabaseMigrationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
