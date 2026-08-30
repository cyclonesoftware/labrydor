namespace Labrydor.Application.Security;

/// <summary>Derives and verifies salted hashes of local management tokens.</summary>
public interface ILocalTokenHasher
{
    /// <summary>Returns a fresh random salt, encoded for storage.</summary>
    string CreateSalt();

    /// <summary>Derives the storage hash for a token and salt.</summary>
    string Hash(string token, string salt);

    /// <summary>Constant-time comparison of a presented token against a stored hash and salt.</summary>
    bool Verify(string token, string salt, string expectedHash);
}
