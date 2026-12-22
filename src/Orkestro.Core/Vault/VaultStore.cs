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

    /// <summary>
    /// This computer's copy of the file's default password (0.47), so that the password file next to the backups can be
    /// written again when it is deleted or the backups go elsewhere: the key in master.key can't give the password back.
    /// </summary>
    public string DefaultPasswordFile => Path.Combine(Path.GetDirectoryName(KeyFile) ?? "", "default-password");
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
    /// The password every file had until its user set their own, the same in Orkestro X (0.42-0.46). Since 0.47 each
    /// file gets its own default password (<see cref="DefaultPasswordText"/>); this one is still tried when a file or a
    /// backup is opened (an older version's, or the Mac's), and a file found with it moves to a password of its own.
    /// </summary>
    public const string DefaultPassword = "cloudforest";

    /// <summary>
    /// What this computer is called in its password file's name (two computers writing backups to one folder each keep
    /// their own). Windows' computer name; the tests set another.
    /// </summary>
    public string ComputerName { get; set; } = Environment.MachineName;

    /// <summary>
    /// Another folder whose password files open the file too: the default backup folder while a chosen one is used
    /// (backups and their password file stay there while the chosen one can't be reached).
    /// </summary>
    public string? OtherBackupDir { get; set; }

    private static readonly Regex PasswordFileName = new(@"^Connections-password-.+\.txt$", RegexOptions.IgnoreCase);

    private static readonly Regex DefaultPasswordShape = new("^[a-z0-9]{5}(-[a-z0-9]{5}){3}$");

    private byte[]? _defaultTextKey;
    private string? _defaultText;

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

    /// <summary>
    /// The file is open with its default password, or with the old shared one before the move (Settings → Security
    /// offers to set one's own; ☰ → Lock is hidden: the password lies next to the backups).
    /// </summary>
    public bool UsesDefaultPassword => DefaultPasswordText is not null || UsesOldDefaultPassword;

    /// <summary>
    /// The file's default password (owner, 0.47: made by the program for this file, kept in a text file next to the
    /// backups) when the file is open with it; null with one's own password, or with the old shared one.
    /// </summary>
    public string? DefaultPasswordText
    {
        get
        {
            if (_key is null || _file?.Kdf is not { } kdf) return null;
            if (ReferenceEquals(_defaultTextKey, _key)) return _defaultText;
            _defaultText = null;
            foreach (var text in DefaultPasswordCandidates())
            {
                if (CryptographicOperations.FixedTimeEquals(_key, VaultCrypto.DeriveKey(text, kdf)))
                {
                    _defaultText = text;
                    break;
                }
            }
            _defaultTextKey = _key;
            return _defaultText;
        }
    }

    /// <summary>The file is open with <see cref="DefaultPassword"/> (cloudforest): it moves to a password of its own.</summary>
    public bool UsesOldDefaultPassword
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
        await ScrubRdmPasswordsAsync(file);
        return Status;
    }

    /// <summary>
    /// Orkestro Classic kept RDM's own copy of a password (readable without any key) with every connection
    /// imported from an .rdm: it is taken out of the file and of the backups made of it (as Orkestro X 0.41).
    /// Not while Orkestro Classic has the file open; a file that can't be written now is cleaned next time.
    /// </summary>
    private async Task ScrubRdmPasswordsAsync(VaultFile file)
    {
        if (ReadOnly || !Rdm.RdmScrub.ScrubNodes(file.Nodes)) return;
        try
        {
            await WriteAsync(file.Serialize());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or VaultChangedOnDiskException)
        {
            return;
        }
        _scrubBackups = true;
        await ScrubBackupsAsync();
    }

    /// <summary>The file had RDM's passwords when it was opened: its backups are cleaned of them.</summary>
    private bool _scrubBackups;

    /// <summary>
    /// RDM's passwords out of the backups too, if the file had them. A backup that can't be read or written stays as
    /// it is. Again once the backup folder is known (<see cref="UseBackupDir"/>: a chosen one is looked for after the
    /// file is open).
    /// </summary>
    public async Task ScrubBackupsAsync()
    {
        if (!_scrubBackups) return;
        foreach (var dir in new[] { Paths.BackupDir, OtherBackupDir }.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var path in Directory.EnumerateFiles(dir, "*.orkestro"))
            {
                try
                {
                    if (Rdm.RdmScrub.ScrubFileText(await System.IO.File.ReadAllTextAsync(path)) is { } clean) await WriteAtomicAsync(path, clean);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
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
    /// A file without a password (made new, or from before 0.42) or with the old shared one (cloudforest, 0.42-0.46)
    /// gets a default password of its own (owner, 0.47): the file and every backup it opens are re-encrypted with it,
    /// as for a password change; this computer remembers it, and it is written next to the backups. The password is
    /// written down before anything changes, so it is never lost (a second try takes the same one). False when the
    /// file already had a password of its own or its default one.
    /// </summary>
    public async Task<bool> EnsurePasswordAsync()
    {
        RequireKey();
        var fromOld = File.Kdf is not null && UsesOldDefaultPassword;
        if (File.Kdf is not null && !fromOld) return false;
        var text = ReadPasswordText(Paths.DefaultPasswordFile) is { } kept && DefaultPasswordShape.IsMatch(kept) ? kept : NewDefaultPassword();
        await WriteAtomicAsync(Paths.DefaultPasswordFile, text);
        await WritePasswordFileAsync(text, cleanUp: false);
        if (fromOld)
        {
            await ChangeMasterPasswordAsync(DefaultPassword, text);
            await TryRememberAsync(RequireKey(), true);
        }
        else
        {
            await EnableMasterPasswordAsync(text, remember: true);
        }
        _defaultText = text;
        _defaultTextKey = _key;
        await EnsurePasswordFileAsync();
        return true;
    }

    /// <summary>A new default password: 20 letters and digits that can't be taken for one another, in groups of five.</summary>
    public static string NewDefaultPassword()
    {
        const string alphabet = "abcdefghjkmnpqrstuvwxyz23456789";
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < 20; i++)
        {
            if (i > 0 && i % 5 == 0) text.Append('-');
            text.Append(alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]);
        }
        return text.ToString();
    }

    /// <summary>
    /// With the default password: this computer's copy of it is there, and so is its password file in the backup folder,
    /// holding it; other password files there with the same password (from an earlier name of this computer) go. At
    /// every start and before every backup (owner, 0.47: automatic backups can be off). With one's own password: nothing.
    /// </summary>
    public async Task EnsurePasswordFileAsync()
    {
        if (DefaultPasswordText is not { } text) return;
        await TrySaveDefaultPasswordAsync(text);
        await WritePasswordFileAsync(text, cleanUp: true);
    }

    /// <summary>
    /// Settings → Security → Set your own password…, from the default one: the file and the backups are re-encrypted
    /// with it and this computer remembers it. The default password's file goes only when every backup it opened was
    /// re-encrypted; else it stays, or those backups could never be opened (owner, 0.47). The old password (for backups
    /// copied elsewhere before) and the number of backups left as they were.
    /// </summary>
    public async Task<(string Old, int Skipped)> SetOwnPasswordAsync(string password)
    {
        var old = DefaultPasswordText ?? (UsesOldDefaultPassword ? DefaultPassword : throw new VaultException("Vault_NotDefault"));
        var skipped = await ChangeMasterPasswordAsync(old, password);
        await TryRememberAsync(RequireKey(), true);
        DeleteIfExists(Paths.DefaultPasswordFile);
        if (skipped == 0)
        {
            foreach (var f in PasswordFilesIn(Paths.BackupDir))
            {
                if (ReadPasswordText(f) == old) DeleteIfExists(f);
            }
        }
        _defaultText = null;
        _defaultTextKey = _key;
        return (old, skipped);
    }

    /// <summary>The password files in a folder: <c>Connections-password-&lt;computer&gt;.txt</c>, holding only the password.</summary>
    public static List<string> PasswordFilesIn(string? dir)
    {
        if (dir is null || !Directory.Exists(dir)) return [];
        try
        {
            return Directory.EnumerateFiles(dir).Where(p => PasswordFileName.IsMatch(Path.GetFileName(p))).Order(StringComparer.Ordinal).ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>This computer's password file in <paramref name="dir"/>.</summary>
    public string PasswordFileIn(string dir)
    {
        var name = new string(ComputerName.Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return Path.Combine(dir, $"Connections-password-{(name.Length > 0 ? name : "computer")}.txt");
    }

    /// <summary>A password file's password (spaces and line ends around it dropped: it may have been edited by hand).</summary>
    public static string? ReadPasswordText(string path)
    {
        try
        {
            if (!System.IO.File.Exists(path)) return null;
            var text = System.IO.File.ReadAllText(path).Trim();
            return text.Length > 0 ? text : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The default passwords there are: this computer's copy, then the password files next to the backups.</summary>
    private IEnumerable<string> DefaultPasswordCandidates()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (ReadPasswordText(Paths.DefaultPasswordFile) is { } own && seen.Add(own)) yield return own;
        foreach (var dir in new[] { Paths.BackupDir, OtherBackupDir })
        {
            foreach (var f in PasswordFilesIn(dir))
            {
                if (ReadPasswordText(f) is { } text && seen.Add(text)) yield return text;
            }
        }
    }

    private async Task TrySaveDefaultPasswordAsync(string text)
    {
        try
        {
            if (ReadPasswordText(Paths.DefaultPasswordFile) != text) await WriteAtomicAsync(Paths.DefaultPasswordFile, text);
        }
        catch (Exception)
        {
            // the password file next to the backups still has it
        }
    }

    /// <summary>
    /// This computer's password file in the backup folder holds <paramref name="text"/>. One there with another default
    /// password under this computer's name (an earlier installation's, say) is not overwritten but moved aside: its
    /// backups still need it. cleanUp: other files with this same password go (an earlier name of this computer).
    /// </summary>
    private async Task WritePasswordFileAsync(string text, bool cleanUp)
    {
        var dir = Paths.BackupDir;
        Directory.CreateDirectory(dir);
        var mine = PasswordFileIn(dir);
        var there = ReadPasswordText(mine);
        if (there != text)
        {
            if (there is not null && DefaultPasswordShape.IsMatch(there)) System.IO.File.Move(mine, FreeName(mine));
            await WriteAtomicAsync(mine, text);
        }
        if (!cleanUp) return;
        foreach (var f in PasswordFilesIn(dir))
        {
            if (!string.Equals(Path.GetFileName(f), Path.GetFileName(mine), StringComparison.OrdinalIgnoreCase) && ReadPasswordText(f) == text) DeleteIfExists(f);
        }
    }

    /// <summary>"name.txt" → "name-2.txt", "name-3.txt"…: the first one not taken.</summary>
    private static string FreeName(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var n = 2; ; n++)
        {
            var next = Path.Combine(dir, $"{stem}-{n}{ext}");
            if (!System.IO.File.Exists(next)) return next;
        }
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
        skipped += await WriteRekeyedAsync(next, newKey, backups);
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
        await WriteRekeyedAsync(next, newKey, backups);
        // The copy of the password's key opens nothing now: everything is re-encrypted with the new key.
        DeleteIfExists(Paths.MasterKeyFile);
        DeleteIfExists(Paths.RememberOffFile);
        Remembered = RememberedKeyState.NotUsed;
    }

    /// <summary>
    /// Change the master password; the current one is checked first. The number of backups left as they were (a
    /// password in them that doesn't open, or a file that could not be replaced): the old password opens them.
    /// </summary>
    public async Task<int> ChangeMasterPasswordAsync(string current, string password)
    {
        var oldKey = RequireKey();
        RequireWritable();
        var kdf = File.Kdf ?? throw new VaultException("Vault_MasterNotOn");
        var check = await VaultCrypto.DeriveKeyAsync(current, kdf);
        if (!VaultCrypto.CheckKey(File.Sentinel, check)) throw new WrongPasswordException();
        var newKdf = KdfParams.CreateNew();
        var newKey = await VaultCrypto.DeriveKeyAsync(password, newKdf);
        var (backups, skipped) = await PrepareBackupsAsync([oldKey], newKey, newKdf);
        var next = Rekeyed(backups, oldKey, newKey, newKdf);
        skipped += await WriteRekeyedAsync(next, newKey, backups);
        // A remembered copy follows the new password.
        if (IsRemembered) await TryRememberAsync(newKey, true);
        return skipped;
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
            foreach (var b in FindBackups())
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

    /// <summary>
    /// The connections file re-encrypted with <paramref name="newKey"/> is written, and only then the backups
    /// prepared for it take their places (1.16). The other way round a write that was refused (the file changed
    /// meanwhile) or failed left the file with the old password and its backups with the new one. Now nothing has
    /// changed then. The number of backups that could not be replaced (they stay as they were).
    /// </summary>
    private async Task<int> WriteRekeyedAsync(VaultFile next, byte[] newKey, List<string> backups)
    {
        try
        {
            await WriteAsync(next.Serialize());
        }
        catch (Exception)
        {
            foreach (var t in backups) DeleteIfExists(t);
            throw;
        }
        _file = next;
        _key = newKey;
        NoteUnreadable();
        var left = 0;
        foreach (var tmp in backups)
        {
            if (await TryReplaceAsync(tmp, tmp[..^".tmp".Length])) continue;
            DeleteIfExists(tmp);
            left++;
        }
        return left;
    }

    /// <summary>Move over a file; a moment's hold on it (the antivirus, a sync program) is waited out.</summary>
    private static async Task<bool> TryReplaceAsync(string from, string to)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                System.IO.File.Move(from, to, overwrite: true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (i == 4) return false;
                await Task.Delay(200);
            }
        }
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
    /// "before-&lt;version&gt;". keep: backups kept (else <see cref="KeepBackups"/>), those made before an update apart
    /// from them (<see cref="KeepBeforeUpdate"/>).
    /// </summary>
    public async Task<string> BackupAsync(string label, int? keep = null)
    {
        Directory.CreateDirectory(Paths.BackupDir);
        try
        {
            await EnsurePasswordFileAsync();
        }
        catch (Exception)
        {
            // the backup still goes; the next start writes the password file again
        }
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
        // Not while the file is being saved: a backup can be made at any hour now (1.17).
        await _writing.WaitAsync();
        try
        {
            System.IO.File.Copy(Paths.Vault, dest, overwrite: false);
        }
        finally
        {
            _writing.Release();
        }
        PruneBackups(keep ?? KeepBackups);
        return dest;
    }

    /// <summary>Backups are listed and made in <paramref name="dir"/> from now on (nothing is moved).</summary>
    public void UseBackupDir(string dir) => Paths = Paths with { BackupDir = dir };

    /// <summary>
    /// Every backup and every password file moves to <paramref name="dir"/>, where backups are made from now on (owner,
    /// 0.47: without a question). All are copied first and the old ones removed only when every copy is there; if a copy
    /// fails, the copies go and nothing changes. A backup of the same name already there is kept and the old one left
    /// where it was; a password file of the same name with the same password just goes, one with another password
    /// moves in under a free name. Other files of either folder are not touched. The number of backups moved.
    /// </summary>
    public async Task<int> MoveBackupsAsync(string dir)
    {
        if (SameDir(Paths.BackupDir, dir))
        {
            UseBackupDir(dir);
            return 0;
        }
        var moved = await MoveBackupFilesAsync(Paths.BackupDir, dir);
        UseBackupDir(dir);
        await EnsurePasswordFileAsync();
        return moved;
    }

    /// <summary>
    /// The backups made in <paramref name="dir"/> (the default folder) while the chosen one couldn't be reached come
    /// back to the backup folder with their password files, as in Orkestro X (owner, 0.47). The number moved.
    /// </summary>
    public async Task<int> GatherBackupsAsync(string dir)
    {
        if (SameDir(Paths.BackupDir, dir) || !Directory.Exists(dir)) return 0;
        if (BackupNamesIn(dir).Count == 0 && PasswordFilesIn(dir).Count == 0) return 0;
        var moved = await MoveBackupFilesAsync(dir, Paths.BackupDir);
        await EnsurePasswordFileAsync();
        return moved;
    }

    /// <summary>How many backups a folder holds (Settings → Backups → Change… warns about them).</summary>
    public static int CountBackupsIn(string dir) => BackupNamesIn(dir).Count;

    private static bool SameDir(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static List<string> BackupNamesIn(string dir)
    {
        if (!Directory.Exists(dir)) return [];
        try
        {
            return Directory.EnumerateFiles(dir).Select(Path.GetFileName).OfType<string>()
                .Where(n => BackupName.Match(n) is { Success: true } m && StampTime(m.Groups[1].Value) is not null).ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static async Task<int> MoveBackupFilesAsync(string from, string to)
    {
        Directory.CreateDirectory(to);
        var copied = new List<(string From, string To)>();
        var same = new List<string>();
        var backups = 0;
        try
        {
            foreach (var name in BackupNamesIn(from))
            {
                var target = Path.Combine(to, name);
                if (System.IO.File.Exists(target)) continue;
                var source = Path.Combine(from, name);
                await Task.Run(() => System.IO.File.Copy(source, target));
                copied.Add((source, target));
                backups++;
            }
            foreach (var source in PasswordFilesIn(from))
            {
                var target = Path.Combine(to, Path.GetFileName(source));
                if (System.IO.File.Exists(target))
                {
                    if (ReadPasswordText(target) == ReadPasswordText(source))
                    {
                        same.Add(source);
                        continue;
                    }
                    target = FreeName(target);
                }
                System.IO.File.Copy(source, target);
                copied.Add((source, target));
            }
        }
        catch (Exception)
        {
            foreach (var c in copied) DeleteIfExists(c.To);
            throw;
        }
        foreach (var c in copied) DeleteIfExists(c.From);
        foreach (var f in same) DeleteIfExists(f);
        return backups;
    }

    /// <summary>The backups in the backup folder, newest first, by their names only (no file is read).</summary>
    private List<FoundBackup> FindBackups()
    {
        if (!Directory.Exists(Paths.BackupDir)) return [];
        var found = new List<FoundBackup>();
        foreach (var path in Directory.EnumerateFiles(Paths.BackupDir))
        {
            var name = Path.GetFileName(path);
            var m = BackupName.Match(name);
            if (!m.Success) continue;
            if (StampTime(m.Groups[1].Value) is not { } time) continue;
            long size;
            DateTime written;
            try
            {
                var info = new FileInfo(path);
                size = info.Length;
                written = info.LastWriteTimeUtc;
            }
            catch (Exception)
            {
                continue;
            }
            var (kind, version) = KindOf(m.Groups[2].Value);
            found.Add(new FoundBackup(name, time, size, written, kind, version));
        }
        found.Sort((a, b) => b.Time.CompareTo(a.Time));
        return found;
    }

    private sealed record FoundBackup(string Name, DateTimeOffset Time, long Size, DateTime Written, BackupKind Kind, string? Version);

    /// <summary>
    /// What a backup's check found, kept until the program closes (1.12-beta2: Settings → Backups read every backup
    /// and tried every password on each opening, and its list stayed empty meanwhile). Checked again when the file
    /// (its size or time) or the keys that open it change.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long Size, DateTime Written, string Keys, BackupAccess Access, int Unreadable)> _backupChecks = new();

    /// <summary>
    /// The backups, newest first, each with who opens it. The files are read away from the caller's thread, and a
    /// backup checked before (with the same keys, unchanged) is not read again.
    /// </summary>
    public async Task<List<BackupInfo>> ListBackupsAsync()
    {
        var found = await Task.Run(FindBackups).ConfigureAwait(false);
        if (found.Count == 0) return [];
        var keys = new List<byte[]>();
        if (await ReadKeyFileAsync().ConfigureAwait(false) is { } current) keys.Add(current);
        keys.AddRange(await OldKeysAsync().ConfigureAwait(false));
        var open = _key;
        var stamp = KeysStamp(keys, open);
        var result = new List<BackupInfo>();
        foreach (var f in found)
        {
            BackupAccess access;
            int unreadable;
            if (_backupChecks.TryGetValue(f.Name, out var c) && c.Size == f.Size && c.Written == f.Written && c.Keys == stamp)
            {
                (access, unreadable) = (c.Access, c.Unreadable);
            }
            else
            {
                var path = Path.Combine(Paths.BackupDir, f.Name);
                (access, unreadable) = await Task.Run(() => BackupAccessAsync(path, keys, open)).ConfigureAwait(false);
                _backupChecks[f.Name] = (f.Size, f.Written, stamp, access, unreadable);
            }
            result.Add(new BackupInfo(f.Name, f.Time, f.Size, f.Kind, f.Version, access, unreadable));
        }
        return result;
    }

    /// <summary>A fingerprint of the keys a check used (the checks are kept per keys).</summary>
    private static string KeysStamp(List<byte[]> keys, byte[]? open)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var k in keys)
        {
            hash.AppendData(BitConverter.GetBytes(k.Length));
            hash.AppendData(k);
        }
        hash.AppendData(new[] { open is null ? (byte)0 : (byte)1 });
        if (open is not null) hash.AppendData(open);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Who opens a backup, and how many of its passwords don't open with that key (counted when a key here opens it).</summary>
    private static async Task<(BackupAccess Access, int Unreadable)> BackupAccessAsync(string path, IReadOnlyList<byte[]> keys, byte[]? open)
    {
        VaultFile file;
        try
        {
            file = VaultFile.Parse(await System.IO.File.ReadAllTextAsync(path).ConfigureAwait(false));
        }
        catch (Exception)
        {
            return (BackupAccess.Damaged, 0);
        }
        IEnumerable<byte[]> candidates = file.Kdf is null ? keys : open is not null ? [open] : [];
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
            var last = FindBackups().FirstOrDefault(b => b.Kind is BackupKind.Auto or BackupKind.Manual);
            var interval = frequency == "weekly" ? 7 * Day : Day;
            if (last is not null && (now ?? DateTimeOffset.UtcNow) - last.Time < interval) return null;
        }
        return await BackupAsync("auto", keep);
    }

    /// <summary>
    /// Restore a backup: the current file is backed up first ("restore"), then the backup's connections take its place,
    /// re-encrypted with the current password, which never changes (owner, 0.47: else the password file would no
    /// longer open the other backups). The backup is read with the current key, a key this computer had (no password),
    /// a default password (this computer's, the password files', the old shared one) or <paramref name="password"/>.
    /// None fits: Backup_NeedsPassword (the window asks for its password), Backup_WrongPassword (the one given
    /// doesn't open it) or Backup_OtherKey; nothing has changed then.
    /// </summary>
    public async Task<VaultStatus> RestoreBackupAsync(string name, string? password = null)
    {
        if (!BackupName.IsMatch(name) || Path.GetFileName(name) != name) throw new ArgumentException("invalid backup name", nameof(name));
        return await RestoreBackupFileAsync(Path.Combine(Paths.BackupDir, name), password);
    }

    /// <summary>
    /// The same for a connections file anywhere (Settings → Backups → Restore from file…, owner 1.3): a backup kept in
    /// another folder or brought from another computer. The file itself is only read. Not a connections file:
    /// VaultFormatException ("Vault_NotOrkestro", …).
    /// </summary>
    public async Task<VaultStatus> RestoreBackupFileAsync(string path, string? password = null)
    {
        RequireWritable();
        var current = RequireKey();
        var file = VaultFile.Parse(await System.IO.File.ReadAllTextAsync(path));
        // The password files next to it too (1.4): a whole backup folder brought from another computer opens by
        // itself. They are only read, neither copied nor remembered.
        var key = await BackupKeyAsync(file, current, password, Path.GetDirectoryName(Path.GetFullPath(path)));
        var next = RekeyFile(file, key, current, []);
        Rdm.RdmScrub.ScrubNodes(next.Nodes);
        next.Kdf = File.Kdf;
        next.Settings.MasterPassword = File.Kdf is not null;
        next.Settings.KeepPlaces(File.Settings);
        if (System.IO.File.Exists(Paths.Vault)) await BackupAsync("restore");
        var text = next.Serialize();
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
        _file = VaultFile.Parse(text);
        NoteUnreadable();
        return Status;
    }

    /// <summary>
    /// The connections file can't be opened (damaged): a backup takes its place as it is, with its own password, and
    /// <see cref="OpenAsync"/> then opens it as any file (this computer's copy of the key, a default password, or the
    /// lock screen asks). The file that was there is kept next to it under another name, never deleted; its name, or
    /// null when there was none. A backup that is damaged too, or whose key this computer doesn't have, is refused
    /// and nothing has changed.
    /// </summary>
    public async Task<string?> PutBackupInPlaceAsync(string path)
    {
        RequireWritable();
        var text = await System.IO.File.ReadAllTextAsync(path);
        var file = VaultFile.Parse(text);
        if (file.Kdf is null)
        {
            var keys = await OldKeysAsync();
            if (await ReadKeyFileAsync() is { } k) keys.Add(k);
            if (!keys.Any(x => VaultCrypto.CheckKey(file.Sentinel, x))) throw new VaultException("Backup_OtherKey");
        }
        string? kept = null;
        await _writing.WaitAsync();
        try
        {
            if (System.IO.File.Exists(Paths.Vault))
            {
                var stamp = DateTime.Now.ToString("yyyy'-'MM'-'dd'-'HH'-'mm'-'ss", CultureInfo.InvariantCulture);
                var aside = Path.Combine(Path.GetDirectoryName(Paths.Vault)!, $"Connections-damaged-{stamp}.orkestro");
                if (System.IO.File.Exists(aside)) aside = FreeName(aside);
                System.IO.File.Copy(Paths.Vault, aside);
                kept = Path.GetFileName(aside);
            }
            await WriteAtomicAsync(Paths.Vault, text);
            _file = null;
            _key = null;
            _diskText = null;
        }
        finally
        {
            _writing.Release();
        }
        return kept;
    }

    private async Task<byte[]> BackupKeyAsync(VaultFile file, byte[] current, string? password, string? besideDir = null)
    {
        if (VaultCrypto.CheckKey(file.Sentinel, current)) return current;
        if (file.Kdf is null)
        {
            var keys = new List<byte[]>();
            if (await ReadKeyFileAsync() is { } k) keys.Add(k);
            keys.AddRange(await OldKeysAsync());
            return keys.FirstOrDefault(x => VaultCrypto.CheckKey(file.Sentinel, x)) ?? throw new VaultException("Backup_OtherKey");
        }
        var tried = new List<string>();
        if (password is not null) tried.Add(password);
        tried.AddRange(DefaultPasswordCandidates());
        foreach (var f in PasswordFilesIn(besideDir))
        {
            if (ReadPasswordText(f) is { } beside) tried.Add(beside);
        }
        tried.Add(DefaultPassword);
        foreach (var text in tried.Distinct(StringComparer.Ordinal))
        {
            var k = await VaultCrypto.DeriveKeyAsync(text, file.Kdf);
            if (VaultCrypto.CheckKey(file.Sentinel, k)) return k;
        }
        throw new VaultException(password is null ? "Backup_NeedsPassword" : "Backup_WrongPassword");
    }

    /// <summary>
    /// Backups made before an update are kept apart, the last 3 (1.17, as Orkestro X 1.2): several betas in a day
    /// pushed out the daily ones.
    /// </summary>
    public const int KeepBeforeUpdate = 3;

    private void PruneBackups(int keep)
    {
        // Newest first: past the last N of all the others, and past the last 3 of those before an update.
        var all = FindBackups();
        var old = all.Where(b => b.Kind != BackupKind.Update).Skip(Math.Max(1, keep))
            .Concat(all.Where(b => b.Kind == BackupKind.Update).Skip(KeepBeforeUpdate));
        foreach (var b in old) DeleteIfExists(Path.Combine(Paths.BackupDir, b.Name));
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
        // The default password, from this computer's copy or a password file next to the backups (master.key lost).
        foreach (var candidate in DefaultPasswordCandidates())
        {
            var k = await VaultCrypto.DeriveKeyAsync(candidate, file.Kdf!);
            if (!VaultCrypto.CheckKey(file.Sentinel, k)) continue;
            Remembered = RememberedKeyState.DefaultPassword;
            await TryRememberAsync(k, true);
            _defaultText = candidate;
            _defaultTextKey = k;
            await TrySaveDefaultPasswordAsync(candidate);
            return k;
        }
        var byDefault = await VaultCrypto.DeriveKeyAsync(DefaultPassword, file.Kdf!);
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
