namespace Labrydor.Application.Security;

/// <summary>
/// A reference to a secret held in the local secret store, written as <c>secret://name</c>. Configuration
/// carries references, never inline secret values, so a secret is resolved only at the moment of use and
/// never persisted in plaintext alongside the configuration.
/// </summary>
public sealed record SecretReference
{
    public const string Scheme = "secret://";

    private SecretReference(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public override string ToString() => Scheme + Name;

    /// <summary>Parses a <c>secret://name</c> reference, returning false for anything else.</summary>
    public static bool TryParse(string? value, out SecretReference reference)
    {
        reference = null!;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string trimmed = value.Trim();
        if (!trimmed.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string name = trimmed[Scheme.Length..].Trim();
        if (name.Length == 0)
        {
            return false;
        }

        reference = new SecretReference(name);
        return true;
    }

    public static bool IsReference(string? value)
        => value is not null && value.TrimStart().StartsWith(Scheme, StringComparison.OrdinalIgnoreCase);
}
