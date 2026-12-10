using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Orkestro.Core.Vault;

/// <summary>Where the files are. Orkestro and Orkestro Classic use the same ones.</summary>
/// <param name="Vault">Documents\Orkestro\Connections.orkestro</param>
/// <param name="KeyFile">%APPDATA%\Orkestro\vault.key: the key of a file without a password (before 0.42; then moved to the default password).</param>
/// <param name="BackupDir">Documents\Orkestro\Backups</param>
/// <param name="VersionFile">This app's own record of the version that last opened the file.</param>
public sealed record VaultPaths(string Vault, string KeyFile, string BackupDir, string VersionFile)
{
    /// <summary>
    /// %APPDATA%\Orkestro\master.key, next to the key file: this computer's copy of the master password's key
    /// (base64), as Orkestro X's master.key on the Mac (owner, 0.42). The password itself is kept nowhere.
    /// </summary>
    public string MasterKeyFile => Path.Combine(Path.GetDirectoryName(KeyFile) ?? "", "master.key");

    /// <summary>There when the user chose not to remember the password on this computer.</summary>
    public string RememberOffFile => Path.Combine(Path.GetDirectoryName(KeyFile) ?? "", "remember-password-off");

    /// <summary>0.40-0.41's copy, encrypted by Windows (DPAPI), or "off": moved to <see cref="MasterKeyFile"/>.</summary>
    public string OldRememberedKeyFile => Path.Combine(Path.GetDirectoryName(KeyFile) ?? "", "remembered.key");
}

public enum VaultStatus
{
    Locked,
    Unlocked,
}

/// <summary>What this computer's copy of the master password's key did at the last opening.</summary>
public enum RememberedKeyState
{
    /// <summary>No master password, no protection here, or locked by hand.</summary>
    NotUsed,

    /// <summary>The file opened with it, without the password.</summary>
    Opened,

    /// <summary>There was no copy that fits, and the default password opened the file (the copy is made again).</summary>
    DefaultPassword,

    /// <summary>There is none: never remembered here, or its folder was removed.</summary>
    Missing,

    /// <summary>There is one, but it doesn't open here or doesn't open this file (another computer or user, Windows reinstalled, another password).</summary>
    DidNotFit,

    /// <summary>The user chose not to remember the password on this computer.</summary>
    TurnedOff,
}

public enum BackupKind
{
    Auto,
    Manual,
    Update,
    Restore,
}

/// <summary>Can this backup be opened here?</summary>
public enum BackupAccess
{
    Key,
    Master,
    OtherKey,
    Damaged,
}

/// <param name="Unreadable">Passwords in it that don't open with the key that opens it (the list says it is damaged; it can still be restored).</param>
public sealed record BackupInfo(string Name, DateTimeOffset Time, long Size, BackupKind Kind, string? Version, BackupAccess Access, int Unreadable = 0);

public sealed class WrongPasswordException() : Exception("wrong master password");

/// <summary>The file was changed by another program (Orkestro Classic) since it was read here.</summary>
public sealed class VaultChangedOnDiskException() : Exception("the connections file was changed by another program");

/// <summary>Writing is off while Orkestro Classic has the same file open.</summary>
public sealed class VaultReadOnlyException() : Exception("the connections file is open in Orkestro Classic");

/// <summary>A message for the user; <see cref="Key"/> names the interface string.</summary>
public sealed class VaultException(string key) : Exception(key)
{
    public string Key { get; } = key;
}

/// <summary>
/// The connections file plus its key, as in Orkestro Classic (src/main/vault/store.ts):
/// the key file, the old keys (vault.key.old), the master password, backups and restoring them.
/// Keys are never deleted; the one exception is turning the master password on, after every
/// backup has been re-encrypted and checked. Orkestro always has a password (owner, 0.42): the
/// default one (<see cref="DefaultPassword"/>) until the user sets their own, and a file without
/// one is moved to it (<see cref="EnsurePasswordAsync"/>). This computer keeps a copy of the
/// password's key in master.key: then the file opens without the password, which is asked only
/// when the copy is gone or doesn't fit and the default password doesn't open the file either.
/// <paramref name="oldRememberedKeyProtection"/> opens 0.40-0.41's copy, encrypted by Windows, once.
/// </summary>
public sealed class VaultStore(VaultPaths paths, IKeyProtection? oldRememberedKeyProtection = null)
{
    /// <summary>
    /// The password of every file until its user sets their own, the same in Orkestro X (owner, 0.42).
    /// Anyone with the program knows it: Settings → Security says so.
    /// </summary>
    public const string DefaultPassword = "cloudforest";

    /// <summary>0.40-0.41's remembered key file's content when the user chose not to remember the password.</summary>
    private const string OldRememberOff = "off";

    private byte[]? _defaultCheckedKey;
    private bool _usesDefaultPassword;

    /// <summary>
    /// Settings → Backups → Keep: the last N backups of every kind together, automatic, manual, before a new version
    /// and before a restore (owner, 0.44; before, the last two kinds were kept apart, up to 5 more, and these two
    /// pruned the others to 7 whatever the setting said).
    /// </summary>
    public int KeepBackups => _file?.Settings.BackupKeep ?? 7;

