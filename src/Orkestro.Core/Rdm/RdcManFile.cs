using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Orkestro.Core.Share;

namespace Orkestro.Core.Rdm;

/// <summary>What came out of a Remote Desktop Connection Manager file.</summary>
public sealed record RdcManImport(List<ShareEntry> Entries, int PasswordsFailed);

/// <summary>
/// Files of Remote Desktop Connection Manager (RDCMan, Microsoft Sysinternals): .rdg, XML
/// <c>&lt;RDCMan schemaVersion="3"&gt;&lt;file&gt;…</c>. Its groups become folders and its servers
/// Remote Desktop connections (name, address, port, user, domain, password). Sign-in and
/// connection settings a group or server takes from the one above it ("inherit": FromParent, the
/// default) are written out; a named profile ("profileName" other than Custom) comes from the
/// file's own profiles or, for a "Local" one, from RDCMan's settings file. Smart groups are
/// searches, not folders: left out.
///
/// RDCMan keeps passwords encrypted by Windows for the user who saved them (DPAPI, no extra
/// key): only that user can read them, on that computer. Ones that cannot be read (another user,
/// another computer, a certificate) come without a password and are counted.
/// </summary>
public static class RdcManFile
{
    public const string Extension = ".rdg";

    /// <summary>Whether <paramref name="text"/> is an RDCMan file.</summary>
    public static bool IsRdcMan(string text)
    {
        var start = text.TrimStart('﻿', ' ', '\t', '\r', '\n');
        if (!start.StartsWith('<')) return false;
        var head = start.Length > 400 ? start[..400] : start;
        return head.Contains("<RDCMan", StringComparison.Ordinal);
    }

