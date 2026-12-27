using System.Security.Cryptography;
using System.Text;

namespace Labrydor.Infrastructure.Persistence;

/// <summary>The database key, encrypted with a recovery key.</summary>
internal sealed record RecoveryCopy(byte[]? Nonce, byte[]? Tag, byte[]? EncryptedKey);

/// <summary>
/// A random key that an administrator keeps outside the computer. It has 160 random bits, so it needs no slow password
/// hashing.
/// </summary>
internal sealed class DatabaseRecoveryKey
{
    // Leaves out I, L, O and U, which are easily misread.
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int Length = 32;
    private const int GroupLength = 4;

    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("Labrydor.DatabaseRecoveryKey.v1");

    private readonly string _characters;

    private DatabaseRecoveryKey(string characters) => _characters = characters;

    public static DatabaseRecoveryKey Create() => new(RandomNumberGenerator.GetString(Alphabet, Length));

    /// <summary>Accepts lower case, any spacing and dashes, and the letters that look like digits.</summary>
    public static DatabaseRecoveryKey? TryParse(string? text)
    {
        string characters = string.Concat((text ?? string.Empty)
            .Where(character => character != '-' && !char.IsWhiteSpace(character))
            .Select(character => char.ToUpperInvariant(character) switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                char other => other
            }));
        return characters.Length == Length && characters.All(Alphabet.Contains) ? new(characters) : null;
    }

    /// <summary>The key as an administrator writes it down. Never log this.</summary>
    public string Format() => string.Join('-', _characters.Chunk(GroupLength).Select(group => new string(group)));

    public RecoveryCopy Protect(byte[] databaseKey)
    {
        byte[] nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        byte[] tag = new byte[AesGcm.TagByteSizes.MaxSize];
        byte[] encrypted = new byte[databaseKey.Length];
        using AesGcm cipher = CreateCipher();
        cipher.Encrypt(nonce, databaseKey, encrypted, tag, Purpose);
        return new RecoveryCopy(nonce, tag, encrypted);
    }

    /// <summary>Returns the database key, or null when this is not the right recovery key or the copy was changed.</summary>
    public byte[]? TryUnprotect(RecoveryCopy copy)
    {
        if (copy.Nonce?.Length != AesGcm.NonceByteSizes.MaxSize || copy.Tag?.Length != AesGcm.TagByteSizes.MaxSize || copy.EncryptedKey is null)
        {
            return null;
        }

        byte[] databaseKey = new byte[copy.EncryptedKey.Length];
        try
        {
            using AesGcm cipher = CreateCipher();
            cipher.Decrypt(copy.Nonce, copy.EncryptedKey, copy.Tag, databaseKey, Purpose);
            return databaseKey;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }

    private AesGcm CreateCipher()
        => new(HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.ASCII.GetBytes(_characters), outputLength: 32, info: Purpose),
            AesGcm.TagByteSizes.MaxSize);
}
