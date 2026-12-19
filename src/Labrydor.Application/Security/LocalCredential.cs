namespace Labrydor.Application.Security;

/// <summary>
/// A stored local credential. Only the salted hash of the token is kept, never the token itself, so the
/// store cannot leak a usable secret even if read.
/// </summary>
public sealed record LocalCredential(
    string Name,
    LocalRole Role,
    string TokenHash,
    string Salt,
    DateTimeOffset CreatedAtUtc,
    LocalCredentialKind Kind = LocalCredentialKind.ApiToken);
