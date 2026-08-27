namespace Labrydor.Application.Persistence;

public interface ILocalDatabaseMigrator
{
    Task MigrateAsync(CancellationToken cancellationToken);
}
