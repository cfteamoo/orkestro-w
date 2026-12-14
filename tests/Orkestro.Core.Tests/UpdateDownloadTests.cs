using System.Net;
using Orkestro.Core.Updates;

namespace Orkestro.Core.Tests;

public class UpdateDownloadTests
{
    private const string Repository = "example-owner/example-app";

    private sealed class Server(byte[] body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
        }
    }

    private static string Url(string name) => $"https://github.com/{Repository}/releases/download/v0.9/{name}";

    private static string Folder() => Path.Combine(Path.GetTempPath(), "orkestro-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Only_an_installer_of_this_repository_is_taken()
    {
        Assert.Equal("Orkestro-0.9-x64-setup.exe", UpdateDownload.InstallerFileName(Repository, Url("Orkestro-0.9-x64-setup.exe")));
        Assert.Null(UpdateDownload.InstallerFileName(Repository, "https://example.com/Orkestro-0.9-x64-setup.exe"));
        Assert.Null(UpdateDownload.InstallerFileName(Repository, $"https://github.com/someone-else/app/releases/download/v0.9/Orkestro-0.9-x64-setup.exe"));
        Assert.Null(UpdateDownload.InstallerFileName(Repository, Url("other.exe")));
        Assert.Null(UpdateDownload.InstallerFileName(Repository, Url("..%5Csetup.exe")));
    }

    [Fact]
    public async Task The_installer_is_downloaded_whole_and_older_ones_go()
    {
        var body = Enumerable.Range(0, 300_000).Select(i => (byte)i).ToArray();
        var folder = Folder();
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "Orkestro-0.8-x64-setup.exe"), "old");
        var seen = new List<(long, long)>();
        var path = await UpdateDownload.DownloadAsync(new HttpClient(new Server(body)), Repository,
            new ReleaseInfo("0.9", "", Url("Orkestro-0.9-x64-setup.exe"), body.Length), folder, new SyncProgress(seen), CancellationToken.None);
        Assert.Equal(body, await File.ReadAllBytesAsync(path));
        Assert.Equal(new[] { "Orkestro-0.9-x64-setup.exe" }, Directory.GetFiles(folder).Select(Path.GetFileName));
        Assert.Equal((body.Length, (long)body.Length), seen[^1]);
    }

    [Fact]
    public async Task An_incomplete_download_leaves_nothing()
    {
        var folder = Folder();
        await Assert.ThrowsAsync<IOException>(() => UpdateDownload.DownloadAsync(new HttpClient(new Server(new byte[1000])), Repository,
            new ReleaseInfo("0.9", "", Url("Orkestro-0.9-x64-setup.exe"), 5000), folder, null, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task A_failed_request_leaves_nothing()
    {
        var folder = Folder();
        await Assert.ThrowsAsync<HttpRequestException>(() => UpdateDownload.DownloadAsync(new HttpClient(new Server([], HttpStatusCode.NotFound)), Repository,
            new ReleaseInfo("0.9", "", Url("Orkestro-0.9-x64-setup.exe"), 0), folder, null, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task Another_address_is_refused_without_asking_it()
    {
        var server = new Server([1, 2, 3]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateDownload.DownloadAsync(new HttpClient(server), Repository,
            new ReleaseInfo("0.9", "", "https://example.com/Orkestro-0.9-x64-setup.exe", 3), Folder(), null, CancellationToken.None));
        Assert.Empty(server.Asked);
    }

    [Fact]
    public void The_size_of_the_installer_comes_with_the_release()
    {
        var list = System.Text.Json.Nodes.JsonNode.Parse("""
            [{"tag_name":"v0.9","html_url":"https://github.com/example-owner/example-app/releases/tag/v0.9",
              "assets":[{"name":"Orkestro-0.9-x64-setup.exe","size":12345,
                         "browser_download_url":"https://github.com/example-owner/example-app/releases/download/v0.9/Orkestro-0.9-x64-setup.exe"}]}]
            """)!.AsArray();
        Assert.Equal(12345, Releases.Newest(list)!.DownloadSize);
    }

    /// <summary>Progress reported at once, on the same thread (Progress&lt;T&gt; would post it later).</summary>
    /// <summary>A body that sends some bytes, then nothing (a line that stopped).</summary>
    private sealed class Stalling : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream()) });
    }

    private sealed class StallingStream : Stream
    {
        private bool _sent;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_sent)
            {
                _sent = true;
                buffer.Span[..100].Fill(7);
                return 100;
            }
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    [Fact]
    public async Task A_download_that_stops_ends_with_an_error_instead_of_waiting_for_ever()
    {
        var error = await Assert.ThrowsAsync<IOException>(() => UpdateDownload.DownloadAsync(new HttpClient(new Stalling()), Repository,
            new ReleaseInfo("0.9", "", Url("Orkestro-0.9-x64-setup.exe"), 1000), Folder(), null, CancellationToken.None, TimeSpan.FromMilliseconds(300)));
        Assert.Contains("No data", error.Message);
    }

    [Fact]
    public async Task Progress_comes_a_few_times_a_second_not_for_every_piece()
    {
        var body = new byte[20_000_000];
        var seen = new List<(long, long)>();
        await UpdateDownload.DownloadAsync(new HttpClient(new Server(body)), Repository,
            new ReleaseInfo("0.9", "", Url("Orkestro-0.9-x64-setup.exe"), body.Length), Folder(), new SyncProgress(seen), CancellationToken.None);
        Assert.True(seen.Count < body.Length / 81920 / 2, $"{seen.Count} reports");
        Assert.Equal((body.Length, (long)body.Length), seen[^1]);
    }

    private sealed class SyncProgress(List<(long, long)> seen) : IProgress<(long Done, long Total)>
    {
        public void Report((long Done, long Total) value) => seen.Add(value);
    }
}
