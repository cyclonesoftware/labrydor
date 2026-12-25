using Microsoft.Data.Sqlite;

namespace Labrydor.Hosting.Tests;

internal sealed class TestDirectory : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));

    public TestDirectory() => Directory.CreateDirectory(_path);

    public string DatabasePath => Path.Combine(_path, "agent.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A leftover temporary folder must not hide the test's own result.
        }
    }
}
