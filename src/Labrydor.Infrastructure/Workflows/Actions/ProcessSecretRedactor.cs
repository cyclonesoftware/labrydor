namespace Labrydor.Infrastructure.Workflows.Actions;

internal sealed class ProcessSecretRedactor
{
    private readonly IReadOnlyList<string> _secrets;

    private ProcessSecretRedactor(IReadOnlyList<string> secrets)
    {
        _secrets = secrets;
    }

    public static ProcessSecretRedactor FromParameters(IReadOnlyDictionary<string, string> parameters)
    {
        List<string> secrets = new();

        foreach (KeyValuePair<string, string> parameter in parameters)
        {
            string key = parameter.Key;
            string value = parameter.Value;

            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            if (key.StartsWith(ProcessActionParameters.RedactPrefix, StringComparison.OrdinalIgnoreCase)
                || IsSensitiveKey(key)
                || (key.StartsWith(ProcessActionParameters.EnvironmentPrefix, StringComparison.OrdinalIgnoreCase)
                    && IsSensitiveKey(key[ProcessActionParameters.EnvironmentPrefix.Length..])))
            {
                secrets.Add(value);
            }
        }

        return new ProcessSecretRedactor(secrets.Distinct(StringComparer.Ordinal).ToArray());
    }

    public string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        string redacted = value;
        foreach (string secret in _secrets)
        {
            redacted = redacted.Replace(secret, "[REDACTED]", StringComparison.Ordinal);
        }

        return redacted;
    }

    private static bool IsSensitiveKey(string key)
        => key.Contains("secret", StringComparison.OrdinalIgnoreCase)
            || key.Contains("password", StringComparison.OrdinalIgnoreCase)
            || key.Contains("token", StringComparison.OrdinalIgnoreCase)
            || key.Contains("apiKey", StringComparison.OrdinalIgnoreCase)
            || key.Contains("api_key", StringComparison.OrdinalIgnoreCase)
            || key.Contains("privateKey", StringComparison.OrdinalIgnoreCase)
            || key.Contains("private_key", StringComparison.OrdinalIgnoreCase)
            || key.Contains("connectionString", StringComparison.OrdinalIgnoreCase)
            || key.Contains("credential", StringComparison.OrdinalIgnoreCase);
}
