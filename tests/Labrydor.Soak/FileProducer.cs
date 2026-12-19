using System.Diagnostics;

namespace Labrydor.Soak;

/// <summary>
/// Writes uniquely named files into the watched folder at a steady rate, with periodic bursts. Each name is
/// recorded so delivery can be checked file by file rather than by count alone.
/// </summary>
internal sealed class FileProducer
{
    private readonly string _incoming;
    private readonly SoakOptions _options;
    private readonly Random _random = new(804);
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private int _sequence;

    public FileProducer(string incoming, SoakOptions options)
    {
        _incoming = incoming;
        _options = options;
    }

    public int Written
    {
        get
        {
            lock (_gate)
            {
                return _names.Count;
            }
        }
    }

    public int WriteFailures { get; private set; }

    public IReadOnlyCollection<string> Names
    {
        get
        {
            lock (_gate)
            {
                return _names.ToArray();
            }
        }
    }

    public async Task RunAsync(TimeSpan duration, CancellationToken cancellationToken)
    {
        Stopwatch clock = Stopwatch.StartNew();
        TimeSpan burstInterval = TimeSpan.FromMinutes(_options.BurstEveryMinutes);
        TimeSpan nextBurst = burstInterval > TimeSpan.Zero ? burstInterval : TimeSpan.MaxValue;
        double steady = 0;

        while (clock.Elapsed < duration && !cancellationToken.IsCancellationRequested)
        {
            if (clock.Elapsed >= nextBurst)
            {
                for (int i = 0; i < _options.BurstSize; i++)
                {
                    await WriteOneAsync(cancellationToken).ConfigureAwait(false);
                }

                nextBurst += burstInterval;
            }

            // Pace against wall time so slow writes do not silently lower the offered rate.
            double due = clock.Elapsed.TotalSeconds * _options.FilesPerSecond;
            while (steady < due)
            {
                await WriteOneAsync(cancellationToken).ConfigureAwait(false);
                steady++;
            }

            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WriteOneAsync(CancellationToken cancellationToken)
    {
        string name = $"soak-{Interlocked.Increment(ref _sequence):D8}.dat";
        byte[] content = new byte[_random.Next(_options.MinFileBytes, _options.MaxFileBytes + 1)];
        _random.NextBytes(content);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(_incoming, name), content, cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                _names.Add(name);
            }
        }
        catch (IOException)
        {
            WriteFailures++;
        }
    }
}
