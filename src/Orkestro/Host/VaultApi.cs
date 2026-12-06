using System.Diagnostics;
using System.Net.Http;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Orkestro.Core;
using Orkestro.Core.Model;
using Orkestro.Core.Rdm;
using Orkestro.Core.Share;
using Orkestro.Core.Updates;
using Orkestro.Core.Vault;
using Orkestro.Services;

namespace Orkestro.Host;

/// <summary>
/// The connections file for the page: open, unlock, read and save, the master password, backups,
/// remembered server keys, import and export, update check. The file's JSON is kept as it is
/// (fields this app doesn't know stay), so it stays compatible with Orkestro Classic.
/// </summary>
public sealed class VaultApi
{
    private readonly MainWindow _window;
    private readonly Bridge _bridge;
    private readonly DispatcherQueueTimer _reloadTimer;
    private readonly DispatcherQueueTimer _backupTimer;
    private FileSystemWatcher? _watcher;
    private bool _opened;
    private bool _launchBackupDone;
    private string? _backupError;

    public VaultApi(MainWindow window, Bridge bridge)
    {
        _window = window;
        _bridge = bridge;
        Trust = new TrustStore(this, bridge);
        _reloadTimer = window.DispatcherQueue.CreateTimer();
        _reloadTimer.Interval = TimeSpan.FromMilliseconds(700);
        _reloadTimer.IsRepeating = false;
        _reloadTimer.Tick += async (_, _) => await ReloadIfChangedAsync();
        _backupTimer = window.DispatcherQueue.CreateTimer();
        _backupTimer.Interval = TimeSpan.FromHours(1);
        _backupTimer.IsRepeating = true;
        _backupTimer.Tick += async (_, _) => await AutoBackupAsync();
        Register();
    }

    public VaultStore Store { get; } = new(AppPaths.Vault);

    public TrustStore Trust { get; }

    public bool Unlocked => Store.IsOpen && Store.Status == VaultStatus.Unlocked;

    /// <summary>The raw settings of the file (defaults where a field is missing).</summary>
    public AppSettings Settings => Store.IsOpen ? Store.File.Settings : new AppSettings(new JsonObject());

    public Node? FindNode(string? id) => id is null || !Unlocked ? null : Store.File.Find(id);

    public IReadOnlyList<Node> Nodes => Unlocked ? Store.File.Nodes : [];

    public string? DecryptPassword(Node node)
    {
        if (node.Password is not { } s) return null;
        try
        {
            return Store.Decrypt(s);
        }
        catch (Exception e)
        {
            Log.Error("decrypt", e);
            throw new HostError("@main.decryptFailed");
        }
    }

