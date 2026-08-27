using Labrydor.Domain.Common;

namespace Labrydor.Domain.Events;

public readonly record struct FilesystemEventId
{
    public FilesystemEventId(Guid value)
    {
        Value = Guard.NotEmpty(value, nameof(value));
    }

    public Guid Value { get; }

    public static FilesystemEventId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D");
}
