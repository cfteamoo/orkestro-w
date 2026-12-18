using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Enumeration;
using System.Text;

namespace Orkestro.Core.Docs;

/// <summary>What a documentation file has of the connection: its password and address, only its address, only its password.</summary>
public enum DocMatch
{
    PasswordAndAddress,
    Address,
    PasswordOnly,
}

/// <summary>A documentation file found: its path, its folder from the chosen folder down, when it was changed, what it has.</summary>
public sealed record DocFile(string Path, string Folder, DateTime ModifiedUtc, DocMatch Match);

/// <summary>
/// What a search found: the files to offer (in order), whether the only one opens at once, and the
/// numbers for the log (no names, no password).
/// </summary>
public sealed record DocSearchResult(IReadOnlyList<DocFile> Files, bool OpenAtOnce, string LogLine);

/// <summary>
/// Settings → General → Documentation: the file of a server is found by its password, then by its
/// address (owner, 1.14; as in Orkestro X 1.1). Each time anew, with nothing kept between searches
/// (owner: for safety). Text files of the chosen types up to 1024 KB, in the chosen folders and their
/// subfolders; hidden ones and ones not downloaded from the cloud are left out. UTF-8, UTF-16 and
/// Windows-1251.
/// </summary>
public static class DocSearch
{
    /// <summary>File types searched out of the box.</summary>
    public const string DefaultTypes = "txt, md";

    public const long MaxSize = 1024 * 1024;

    /// <summary>Types that are never text, left out when every text file is searched (no types chosen).</summary>
    public static readonly HashSet<string> NotText = new(StringComparer.OrdinalIgnoreCase)
    {
        "pdf", "png", "jpg", "jpeg", "gif", "bmp", "tif", "tiff", "webp", "ico", "heic", "heif", "svgz", "psd", "raw",
        "zip", "rar", "7z", "gz", "tgz", "bz2", "xz", "tar", "cab", "zst", "lz", "lzma",
        "iso", "img", "dmg", "vhd", "vhdx", "vmdk", "qcow2", "ova", "ovf",
        "exe", "dll", "msi", "msp", "sys", "com", "scr", "cpl", "ocx", "drv", "app", "pkg", "deb", "rpm", "apk", "jar", "so", "dylib", "bin", "o", "obj", "lib", "pdb",
        "doc", "docx", "docm", "dot", "dotx", "xls", "xlsx", "xlsm", "xlsb", "xlt", "xltx", "ppt", "pptx", "pptm", "pps", "ppsx", "odt", "ods", "odp", "odg", "pages", "numbers", "key", "vsd", "vsdx", "mpp", "one", "pub", "rtfd",
        "mp4", "mkv", "avi", "mov", "wmv", "flv", "webm", "m4v", "mpg", "mpeg", "3gp",
        "mp3", "wav", "flac", "aac", "ogg", "m4a", "wma", "opus", "aiff",
        "db", "sqlite", "sqlite3", "mdb", "accdb", "mdf", "ldf", "ndf", "bak", "dbf", "frm", "ibd", "kdbx",
        "ttf", "otf", "woff", "woff2", "eot", "class", "pyc", "swf", "lnk", "pst", "ost", "eml", "msg",
    };

    /// <summary>
    /// The types setting from what was typed: ".txt", "*.txt", separated by commas, spaces or semicolons;
    /// lower case, no repeats, in the order typed.
    /// </summary>
    public static IReadOnlyList<string> ParseTypes(string text)
    {
        var list = new List<string>();
        foreach (var part in text.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var t = part.Trim().TrimStart('*').TrimStart('.').Trim().ToLowerInvariant();
            if (t.Length > 0 && !list.Contains(t)) list.Add(t);
        }
        return list;
    }

    /// <summary>The types setting as it is kept and shown: "txt, md".</summary>
    public static string FormatTypes(IEnumerable<string> types) => string.Join(", ", types);

    /// <summary>
    /// Text: no zero bytes at the start, or UTF-16 (its mark, or zeros only at even or only at odd places).
    /// </summary>
    public static bool LooksLikeText(ReadOnlySpan<byte> head) => Kind(head) != TextKind.Binary;

    private enum TextKind
    {
        Binary,
        Bytes, // UTF-8 or Windows-1251
        Utf16Le,
        Utf16Be,
    }

