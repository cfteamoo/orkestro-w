using System.Security.Cryptography;
using System.Text;

namespace Orkestro.Core.Rdm;

/// <summary>
/// Passwords in an .rdm file exported without a file password (Remote Desktop Manager's
/// SafePassword): Triple DES, ECB, PKCS#7 padding, base64. The key is the MD5 of a GUID built into
/// Remote Desktop Manager — the same in every copy, one per entry type — extended from 16 to 24
/// bytes with its first 8 bytes. That is why any copy opens such a file without asking.
/// </summary>
public static class RdmPassword
{
    private const int Block = 8;

    private static byte[] KeyFor(string kind)
    {
        var guid = kind == "ssh" ? "{D6037472-976A-4EAB-8135-DE779F4EDF29}" : "{9E6D0FD3-AD2B-4fe1-BBAC-F520BF2F1AE1}";
        var h = MD5.HashData(Encoding.ASCII.GetBytes(guid));
        return [.. h, .. h.AsSpan(0, 8)];
    }

    /// <summary>SafePassword → plain text; null when it isn't one made with the built-in key.</summary>
    public static string? Decode(string safePassword, string kind)
    {
        try
        {
            var data = Convert.FromBase64String(safePassword.Trim());
            if (data.Length == 0 || data.Length % Block != 0) return null;
            using var des = TripleDES.Create();
            des.Key = KeyFor(kind);
            var plain = des.DecryptEcb(data, PaddingMode.None);
            int pad = plain[^1];
            if (pad < 1 || pad > Block || pad > plain.Length) return null;
            for (var i = plain.Length - pad; i < plain.Length; i++)
            {
                if (plain[i] != pad) return null;
            }
            return Encoding.UTF8.GetString(plain, 0, plain.Length - pad);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Plain text → SafePassword that Remote Desktop Manager reads without a password.</summary>
    public static string Encode(string plaintext, string kind)
    {
        using var des = TripleDES.Create();
        des.Key = KeyFor(kind);
        return Convert.ToBase64String(des.EncryptEcb(Encoding.UTF8.GetBytes(plaintext), PaddingMode.PKCS7));
    }
}
