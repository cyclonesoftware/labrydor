namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public class ReadDirectoryChangesException : Exception
{
    public ReadDirectoryChangesException(string message)
        : base(message)
    {
    }

    public ReadDirectoryChangesException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class ReadDirectoryChangesUnavailableException : ReadDirectoryChangesException
{
    public ReadDirectoryChangesUnavailableException(string message)
        : base(message)
    {
    }

    public ReadDirectoryChangesUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class ReadDirectoryChangesOverflowException : ReadDirectoryChangesException
{
    public ReadDirectoryChangesOverflowException(string message)
        : base(message)
    {
    }
}