    private void Register()
    {
        var b = _bridge;
        b.CallAsync("vault.open", async _ => await OpenAsync());
        b.CallAsync("vault.unlock", async a =>
        {
            try
            {
                await Store.UnlockAsync(Bridge.Str(a, 0));
                await AfterUnlockAsync();
                return new { ok = true };
            }
            catch (WrongPasswordException)
            {
                return new { ok = false, error = "@main.wrongPassword" };
            }
            catch (Exception e)
            {
                Log.Error("unlock", e);
                return new { ok = false, error = Explain(e) };
            }
        });
        b.Call("vault.state", _ =>
        {
            if (!Unlocked) throw new HostError("@vault.locked");
            return new JsonObject
            {
                ["nodes"] = Store.File.NodesJson.DeepClone(),
                ["settings"] = Store.File.Root["settings"]?.DeepClone() ?? new JsonObject(),
            };
        });
        b.CallAsync("vault.saveNodes", async a =>
        {
            if (!Unlocked) return SaveError(new HostError("@vault.locked"));
            if (a.Count == 0 || a[0] is not JsonArray nodes) return SaveError(new HostError("no nodes"));
            var from = _bridge.Current;
            var result = await SaveAsync(() => Store.File.Root["nodes"] = nodes.DeepClone());
            _bridge.EmitExcept(from, "vault.reloaded", null);
            return result;
        });
        b.CallAsync("vault.saveSettings", async a =>
        {
            if (!Store.IsOpen) return SaveError(new HostError("@vault.notOpen"));
            var from = _bridge.Current;
            var incoming = Bridge.Obj(a, 0);
            var result = await SaveAsync(() =>
            {
                // Every field the page sent; fields it doesn't know stay as they are.
                var settings = Store.File.Root["settings"] as JsonObject ?? new JsonObject();
                foreach (var (k, v) in incoming) settings[k] = v?.DeepClone();
                Store.File.Root["settings"] = settings;
            });
            _window.ApplySettings();
            // The other window (main / settings) takes the new settings too.
            _bridge.EmitExcept(from, "vault.reloaded", null);
            return result;
        });
        b.Call("vault.encrypt", a => Store.Encrypt(Bridge.Str(a, 0)).ToJson());
        b.Call("vault.reveal", a =>
        {
            try
            {
                return Secret.FromJson(a.Count > 0 ? a[0] : null) is { } s ? Store.Decrypt(s) : null;
            }
            catch (Exception)
            {
                return null;
            }
        });
        b.Call("vault.copyPassword", a =>
        {
            var node = FindNode(Bridge.Str(a, 0));
            if (node is null || node.IsFolder) return new { ok = false, error = "not a connection" };
            if (node.Password is null) return new { ok = false, error = "no password" };
            string pw;
            try
            {
                pw = Store.Decrypt(node.Password);
            }
            catch (Exception)
            {
                return new { ok = false, error = "decrypt failed" };
            }
            AppApi.CopySecret(pw, _window.DispatcherQueue);
            return new { ok = true };
        });
        b.CallAsync("vault.enableMaster", async a =>
        {
            await Guard(() => Store.EnableMasterPasswordAsync(Bridge.Str(a, 0)));
            return null;
        });
        b.CallAsync("vault.disableMaster", async _ =>
        {
            await Guard(Store.DisableMasterPasswordAsync);
            return null;
        });
        b.CallAsync("vault.changeMaster", async a =>
        {
            await Guard(() => Store.ChangeMasterPasswordAsync(Bridge.Str(a, 0), Bridge.Str(a, 1)));
            return null;
        });

        // ---- backups ----
        b.CallAsync("backups.list", async _ => new
        {
            dir = AppPaths.BackupFolder,
            items = (await Store.ListBackupsAsync()).Select(Describe).ToList(),
        });
        b.CallAsync("backups.now", async _ =>
        {
            await TrackBackupAsync(() => Store.BackupAsync("manual", Settings.BackupKeep));
            return null;
        });
        b.CallAsync("backups.status", async _ =>
        {
            var last = (await Store.ListBackupsAsync()).Where(x => x.Kind is BackupKind.Auto or BackupKind.Manual).MaxBy(x => x.Time);
            return new JsonObject
            {
                ["enabled"] = Settings.BackupEnabled,
                ["last"] = last is null ? null : (JsonNode)last.Time.ToUnixTimeMilliseconds(),
                ["error"] = _backupError,
            };
        });
        b.CallAsync("backups.restore", async a =>
        {
            try
            {
                await Store.RestoreBackupAsync(Bridge.Str(a, 0));
                _bridge.Emit("backups.changed", null);
                _window.ApplySettings();
                return new { ok = true };
            }
            catch (Exception e)
            {
                Log.Error("restore", e);
                return new { ok = false, error = Explain(e) };
            }
        });
        b.Call("backups.show", _ =>
        {
            Directory.CreateDirectory(AppPaths.BackupFolder);
            AppApi.OpenFolder(AppPaths.BackupFolder);
            return null;
        });

        // ---- remembered server keys ----
        b.Call("trust.get", a => Unlocked ? Trust.Get(Bridge.Str(a, 0), Bridge.Str(a, 1), Bridge.Int(a, 2)) : null);
        b.CallAsync("trust.forget", async a =>
        {
            await Trust.ForgetAsync(Bridge.Str(a, 0), Bridge.Str(a, 1), Bridge.Int(a, 2));
            return null;
        });
        b.Send("trust.answer", a => Trust.Answer(Bridge.Str(a, 0), Bridge.Bool(a, 1), Bridge.Bool(a, 2)));

        // ---- import and export ----
        b.CallAsync("share.decode", async a =>
        {
            try
            {
                var entries = await ShareFile.DecodeAsync(Bridge.Str(a, 0), Bridge.Str(a, 1));
                // Passwords go into the page already encrypted for this vault: "\u0001N" = secrets[N].
                var secrets = new JsonArray();
                var list = new JsonArray();
                foreach (var e in entries)
                {
                    var json = e.ToJson();
                    if (e.Password is { } p)
                    {
                        json["password"] = "\u0001" + secrets.Count;
                        secrets.Add(Store.Encrypt(p).ToJson());
                    }
                    list.Add(json);
                }
                return new JsonObject { ["ok"] = true, ["entries"] = list, ["secrets"] = secrets };
            }
            catch (WrongSharePasswordException)
            {
                return new { ok = false, wrongPassword = true };
            }
            catch (Exception e)
            {
                Log.Error("share decode", e);
                return new { ok = false, error = Explain(e) };
            }
        });
        b.CallAsync("share.export", async a =>
        {
            var o = Bridge.Obj(a, 0);
            var path = AppApi.SaveFileDialog(_window.Hwnd, (string?)o["title"] ?? "", (string?)o["defaultName"] ?? "Orkestro.orkestro-share", "Orkestro", "orkestro-share");
            if (path is null) return new { ok = false, canceled = true };
            try
            {
                IReadOnlySet<string>? folders = o["folderIds"] is JsonArray ids ? ids.Select(x => (string?)x ?? "").ToHashSet() : null;
                var entries = ShareTree.ToEntries(Nodes, folders, Store.Decrypt);
                await File.WriteAllTextAsync(path, await ShareFile.EncodeAsync(entries, (string?)o["password"] ?? ""));
                return new { ok = true, path, passwordsWritten = entries.Count(e => e.Password is not null) };
            }
            catch (Exception e)
            {
                Log.Error("share export", e);
                return new { ok = false, error = e.Message };
            }
        });
        b.Call("rdm.importPasswords", a =>
        {
            var list = a.Count > 0 && a[0] is JsonArray l ? l : new JsonArray();
            var result = new JsonArray();
            foreach (var item in list.OfType<JsonObject>())
            {
                var plain = RdmPassword.Decode((string?)item["safePassword"] ?? "", (string?)item["kind"] ?? "rdp");
                result.Add(plain is null ? null : Store.Encrypt(plain).ToJson());
            }
            return result;
        });
        b.Call("rdm.exportPasswords", a =>
        {
            var list = a.Count > 0 && a[0] is JsonArray l ? l : new JsonArray();
            var result = new JsonArray();
            foreach (var item in list.OfType<JsonObject>())
            {
                string? safe = null;
                try
                {
                    if (Secret.FromJson(item["secret"]) is { } s) safe = RdmPassword.Encode(Store.Decrypt(s), (string?)item["kind"] ?? "rdp");
                }
                catch (Exception)
                {
                    // not written
                }
                result.Add(safe);
            }
            return result;
        });

        b.CallAsync("updates.check", async _ => await CheckUpdatesAsync());
    }

