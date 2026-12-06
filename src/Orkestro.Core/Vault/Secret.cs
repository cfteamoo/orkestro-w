using System.Text.Json.Nodes;

namespace Orkestro.Core.Vault;

/// <summary>
/// An encrypted field: AES-256-GCM, base64 ciphertext, 12-byte nonce and 16-byte tag.
/// Passwords are always stored like this in the connections file.
/// </summary>
public sealed record Secret(string Ct, string Iv, string Tag)
{
    public JsonObject ToJson() => new() { ["ct"] = Ct, ["iv"] = Iv, ["tag"] = Tag };

    public static Secret? FromJson(JsonNode? node)
    {
        if (node is not JsonObject o) return null;
        var ct = Json.Str(o, "ct");
        var iv = Json.Str(o, "iv");
        var tag = Json.Str(o, "tag");
        return ct is null || iv is null || tag is null ? null : new Secret(ct, iv, tag);
    }
}

/// <summary>Argon2id parameters, stored with the salt so the file still opens if the defaults change.</summary>
public sealed record KdfParams(int MemoryCost, int TimeCost, int Parallelism, string Salt)
{
    /// <summary>19 MiB, 2 passes, 1 lane: the same as Orkestro Classic (OWASP recommendation for Argon2id).</summary>
    public static KdfParams CreateNew() =>
        new(19456, 2, 1, Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)));

    public JsonObject ToJson() => new()
    {
        ["memoryCost"] = MemoryCost,
        ["timeCost"] = TimeCost,
        ["parallelism"] = Parallelism,
        ["salt"] = Salt,
    };

    public static KdfParams? FromJson(JsonNode? node)
    {
        if (node is not JsonObject o) return null;
        var salt = Json.Str(o, "salt");
        if (salt is null) return null;
        return new KdfParams(
            Json.Int(o, "memoryCost", 19456),
            Json.Int(o, "timeCost", 2),
            Json.Int(o, "parallelism", 1),
            salt);
    }
}
