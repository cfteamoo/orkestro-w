using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Konscious.Security.Cryptography;

namespace Orkestro.Core.Vault;

/// <summary>
/// Field encryption, the same as Orkestro Classic (src/main/vault/crypto.ts):
/// AES-256-GCM with a 32-byte key that comes either from the key file (no master password) or
/// from the master password through Argon2id (never stored).
/// </summary>
public static class VaultCrypto
{
    public const int KeyLength = 32;
    private const int IvLength = 12;
    private const int TagLength = 16;

    /// <summary>The text of the sentinel: a key is right when the sentinel decrypts to it.</summary>
    public const string SentinelText = "orkestro-vault-ok";

    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(KeyLength);

    public static byte[] DeriveKey(string password, KdfParams kdf)
    {
        using var argon = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = Convert.FromBase64String(kdf.Salt),
            MemorySize = kdf.MemoryCost,
            Iterations = kdf.TimeCost,
            DegreeOfParallelism = kdf.Parallelism,
        };
        return argon.GetBytes(KeyLength);
    }

    public static Task<byte[]> DeriveKeyAsync(string password, KdfParams kdf) =>
        Task.Run(() => DeriveKey(password, kdf));

    public static Secret Encrypt(string plaintext, byte[] key)
    {
        if (key.Length != KeyLength) throw new ArgumentException("bad key length", nameof(key));
        var iv = RandomNumberGenerator.GetBytes(IvLength);
        var pt = Encoding.UTF8.GetBytes(plaintext);
        var ct = new byte[pt.Length];
        var tag = new byte[TagLength];
        using var aes = new AesGcm(key, TagLength);
        aes.Encrypt(iv, pt, ct, tag);
        return new Secret(Convert.ToBase64String(ct), Convert.ToBase64String(iv), Convert.ToBase64String(tag));
    }

    /// <summary>The text, or null when the key doesn't open it (another key, or the field damaged).</summary>
    public static string? TryDecrypt(Secret secret, byte[] key)
    {
        try
        {
            return Decrypt(secret, key);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Throws <see cref="CryptographicException"/> when the key is wrong or the field damaged.</summary>
    public static string Decrypt(Secret secret, byte[] key)
    {
        if (key.Length != KeyLength) throw new ArgumentException("bad key length", nameof(key));
        byte[] iv, ct, tag;
        try
        {
            iv = Convert.FromBase64String(secret.Iv);
            ct = Convert.FromBase64String(secret.Ct);
            tag = Convert.FromBase64String(secret.Tag);
        }
        catch (FormatException e)
        {
            throw new CryptographicException("damaged field", e);
        }
        // A nonce of another length is damage too (1.16): AesGcm answers it with an ArgumentException, which stopped
        // the whole file from opening for one damaged password.
        if (iv.Length != IvLength || tag.Length != TagLength) throw new CryptographicException("damaged field");
        var pt = new byte[ct.Length];
        using var aes = new AesGcm(key, TagLength);
        aes.Decrypt(iv, ct, tag, pt);
        return Encoding.UTF8.GetString(pt);
    }

    public static Secret MakeSentinel(byte[] key) => Encrypt(SentinelText, key);

    public static bool CheckKey(Secret sentinel, byte[] key)
    {
        try
        {
            return Decrypt(sentinel, key) == SentinelText;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
