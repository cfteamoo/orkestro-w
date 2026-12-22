using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FluentFTP;
using FluentFTP.Exceptions;
using Orkestro.Core.Files;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace Orkestro.Sessions;

/// <summary>The files of a server: SFTP (SSH.NET) or FTP and FTPS (FluentFTP).</summary>
public interface IFileBackend : IDisposable
{
    /// <summary>The folder the server opens first (the user's home, or "/").</summary>
    string Home { get; }

    /// <summary>The server can open a terminal in a folder (SFTP: the same server over SSH).</summary>
    bool IsSftp { get; }

    bool IsConnected { get; }

    Task<IReadOnlyList<RemoteEntry>> ListAsync(string path, CancellationToken ct);

    /// <summary>Is it a folder (a link to a folder counts)?</summary>
    Task<bool> IsFolderAsync(string path, CancellationToken ct);

    Task<bool> ExistsAsync(string path, CancellationToken ct);

    Task DownloadAsync(string remote, Stream target, Action<long> progress, CancellationToken ct);

    /// <summary>Written over a file of that name.</summary>
    Task UploadAsync(Stream source, string remote, Action<long> progress, CancellationToken ct);

    Task CreateFolderAsync(string path, CancellationToken ct);

    Task RenameAsync(string from, string to, CancellationToken ct);

    Task DeleteFileAsync(string path, CancellationToken ct);

    /// <summary>The folder and everything in it.</summary>
    Task DeleteFolderAsync(string path, CancellationToken ct);

    Task ChangeModeAsync(string path, int mode, CancellationToken ct);
}

/// <summary>A server's certificate (FTPS), to accept or not.</summary>
public sealed record CertificateInfo(string Host, int Port, string Fingerprint, string Subject, string Issuer, DateTime ValidTo, bool Trusted);

/// <summary>The server's certificate was not accepted (FTPS).</summary>
public sealed class CertificateRejectedException() : Exception("certificate rejected");

/// <summary>The server ended the connection, or it broke, and it could not be used again.</summary>
public sealed class ConnectionLostException(Exception inner) : IOException("the connection to the server is gone", inner);

/// <summary>What a file connection needs to sign in; <paramref name="Parallel"/>: transfers at the same time.</summary>
public sealed record FileServer(string Host, int Port, string Protocol, string User, string Password, int Parallel = 1);

public static class FileBackends
{
    /// <param name="checkHostKey">SFTP: called on a background thread; may wait for the user.</param>
    /// <param name="checkCertificate">FTPS: called on a background thread; may wait for the user. Null: any certificate.</param>
    public static async Task<IFileBackend> ConnectAsync(FileServer server, Func<HostKeyInfo, bool> checkHostKey, Func<CertificateInfo, bool>? checkCertificate, CancellationToken ct)
    {
        if (server.Protocol == "sftp") return await SftpFiles.ConnectAsync(server, checkHostKey, ct);
        return await FtpFiles.ConnectAsync(server, checkCertificate, ct);
    }

    /// <summary>The interface string key for a failed connection or operation; empty: show the error's own text.</summary>
    public static string Explain(Exception e) => e switch
    {
        CertificateRejectedException => "Files_CertificateRejected",
        ConnectionLostException => "Tabs_Reset",
        FtpAuthenticationException => "Ssh_AuthFailed",
        AuthenticationException => "Files_TlsFailed",
        SftpPermissionDeniedException => "Files_Denied",
        SftpPathNotFoundException => "Files_NotFound",
        TimeoutException => "Tabs_Timeout",
        // The library's own "see the inner exception": what is in it says more.
        FtpException { InnerException: { } inner } => Explain(inner),
        _ => SshConnection.Explain(e),
    };
}

/// <summary>Progress reports passed on at once, on the thread that makes them.</summary>
internal sealed class DirectProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}

internal sealed class SftpFiles : IFileBackend
{
    private readonly SftpClient _client;

    private SftpFiles(SftpClient client, string home)
    {
        _client = client;
        Home = home;
    }

    public string Home { get; }

    public bool IsSftp => true;

    public bool IsConnected => _client.IsConnected;

