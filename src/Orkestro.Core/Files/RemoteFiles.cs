using System.Globalization;
using System.Security.Cryptography;

namespace Orkestro.Core.Files;

/// <summary>One entry of a folder on a server (SFTP or FTP).</summary>
/// <param name="Size">Bytes; -1 when the server did not say.</param>
/// <param name="Mode">POSIX permissions (0755); null when the server did not say.</param>
public sealed record RemoteEntry(string Name, string Path, bool IsDirectory, bool IsLink, long Size, DateTime? Modified, int? Mode, string Owner)
{
    /// <summary>Hidden as on Unix: the name starts with a dot.</summary>
    public bool IsHidden => Name.StartsWith('.');
}

/// <summary>Paths on a server: parts divided by "/", whatever the server's system.</summary>
public static class RemotePath
{
    public static string Combine(string dir, string name)
    {
        if (name.StartsWith('/') || dir.Length == 0) return name;
        return dir.EndsWith('/') ? dir + name : dir + "/" + name;
    }

    /// <summary>The folder above; "/" stays "/".</summary>
    public static string Parent(string path)
    {
        var p = Trim(path);
        if (p is "/" or "") return p;
        var i = p.LastIndexOf('/');
        return i < 0 ? "" : i == 0 ? "/" : p[..i];
    }

    public static string Name(string path)
    {
        var p = Trim(path);
        var i = p.LastIndexOf('/');
        return i < 0 ? p : p[(i + 1)..];
    }

    /// <summary>Without "/" at the end ("/" itself stays).</summary>
    public static string Trim(string path)
    {
        if (path.Length <= 1) return path;
        var t = path.TrimEnd('/');
        return t.Length == 0 ? "/" : t;
    }

    /// <summary>A name a server takes: not empty, no "/", not "." or "..".</summary>
    public static bool IsValidName(string name)
    {
        var t = name.Trim();
        return t.Length > 0 && !t.Contains('/') && t is not ("." or "..");
    }
}

/// <summary>How a folder's entries are shown: sizes, permissions, order.</summary>
public static class FileFormat
{
    /// <summary>"rwxr-xr-x" for 0755; empty when unknown.</summary>
    public static string Permissions(int? mode)
    {
        if (mode is not { } m) return "";
        const string letters = "rwx";
        var chars = new char[9];
        for (var i = 0; i < 9; i++) chars[i] = (m & (1 << (8 - i))) != 0 ? letters[i % 3] : '-';
        return new string(chars);
    }

    /// <summary>The octal form people type: "644", "4755".</summary>
    public static string Octal(int mode) => Convert.ToString(mode & 0xfff, 8).PadLeft(3, '0');

    /// <summary>"644" or "0755" (three or four digits 0–7) as a mode; null for anything else.</summary>
    public static int? ParseMode(string text)
    {
        var t = text.Trim();
        if (t.Length is < 3 or > 4 || t.Any(c => c is < '0' or > '7')) return null;
        return Convert.ToInt32(t, 8);
    }

    /// <summary>The CHMOD number of FTP and SSH.NET: the octal digits read as a decimal number (0755 → 755).</summary>
    public static int ChmodNumber(int mode) => int.Parse(Octal(mode), CultureInfo.InvariantCulture);

    /// <summary>FTP's CHMOD number back to a mode (755 → 0755); null when it is none.</summary>
    public static int? FromChmodNumber(int chmod) =>
        chmod <= 0 ? null : ParseMode(chmod.ToString(CultureInfo.InvariantCulture).PadLeft(3, '0'));

