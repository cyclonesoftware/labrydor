namespace Labrydor.Application.Time;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