    /// <param name="xml">The .rdg file.</param>
    /// <param name="settingsXml">RDCMan.settings (its own profiles), if there is one.</param>
    /// <param name="unprotect">Reads a password Windows encrypted (null where it cannot).</param>
    public static RdcManImport Parse(string xml, string? settingsXml, Func<byte[], byte[]?> unprotect)
    {
        var doc = XDocument.Parse(xml);
        var file = doc.Root?.Element("file") ?? throw new FormatException("not an RDCMan file");
        var failed = 0;

        string? Password(XElement? creds)
        {
            var text = creds?.Element("password")?.Value;
            if (string.IsNullOrEmpty(text)) return null;
            byte[]? plain = null;
            try
            {
                plain = unprotect(Convert.FromBase64String(text));
            }
            catch (FormatException)
            {
                // not base64: no password
            }
            if (plain is null)
            {
                failed++;
                return null;
            }
            var s = Encoding.Unicode.GetString(plain);
            var end = s.IndexOf('\0');
            return end >= 0 ? s[..end] : s;
        }

        var profiles = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
        void AddProfiles(XElement? root, string scope)
        {
            if (root is null) return;
            foreach (var p in root.Descendants("credentialsProfile"))
            {
                var name = p.Element("profileName")?.Value;
                if (!string.IsNullOrEmpty(name)) profiles.TryAdd(scope + "\0" + name, p);
            }
        }
        AddProfiles(file.Element("credentialsProfiles"), "File");
        if (settingsXml is not null)
        {
            try
            {
                AddProfiles(XDocument.Parse(settingsXml).Root, "Local");
            }
            catch (System.Xml.XmlException)
            {
                // RDCMan's settings unreadable: its profiles are not used
            }
        }

        // The sign-in of an element: its own, a profile's, or the one above it.
        Creds Resolve(XElement element, Creds above)
        {
            var c = element.Element("logonCredentials");
            if (c is null || !string.Equals(c.Attribute("inherit")?.Value, "None", StringComparison.OrdinalIgnoreCase)) return above;
            var profile = c.Element("profileName");
            var name = profile?.Value ?? "Custom";
            if (!string.Equals(name, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                var scope = profile?.Attribute("scope")?.Value ?? "File";
                if (profiles.TryGetValue(scope + "\0" + name, out var p) || profiles.TryGetValue((scope == "File" ? "Local" : "File") + "\0" + name, out p))
                    c = p;
                else
                    return new Creds(null, null, null);
            }
            return LocalAccount(new Creds(c.Element("userName")?.Value, c.Element("domain")?.Value, Password(c)));
        }

        int? Port(XElement element, int? above)
        {
            var s = element.Element("connectionSettings");
            if (s is null || !string.Equals(s.Attribute("inherit")?.Value, "None", StringComparison.OrdinalIgnoreCase)) return above;
            return int.TryParse(s.Element("port")?.Value, out var port) && port is > 0 and < 65536 ? port : null;
        }

        var entries = new List<ShareEntry>();
        void Walk(XElement group, List<string> path, Creds creds, int? port)
        {
            foreach (var child in group.Elements())
            {
                if (child.Name == "group")
                {
                    var name = Text(child, "name") ?? "";
                    if (name.Length == 0) continue;
                    entries.Add(new ShareEntry { Kind = "folder", Path = [.. path], Name = name });
                    Walk(child, [.. path, name], Resolve(child, creds), Port(child, port));
                }
                else if (child.Name == "server")
                {
                    var host = Text(child, "name") ?? "";
                    if (host.Length == 0) continue;
                    var c = Resolve(child, creds);
                    entries.Add(new ShareEntry
                    {
                        Kind = "rdp",
                        Path = [.. path],
                        Name = Text(child, "displayName") is { Length: > 0 } display ? display : host,
                        Host = host,
                        Port = Port(child, port),
                        Username = c.User ?? "",
                        Domain = c.Domain ?? "",
                        Password = c.Password,
                    });
                }
            }
        }
        Walk(file, [], Resolve(file, new Creds(null, null, null)), Port(file, null));
        return new RdcManImport(entries, failed);
    }

    /// <summary>A value of a group or server: under "properties" (schema 3) or right inside it (older files).</summary>
    private static string? Text(XElement element, string name) =>
        (element.Element("properties")?.Element(name) ?? element.Element(name))?.Value.Trim();

    private sealed record Creds(string? User, string? Domain, string? Password);

    /// <summary>
    /// An account of the server itself comes in one form: ".\user" with no domain (owner, 1.10). A dot
    /// alone in the Domain box is easy to miss, and Orkestro, Orkestro Classic and Orkestro X all send
    /// ".\user" as the user "user" of the domain "." (<see cref="Orkestro.Core.Net.SignInName"/>), while
    /// the other two send a Domain box ".\" whole. RDCMan writes such an account with the domain ".",
    /// ".\", "[server]" or "[display]" (its words for the server's or display name). A user name that
    /// already names its domain ("domain\user", "user@domain") is kept, without the Domain box (1.8).
    /// </summary>
    private static Creds LocalAccount(Creds c)
    {
        if (Orkestro.Core.Net.SignInName.HasDomain(c.User)) return c with { Domain = "" };
        var domain = Orkestro.Core.Net.SignInName.Domain(c.Domain);
        var local = domain == "."
            || domain.Equals("[server]", StringComparison.OrdinalIgnoreCase)
            || domain.Equals("[display]", StringComparison.OrdinalIgnoreCase);
        if (!local) return c;
        var user = c.User ?? "";
        if (user.Length > 0) user = ".\\" + user;
        return c with { User = user, Domain = "" };
    }

    /// <summary>Windows' DPAPI for the user who runs Orkestro (null elsewhere, or where it cannot).</summary>
    public static byte[]? Unprotect(byte[] data)
    {
        if (!OperatingSystem.IsWindows()) return null;
        return Dpapi(data, protect: false);
    }

    /// <summary>For the tests: encrypt as RDCMan does (Windows only).</summary>
    public static byte[]? Protect(byte[] data) => OperatingSystem.IsWindows() ? Dpapi(data, protect: true) : null;

    private static byte[]? Dpapi(byte[] data, bool protect)
    {
        var input = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var blobIn = new DataBlob { Size = data.Length, Data = input.AddrOfPinnedObject() };
            var blobOut = new DataBlob();
            const int uiForbidden = 0x1;
            var ok = protect
                ? CryptProtectData(ref blobIn, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, uiForbidden, ref blobOut)
                : CryptUnprotectData(ref blobIn, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, uiForbidden, ref blobOut);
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
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob dataIn, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);
}

/// <summary>Part of a file's entries: the checked folders (Orkestro Classic's selectFolders).</summary>
public static class ShareSelect
{
    /// <summary>
    /// The folders whose paths (names from the top of the file, joined by <see cref="Separator"/>) are
    /// in <paramref name="checkedPaths"/>, and the connections right inside them. A checked folder
    /// whose folder above is not checked starts at the top. Connections outside any folder are left.
    /// </summary>
    public static List<ShareEntry> Folders(IReadOnlyList<ShareEntry> entries, IReadOnlySet<string> checkedPaths)
    {
        string Key(IEnumerable<string> p) => string.Join(Separator, p);
        List<string> Cut(List<string> path)
        {
            var start = path.Count;
            while (start > 0 && checkedPaths.Contains(Key(path.Take(start)))) start--;
            return path.Skip(start).ToList();
        }
        var kept = new List<ShareEntry>();
        foreach (var e in entries)
        {
            List<string> own = e.Kind == "folder" ? [.. e.Path, e.Name] : e.Path;
            if (own.Count == 0 || !checkedPaths.Contains(Key(own))) continue;
            var cut = Cut(own);
            var copy = ShareEntry.FromJson(e.ToJson())!;
            copy.Path = e.Kind == "folder" ? cut.Take(cut.Count - 1).ToList() : cut;
            kept.Add(copy);
        }
        return kept;
    }

    public const string Separator = "\u0000";

    /// <summary>The folders of a file's entries: (path key, name, parent's path key or null), in order.</summary>
    public static List<(string Key, string Name, string? Parent)> FolderList(IReadOnlyList<ShareEntry> entries)
    {
        var seen = new HashSet<string>();
        var list = new List<(string, string, string?)>();
        void Add(List<string> path)
        {
            for (var i = 1; i <= path.Count; i++)
            {
                var key = string.Join(Separator, path.Take(i));
                if (!seen.Add(key)) continue;
                list.Add((key, path[i - 1], i > 1 ? string.Join(Separator, path.Take(i - 1)) : null));
            }
        }
        foreach (var e in entries) Add(e.Kind == "folder" ? [.. e.Path, e.Name] : e.Path);
        return list;
    }
}
