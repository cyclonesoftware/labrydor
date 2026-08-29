namespace Labrydor.Platform.Windows.Monitoring.Usn;

public class UsnJournalException : Exception
{
    public UsnJournalException(string message)
        : base(message)
    {
    }

    public UsnJournalException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class UsnJournalUnavailableException : UsnJournalException
{
    public UsnJournalUnavailableException(string message)
        : base(message)
    {
    }

    public UsnJournalUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class UsnJournalContinuityException : UsnJournalException
{
    public UsnJournalContinuityException(string message)
        : base(message)
    {
    }
}
