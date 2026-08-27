using Labrydor.Domain.Common;

namespace Labrydor.Domain.Watches;

public readonly record struct WatchId
{
    public WatchId(Guid value)
    {
        Value = Guard.NotEmpty(value, nameof(value));
    }

    public Guid Value { get; }

    public static WatchId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D");
}