    private static readonly Regex BackupName = new(
        @"^Connections-(\d{4}-\d{2}-\d{2}T\d{2}-\d{2}-\d{2}-\d{3}Z)-(.+)\.orkestro$", RegexOptions.CultureInvariant);

    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    private readonly SemaphoreSlim _writing = new(1, 1);
    private VaultFile? _file;
    private byte[]? _key;

    /// <summary>The file text as it was last read or written here: anything else on disk was written by another program.</summary>
    private string? _diskText;

    /// <summary>Where the files are; the backup folder can change (Settings → Backups → Change…).</summary>
    public VaultPaths Paths { get; private set; } = paths;

    public VaultStatus Status => _key is null ? VaultStatus.Locked : VaultStatus.Unlocked;

    public bool IsOpen => _file is not null;

    public bool HasMasterPassword => _file?.Kdf is not null;

    /// <summary>What the remembered key did at the last opening (the lock screen says why the password is asked).</summary>
    public RememberedKeyState Remembered { get; private set; }

    /// <summary>This computer keeps a copy of the password's key (Settings → Security → Remember the password).</summary>
    public bool IsRemembered => System.IO.File.Exists(Paths.MasterKeyFile);

    /// <summary>The user chose not to remember the password on this computer.</summary>
    public bool RememberTurnedOff => System.IO.File.Exists(Paths.RememberOffFile);

    /// <summary>The file is open with the default password (Settings → Security offers to set one's own).</summary>
    public bool UsesDefaultPassword
    {
        get
        {
            if (_key is null || _file?.Kdf is not { } kdf) return false;
            if (!ReferenceEquals(_defaultCheckedKey, _key))
            {
                _usesDefaultPassword = CryptographicOperations.FixedTimeEquals(_key, VaultCrypto.DeriveKey(DefaultPassword, kdf));
                _defaultCheckedKey = _key;
            }
            return _usesDefaultPassword;
        }
    }

    /// <summary>The password opens the file (asked before something is done with every password, such as an export).</summary>
    public async Task<bool> CheckPasswordAsync(string password)
    {
        if (_file?.Kdf is not { } kdf) return true;
        return VaultCrypto.CheckKey(_file.Sentinel, await VaultCrypto.DeriveKeyAsync(password, kdf));
    }

    /// <summary>Set while Orkestro Classic is open: nothing is written to the connections file.</summary>
    public bool ReadOnly { get; set; }

    /// <summary>The open file. Its settings can be read while locked; the nodes need the key.</summary>
    public VaultFile File => _file ?? throw new VaultException("Vault_NotOpen");

    /// <summary>
    /// Open the file. Without a file a new one is made (no master password). Without a master
    /// password it unlocks right away with the key file; with one, with this computer's
    /// remembered key if there is one that fits, else it stays locked until <see cref="UnlockAsync"/>.
    /// </summary>
    public async Task<VaultStatus> OpenAsync()
    {
        Remembered = RememberedKeyState.NotUsed;
        if (!System.IO.File.Exists(Paths.Vault))
        {
            if (ReadOnly) throw new VaultReadOnlyException();
            await CreateNewAsync();
            return Status;
        }
        var text = await System.IO.File.ReadAllTextAsync(Paths.Vault);
        var file = VaultFile.Parse(text);
        _key = null;
        _key = file.Kdf is null ? await KeyForAsync(file.Sentinel, switchIfOld: !ReadOnly) : await RememberedKeyForAsync(file);
        _file = file;
        NoteUnreadable();
        _diskText = text;
        return Status;
    }

    /// <summary>
    /// Read the file again after another program wrote it. The key stays if it still opens it;
    /// otherwise the key file and old keys are tried (no master password) or, if it was open, the
    /// remembered key (master password), or it is locked.
    /// </summary>
    public async Task<VaultStatus> ReloadAsync()
    {
        if (!System.IO.File.Exists(Paths.Vault)) return Status;
        var text = await System.IO.File.ReadAllTextAsync(Paths.Vault);
        var file = VaultFile.Parse(text);
        var wasUnlocked = _key is not null;
        var key = wasUnlocked && VaultCrypto.CheckKey(file.Sentinel, _key!) ? _key : null;
        // Locked (by hand or at the start) stays locked; an open file whose key changed elsewhere tries the remembered one.
        if (key is null && file.Kdf is null) key = await KeyForAsync(file.Sentinel, switchIfOld: !ReadOnly);
        else if (key is null && wasUnlocked) key = await RememberedKeyForAsync(file);
        _file = file;
        _key = key;
        NoteUnreadable();
        _diskText = text;
        return Status;
    }

