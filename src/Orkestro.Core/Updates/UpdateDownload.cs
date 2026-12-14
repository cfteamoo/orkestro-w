using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Orkestro.Core.Updates;

/// <summary>
/// The installer of a newer version, downloaded by the app itself (owner, 0.54): from the browser's download bar it
/// sometimes did not start at the first click (a file just downloaded, unsigned, is checked by Windows first). Only an
/// installer of this repository's releases, written in a part file and kept only when it is complete and, when the
/// release's text gives it, has its SHA-256 (0.58).
/// </summary>
public static partial class UpdateDownload
{
    [GeneratedRegex(@"^Orkestro-\d+\.\d+(-beta\d+)?-x64-setup\.exe$")]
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
    /// <summary>How long a download may go without data before it is given up (1.2).</summary>
    public static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Progress at most this often, in milliseconds (1.2).</summary>
    public const int ReportEveryMs = 200;

    public static async Task<string> DownloadAsync(HttpClient http, string repository, ReleaseInfo release, string folder,
        IProgress<(long Done, long Total)>? progress, CancellationToken cancel, TimeSpan? stallTimeout = null)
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
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = release.DownloadSize > 0 ? release.DownloadSize : response.Content.Headers.ContentLength ?? 0;
            long done = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            await using (var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                progress?.Report((0, total));
                // Off the window's thread, and the progress a few times a second only (1.2): on a fast line (a
                // terminal server) a report for every piece flooded the window, which stopped answering, the
                // download with it. No data for a while ends it, instead of waiting for ever.
                var noData = stallTimeout ?? StallTimeout;
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                long reported = Environment.TickCount64;
                while (true)
                {
                    stall.CancelAfter(noData);
                    int read;
                    try
                    {
                        read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                    {
                        throw new IOException($"No data for {noData.TotalSeconds:0} s, at {done} of {total} bytes.");
                    }
                    if (read == 0) break;
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    done += read;
                    var now = Environment.TickCount64;
                    if (now - reported >= ReportEveryMs)
                    {
                        reported = now;
                        progress?.Report((done, total));
                    }
                }
                progress?.Report((done, total));
            }
            if (total > 0 && done != total) throw new IOException($"The installer came incomplete: {done} of {total} bytes.");
            if (done == 0) throw new IOException("The installer came empty.");
            // The SHA-256 the release's text gives (0.58): a file changed on its way does not start.
            if (release.Sha256 is { } expected)
            {
                string actual;
                await using (var file = File.OpenRead(part))
                    actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancel).ConfigureAwait(false));
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"The installer's SHA-256 is not the release's: {actual}, the release says {expected}.");
            }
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