    private static TextKind Kind(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 2 && head[0] == 0xFF && head[1] == 0xFE) return TextKind.Utf16Le;
        if (head.Length >= 2 && head[0] == 0xFE && head[1] == 0xFF) return TextKind.Utf16Be;
        bool evenZero = false, oddZero = false;
        for (var i = 0; i < head.Length; i++)
        {
            if (head[i] != 0) continue;
            if (i % 2 == 0) evenZero = true;
            else oddZero = true;
        }
        if (!evenZero && !oddZero) return TextKind.Bytes;
        if (oddZero && !evenZero) return TextKind.Utf16Le; // "a\0b\0"
        if (evenZero && !oddZero) return TextKind.Utf16Be; // "\0a\0b"
        return TextKind.Binary;
    }

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static Encoding? _cp1251;

    private static Encoding Cp1251
    {
        get
        {
            if (_cp1251 is null)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                _cp1251 = Encoding.GetEncoding(1251);
            }
            return _cp1251;
        }
    }

    /// <summary>A file's text in its own encoding (UTF-8, UTF-16 either way, else Windows-1251); null: not text.</summary>
    public static string? Decode(byte[] bytes)
    {
        var head = bytes.AsSpan(0, Math.Min(bytes.Length, 4096));
        switch (Kind(head))
        {
            case TextKind.Binary:
                return null;
            case TextKind.Utf16Le:
                {
                    var start = bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE ? 2 : 0;
                    return Encoding.Unicode.GetString(bytes, start, (bytes.Length - start) & ~1);
                }
            case TextKind.Utf16Be:
                {
                    var start = bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF ? 2 : 0;
                    return Encoding.BigEndianUnicode.GetString(bytes, start, (bytes.Length - start) & ~1);
                }
        }
        // A zero further on (past the start): not text either.
        if (bytes.AsSpan().IndexOf((byte)0) >= 0) return null;
        var skip = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        try
        {
            return StrictUtf8.GetString(bytes, skip, bytes.Length - skip);
        }
        catch (DecoderFallbackException)
        {
            return Cp1251.GetString(bytes);
        }
    }

    /// <summary>
    /// The address as a whole value, Latin letters in any case: "10.0.0.1" is not in "10.0.0.15", "srv1" not
    /// in "srv10" (no Latin letter or digit right before or after it).
    /// </summary>
    public static bool HasAddress(string text, string address)
    {
        if (address.Length == 0) return false;
        var from = 0;
        while (from <= text.Length - address.Length)
        {
            var at = text.IndexOf(address, from, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return false;
            var end = at + address.Length;
            if ((at == 0 || !IsWordChar(text[at - 1])) && (end == text.Length || !IsWordChar(text[end]))) return true;
            from = at + 1;
        }
        return false;
    }

    private static bool IsWordChar(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9');

    /// <summary>A file that passed the choice by type, size and attributes.</summary>
    private sealed record Candidate(string Path, string Root, long Size, DateTime ModifiedUtc);

    // Windows: a file that is only in the cloud (OneDrive and the like): reading it would download it.
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
    private const FileAttributes NotHere = FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess;

    /// <summary>
    /// The folders without repeats: a folder given twice, or inside another given one, is walked once; one
    /// that does not exist is left out.
    /// </summary>
    public static IReadOnlyList<string> Roots(IEnumerable<string> folders)
    {
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var full = new List<string>();
        foreach (var f in folders)
        {
            if (string.IsNullOrWhiteSpace(f)) continue;
            string path;
            try
            {
                path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(f.Trim()));
            }
            catch (Exception)
            {
                continue;
            }
            if (Directory.Exists(path)) full.Add(path);
        }
        full.Sort((a, b) => a.Length.CompareTo(b.Length));
        var roots = new List<string>();
        foreach (var path in full)
        {
            if (roots.Any(r => string.Equals(r, path, cmp) || path.StartsWith(Path.EndsInDirectorySeparator(r) ? r : r + Path.DirectorySeparatorChar, cmp))) continue;
            roots.Add(path);
        }
        return roots;
    }

    /// <summary>
    /// Finds the documentation of a connection: <paramref name="password"/> (exact; null or empty: none saved)
    /// and <paramref name="address"/> (in a file's text and in its path from the chosen folder down).
    /// </summary>
    public static DocSearchResult Search(IEnumerable<string> folders, IReadOnlyList<string> types, string? password, string address, CancellationToken cancel = default)
    {
        var watch = Stopwatch.StartNew();
        address = address.Trim();
        var roots = Roots(folders);
        var wanted = new HashSet<string>(types, StringComparer.OrdinalIgnoreCase);
        long total = 0, notHere = 0;
        var candidates = new ConcurrentBag<Candidate>();

        bool TypeOk(ReadOnlySpan<char> name)
        {
            var dot = name.LastIndexOf('.');
            var ext = dot <= 0 ? ReadOnlySpan<char>.Empty : name[(dot + 1)..];
            if (wanted.Count > 0) return ext.Length > 0 && wanted.Contains(ext.ToString());
            return ext.Length == 0 || !NotText.Contains(ext.ToString());
        }

        void Walk(string root, string dir, bool recurse)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = recurse,
                IgnoreInaccessible = true,
                AttributesToSkip = 0,
                ReturnSpecialDirectories = false,
                BufferSize = 64 * 1024,
            };
            var files = new FileSystemEnumerable<Candidate?>(dir, (ref FileSystemEntry e) =>
            {
                // Size and attributes come with the entry: no question to the disk per file.
                Interlocked.Increment(ref total);
                if (e.FileName.StartsWith('.') || (e.Attributes & FileAttributes.Hidden) != 0) return null;
                if (!TypeOk(e.FileName)) return null;
                if ((e.Attributes & NotHere) != 0)
                {
                    Interlocked.Increment(ref notHere);
                    return null;
                }
                if (e.Length < 1 || e.Length > MaxSize) return null;
                return new Candidate(e.ToFullPath(), root, e.Length, e.LastWriteTimeUtc.UtcDateTime);
            }, options)
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory,
                ShouldRecursePredicate = (ref FileSystemEntry e) => !e.FileName.StartsWith('.') && (e.Attributes & FileAttributes.Hidden) == 0,
            };
            foreach (var c in files)
            {
                cancel.ThrowIfCancellationRequested();
                if (c is not null) candidates.Add(c);
            }
        }

        // Each chosen folder's own files, then its subfolders side by side on every core.
        var subfolders = new List<(string Root, string Dir)>();
        foreach (var root in roots)
        {
            Walk(root, root, recurse: false);
            try
            {
                foreach (var d in new DirectoryInfo(root).EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
                {
                    if (d.Name.StartsWith('.') || (d.Attributes & FileAttributes.Hidden) != 0) continue;
                    subfolders.Add((root, d.FullName));
                }
            }
            catch (Exception) when (!cancel.IsCancellationRequested)
            {
                // A folder that can't be listed has nothing to give.
            }
        }
        Parallel.ForEach(subfolders, new ParallelOptions { CancellationToken = cancel }, s => Walk(s.Root, s.Dir, recurse: true));
        var walked = watch.Elapsed.TotalSeconds;

        // Each file read once, side by side.
        long read = 0, bytes = 0;
        var found = new ConcurrentBag<DocFile>();
        var hasPassword = !string.IsNullOrEmpty(password);
        Parallel.ForEach(candidates, new ParallelOptions { CancellationToken = cancel }, c =>
        {
            byte[] content;
            try
            {
                content = File.ReadAllBytes(c.Path);
            }
            catch (Exception)
            {
                return;
            }
            if (Decode(content) is not { } text) return;
            Interlocked.Increment(ref read);
            Interlocked.Add(ref bytes, content.Length);
            var relative = Path.GetRelativePath(c.Root, c.Path);
            var byPassword = hasPassword && text.Contains(password!, StringComparison.Ordinal);
            var byAddress = HasAddress(text, address) || HasAddress(relative, address);
            if (!byPassword && !byAddress) return;
            var match = byPassword && byAddress ? DocMatch.PasswordAndAddress : byPassword ? DocMatch.PasswordOnly : DocMatch.Address;
            found.Add(new DocFile(c.Path, FolderOf(c.Root, relative), c.ModifiedUtc, match));
        });

        var (files, atOnce) = Choose(found);
        var both = found.Count(f => f.Match == DocMatch.PasswordAndAddress);
        var pw = found.Count(f => f.Match == DocMatch.PasswordOnly);
        var ad = found.Count(f => f.Match == DocMatch.Address);
        var line = string.Format(CultureInfo.InvariantCulture,
            "docs: {0} offered (password and address {1}, password only {2}, address {3}), {4} text files read ({5:0.0} MB) in {6:0.00} s, walk {7:0.00} s of {8} files in {9} folder(s), {10} not downloaded skipped, types: {11}",
            files.Count, both, pw, ad, read, bytes / 1048576.0, watch.Elapsed.TotalSeconds, walked, total, roots.Count, notHere,
            types.Count == 0 ? "all text" : FormatTypes(types));
        return new DocSearchResult(files, atOnce, line);
    }

    /// <summary>The folder a file is in, from the chosen folder down; the chosen folder's own name for its own files.</summary>
    private static string FolderOf(string root, string relative)
    {
        var name = Path.GetFileName(root);
        if (name.Length == 0) name = root; // a whole drive: "D:\"
        var dir = Path.GetDirectoryName(relative);
        return string.IsNullOrEmpty(dir) ? name : Path.Combine(name, dir);
    }

    /// <summary>
    /// Which files to offer: files with both, if any; else those with the password, then those with the
    /// address; else those with the address. Newest first in each group. One file opens at once, and so does
    /// a lone password-only file when no file has the address.
    /// </summary>
    public static (IReadOnlyList<DocFile> Files, bool OpenAtOnce) Choose(IEnumerable<DocFile> found)
    {
        var all = found.ToList();
        List<DocFile> Of(DocMatch m) => all.Where(f => f.Match == m).OrderByDescending(f => f.ModifiedUtc).ThenBy(f => f.Path, StringComparer.Ordinal).ToList();
        var both = Of(DocMatch.PasswordAndAddress);
        if (both.Count > 0) return (both, both.Count == 1);
        var pw = Of(DocMatch.PasswordOnly);
        var ad = Of(DocMatch.Address);
        if (pw.Count > 0) return ([.. pw, .. ad], pw.Count == 1 && ad.Count == 0);
        return (ad, ad.Count == 1);
    }
}
