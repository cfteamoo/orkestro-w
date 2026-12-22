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
/// What a search found: the files to offer (in order), whether the only one opens at once, and its line
/// for the log (how many and how long; no names, no password).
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
        // Checked without an error to catch (1.14-beta3: a strict decoder threw on each Windows-1251 file).
        return System.Text.Unicode.Utf8.IsValid(bytes.AsSpan(skip))
            ? Encoding.UTF8.GetString(bytes, skip, bytes.Length - skip)
            : Cp1251.GetString(bytes);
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
            if (roots.Any(r => Inside(path, r))) continue;
            roots.Add(path);
        }
        return roots;
    }

    /// <summary>
    /// How many threads walk and read (1.14-beta2): the work is mostly waiting for the disk, the network or
    /// the antivirus's look at each opened file, so several per core; the thread pool would add them too late
    /// for a search of a fraction of a second (1.14-beta1: as many as cores, walk 0.2 s, read 0.25 s).
    /// </summary>
    public static int Threads => Math.Clamp(Environment.ProcessorCount * 4, 8, 64);

    /// <summary>
    /// A folder to list or a file to read, for the threads of a search. A folder: its real path (without links on
    /// the way) and how many folders are above it, from the chosen one.
    /// </summary>
    private readonly record struct Job(string Root, string Path, long Size, DateTime ModifiedUtc, string? Real = null, int Depth = 0)
    {
        public bool IsFolder => Real is not null;
    }

    /// <summary>Deeper than any real folder: only a drive mounted inside itself gets here.</summary>
    private const int MaxDepth = 64;

    /// <summary>
    /// Where a folder marked as a link really is. A symbolic link or a junction leads elsewhere: null when it is
    /// broken, leads to itself, or back up to a chosen folder (or above one). OneDrive's folders are marked the same
    /// way but lead nowhere: they are where they are.
    /// </summary>
    private static string? Follow(string path, string real, IEnumerable<string> realRoots)
    {
        try
        {
            if (new DirectoryInfo(path).LinkTarget is null) return real;
            var target = RealPath(path);
            return realRoots.Any(r => Inside(r, target)) ? null : target;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string RealOrSame(string path)
    {
        try
        {
            return RealPath(path);
        }
        catch (Exception)
        {
            return path;
        }
    }

    /// <summary>The folder's path without links on the way to it.</summary>
    private static string RealPath(string path, int links = 0)
    {
        var real = Path.GetPathRoot(path) ?? "";
        foreach (var part in path[real.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            real = Path.Combine(real, part);
            var folder = new DirectoryInfo(real);
            if (folder.LinkTarget is null || folder.ResolveLinkTarget(returnFinalTarget: true) is not { } target) continue;
            if (links >= 40) throw new IOException("too many links");
            real = RealPath(Path.TrimEndingDirectorySeparator(target.FullName), links + 1);
        }
        return Path.TrimEndingDirectorySeparator(real);
    }

    private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Is it this folder, or one inside it?</summary>
    private static bool Inside(string path, string folder) =>
        string.Equals(path, folder, PathComparison)
        || path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, PathComparison);

    /// <summary>
    /// Finds the documentation of a connection: <paramref name="password"/> (exact; null or empty: none saved)
    /// and <paramref name="address"/> (in a file's text and in its path from the chosen folder down).
    /// Every folder, at any depth, is a job of its own, and every file found is read at once, side by side
    /// with the folders still being listed (1.14-beta2; 1.14-beta1 walked only the first level's folders side
    /// by side, and read after the walk).
    /// </summary>
    public static DocSearchResult Search(IEnumerable<string> folders, IReadOnlyList<string> types, string? password, string address, CancellationToken cancel = default)
    {
        var watch = Stopwatch.StartNew();
        address = address.Trim();
        var roots = Roots(folders);
        var wanted = new HashSet<string>(types, StringComparer.OrdinalIgnoreCase);
        var hasPassword = !string.IsNullOrEmpty(password);
        var found = new ConcurrentBag<DocFile>();

        bool TypeOk(ReadOnlySpan<char> name)
        {
            var dot = name.LastIndexOf('.');
            var ext = dot <= 0 ? ReadOnlySpan<char>.Empty : name[(dot + 1)..];
            if (wanted.Count > 0) return ext.Length > 0 && wanted.Contains(ext.ToString());
            return ext.Length == 0 || !NotText.Contains(ext.ToString());
        }

        // Folders before files, so the files to read are found early; a permit per job, all ended when the
        // last job is done.
        var folderJobs = new ConcurrentQueue<Job>();
        var fileJobs = new ConcurrentQueue<Job>();
        var permits = new SemaphoreSlim(0);
        long pending = 0;
        var threads = Threads;
        // Each folder once, by its real path (1.16): links that lead round in a circle gave the same files again and
        // again, and two of them a search without an end (1.14).
        var realRoots = roots.Select(RealOrSame).ToList();
        var listed = new ConcurrentDictionary<string, bool>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        void Add(Job job)
        {
            Interlocked.Increment(ref pending);
            if (job.IsFolder) folderJobs.Enqueue(job);
            else fileJobs.Enqueue(job);
            permits.Release();
        }

        void List(Job folder)
        {
            if (!listed.TryAdd(folder.Real!, true)) return;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = false,
                IgnoreInaccessible = true,
                AttributesToSkip = 0,
                ReturnSpecialDirectories = false,
                BufferSize = 64 * 1024,
            };
            var links = new List<Job>();
            var entries = new FileSystemEnumerable<Job?>(folder.Path, (ref FileSystemEntry e) =>
            {
                // Size and attributes come with the entry: no question to the disk per file.
                var hidden = e.FileName.StartsWith('.') || (e.Attributes & FileAttributes.Hidden) != 0;
                if (e.IsDirectory)
                {
                    if (hidden || folder.Depth >= MaxDepth) return null;
                    var sub = new Job(folder.Root, e.ToFullPath(), 0, default, Path.Combine(folder.Real!, e.FileName.ToString()), folder.Depth + 1);
                    if ((e.Attributes & FileAttributes.ReparsePoint) == 0) return sub;
                    links.Add(sub);
                    return null;
                }
                if (hidden || !TypeOk(e.FileName) || (e.Attributes & NotHere) != 0) return null;
                if (e.Length < 1 || e.Length > MaxSize) return null;
                return new Job(folder.Root, e.ToFullPath(), e.Length, e.LastWriteTimeUtc.UtcDateTime);
            }, options);
            foreach (var job in entries)
            {
                if (job is { } j) Add(j);
            }
            foreach (var link in links)
            {
                if (Follow(link.Path, link.Real!, realRoots) is { } real) Add(link with { Real = real });
            }
        }

        void Read(Job file)
        {
            byte[] content;
            try
            {
                // One open, no question about the size (it came with the folder's list), others may write it.
                using var handle = File.OpenHandle(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.SequentialScan);
                var buffer = new byte[file.Size];
                var got = 0;
                while (got < buffer.Length)
                {
                    var n = RandomAccess.Read(handle, buffer.AsSpan(got), got);
                    if (n == 0) break;
                    got += n;
                }
                content = got == buffer.Length ? buffer : buffer[..got];
            }
            catch (Exception)
            {
                return;
            }
            if (content.Length == 0 || Decode(content) is not { } text) return;
            var relative = Path.GetRelativePath(file.Root, file.Path);
            var byPassword = hasPassword && text.Contains(password!, StringComparison.Ordinal);
            var byAddress = HasAddress(text, address) || HasAddress(relative, address);
            if (!byPassword && !byAddress) return;
            var match = byPassword && byAddress ? DocMatch.PasswordAndAddress : byPassword ? DocMatch.PasswordOnly : DocMatch.Address;
            found.Add(new DocFile(file.Path, FolderOf(file.Root, relative), file.ModifiedUtc, match));
        }

        void Work()
        {
            while (true)
            {
                try
                {
                    permits.Wait(cancel);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                if (!folderJobs.TryDequeue(out var job) && !fileJobs.TryDequeue(out job)) return; // all done
                try
                {
                    if (job.IsFolder) List(job);
                    else Read(job);
                }
                catch (Exception)
                {
                    // A folder that can't be listed or a file that can't be read has nothing to give (a thread
                    // of its own must not end the app).
                }
                finally
                {
                    if (Interlocked.Decrement(ref pending) == 0) permits.Release(threads); // every thread leaves
                }
            }
        }

        if (roots.Count > 0)
        {
            for (var i = 0; i < roots.Count; i++) Add(new Job(roots[i], roots[i], 0, default, realRoots[i]));
            var workers = new Thread[threads];
            for (var i = 0; i < threads; i++)
            {
                workers[i] = new Thread(Work) { IsBackground = true, Name = "documentation search" };
                workers[i].Start();
            }
            foreach (var w in workers) w.Join();
        }
        cancel.ThrowIfCancellationRequested();

        var (files, atOnce) = Choose(found);
        // The log: how many and how long only (owner, 1.14-beta4; the measurements of the betas are done).
        var line = string.Format(CultureInfo.InvariantCulture, "docs: {0} found in {1:0.00} s", files.Count, watch.Elapsed.TotalSeconds);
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
