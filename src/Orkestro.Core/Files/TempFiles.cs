namespace Orkestro.Core.Files;

/// <summary>
/// Files that came from servers to be opened or edited stay in the temporary folder only as long as they are needed
/// (1.16): there may be passwords in them, and Windows itself hardly ever empties that folder.
/// </summary>
public static class TempFiles
{
    // Never through a link: only what this program made is in there.
    private static readonly EnumerationOptions All = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <summary>What is left from earlier starts: files last written before <paramref name="before"/>, and the folders they leave empty. The number of files gone.</summary>
    public static int CleanOld(string folder, DateTime before) =>
        Clean(folder, f => f.LastWriteTimeUtc >= before, d => d.CreationTimeUtc >= before); // a folder just made waits for its file

    /// <summary>
    /// Every file in the folder but the ones to <paramref name="keep"/>, then the folders left empty, itself too. A
    /// file still open in a program stays (<see cref="CleanOld"/> takes it later). The number of files gone.
    /// </summary>
    public static int Clean(string folder, Func<FileInfo, bool> keep, Func<DirectoryInfo, bool>? keepFolder = null)
    {
        var gone = 0;
        try
        {
            var root = new DirectoryInfo(folder);
            if (!root.Exists || root.LinkTarget is not null) return 0;
            foreach (var file in root.EnumerateFiles("*", All).ToList())
            {
                try
                {
                    if (keep(file)) continue;
                    // Downloaded files are not read-only, but a program may have made one so.
                    if (file.IsReadOnly) file.IsReadOnly = false;
                    file.Delete();
                    gone++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // open in a program
                }
            }
            foreach (var dir in root.EnumerateDirectories("*", All).OrderByDescending(d => d.FullName.Length).Append(root).ToList())
            {
                try
                {
                    if (keepFolder?.Invoke(dir) != true) dir.Delete(); // only an empty one goes
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // something is left in it
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the next start tries again
        }
        return gone;
    }
}