    // ---- opening ----

    private async Task<object?> OpenAsync()
    {
        var language = VaultFile.TryReadLanguage(AppPaths.VaultFile) ?? "en";
        try
        {
            if (!_opened)
            {
                await Store.OpenAsync();
                _opened = true;
                try
                {
                    await Store.BackupIfNewVersionAsync(AppPaths.Version);
                }
                catch (Exception e)
                {
                    Log.Error("backup before the new version", e);
                }
                StartWatching();
                if (Unlocked) await AfterUnlockAsync();
            }
            _window.ApplySettings();
            return new
            {
                status = Unlocked ? "unlocked" : "locked",
                hasMasterPassword = Store.HasMasterPassword,
                path = AppPaths.VaultFile,
                language = Store.IsOpen ? Settings.Language : language,
            };
        }
        catch (Exception e)
        {
            Log.Error("open", e);
            return new { status = "locked", hasMasterPassword = false, path = AppPaths.VaultFile, error = Explain(e), language };
        }
    }

    private async Task AfterUnlockAsync()
    {
        _window.ApplySettings();
        await AutoBackupAsync();
        _backupTimer.Start();
    }

    // ---- saving ----

    private static object SaveError(Exception e)
    {
        var kind = e switch
        {
            IOException io when (io.HResult & 0xFFFF) is 0x70 or 0x27 => "no-space",
            UnauthorizedAccessException => "no-access",
            _ => "other",
        };
        return new { ok = false, error = kind, message = Explain(e) };
    }

    private async Task<object> SaveAsync(Action change)
    {
        try
        {
            change();
            await Store.SaveAsync();
            return new { ok = true };
        }
        catch (VaultChangedOnDiskException)
        {
            await ReloadAsync();
            return SaveError(new HostError("@native.changedOnDisk"));
        }
        catch (Exception e)
        {
            Log.Error("save", e);
            await ReloadAsync();
            return SaveError(e);
        }
    }

    /// <summary>Master password changes: an error the page can show.</summary>
    private static async Task Guard(Func<Task> run)
    {
        try
        {
            await run();
        }
        catch (Exception e)
        {
            Log.Error("master password", e);
            throw new HostError(Explain(e));
        }
    }

