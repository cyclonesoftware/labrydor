using System.Collections.Concurrent;

namespace Labrydor.Application.Workflows;

/// <summary>
/// Bounds concurrency per string key using one semaphore per key. Used to cap concurrent actions of a
/// given kind so, for example, a burst of events cannot spawn hundreds of simultaneous processes.
/// </summary>
public sealed class KeyedConcurrencyLimiter
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _semaphores = new();

    public async Task<IDisposable> AcquireAsync(string key, int maxConcurrency, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (maxConcurrency < 1)
        {
            maxConcurrency = 1;
        }

        SemaphoreSlim semaphore = _semaphores.GetOrAdd(key, _ => new SemaphoreSlim(maxConcurrency, maxConcurrency));
        await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Releaser(semaphore);
    }

    private sealed class Releaser : IDisposable
    {
        private readonly SemaphoreSlim _semaphore;
        private bool _released;

        public Releaser(SemaphoreSlim semaphore)
        {
            _semaphore = semaphore;
        }

        public void Dispose()
        {
            if (_released)
            {
                return;
            }

            _released = true;
            _semaphore.Release();
        }
    }
}
