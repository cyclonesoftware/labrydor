using Labrydor.Domain.Common;

namespace Labrydor.Domain.Configuration;

/// <summary>
/// Monotonically increasing version of an Agent's configuration.
/// </summary>
/// <remarks>
/// Configuration must be versioned so an Agent can reject stale or out-of-order updates and
/// preserve the last valid configuration. Versions are ordered so activation can guarantee that
/// a newly activated configuration never regresses to an older revision.
/// </remarks>
public readonly record struct ConfigurationVersion : IComparable<ConfigurationVersion>
{
    public ConfigurationVersion(long value)
    {
        if (value < 1)
        {
            throw new DomainValidationException("Configuration version must be greater than or equal to one.");
        }

        Value = value;
    }

    public long Value { get; }

    /// <summary>
    /// The first configuration version applied to a freshly initialized Agent.
    /// </summary>
    public static ConfigurationVersion Initial => new(1);

    /// <summary>
    /// Returns the next sequential configuration version.
    /// </summary>
    public ConfigurationVersion Next() => new(Value + 1);

    public int CompareTo(ConfigurationVersion other) => Value.CompareTo(other.Value);

    public static bool operator <(ConfigurationVersion left, ConfigurationVersion right)
        => left.CompareTo(right) < 0;

    public static bool operator >(ConfigurationVersion left, ConfigurationVersion right)
        => left.CompareTo(right) > 0;

    public static bool operator <=(ConfigurationVersion left, ConfigurationVersion right)
        => left.CompareTo(right) <= 0;

    public static bool operator >=(ConfigurationVersion left, ConfigurationVersion right)
        => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