    public static async Task<IFileBackend> ConnectAsync(FileServer s, Func<HostKeyInfo, bool> checkHostKey, CancellationToken ct)
    {
        var keyboard = new KeyboardInteractiveAuthenticationMethod(s.User);
        keyboard.AuthenticationPrompt += (_, e) =>
        {
            foreach (var p in e.Prompts) p.Response = s.Password;
        };
        var info = new ConnectionInfo(s.Host, s.Port, s.User, new PasswordAuthenticationMethod(s.User, s.Password), keyboard)
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        var client = new SftpClient(info) { KeepAliveInterval = TimeSpan.FromSeconds(15) };
        var rejected = false;
        client.HostKeyReceived += (_, e) =>
        {
            var fingerprint = "SHA256:" + Convert.ToBase64String(SHA256.HashData(e.HostKey)).TrimEnd('=');
            e.CanTrust = checkHostKey(new HostKeyInfo(s.Host, s.Port, e.HostKeyName, fingerprint));
            rejected = !e.CanTrust;
        };
        try
        {
            await client.ConnectAsync(ct);
        }
        catch (Exception) when (rejected)
        {
            client.Dispose();
            throw new HostKeyRejectedException();
        }
        catch (Exception)
        {
            client.Dispose();
            throw;
        }
        var home = client.WorkingDirectory;
        return new SftpFiles(client, string.IsNullOrEmpty(home) ? "/" : home);
    }

