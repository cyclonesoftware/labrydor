namespace Labrydor.Application.Security;

/// <summary>
/// Replaces known secret values with a redaction marker in free text before it reaches a log, an API
/// response, an exception message, or an audit diff. Redaction is a defense in depth: secrets should not
/// be placed in those channels in the first place, but if one slips through it is masked here.
/// </summary>
public sealed class SecretRedactor
{
    public const string Marker = "[REDACTED]";

    private readonly IReadOnlyList<string> _secrets;

    public SecretRedactor(IEnumerable<string> secretValues)
    {
        ArgumentNullException.ThrowIfNull(secretValues);

        _secrets = secretValues
            .Where(value => !string.IsNullOrEmpty(value))
            .Distinct(StringComparer.Ordinal)
            // Redact longer secrets first so a secret that contains another is fully masked.
            .OrderByDescending(value => value.Length)
            .ToArray();
    }

    public static SecretRedactor Empty { get; } = new(Array.Empty<string>());

    public string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value ?? string.Empty;
        }

        string redacted = value;
        foreach (string secret in _secrets)
        {
            redacted = redacted.Replace(secret, Marker, StringComparison.Ordinal);
        }

        return redacted;
    }

    public string? RedactNullable(string? value) => value is null ? null : Redact(value);
}