    /// <summary>Has another program written the file since it was read or written here?</summary>
    public async Task<bool> ChangedOnDiskAsync()
    {
        if (_diskText is null) return false;
        try
        {
            return await System.IO.File.ReadAllTextAsync(Paths.Vault) != _diskText;
        }
        catch (IOException)
        {
            return false; // being replaced right now; the next check sees it
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Unlock with the master password. <paramref name="remember"/>: true keeps a copy of its key on this
    /// computer (the next start needs no password), false records that the user doesn't want that here,
    /// null leaves the copy as it is.
    /// </summary>
    public async Task UnlockAsync(string password, bool? remember = null)
    {
        var kdf = _file?.Kdf ?? throw new VaultException("Vault_MasterNotOn");
        var key = await VaultCrypto.DeriveKeyAsync(password, kdf);
        if (!VaultCrypto.CheckKey(_file.Sentinel, key)) throw new WrongPasswordException();
        _key = key;
        NoteUnreadable();
        if (remember is { } r) await RememberAsync(key, r);
    }

    /// <summary>Lock (the master password is asked again, even when this computer remembers it).</summary>
    public void Lock()
    {
        if (_file?.Kdf is null) return;
        _key = null;
        Remembered = RememberedKeyState.NotUsed;
    }

    /// <summary>
    /// A file without a password (made new, or from before 0.42) gets the default one: the file and every backup
    /// the keys open are re-encrypted with it and the key files removed, as when a master password is turned
    /// on; this computer remembers it. False when it already had one.
    /// </summary>
    public async Task<bool> EnsurePasswordAsync()
    {
        if (File.Kdf is not null) return false;
        await EnableMasterPasswordAsync(DefaultPassword, remember: true);
        return true;
    }

    /// <summary>Settings → Security → Remember the password on this computer: keep a copy of the key here, or not.</summary>
    public async Task SetRememberedAsync(bool remember)
    {
        var key = RequireKey();
        if (File.Kdf is null) throw new VaultException("Vault_MasterNotOn");
        await RememberAsync(key, remember);
    }

    public Secret Encrypt(string plaintext) => VaultCrypto.Encrypt(plaintext, RequireKey());

    public string Decrypt(Secret secret) => VaultCrypto.Decrypt(secret, RequireKey());

    /// <summary>Write the open file (nodes and settings as they are now).</summary>
    public Task SaveAsync()
    {
        RequireOpen();
        if (_key is { } key) CheckSecrets(File, key);
        return WriteAsync(File.Serialize());
    }

    /// <summary>Remembered server certificates and keys.</summary>
    public List<JsonObject> GetTrust()
    {
        var t = File.Trust;
        if (t is null) return [];
        try
        {
            return JsonNode.Parse(VaultCrypto.Decrypt(t, RequireKey())) is JsonArray list
                ? list.OfType<JsonObject>().ToList()
                : [];
        }
        catch (Exception)
        {
            return [];
        }
    }

    public Task SaveTrustAsync(IReadOnlyList<JsonObject> entries)
    {
        var key = RequireKey();
        var array = new JsonArray(entries.Select(e => (JsonNode)e.DeepClone()).ToArray());
        File.Trust = entries.Count > 0 ? VaultCrypto.Encrypt(Json.WriteCompact(array), key) : null;
        return SaveAsync();
    }

    // ---- master password ----

    /// <summary>
    /// Turn the master password on. Every backup this computer's keys open is re-encrypted with it
    /// too; only when all of them are done are the keys deleted (vault.key and the old keys): the
    /// one case where keys are deleted, so that no key is left on the disk.
    /// </summary>
    public async Task EnableMasterPasswordAsync(string password, bool remember = false)
    {
        var oldKey = RequireKey();
        RequireWritable();
        var kdf = KdfParams.CreateNew();
        var newKey = await VaultCrypto.DeriveKeyAsync(password, kdf);
        var keys = new List<byte[]> { oldKey };
        if (await ReadKeyFileAsync() is { } current) keys.Add(current);
        keys.AddRange(await OldKeysAsync());
        var (backups, skipped) = await PrepareBackupsAsync(keys, newKey, kdf);
        var next = Rekeyed(backups, oldKey, newKey, kdf);
        CommitBackups(backups);
        await WriteAsync(next.Serialize());
        _file = next;
        _key = newKey;
        NoteUnreadable();
        await TryRememberAsync(newKey, remember);
        if (skipped == 0)
        {
            DeleteIfExists(Paths.KeyFile);
            DeleteIfExists(OldKeysFile);
        }
        else
        {
            // A backup with a password that doesn't open was left as it is: its key stays (with the old ones),
            // or it could never be opened again. Keys go only when every backup is re-encrypted.
            if (await ReadKeyFileAsync() is { } kept) await RetireKeyAsync(kept);
            DeleteIfExists(Paths.KeyFile);
        }
    }

    /// <summary>
    /// Turn the master password off: one new key for this computer; the file and every backup the
    /// password opens are re-encrypted with it. A key file that is there anyway joins the old keys.
    /// The master password is asked for and checked first: an open file alone is not enough, or
    /// anyone at the unlocked computer could put the key back on the disk (as in Orkestro X 0.49).
    /// A wrong password changes nothing.
    /// </summary>
    public async Task DisableMasterPasswordAsync(string current)
    {
        var oldKey = RequireKey();
        RequireWritable();
        var kdf = File.Kdf ?? throw new VaultException("Vault_MasterNotOn");
        var check = await VaultCrypto.DeriveKeyAsync(current, kdf);
        if (!VaultCrypto.CheckKey(File.Sentinel, check)) throw new WrongPasswordException();
        var newKey = VaultCrypto.NewKey();
        var (backups, _) = await PrepareBackupsAsync([oldKey], newKey, null);
        var next = Rekeyed(backups, oldKey, newKey, null);
        if (await ReadKeyFileAsync() is { } prev) await RetireKeyAsync(prev);
        // The key first: whatever happens next, what is already re-encrypted can be opened.
        await WriteAtomicAsync(Paths.KeyFile, Convert.ToBase64String(newKey));
        CommitBackups(backups);
        await WriteAsync(next.Serialize());
        _file = next;
        _key = newKey;
        NoteUnreadable();
        // The copy of the password's key opens nothing now: everything is re-encrypted with the new key.
        DeleteIfExists(Paths.MasterKeyFile);
        DeleteIfExists(Paths.RememberOffFile);
        Remembered = RememberedKeyState.NotUsed;
    }

    /// <summary>Change the master password; the current one is checked first.</summary>
    public async Task ChangeMasterPasswordAsync(string current, string password)
    {
        var oldKey = RequireKey();
        RequireWritable();
        var kdf = File.Kdf ?? throw new VaultException("Vault_MasterNotOn");
        var check = await VaultCrypto.DeriveKeyAsync(current, kdf);
        if (!VaultCrypto.CheckKey(File.Sentinel, check)) throw new WrongPasswordException();
        var newKdf = KdfParams.CreateNew();
        var newKey = await VaultCrypto.DeriveKeyAsync(password, newKdf);
        var (backups, _) = await PrepareBackupsAsync([oldKey], newKey, newKdf);
        var next = Rekeyed(backups, oldKey, newKey, newKdf);
        CommitBackups(backups);
        await WriteAsync(next.Serialize());
        _file = next;
        _key = newKey;
        NoteUnreadable();
        // A remembered copy follows the new password; the default one is always remembered (nothing to keep secret).
        if (IsRemembered || password == DefaultPassword) await TryRememberAsync(newKey, true);
    }

    /// <summary>
    /// Re-encrypt into temporary files every backup that one of <paramref name="keys"/> opens, and
    /// check each one: every secret must open with the new key. On any failure the temporary
    /// files go and the error is thrown, so nothing has changed. Backups the keys don't open stay
    /// as they are, and so does one with a password that doesn't open (Skipped; the list marks it):
    /// one such backup no longer stops the change (as in Orkestro X 0.62).
    /// </summary>
    private async Task<(List<string> Done, int Skipped)> PrepareBackupsAsync(IReadOnlyList<byte[]> keys, byte[] newKey, KdfParams? kdf)
    {
        var done = new List<string>();
        var skipped = 0;
        try
        {
            foreach (var b in await ListBackupsAsync())
            {
                var path = Path.Combine(Paths.BackupDir, b.Name);
                VaultFile file;
                try
                {
                    file = VaultFile.Parse(await System.IO.File.ReadAllTextAsync(path));
                }
                catch (Exception)
                {
                    continue; // damaged: left as it is
                }
                var oldKey = keys.FirstOrDefault(k => VaultCrypto.CheckKey(file.Sentinel, k));
                if (oldKey is null) continue;
                var unopened = new List<string>();
                var next = RekeyFile(file, oldKey, newKey, unopened);
                if (unopened.Count > 0)
                {
                    skipped++;
                    continue;
                }
                next.Kdf = kdf;
                next.Settings.MasterPassword = kdf is not null;
                var tmp = path + ".tmp";
                await WriteAtomicAsync(tmp, next.Serialize());
                done.Add(tmp);
                var back = VaultFile.Parse(await System.IO.File.ReadAllTextAsync(tmp));
                if (!VaultCrypto.CheckKey(back.Sentinel, newKey)) throw new CryptographicException("backup check failed");
                foreach (var n in back.Nodes)
                {
                    if (n.Password is { } s) VaultCrypto.Decrypt(s, newKey);
                }
                if (back.Trust is { } t) VaultCrypto.Decrypt(t, newKey);
            }
            return (done, skipped);
        }
        catch (Exception)
        {
            foreach (var t in done) DeleteIfExists(t);
            throw;
        }
    }

    private static void CommitBackups(IEnumerable<string> tmps)
    {
        foreach (var tmp in tmps) System.IO.File.Move(tmp, tmp[..^".tmp".Length], overwrite: true);
    }

    // ---- backups ----

    /// <summary>
    /// Back the file up before the first launch of a new version of this app. Returns the copy,
    /// or null when none was needed.
    /// </summary>
    public async Task<string?> BackupIfNewVersionAsync(string appVersion)
    {
        string? last = null;
        try
        {
            last = (await System.IO.File.ReadAllTextAsync(Paths.VersionFile)).Trim();
        }
        catch (Exception)
        {
            // first launch
        }
        string? copy = null;
        if (last != appVersion && System.IO.File.Exists(Paths.Vault)) copy = await BackupAsync($"before-{appVersion}");
        await WriteAtomicAsync(Paths.VersionFile, appVersion);
        return copy;
    }

    /// <summary>
    /// Copy the file into the backup folder. label: "auto", "manual", "restore" or
    /// "before-&lt;version&gt;". keep: backups kept, of every kind together (else <see cref="KeepBackups"/>).
    /// </summary>
    public async Task<string> BackupAsync(string label, int? keep = null)
    {
        Directory.CreateDirectory(Paths.BackupDir);
        var safe = Regex.Replace(label, @"[^\w.-]", "_", RegexOptions.ECMAScript);
        // Two backups within one millisecond (a new version and an automatic one at the start) would get the same
        // name: the later one moves on by a millisecond.
        var time = DateTime.UtcNow;
        string dest;
        while (true)
        {
            var stamp = time.ToString("yyyy'-'MM'-'dd'T'HH'-'mm'-'ss'-'fff'Z'", CultureInfo.InvariantCulture);
            dest = Path.Combine(Paths.BackupDir, $"Connections-{stamp}-{safe}.orkestro");
            if (!System.IO.File.Exists(dest)) break;
            time = time.AddMilliseconds(1);
        }
        System.IO.File.Copy(Paths.Vault, dest, overwrite: false);
        await PruneBackupsAsync(keep ?? KeepBackups);
        return dest;
    }

    /// <summary>Backups, newest first.</summary>
    /// <summary>Backups are listed and made in <paramref name="dir"/> from now on (nothing is moved).</summary>
    public void UseBackupDir(string dir) => Paths = Paths with { BackupDir = dir };

    /// <summary>
    /// Every backup moves to <paramref name="dir"/>, where backups are made from now on. All are copied first and the
    /// old ones removed only when every copy is there; if a copy fails, the copies go and nothing changes. A backup
    /// of the same name already there is kept and the old one left where it was. Other files of either folder are
    /// not touched. The number of backups moved.
    /// </summary>
    public async Task<int> MoveBackupsAsync(string dir)
    {
        var from = Paths.BackupDir;
        if (string.Equals(Path.GetFullPath(from).TrimEnd('\\', '/'), Path.GetFullPath(dir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            UseBackupDir(dir);
            return 0;
        }
        Directory.CreateDirectory(dir);
        var copied = new List<(string From, string To)>();
        try
        {
            foreach (var b in await ListBackupsAsync())
            {
                var source = Path.Combine(from, b.Name);
                var target = Path.Combine(dir, b.Name);
                if (System.IO.File.Exists(target)) continue;
                await Task.Run(() => System.IO.File.Copy(source, target));
                copied.Add((source, target));
            }
        }
        catch (Exception)
        {
            foreach (var c in copied) DeleteIfExists(c.To);
            throw;
        }
        UseBackupDir(dir);
        foreach (var c in copied) DeleteIfExists(c.From);
        return copied.Count;
    }

    public async Task<List<BackupInfo>> ListBackupsAsync()
    {
        if (!Directory.Exists(Paths.BackupDir)) return [];
        var found = new List<(string Name, DateTimeOffset Time, long Size, BackupKind Kind, string? Version)>();
        foreach (var path in Directory.EnumerateFiles(Paths.BackupDir))
        {
            var name = Path.GetFileName(path);
            var m = BackupName.Match(name);
            if (!m.Success) continue;
            if (StampTime(m.Groups[1].Value) is not { } time) continue;
            long size;
            try
            {
                size = new FileInfo(path).Length;
            }
            catch (Exception)
            {
                continue;
            }
            var (kind, version) = KindOf(m.Groups[2].Value);
            found.Add((name, time, size, kind, version));
        }
        found.Sort((a, b) => b.Time.CompareTo(a.Time));
        var keys = new List<byte[]>();
        if (await ReadKeyFileAsync() is { } current) keys.Add(current);
        keys.AddRange(await OldKeysAsync());
        var result = new List<BackupInfo>();
        foreach (var f in found)
        {
            var (access, unreadable) = await BackupAccessAsync(Path.Combine(Paths.BackupDir, f.Name), keys);
            result.Add(new BackupInfo(f.Name, f.Time, f.Size, f.Kind, f.Version, access, unreadable));
        }
        return result;
    }

    /// <summary>Who opens a backup, and how many of its passwords don't open with that key (counted when a key here opens it).</summary>
    private async Task<(BackupAccess Access, int Unreadable)> BackupAccessAsync(string path, IReadOnlyList<byte[]> keys)
    {
        VaultFile file;
        try
        {
            file = VaultFile.Parse(await System.IO.File.ReadAllTextAsync(path));
        }
        catch (Exception)
        {
            return (BackupAccess.Damaged, 0);
        }
        IEnumerable<byte[]> candidates = file.Kdf is null ? keys : _key is { } open ? [open] : [];
        var key = candidates.FirstOrDefault(k => VaultCrypto.CheckKey(file.Sentinel, k));
        var unreadable = key is null ? 0 : Secrets(file).Count(x => VaultCrypto.TryDecrypt(x.Secret, key) is null);
        var access = file.Kdf is not null ? BackupAccess.Master : key is not null ? BackupAccess.Key : BackupAccess.OtherKey;
        return (access, unreadable);
    }

    /// <summary>
    /// An automatic backup when one is due: a day or a week since the newest automatic or manual
    /// backup, or "launch" (the caller runs it once per start). Returns the copy, or null.
    /// </summary>
    public async Task<string?> AutoBackupIfDueAsync(string frequency, int keep, DateTimeOffset? now = null)
    {
        if (!System.IO.File.Exists(Paths.Vault)) return null;
        if (frequency != "launch")
        {
            var last = (await ListBackupsAsync()).FirstOrDefault(b => b.Kind is BackupKind.Auto or BackupKind.Manual);
            var interval = frequency == "weekly" ? 7 * Day : Day;
            if (last is not null && (now ?? DateTimeOffset.UtcNow) - last.Time < interval) return null;
        }
        return await BackupAsync("auto", keep);
    }

    /// <summary>
    /// Restore a backup: the current file is backed up first ("restore"), then replaced and opened
    /// again. A backup that can't be opened here (damaged, or made with another key) is refused
    /// before anything changes. One made with a key this computer had before comes back as it is
    /// and its key becomes the current one; the current key joins the old ones.
    /// </summary>
    public async Task<VaultStatus> RestoreBackupAsync(string name)
    {
        RequireWritable();
        if (!BackupName.IsMatch(name) || Path.GetFileName(name) != name) throw new ArgumentException("invalid backup name", nameof(name));
        var text = await System.IO.File.ReadAllTextAsync(Path.Combine(Paths.BackupDir, name));
        var file = VaultFile.Parse(text);
        byte[]? switchTo = null;
        if (file.Kdf is null)
        {
            var key = await ReadKeyFileAsync();
            if (key is null || !VaultCrypto.CheckKey(file.Sentinel, key))
            {
                switchTo = (await OldKeysAsync()).FirstOrDefault(k => VaultCrypto.CheckKey(file.Sentinel, k))
                    ?? throw new VaultException("Backup_OtherKey");
            }
        }
        if (System.IO.File.Exists(Paths.Vault)) await BackupAsync("restore");
        // The key first: if the file write fails, opening still finds the current file's key among the old.
        if (switchTo is not null) await MakeCurrentKeyAsync(switchTo);
        await _writing.WaitAsync();
        try
        {
            await WriteAtomicAsync(Paths.Vault, text);
            _diskText = text;
        }
        finally
        {
            _writing.Release();
        }
        return await OpenAsync();
    }

    private async Task PruneBackupsAsync(int keep)
    {
        // Newest first: everything past the last N goes, whatever its kind.
        foreach (var b in (await ListBackupsAsync()).Skip(Math.Max(1, keep))) DeleteIfExists(Path.Combine(Paths.BackupDir, b.Name));
    }

    private static DateTimeOffset? StampTime(string stamp) =>
        DateTimeOffset.TryParseExact(
            stamp, "yyyy'-'MM'-'dd'T'HH'-'mm'-'ss'-'fff'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)
            ? t
            : null;

    private static (BackupKind, string?) KindOf(string label) => label switch
    {
        "auto" => (BackupKind.Auto, null),
        "manual" => (BackupKind.Manual, null),
        "restore" => (BackupKind.Restore, null),
        _ when label.StartsWith("before-", StringComparison.Ordinal) => (BackupKind.Update, label[7..]),
        _ => (BackupKind.Manual, null),
    };

    // ---- keys ----

    /// <summary>
    /// The key that opens a file without a master password: the key file, or one of the old keys —
    /// which then becomes the current one again (the current one joins the old keys).
    /// </summary>
    private async Task<byte[]> KeyForAsync(Secret sentinel, bool switchIfOld)
    {
        if (await ReadKeyFileAsync() is { } key && VaultCrypto.CheckKey(sentinel, key)) return key;
        var old = (await OldKeysAsync()).FirstOrDefault(k => VaultCrypto.CheckKey(sentinel, k))
            ?? throw new VaultException("Vault_NoKey");
        if (switchIfOld) await MakeCurrentKeyAsync(old);
        return old;
    }

    /// <summary>
    /// The key for <paramref name="file"/> without asking: this computer's copy (master.key), else the default
    /// password (then the copy is made again); <see cref="Remembered"/> says what happened.
    /// </summary>
    private async Task<byte[]?> RememberedKeyForAsync(VaultFile file)
    {
        if (file.Kdf is null)
        {
            Remembered = RememberedKeyState.NotUsed;
            return null;
        }
        await MoveOldRememberedKeyAsync();
        string? text = null;
        try
        {
            if (System.IO.File.Exists(Paths.MasterKeyFile)) text = (await System.IO.File.ReadAllTextAsync(Paths.MasterKeyFile)).Trim();
        }
        catch (Exception)
        {
            // unreadable: as if there were none
        }
        byte[]? key = null;
        try
        {
            if (text is not null) key = Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            // damaged
        }
        if (key is not null && key.Length == VaultCrypto.KeyLength && VaultCrypto.CheckKey(file.Sentinel, key))
        {
            Remembered = RememberedKeyState.Opened;
            return key;
        }
        var byDefault = await VaultCrypto.DeriveKeyAsync(DefaultPassword, file.Kdf);
        if (VaultCrypto.CheckKey(file.Sentinel, byDefault))
        {
            Remembered = RememberedKeyState.DefaultPassword;
            await TryRememberAsync(byDefault, true);
            return byDefault;
        }
        Remembered = text is not null ? RememberedKeyState.DidNotFit
            : RememberTurnedOff ? RememberedKeyState.TurnedOff
            : RememberedKeyState.Missing;
        return null;
    }

    /// <summary>0.40-0.41's copy, encrypted by Windows, becomes master.key (or the "off" choice); then it goes.</summary>
    private async Task MoveOldRememberedKeyAsync()
    {
        if (!System.IO.File.Exists(Paths.OldRememberedKeyFile)) return;
        try
        {
            var text = (await System.IO.File.ReadAllTextAsync(Paths.OldRememberedKeyFile)).Trim();
            if (text == OldRememberOff)
            {
                if (!System.IO.File.Exists(Paths.MasterKeyFile)) await WriteAtomicAsync(Paths.RememberOffFile, "off");
            }
            else if (oldRememberedKeyProtection?.Unprotect(Convert.FromBase64String(text)) is { Length: VaultCrypto.KeyLength } key
                     && !System.IO.File.Exists(Paths.MasterKeyFile))
            {
                await WriteAtomicAsync(Paths.MasterKeyFile, Convert.ToBase64String(key));
            }
            // A copy that doesn't open here opens nothing; the password still opens everything.
            DeleteIfExists(Paths.OldRememberedKeyFile);
        }
        catch (Exception)
        {
            // left as it is: the password or the default one still opens the file
        }
    }

    /// <summary>Keep a copy of the password's key on this computer, or remove it and record that the user doesn't want one.</summary>
    private async Task RememberAsync(byte[] key, bool remember)
    {
        if (remember)
        {
            await WriteAtomicAsync(Paths.MasterKeyFile, Convert.ToBase64String(key));
            DeleteIfExists(Paths.RememberOffFile);
        }
        else
        {
            DeleteIfExists(Paths.MasterKeyFile);
            await WriteAtomicAsync(Paths.RememberOffFile, "off");
        }
    }

    /// <summary>As <see cref="RememberAsync"/>, after the password is already set: a failure here only means the password is asked at the next start.</summary>
    private async Task TryRememberAsync(byte[] key, bool remember)
    {
        try
        {
            await RememberAsync(key, remember);
        }
        catch (Exception)
        {
            // the master password still opens everything
        }
    }

    private async Task CreateNewAsync()
    {
        // The key this computer already has, if any: a new file made after the old one was deleted
        // keeps the key, so every backup still opens.
        var key = await ReadKeyFileAsync();
        if (key is null)
        {
            key = VaultCrypto.NewKey();
            await WriteAtomicAsync(Paths.KeyFile, Convert.ToBase64String(key));
        }
        _key = key;
        _file = VaultFile.CreateNew(key);
        NoteUnreadable();
        _diskText = null;
        await WriteAsync(_file.Serialize(), checkDisk: false);
    }

    /// <summary>Where keys this computer had before are kept, one per line: "&lt;date&gt; &lt;base64&gt;".</summary>
    private string OldKeysFile => Paths.KeyFile + ".old";

    /// <summary>Keep a key that is being replaced: backups made with it still open.</summary>
    private async Task RetireKeyAsync(byte[] key)
    {
        if ((await OldKeysAsync()).Any(k => k.AsSpan().SequenceEqual(key))) return;
        var lines = (await ReadOldKeysTextAsync()).Split('\n').Where(l => l.Trim().Length > 0).ToList();
        lines.Add($"{DateTime.UtcNow.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fff'Z'", CultureInfo.InvariantCulture)} {Convert.ToBase64String(key)}");
        await WriteAtomicAsync(OldKeysFile, string.Join('\n', lines) + "\n");
    }

    /// <summary>An old key becomes this computer's key again; the current one is kept with the old keys first.</summary>
    private async Task MakeCurrentKeyAsync(byte[] key)
    {
        var current = await ReadKeyFileAsync();
        if (current is not null && current.AsSpan().SequenceEqual(key)) return;
        if (current is not null) await RetireKeyAsync(current);
        var b64 = Convert.ToBase64String(key);
        await WriteAtomicAsync(Paths.KeyFile, b64);
        var lines = (await ReadOldKeysTextAsync()).Split('\n')
            .Where(l => l.Trim().Length > 0 && l.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() != b64)
            .ToList();
        await WriteAtomicAsync(OldKeysFile, lines.Count > 0 ? string.Join('\n', lines) + "\n" : "");
    }

    private async Task<string> ReadOldKeysTextAsync()
    {
        try
        {
            return await System.IO.File.ReadAllTextAsync(OldKeysFile);
        }
        catch (Exception)
        {
            return "";
        }
    }

    /// <summary>Keys this computer had before, newest last.</summary>
    private async Task<List<byte[]>> OldKeysAsync()
    {
        var result = new List<byte[]>();
        foreach (var line in (await ReadOldKeysTextAsync()).Split('\n'))
        {
            var b64 = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (b64 is null) continue;
            try
            {
                var k = Convert.FromBase64String(b64);
                if (k.Length == VaultCrypto.KeyLength) result.Add(k);
            }
            catch (FormatException)
            {
                // not a key
            }
        }
        return result;
    }

    private async Task<byte[]?> ReadKeyFileAsync()
    {
        try
        {
            var k = Convert.FromBase64String((await System.IO.File.ReadAllTextAsync(Paths.KeyFile)).Trim());
            return k.Length == VaultCrypto.KeyLength ? k : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ---- writing ----

    /// <summary>
    /// Write the connections file. Refused while Orkestro Classic has it open, and when another
    /// program changed it since it was read here (then it must be read again first).
    /// </summary>
    private async Task WriteAsync(string text, bool checkDisk = true)
    {
        RequireWritable();
        await _writing.WaitAsync();
        try
        {
            if (checkDisk && _diskText is not null && System.IO.File.Exists(Paths.Vault))
            {
                var onDisk = await System.IO.File.ReadAllTextAsync(Paths.Vault);
                if (onDisk != _diskText) throw new VaultChangedOnDiskException();
            }
            await WriteAtomicAsync(Paths.Vault, text);
            _diskText = text;
        }
        finally
        {
            _writing.Release();
        }
    }

    /// <summary>
    /// To a temporary file next to it, flushed to the disk, then moved over the old one: a power
    /// loss can't leave a half-written or empty file.
    /// </summary>
    private static async Task WriteAtomicAsync(string path, string text)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = new System.Text.UTF8Encoding(false).GetBytes(text);
                await fs.WriteAsync(bytes);
                fs.Flush(flushToDisk: true);
            }
            System.IO.File.Move(tmp, path, overwrite: true);
        }
        catch (Exception)
        {
            DeleteIfExists(tmp);
            throw;
        }
    }

    private static void DeleteIfExists(string path)
    {
        try
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch (Exception)
        {
            // best effort
        }
    }

    private void RequireOpen()
    {
        if (_file is null) throw new VaultException("Vault_NotOpen");
    }

    private void RequireWritable()
    {
        if (ReadOnly) throw new VaultReadOnlyException();
    }

    private byte[] RequireKey()
    {
        if (_file is null || _key is null) throw new VaultException("Vault_Locked");
        return _key;
    }

    /// <summary>The file with every secret (and the trust list) re-encrypted from one key to another.</summary>
    /// <summary>
    /// The file with every secret re-encrypted from <paramref name="oldKey"/> to <paramref name="newKey"/>. A secret
    /// that doesn't open with the old key is left as it is (perhaps an older password still opens it), and its
    /// connection's id (or <see cref="TrustId"/>) goes into <paramref name="unopened"/>.
    /// </summary>
    private static VaultFile RekeyFile(VaultFile file, byte[] oldKey, byte[] newKey, List<string> unopened)
    {
        var next = file.Clone();
        Secret Rekey(Secret s, string id)
        {
            if (VaultCrypto.TryDecrypt(s, oldKey) is { } plain) return VaultCrypto.Encrypt(plain, newKey);
            unopened.Add(id);
            return s;
        }
        foreach (var n in next.Nodes)
        {
            if (n.Password is { } s) n.Password = Rekey(s, n.Id);
        }
        if (next.Trust is { } t) next.Trust = Rekey(t, TrustId);
        next.Sentinel = VaultCrypto.MakeSentinel(newKey);
        return next;
    }

    /// <summary>Stands for the remembered certificates and keys among the ids of secrets that don't open.</summary>
    public const string TrustId = "(trust)";

    /// <summary>
    /// The open file re-encrypted for a password change, checked before anything is written; if the check fails,
    /// the backups re-encrypted for it go and nothing has changed.
    /// </summary>
    private VaultFile Rekeyed(List<string> backups, byte[] oldKey, byte[] newKey, KdfParams? kdf)
    {
        try
        {
            var next = RekeyFile(File, oldKey, newKey, []);
            next.Kdf = kdf;
            next.Settings.MasterPassword = kdf is not null;
            CheckSecrets(next, newKey);
            return next;
        }
        catch (Exception)
        {
            foreach (var t in backups) DeleteIfExists(t);
            throw;
        }
    }

    /// <summary>The connections whose password doesn't open with the file's key: it has to be typed again.</summary>
    public IReadOnlyList<string> UnreadablePasswordIds { get; private set; } = [];

    // The ciphertexts that didn't open when the file was read: left as they are, and the only ones a write may carry unopened.
    private HashSet<string> _unreadable = [];

    private void NoteUnreadable()
    {
        if (_key is null || _file is null)
        {
            _unreadable = [];
            UnreadablePasswordIds = [];
            return;
        }
        var ids = new List<string>();
        var cts = new HashSet<string>();
        foreach (var (id, s) in Secrets(_file))
        {
            if (VaultCrypto.TryDecrypt(s, _key) is not null) continue;
            cts.Add(s.Ct);
            if (id != TrustId) ids.Add(id);
        }
        _unreadable = cts;
        UnreadablePasswordIds = ids;
    }

    private static IEnumerable<(string Id, Secret Secret)> Secrets(VaultFile file)
    {
        foreach (var n in file.Nodes)
        {
            if (n.Password is { } s) yield return (n.Id, s);
        }
        if (file.Trust is { } t) yield return (TrustId, t);
    }

    /// <summary>
    /// Before a write: every password and the trust list open with <paramref name="key"/>, except those that already
    /// didn't when the file was read. On the Mac (Orkestro X 0.61) a copy kept from before a password change was
    /// written over the file, and the passwords in it no longer opened; here the write is refused instead, and the
    /// file on the disk stays as it was.
    /// </summary>
    private void CheckSecrets(VaultFile file, byte[] key)
    {
        foreach (var (_, s) in Secrets(file))
        {
            if (VaultCrypto.TryDecrypt(s, key) is null && !_unreadable.Contains(s.Ct)) throw new VaultException("Vault_WouldBreak");
        }
    }
}