    public async Task<IReadOnlyList<RemoteEntry>> ListAsync(string path, CancellationToken ct)
    {
        var list = new List<RemoteEntry>();
        await foreach (var f in _client.ListDirectoryAsync(path, ct))
        {
            if (f.Name is "." or "..") continue;
            var isDir = f.IsDirectory;
            if (f.IsSymbolicLink)
            {
                try
                {
                    isDir = (await _client.GetAttributesAsync(f.FullName, ct)).IsDirectory;
                }
                catch (Exception)
                {
                    isDir = false; // a broken link
                }
            }
            list.Add(new RemoteEntry(f.Name, f.FullName, isDir, f.IsSymbolicLink, isDir ? -1 : f.Length, f.LastWriteTime, ModeOf(f),
                f.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        return list;
    }

    private static int ModeOf(ISftpFile f)
    {
        var mode = 0;
        if (f.OwnerCanRead) mode |= 0x100;
        if (f.OwnerCanWrite) mode |= 0x80;
        if (f.OwnerCanExecute) mode |= 0x40;
        if (f.GroupCanRead) mode |= 0x20;
        if (f.GroupCanWrite) mode |= 0x10;
        if (f.GroupCanExecute) mode |= 0x8;
        if (f.OthersCanRead) mode |= 0x4;
        if (f.OthersCanWrite) mode |= 0x2;
        if (f.OthersCanExecute) mode |= 0x1;
        return mode;
    }

    public async Task<bool> IsFolderAsync(string path, CancellationToken ct) => (await _client.GetAttributesAsync(path, ct)).IsDirectory;

    public Task<bool> ExistsAsync(string path, CancellationToken ct) => _client.ExistsAsync(path, ct);

    public Task DownloadAsync(string remote, Stream target, Action<long> progress, CancellationToken ct) =>
        _client.DownloadFileAsync(remote, target, new DirectProgress<DownloadFileProgressReport>(r => progress((long)r.TotalBytesDownloaded)), ct);

    public Task UploadAsync(Stream source, string remote, Action<long> progress, CancellationToken ct) =>
        _client.UploadFileAsync(source, remote, true, new DirectProgress<UploadFileProgressReport>(r => progress((long)r.TotalBytesUploaded)), ct);

    public Task CreateFolderAsync(string path, CancellationToken ct) => _client.CreateDirectoryAsync(path, ct);

    public Task RenameAsync(string from, string to, CancellationToken ct) => _client.RenameFileAsync(from, to, ct);

    public Task DeleteFileAsync(string path, CancellationToken ct) => _client.DeleteFileAsync(path, ct);

    public async Task DeleteFolderAsync(string path, CancellationToken ct)
    {
        foreach (var e in await ListAsync(path, ct))
        {
            // A link is taken away itself, never what it points to.
            if (e.IsDirectory && !e.IsLink) await DeleteFolderAsync(e.Path, ct);
            else await _client.DeleteFileAsync(e.Path, ct);
        }
        await _client.DeleteDirectoryAsync(path, ct);
    }

    public Task ChangeModeAsync(string path, int mode, CancellationToken ct) =>
        Task.Run(() => _client.ChangePermissions(path, (short)FileFormat.ChmodNumber(mode)), ct);

    public void Dispose()
    {
        try
        {
            _client.Disconnect();
        }
        catch (Exception)
        {
            // closing anyway
        }
        _client.Dispose();
    }
}

/// <summary>
/// FTP and FTPS. One connection for the folders and the commands; the files go over connections
/// of their own, made as they are needed (one per transfer running at the same time), so a long
/// download does not hold up browsing. Each connection does one thing at a time.
/// </summary>
internal sealed class FtpFiles : IFileBackend
{
    private readonly FileServer _server;
    private readonly Func<CertificateInfo, bool>? _checkCertificate;
    /// <summary>One connection to the server, and when it was last used.</summary>
    private sealed class Line(AsyncFtpClient client)
    {
        public AsyncFtpClient Client { get; } = client;
        public long Used { get; set; } = Environment.TickCount64;
    }

    /// <summary>
    /// A connection not used for this long is asked whether it is still there before it is used (1.17): servers end
    /// idle ones after some minutes, and the library found that out only when a command had failed.
    /// </summary>
    internal static TimeSpan AskAfter { get; set; } = TimeSpan.FromSeconds(30);

    private readonly Line _ops;
    private readonly SemaphoreSlim _opsGate = new(1, 1);
    private readonly SemaphoreSlim _dataSlots;
    private readonly System.Collections.Concurrent.ConcurrentBag<Line> _idle = [];
    private readonly List<Line> _all = [];
    private bool _rejected;

    private FtpFiles(FileServer server, Func<CertificateInfo, bool>? checkCertificate)
    {
        _server = server;
        _checkCertificate = checkCertificate;
        _dataSlots = new SemaphoreSlim(Math.Clamp(server.Parallel, 1, 4));
        _ops = new Line(Make());
    }

    public string Home { get; private set; } = "/";

    public bool IsSftp => false;

    public bool IsConnected => _ops.Client.IsConnected;

    public static async Task<IFileBackend> ConnectAsync(FileServer server, Func<CertificateInfo, bool>? checkCertificate, CancellationToken ct)
    {
        var files = new FtpFiles(server, checkCertificate);
        try
        {
            await files.OpenAsync(files._ops.Client, ct);
            var home = await files._ops.Client.GetWorkingDirectory(ct);
            files.Home = string.IsNullOrEmpty(home) ? "/" : home;
            return files;
        }
        catch (Exception)
        {
            files.Dispose();
            throw;
        }
    }

    private AsyncFtpClient Make()
    {
        // An empty user name signs in anonymously.
        var user = _server.User.Length > 0 ? _server.User : "anonymous";
        var password = _server.User.Length > 0 ? _server.Password : "anonymous@";
        var config = new FtpConfig
        {
            EncryptionMode = _server.Protocol switch
            {
                "implicit" => FtpEncryptionMode.Implicit,
                "explicit" => FtpEncryptionMode.Explicit,
                _ => FtpEncryptionMode.None,
            },
            ValidateAnyCertificate = _checkCertificate is null,
            ConnectTimeout = 15000,
            DataConnectionType = FtpDataConnectionType.AutoPassive,
        };
        var client = new AsyncFtpClient(_server.Host, new NetworkCredential(user, password), _server.Port, config);
        if (_checkCertificate is not null) client.ValidateCertificate += OnCertificate;
        return client;
    }

    /// <summary>
    /// A certificate Windows trusts for this name is taken; any other one is asked about (and
    /// remembered), as Orkestro Classic does.
    /// </summary>
    private void OnCertificate(FluentFTP.Client.BaseClient.BaseFtpClient control, FtpSslValidationEventArgs e)
    {
        if (e.PolicyErrors == SslPolicyErrors.None)
        {
            e.Accept = true;
            return;
        }
        if (e.Certificate is null || _checkCertificate is null)
        {
            e.Accept = false;
            return;
        }
        var cert = e.Certificate as X509Certificate2 ?? X509CertificateLoader.LoadCertificate(e.Certificate.GetRawCertData());
        var info = new CertificateInfo(_server.Host, _server.Port, TrustFingerprint.Certificate(cert.RawData),
            cert.GetNameInfo(X509NameType.SimpleName, false), cert.GetNameInfo(X509NameType.SimpleName, true), cert.NotAfter, false);
        e.Accept = _checkCertificate(info);
        if (!e.Accept) _rejected = true;
    }

    private async Task OpenAsync(AsyncFtpClient client, CancellationToken ct)
    {
        try
        {
            await client.Connect(ct);
        }
        catch (Exception) when (_rejected)
        {
            throw new CertificateRejectedException();
        }
    }

    /// <summary>The connection, made again when it is gone.</summary>
    private async Task ReadyAsync(Line line, CancellationToken ct)
    {
        var idle = Environment.TickCount64 - line.Used > AskAfter.TotalMilliseconds;
        if (!line.Client.IsConnected || (idle && !await line.Client.IsStillConnected(5000, ct))) await OpenAsync(line.Client, ct);
    }

    /// <summary>
    /// Work on a connection. One that turns out to be gone is said so (1.17: the library's own errors then were
    /// "Object reference not set to an instance of an object" and the like); what only <paramref name="reads"/> is
    /// done once more over a new connection first.
    /// </summary>
    private async Task<T> WorkAsync<T>(Line line, Func<AsyncFtpClient, Task<T>> work, bool reads, CancellationToken ct)
    {
        await ReadyAsync(line, ct);
        try
        {
            return await work(line.Client);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && !line.Client.IsConnected)
        {
            if (!reads) throw new ConnectionLostException(e);
        }
        finally
        {
            line.Used = Environment.TickCount64;
        }
        await OpenAsync(line.Client, ct);
        try
        {
            return await work(line.Client);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && !line.Client.IsConnected)
        {
            throw new ConnectionLostException(e);
        }
    }

    private async Task<T> OpsAsync<T>(Func<AsyncFtpClient, Task<T>> work, CancellationToken ct, bool reads = true)
    {
        await _opsGate.WaitAsync(ct);
        try
        {
            return await WorkAsync(_ops, work, reads, ct);
        }
        finally
        {
            _opsGate.Release();
        }
    }

    /// <summary>A change on the server: never done twice by itself (the first time may have gone through).</summary>
    private Task ChangeAsync(Func<AsyncFtpClient, Task> work, CancellationToken ct) => OpsAsync(async c =>
    {
        await work(c);
        return true;
    }, ct, reads: false);

    private async Task DataAsync(Func<AsyncFtpClient, Task> work, CancellationToken ct)
    {
        await _dataSlots.WaitAsync(ct);
        Line? line = null;
        try
        {
            if (!_idle.TryTake(out line))
            {
                line = new Line(Make());
                lock (_all) _all.Add(line);
            }
            await WorkAsync(line, async c =>
            {
                await work(c);
                return true;
            }, reads: false, ct);
        }
        finally
        {
            if (line is not null) _idle.Add(line);
            _dataSlots.Release();
        }
    }

    public Task<IReadOnlyList<RemoteEntry>> ListAsync(string path, CancellationToken ct) => OpsAsync<IReadOnlyList<RemoteEntry>>(async c =>
    {
        var items = await c.GetListing(path, FtpListOption.AllFiles, ct);
        return items.Where(i => i.Name is not ("." or "..")).Select(i =>
        {
            var isDir = i.Type == FtpObjectType.Directory || (i.Type == FtpObjectType.Link && i.LinkObject?.Type == FtpObjectType.Directory);
            DateTime? modified = i.Modified == DateTime.MinValue ? null : i.Modified.Kind == DateTimeKind.Utc ? i.Modified.ToLocalTime() : i.Modified;
            var full = string.IsNullOrEmpty(i.FullName) ? RemotePath.Combine(path, i.Name) : i.FullName;
            return new RemoteEntry(i.Name, full, isDir, i.Type == FtpObjectType.Link, isDir ? -1 : i.Size, modified, FileFormat.FromChmodNumber(i.Chmod), i.RawOwner ?? "");
        }).ToList();
    }, ct);

    public Task<bool> IsFolderAsync(string path, CancellationToken ct) => OpsAsync(c => c.DirectoryExists(path, ct), ct);

    public Task<bool> ExistsAsync(string path, CancellationToken ct) => OpsAsync(async c => await c.FileExists(path, ct) || await c.DirectoryExists(path, ct), ct);

    public Task DownloadAsync(string remote, Stream target, Action<long> progress, CancellationToken ct) => DataAsync(async c =>
    {
        if (!await c.DownloadStream(target, remote, 0, new DirectProgress<FtpProgress>(p => progress(p.TransferredBytes)), ct))
            throw new IOException($"download failed: {remote}");
    }, ct);

    public Task UploadAsync(Stream source, string remote, Action<long> progress, CancellationToken ct) => DataAsync(async c =>
    {
        var status = await c.UploadStream(source, remote, FtpRemoteExists.Overwrite, false, new DirectProgress<FtpProgress>(p => progress(p.TransferredBytes)), ct);
        if (status == FtpStatus.Failed) throw new IOException($"upload failed: {remote}");
    }, ct);

    public Task CreateFolderAsync(string path, CancellationToken ct) => ChangeAsync(c => c.CreateDirectory(path, ct), ct);

    public Task RenameAsync(string from, string to, CancellationToken ct) => ChangeAsync(c => c.Rename(from, to, ct), ct);

    public Task DeleteFileAsync(string path, CancellationToken ct) => ChangeAsync(c => c.DeleteFile(path, ct), ct);

    public Task DeleteFolderAsync(string path, CancellationToken ct) => ChangeAsync(c => c.DeleteDirectory(path, ct), ct);

    public Task ChangeModeAsync(string path, int mode, CancellationToken ct) => ChangeAsync(c => c.SetFilePermissions(path, FileFormat.ChmodNumber(mode), ct), ct);

    public void Dispose()
    {
        List<Line> all;
        lock (_all) all = [_ops, .. _all];
        foreach (var c in all)
        {
            try
            {
                c.Client.Dispose();
            }
            catch (Exception)
            {
                // closing anyway
            }
        }
    }
}
