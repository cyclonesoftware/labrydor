using Labrydor.Application.Time;

namespace Labrydor.Infrastructure.Tests.Monitoring;

internal sealed class MutableTestClock : IClock
{
    public MutableTestClock(DateTimeOffset utcNow)
    {
        UtcNow = utcNow;
    }

    public DateTimeOffset UtcNow { get; set; }

    public void Advance(TimeSpan delta) => UtcNow += delta;
}
