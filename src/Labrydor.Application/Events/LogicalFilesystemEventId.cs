namespace Labrydor.Application.Events;

public readonly record struct LogicalFilesystemEventId
{
    public LogicalFilesystemEventId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("Logical filesystem event id must not be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static LogicalFilesystemEventId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D");
}
