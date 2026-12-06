using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

public class CryptoTests
{
    [Fact]
    public void Argon2id_gives_the_same_keys_as_orkestro_classic()
    {
        var vectors = JsonNode.Parse(TestFiles.Fixture("argon2-vectors.json"))!.AsArray();
        Assert.NotEmpty(vectors);
        foreach (var v in vectors.OfType<JsonObject>())
        {
            var kdf = KdfParams.FromJson(v)!;
            var key = VaultCrypto.DeriveKey(Json.Str(v, "password")!, kdf);
            Assert.Equal(Json.Str(v, "key"), Convert.ToBase64String(key));
        }
    }

    [Fact]
    public void Encrypt_then_decrypt_returns_the_text()
    {
        var key = VaultCrypto.NewKey();
        var secret = VaultCrypto.Encrypt("Пароль-1 with spaces", key);
        Assert.Equal("Пароль-1 with spaces", VaultCrypto.Decrypt(secret, key));
        Assert.Equal(12, Convert.FromBase64String(secret.Iv).Length);
        Assert.Equal(16, Convert.FromBase64String(secret.Tag).Length);
    }

    [Fact]
    public void A_wrong_key_fails_instead_of_giving_garbage()
    {
        var secret = VaultCrypto.Encrypt("text", VaultCrypto.NewKey());
        Assert.ThrowsAny<CryptographicException>(() => VaultCrypto.Decrypt(secret, VaultCrypto.NewKey()));
    }

    [Fact]
    public void The_sentinel_tells_the_right_key()
    {
        var key = VaultCrypto.NewKey();
        var sentinel = VaultCrypto.MakeSentinel(key);
        Assert.True(VaultCrypto.CheckKey(sentinel, key));
        Assert.False(VaultCrypto.CheckKey(sentinel, VaultCrypto.NewKey()));
    }
}
