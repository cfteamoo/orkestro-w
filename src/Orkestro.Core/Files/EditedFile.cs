namespace Orkestro.Core.Files;

/// <summary>A file as it was at one moment: a save changes it.</summary>
public readonly record struct FileStamp(DateTime WrittenUtc, long Length)
{
    /// <summary>Null when the file is not there.</summary>
    public static FileStamp? Of(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.LastWriteTimeUtc, info.Length) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

/// <summary>
/// A server's file being edited here: which saves are still to be sent, and sending them one after another. Two saves
/// close together went to the server at the same time, over the same file (1.15). All on the caller's thread (the
/// window's): no locks.
/// </summary>
public sealed class EditedFile(string local)
{
    private FileStamp? _onServer = FileStamp.Of(local);
    private bool _again;

    public string Local { get; } = local;

    /// <summary>A save is on its way to the server.</summary>
    public bool Sending { get; private set; }

    /// <summary>The file has a save the server doesn't have (not sent yet, on its way, or failed).</summary>
    public bool Unsent => Sending || FileStamp.Of(Local) is { } now && now != _onServer;

    /// <summary>The file here is the server's now (it was just downloaded).</summary>
    public void Downloaded() => _onServer = FileStamp.Of(Local);

    /// <summary>
    /// The file was written: <paramref name="send"/> sends it (true: it arrived). A save that comes while one is on
    /// its way is sent after it, once, however many there were. Nothing to send: nothing happens.
    /// </summary>
    public async Task SendAsync(Func<Task<bool>> send)
    {
        if (Sending)
        {
            _again = true;
            return;
        }
        if (!Unsent) return;
        Sending = true;
        try
        {
            do
            {
                _again = false;
                // As it is before it is read: a save made meanwhile makes it unsent again.
                if (FileStamp.Of(Local) is not { } stamp || stamp == _onServer) continue;
                if (await send()) _onServer = stamp;
            }
            while (_again);
        }
        finally
        {
            Sending = false;
        }
    }
}
