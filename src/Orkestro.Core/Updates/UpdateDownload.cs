using System.Text.RegularExpressions;

namespace Orkestro.Core.Updates;

/// <summary>
/// The installer of a newer version, downloaded by the app itself (owner, 0.54): from the browser's download bar it
/// sometimes did not start at the first click (a file just downloaded, unsigned, is checked by Windows first). Only an
/// installer of this repository's releases, written in a part file and kept only when it is complete.
/// </summary>
public static partial class UpdateDownload
{
    [GeneratedRegex(@"^Orkestro-\d+\.\d+-x64-setup\.exe$")]
    private static partial Regex InstallerName();

    /// <summary>The installer's file name, or null when the address is not one of this repository's release files.</summary>
    public static string? InstallerFileName(string repository, string url)
    {
        var prefix = $"https://github.com/{repository}/releases/download/";
        if (!url.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var name = url[(url.LastIndexOf('/') + 1)..];
        return InstallerName().IsMatch(name) ? name : null;
    }

    /// <summary>
    /// Downloads the release's installer into <paramref name="folder"/> (older installers there go) and returns its path;
    /// <paramref name="progress"/> gets (bytes so far, bytes in all: 0 when unknown).
    /// </summary>
    public static async Task<string> DownloadAsync(HttpClient http, string repository, ReleaseInfo release, string folder,
        IProgress<(long Done, long Total)>? progress, CancellationToken cancel)
    {
        var url = release.Download ?? throw new InvalidOperationException("The release has no installer.");
        var name = InstallerFileName(repository, url) ?? throw new InvalidOperationException($"Not an installer of this app: {url}");
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.EnumerateFiles(folder))
        {
            try
            {
                File.Delete(old);
            }
            catch (IOException)
            {
                // still open (an installer running): left
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        var path = Path.Combine(folder, name);
        var part = path + ".part";
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel);
            response.EnsureSuccessStatusCode();
            var total = release.DownloadSize > 0 ? release.DownloadSize : response.Content.Headers.ContentLength ?? 0;
            long done = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(cancel))
            await using (var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                progress?.Report((0, total));
                while ((read = await source.ReadAsync(buffer, cancel)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                    done += read;
                    progress?.Report((done, total));
                }
            }
            if (total > 0 && done != total) throw new IOException($"The installer came incomplete: {done} of {total} bytes.");
            if (done == 0) throw new IOException("The installer came empty.");
            File.Move(part, path, overwrite: true);
            return path;
        }
        catch
        {
            try
            {
                File.Delete(part);
            }
            catch (Exception)
            {
                // nothing more to do
            }
            throw;
        }
    }
}
