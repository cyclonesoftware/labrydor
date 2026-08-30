using System.Security.Cryptography;

namespace Labrydor.Application.Security;

/// <summary>
/// PBKDF2 (SHA-256) token hasher. Tokens are hashed with a per-credential salt and a high iteration count,
/// and verification is constant-time so a stored credential cannot be brute-forced cheaply or probed by
/// timing.
/// </summary>
public sealed class Pbkdf2TokenHasher : ILocalTokenHasher
{
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int Iterations = 100_000;

    public string CreateSalt() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(SaltBytes));

    public string Hash(string token, string salt)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        ArgumentException.ThrowIfNullOrEmpty(salt);

        byte[] saltBytes = Convert.FromBase64String(salt);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(token, saltBytes, Iterations, HashAlgorithmName.SHA256, HashBytes);
        return Convert.ToBase64String(hash);
    }

    public bool Verify(string token, string salt, string expectedHash)
    {
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(salt) || string.IsNullOrEmpty(expectedHash))
        {
            return false;
        }

        byte[] expected;
        try
        {
            expected = Convert.FromBase64String(expectedHash);
        }
        catch (FormatException)
        {
            return false;
        }

        byte[] actual = Convert.FromBase64String(Hash(token, salt));
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