    /// <summary>"512 B", "12 KB", "1.4 GB" with the given units (B, KB, MB, GB, TB); empty when unknown.</summary>
    public static string Size(long bytes, IReadOnlyList<string> units, CultureInfo culture)
    {
        if (bytes < 0) return "";
        if (bytes < 1024) return $"{bytes.ToString(culture)} {units[0]}";
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Count - 1)
        {
            value /= 1024;
            unit++;
        }
        var text = value < 10 ? value.ToString("0.0", culture) : Math.Round(value).ToString("0", culture);
        return $"{text} {units[unit]}";
    }

    private static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".gz", ".tgz", ".tar", ".bz2", ".xz", ".7z", ".rar", ".zst", ".iso", ".img", ".dmg", ".exe", ".msi", ".bin",
        ".so", ".dll", ".jar", ".war", ".deb", ".rpm", ".apk", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ico", ".pdf",
        ".mp3", ".mp4", ".mov", ".avi", ".mkv", ".wav", ".flac", ".woff", ".woff2", ".ttf", ".otf", ".sqlite", ".db",
    };

    /// <summary>Not a text to edit (an archive, a picture, a program…), by its extension; anything else is taken for text.</summary>
    public static bool IsBinary(string name) => BinaryExtensions.Contains(Path.GetExtension(name));

    /// <summary>
    /// Folders first, then files, each by the chosen column (a click on its name, as in Orkestro
    /// Classic; again: the other way round), names in natural order (file2 before file10) where the
    /// column has equal values; "." and ".." left out.
    /// </summary>
    public static List<RemoteEntry> Sorted(IEnumerable<RemoteEntry> entries, bool showHidden, FileSort sort = FileSort.Name, bool descending = false)
    {
        var shown = entries.Where(e => e.Name is not ("." or "..") && (showHidden || !e.IsHidden));
        var folders = shown.Where(e => e.IsDirectory).OrderBy(e => 0);
        var files = shown.Where(e => !e.IsDirectory).OrderBy(e => 0);
        IOrderedEnumerable<RemoteEntry> By(IOrderedEnumerable<RemoteEntry> list)
        {
            var ordered = sort switch
            {
                FileSort.Size => descending ? list.ThenByDescending(e => e.Size) : list.ThenBy(e => e.Size),
                FileSort.Modified => descending ? list.ThenByDescending(e => e.Modified ?? DateTime.MinValue) : list.ThenBy(e => e.Modified ?? DateTime.MinValue),
                FileSort.Permissions => descending ? list.ThenByDescending(e => e.Mode ?? -1) : list.ThenBy(e => e.Mode ?? -1),
                FileSort.Owner => descending ? list.ThenByDescending(e => e.Owner, NaturalOrder.Instance) : list.ThenBy(e => e.Owner, NaturalOrder.Instance),
                _ => descending ? list.ThenByDescending(e => e.Name, NaturalOrder.Instance) : list.ThenBy(e => e.Name, NaturalOrder.Instance),
            };
            return sort == FileSort.Name ? ordered : ordered.ThenBy(e => e.Name, NaturalOrder.Instance);
        }
        return By(folders).Concat(By(files)).ToList();
    }
}

/// <summary>The column a file list is sorted by.</summary>
public enum FileSort
{
    Name,
    Size,
    Modified,
    Permissions,
    Owner,
}

/// <summary>Names compared as people read them: case ignored, numbers by their value.</summary>
public sealed class NaturalOrder : IComparer<string>
{
    public static readonly NaturalOrder Instance = new();

    public int Compare(string? a, string? b)
    {
        if (ReferenceEquals(a, b)) return 0;
        if (a is null) return -1;
        if (b is null) return 1;
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                var na = a[si..i].TrimStart('0');
                var nb = b[sj..j].TrimStart('0');
                if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                var n = string.CompareOrdinal(na, nb);
                if (n != 0) return n;
                continue;
            }
            var c = string.Compare(a, i, b, j, 1, StringComparison.InvariantCultureIgnoreCase);
            if (c != 0) return c;
            i++;
            j++;
        }
        var rest = (a.Length - i).CompareTo(b.Length - j);
        return rest != 0 ? rest : string.CompareOrdinal(a, b);
    }
}

/// <summary>Files from a server written on this computer.</summary>
public static class LocalNames
{
    private static readonly char[] Forbidden = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    private static readonly string[] Reserved =
        ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];

    /// <summary>A server's name made one Windows takes: forbidden characters become "_", no dot or space at the end.</summary>
    public static string Safe(string name)
    {
        var chars = name.Select(c => c < ' ' || Forbidden.Contains(c) ? '_' : c).ToArray();
        var safe = new string(chars).TrimEnd('.', ' ');
        if (safe.Length == 0) return "_";
        var stem = safe.Split('.')[0];
        return Reserved.Contains(stem, StringComparer.OrdinalIgnoreCase) ? "_" + safe : safe;
    }

    /// <summary>The name, or "name (1).ext", "name (2).ext"… when it is taken.</summary>
    public static string Free(string name, Func<string, bool> taken)
    {
        if (!taken(name)) return name;
        var ext = Path.GetExtension(name);
        if (ext.Length == name.Length) ext = ""; // ".bashrc": all of it is the name
        var stem = name[..^ext.Length];
        for (var n = 1; ; n++)
        {
            var candidate = $"{stem} ({n}){ext}";
            if (!taken(candidate)) return candidate;
        }
    }
}

/// <summary>Server keys and certificates as Orkestro Classic keeps them (the shared trust list).</summary>
public static class TrustFingerprint
{
    /// <summary>A certificate's SHA-256: AA:BB:… in capitals (kind "tls").</summary>
    public static string Certificate(byte[] raw) =>
        string.Join(':', SHA256.HashData(raw).Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
}
