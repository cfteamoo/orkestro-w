using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Orkestro.Core.Vault;

/// <summary>
/// Keeps a key on this computer that only the user who saved it can read. 0.40-0.41 kept the copy of
/// the master password's key so (remembered.key); since 0.42 it is master.key, a plain file as in
/// Orkestro X (owner's choice), and this only opens the old copy once.
/// </summary>
public interface IKeyProtection
{
    byte[] Protect(byte[] data);

    /// <summary>The data, or null when this computer and user can't open it (another computer or user, damaged).</summary>
    byte[]? Unprotect(byte[] data);
}

/// <summary>
/// Windows' DPAPI for the current user, as RDCMan's passwords, the Remote Desktop client's saved
/// credentials and the browsers' saved passwords: Windows encrypts with the user's own key, which
/// the user's Windows sign-in opens. Any program of this user can open it; another user, another
/// computer or a copy of the disk can't.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsKeyProtection : IKeyProtection
{
    // Mixed in by Orkestro: another program has to know it too (not a secret: the code is open).
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Orkestro remembered master password key");

    public byte[] Protect(byte[] data) =>
        Dpapi(data, protect: true) ?? throw new System.Security.Cryptography.CryptographicException("Windows could not protect the key");

    public byte[]? Unprotect(byte[] data) => Dpapi(data, protect: false);

    private static byte[]? Dpapi(byte[] data, bool protect)
    {
        var input = GCHandle.Alloc(data, GCHandleType.Pinned);
        var extra = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            var blobIn = new DataBlob { Size = data.Length, Data = input.AddrOfPinnedObject() };
            var entropy = new DataBlob { Size = Entropy.Length, Data = extra.AddrOfPinnedObject() };
            var blobOut = new DataBlob();
            const int uiForbidden = 0x1;
            var ok = protect
                ? CryptProtectData(ref blobIn, null, ref entropy, IntPtr.Zero, IntPtr.Zero, uiForbidden, ref blobOut)
                : CryptUnprotectData(ref blobIn, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, uiForbidden, ref blobOut);
            if (!ok) return null;
            try
            {
                var result = new byte[blobOut.Size];
                Marshal.Copy(blobOut.Data, result, 0, blobOut.Size);
                return result;
            }
            finally
            {
                LocalFree(blobOut.Data);
            }
        }
        finally
        {
            input.Free();
            extra.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob dataIn, string? description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);
}
