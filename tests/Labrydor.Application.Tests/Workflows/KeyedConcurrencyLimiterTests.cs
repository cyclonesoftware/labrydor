using Labrydor.Application.Workflows;

namespace Labrydor.Application.Tests.Workflows;

public sealed class KeyedConcurrencyLimiterTests
{
    [Fact]
    public async Task LimitsConcurrentHoldersPerKey()
    {
        KeyedConcurrencyLimiter limiter = new();

        IDisposable first = await limiter.AcquireAsync("k", 2, CancellationToken.None);
        IDisposable second = await limiter.AcquireAsync("k", 2, CancellationToken.None);

        Task<IDisposable> third = limiter.AcquireAsync("k", 2, CancellationToken.None);
        Assert.False(third.IsCompleted);

        first.Dispose();
        IDisposable acquired = await third;
        acquired.Dispose();
        second.Dispose();
    }

    [Fact]
    public async Task DifferentKeysDoNotBlockEachOther()
    {
        KeyedConcurrencyLimiter limiter = new();

        IDisposable a = await limiter.AcquireAsync("a", 1, CancellationToken.None);
        Task<IDisposable> b = limiter.AcquireAsync("b", 1, CancellationToken.None);

        Assert.True(b.IsCompleted);
        a.Dispose();
        (await b).Dispose();
    }
}
