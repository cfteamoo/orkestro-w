using Orkestro.Core.Files;
using Orkestro.Core.Net;

namespace Orkestro.Core.Tests;

/// <summary>1.16: a server's file being edited here — every save goes back, one after another, none is lost.</summary>
public sealed class EditedFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("orkestro-edited-").FullName;
    private DateTime _time = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose() => Directory.Delete(_dir, true);

    private string Path1 => Path.Combine(_dir, "nginx.conf");

    private void Save(string text)
    {
        File.WriteAllText(Path1, text);
        _time = _time.AddSeconds(1);
        File.SetLastWriteTimeUtc(Path1, _time);
    }

    [Fact]
    public async Task What_was_just_downloaded_is_not_sent_back()
    {
        Save("one");
        var file = new EditedFile(Path1);
        Assert.False(file.Unsent);
        await file.SendAsync(() => throw new InvalidOperationException("nothing to send"));
        Save("two, from the server");
        file.Downloaded();
        Assert.False(file.Unsent);
    }

    [Fact]
    public async Task Saves_made_while_one_is_on_its_way_go_after_it_once()
    {
        Save("one");
        var file = new EditedFile(Path1);
        var sent = new List<string>();
        var atOnce = 0;
        var gate = new TaskCompletionSource();
        async Task<bool> Send()
        {
            Assert.Equal(1, Interlocked.Increment(ref atOnce));
            sent.Add(File.ReadAllText(Path1));
            if (sent.Count == 1) await gate.Task;
            Interlocked.Decrement(ref atOnce);
            return true;
        }
        Save("two");
        var first = file.SendAsync(Send);
        Save("three");
        await file.SendAsync(Send);
        Save("four");
        await file.SendAsync(Send);
        Assert.True(file.Sending);
        gate.SetResult();
        await first;
        Assert.Equal(new[] { "two", "four" }, sent);
        Assert.False(file.Unsent);
    }

    [Fact]
    public async Task A_save_that_did_not_arrive_stays_unsent_and_goes_with_the_next_try()
    {
        Save("one");
        var file = new EditedFile(Path1);
        Save("two");
        await file.SendAsync(() => Task.FromResult(false));
        Assert.True(file.Unsent);
        Assert.False(file.Sending);
        await file.SendAsync(() => Task.FromResult(true));
        Assert.False(file.Unsent);
    }

    [Fact]
    public void Old_temporary_files_go_new_ones_and_their_folders_stay()
    {
        var old = Path.Combine(_dir, "tab-1", "a", "old.txt");
        var fresh = Path.Combine(_dir, "tab-2", "b", "new.txt");
        foreach (var f in new[] { old, fresh })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllText(f, "x");
        }
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        Assert.Equal(1, TempFiles.CleanOld(_dir, DateTime.UtcNow.AddDays(-1)));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
        Assert.Equal(0, TempFiles.CleanOld(Path.Combine(_dir, "not there"), DateTime.UtcNow));
    }

    [Fact]
    public void A_closed_tabs_files_go_but_the_kept_ones()
    {
        var tab = Path.Combine(_dir, "tab");
        var sent = Path.Combine(tab, "a", "sent.txt");
        var unsent = Path.Combine(tab, "b", "unsent.txt");
        foreach (var f in new[] { sent, unsent })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllText(f, "x");
        }
        Assert.Equal(1, TempFiles.Clean(tab, f => f.FullName == unsent));
        Assert.False(Directory.Exists(Path.GetDirectoryName(sent)));
        Assert.True(File.Exists(unsent));
        Assert.Equal(1, TempFiles.Clean(tab, _ => false));
        Assert.False(Directory.Exists(tab));
    }
}

/// <summary>1.16: a password changed in the connection counts for "Reconnect" in a Remote Desktop tab already open.</summary>
public class TabSignInTests
{
    private static readonly RdpSignIn Old = new("admin", "OFFICE", "Old-1");
    private static readonly RdpSignIn New = new("admin", "OFFICE", "New-2");
    private static readonly RdpSignIn Typed = new("root", "", "Typed-3");

    [Fact]
    public void A_changed_password_is_used_at_the_next_connection()
    {
        var s = new TabSignIn();
        s.Read(Old);
        Assert.Equal(Old, s.Current);
        Assert.True(s.IsChanged(New));
        s.Read(New);
        Assert.Equal(New, s.Current);
        Assert.False(s.IsChanged(New));
        // The saved password removed: asked for.
        s.Read(null);
        Assert.Null(s.Current);
    }

    [Fact]
    public void A_typed_sign_in_stays_until_the_saved_one_changes()
    {
        var s = new TabSignIn();
        s.Read(Old);
        s.Type(Typed, Old);
        s.Read(Old);
        Assert.Equal(Typed, s.Current);
        s.Read(New);
        Assert.Equal(New, s.Current);
    }

    [Fact]
    public void Typed_with_none_saved_or_after_the_saved_one_was_changed()
    {
        var s = new TabSignIn();
        s.Read(null);
        Assert.Null(s.Current);
        s.Type(Typed, null);
        s.Read(null);
        Assert.Equal(Typed, s.Current);
        // Typed after the saved one changed: the typed one was the later choice.
        s.Type(Typed, New);
        s.Read(New);
        Assert.Equal(Typed, s.Current);
    }

    [Fact]
    public void The_password_is_never_printed() => Assert.DoesNotContain("Old-1", Old.ToString());
}
