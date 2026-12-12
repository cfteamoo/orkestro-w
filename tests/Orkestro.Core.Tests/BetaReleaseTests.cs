using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Orkestro.Core.Updates;

namespace Orkestro.Core.Tests;

public class BetaReleaseTests
{
    [Fact]
    public void Betas_come_before_their_release()
    {
        var order = new[] { "0.99", "1.0", "1.1-beta1", "1.1-beta2", "1.1-beta10", "1.1", "1.2-beta1", "1.2" };
        for (var i = 1; i < order.Length; i++) Assert.True(Releases.Compare(order[i], order[i - 1]) > 0, $"{order[i]} after {order[i - 1]}");
        Assert.Equal(0, Releases.Compare("v1.1-beta2", "1.1-beta2"));
    }

    [Fact]
    public void Every_0_N_and_every_X_Y_betaN_is_a_beta()
    {
        Assert.True(Releases.IsBeta("0.58"));
        Assert.True(Releases.IsBeta("1.1-beta2"));
        Assert.False(Releases.IsBeta("1.0"));
        Assert.False(Releases.IsBeta("1.10"));
        Assert.Equal("1.1 beta 2", Releases.Display("1.1-beta2"));
        Assert.Equal("1.1", Releases.Display("1.1"));
        Assert.Equal("0.58", Releases.Display("0.58"));
    }

    private static JsonArray List() => JsonNode.Parse("""
        [
          {"tag_name":"v1.1-beta2","prerelease":true,"html_url":"https://github.com/example-owner/example-app/releases/tag/v1.1-beta2",
           "body":"News.\n\nSHA-256 of the installer:\n`aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa`  Orkestro-1.1-beta2-x64-setup.exe",
           "assets":[{"name":"Orkestro-1.1-beta2-x64-setup.exe","size":10,"browser_download_url":"https://github.com/example-owner/example-app/releases/download/v1.1-beta2/Orkestro-1.1-beta2-x64-setup.exe"}]},
          {"tag_name":"v1.0","prerelease":false,"html_url":"https://github.com/example-owner/example-app/releases/tag/v1.0",
           "body":"SHA-256 of the installer:\n`BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB`  Orkestro-1.0-x64-setup.exe",
           "assets":[{"name":"Orkestro-1.0-x64-setup.exe","size":10,"browser_download_url":"https://github.com/example-owner/example-app/releases/download/v1.0/Orkestro-1.0-x64-setup.exe"}]},
          {"tag_name":"v0.58","prerelease":true,"html_url":"https://github.com/example-owner/example-app/releases/tag/v0.58","assets":[]},
          {"tag_name":"v1.2-beta1","draft":true,"html_url":"x","assets":[]}
        ]
        """)!.AsArray();

    [Fact]
    public void Betas_only_when_asked_for()
    {
        var withBetas = Releases.Newest(List(), betas: true)!;
        Assert.Equal("1.1-beta2", withBetas.Version);
        Assert.True(withBetas.Beta);
        var releases = Releases.Newest(List(), betas: false)!;
        Assert.Equal("1.0", releases.Version);
        Assert.False(releases.Beta);
    }

    [Fact]
    public void The_sha_256_comes_from_the_release_text()
    {
        Assert.Equal(new string('a', 64), Releases.Newest(List(), betas: true)!.Sha256);
        Assert.Equal(new string('b', 64), Releases.Newest(List(), betas: false)!.Sha256);
        Assert.Null(Releases.Sha256Of("no hash here", "Orkestro-1.0-x64-setup.exe"));
        Assert.Null(Releases.Sha256Of($"`{new string('c', 64)}`  Orkestro-0.9-x64-setup.exe", "Orkestro-1.0-x64-setup.exe"));
    }

    [Fact]
    public void A_beta_installer_is_one_of_this_apps()
    {
        Assert.Equal("Orkestro-1.1-beta2-x64-setup.exe",
            UpdateDownload.InstallerFileName("example-owner/example-app", "https://github.com/example-owner/example-app/releases/download/v1.1-beta2/Orkestro-1.1-beta2-x64-setup.exe"));
    }

    private sealed class Server(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    private const string Url = "https://github.com/example-owner/example-app/releases/download/v1.1/Orkestro-1.1-x64-setup.exe";

    [Fact]
    public async Task An_installer_with_another_sha_256_is_not_kept()
    {
        var body = new byte[] { 1, 2, 3, 4 };
        var folder = Path.Combine(Path.GetTempPath(), "orkestro-tests", Guid.NewGuid().ToString("N"));
        await Assert.ThrowsAsync<IOException>(() => UpdateDownload.DownloadAsync(new HttpClient(new Server(body)), "example-owner/example-app",
            new ReleaseInfo("1.1", "", Url, body.Length, Sha256: new string('0', 64)), folder, null, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(folder));
        var right = Convert.ToHexStringLower(SHA256.HashData(body)).ToUpperInvariant();
        var path = await UpdateDownload.DownloadAsync(new HttpClient(new Server(body)), "example-owner/example-app",
            new ReleaseInfo("1.1", "", Url, body.Length, Sha256: right), folder, null, CancellationToken.None);
        Assert.Equal(body, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void Get_beta_versions_is_untouched_out_of_the_box()
    {
        var settings = new Orkestro.Core.Model.AppSettings(new JsonObject());
        Assert.Null(settings.GetBetas);
        settings.GetBetas = false;
        Assert.False(settings.GetBetas);
    }
}