    /// <summary>An exception as a text for the page ("@section.key" when it has one).</summary>
    public static string Explain(Exception e) => e switch
    {
        HostError h => h.Message,
        WrongPasswordException => "@vault.wrongMaster",
        VaultReadOnlyException => "@native.changedOnDisk",
        VaultException { Key: "Backup_OtherKey" } => "@backup.otherKey",
        VaultException { Key: "Vault_Locked" } => "@vault.locked",
        VaultException { Key: "Vault_MasterNotOn" } => "@vault.masterNotOn",
        VaultException { Key: "Vault_NoKey" } => "@vault.noKey",
        VaultException { Key: "Vault_NotOpen" } => "@vault.notOpen",
        VaultFormatException { Key: "Vault_DamagedJson" } => "@vault.damagedJson",
        VaultFormatException { Key: "Vault_Damaged" } => "@vault.damagedObject",
        VaultFormatException { Key: "Vault_NotOrkestro" } => "@vault.notOrkestro",
        VaultFormatException { Key: "Vault_NewerSchema" } f => $"@vault.newerSchema|{(f.Args.Length > 0 ? f.Args[0] : 0)}",
        _ => e.Message,
    };

    // ---- the file changed on disk (another program, a sync tool) ----

    private void StartWatching()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DocumentsFolder);
            _watcher = new FileSystemWatcher(AppPaths.DocumentsFolder, Path.GetFileName(AppPaths.VaultFile))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            FileSystemEventHandler changed = (_, _) => _window.DispatcherQueue.TryEnqueue(() =>
            {
                _reloadTimer.Stop();
                _reloadTimer.Start();
            });
            _watcher.Changed += changed;
            _watcher.Created += changed;
            _watcher.Renamed += (_, _) => _window.DispatcherQueue.TryEnqueue(() =>
            {
                _reloadTimer.Stop();
                _reloadTimer.Start();
            });
        }
        catch (Exception e)
        {
            Log.Error("watch", e);
        }
    }

    private async Task ReloadIfChangedAsync()
    {
        if (!Store.IsOpen) return;
        if (await Store.ChangedOnDiskAsync()) await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        try
        {
            await Store.ReloadAsync();
            _window.ApplySettings();
            _bridge.Emit("vault.reloaded", null);
        }
        catch (Exception e)
        {
            Log.Error("reload", e);
        }
    }

    // ---- backups ----

    private static JsonObject Describe(BackupInfo b) => new()
    {
        ["name"] = b.Name,
        ["kind"] = b.Kind.ToString().ToLowerInvariant(),
        ["version"] = b.Version,
        ["time"] = b.Time.ToUnixTimeMilliseconds(),
        ["size"] = b.Size,
        ["access"] = b.Access switch
        {
            BackupAccess.Key => "key",
            BackupAccess.Master => "master",
            BackupAccess.OtherKey => "otherKey",
            _ => "damaged",
        },
    };

    private async Task TrackBackupAsync(Func<Task> run)
    {
        try
        {
            await run();
            _backupError = null;
        }
        catch (Exception e)
        {
            _backupError = e switch
            {
                IOException io when (io.HResult & 0xFFFF) is 0x70 or 0x27 => "no-space",
                UnauthorizedAccessException => "no-access",
                _ => "other",
            };
            throw;
        }
        finally
        {
            _bridge.Emit("backups.changed", null);
        }
    }

    /// <summary>Automatic backups (Settings → Security → Backup): checked at unlock and every hour.</summary>
    private async Task AutoBackupAsync()
    {
        if (!Unlocked) return;
        var s = Settings;
        if (!s.BackupEnabled) return;
        if (s.BackupFrequency == "launch")
        {
            if (_launchBackupDone) return;
            _launchBackupDone = true;
        }
        try
        {
            await TrackBackupAsync(() => Store.AutoBackupIfDueAsync(s.BackupFrequency, s.BackupKeep));
        }
        catch (Exception e)
        {
            Log.Error("auto backup", e);
        }
    }

    // ---- updates ----

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd($"Orkestro/{AppPaths.Version}");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    private static async Task<object> CheckUpdatesAsync()
    {
        var current = AppPaths.Version;
        try
        {
            using var r = await Http.GetAsync($"https://api.github.com/repos/{AppPaths.Repository}/releases?per_page=20");
            if (!r.IsSuccessStatusCode) return new { ok = false, current, error = $"@updates.githubStatus|{(int)r.StatusCode}" };
            var list = JsonNode.Parse(await r.Content.ReadAsStringAsync()) as JsonArray ?? new JsonArray();
            var newest = Releases.Newest(list);
            if (newest is null) return new { ok = false, current, error = "@updates.noReleases" };
            return new
            {
                ok = true,
                current,
                latest = newest.Version,
                newer = Releases.Compare(newest.Version, current) > 0,
                url = newest.Url,
                download = newest.Download,
            };
        }
        catch (Exception e)
        {
            return new { ok = false, current, error = $"@updates.noConnection|{Bridge.Arg(e.Message)}" };
        }
    }
}
