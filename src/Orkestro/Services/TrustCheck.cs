using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Orkestro.Core;
using Orkestro.Core.Model;
using Orkestro.Sessions;
using Orkestro.Views;

namespace Orkestro.Services;

/// <summary>
/// Server keys (SSH, SFTP) and certificates (FTPS) in the trust list shared with Orkestro Classic:
/// a remembered one is taken, a new one is asked about and remembered, a changed one is warned about.
/// </summary>
public static class TrustCheck
{
    /// <summary>Is the key check on for this connection (its own choice, else Settings)?</summary>
    public static bool HostKeyCheckOn(Node node, AppSettings settings) => node.Get("hostKeyCheck") switch
    {
        "on" => true,
        "off" => false,
        _ => settings.SshHostKeyCheck,
    };

    /// <summary>Is the certificate check on for this FTPS connection (its own choice, else Settings)?</summary>
    public static bool CertificateCheckOn(Node node, AppSettings settings) => node.Get("certCheck") switch
    {
        "on" => true,
        "off" => false,
        _ => settings.FtpsCertCheck,
    };

    /// <summary>From a background thread: asks on the window's thread and waits for the answer.</summary>
    public static bool Ask(DispatcherQueue queue, Func<Task<bool>> ask)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.TryEnqueue(async () =>
            {
                try
                {
                    done.TrySetResult(await ask());
                }
                catch (Exception e)
                {
                    Log.Error("trust", e);
                    done.TrySetResult(false);
                }
            }))
        {
            return false;
        }
        return done.Task.GetAwaiter().GetResult();
    }

    private static JsonObject? Find(List<JsonObject> trust, string kind, string host, int port) =>
        trust.FirstOrDefault(t => Json.Str(t, "kind") == kind && string.Equals(Json.Str(t, "host"), host, StringComparison.OrdinalIgnoreCase)
                                  && Json.Int(t, "port", 0) == port);

    private static string Now() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static async Task<bool> HostKeyAsync(MainWindow window, HostKeyInfo info)
    {
        var trust = window.GetTrust();
        var same = Find(trust, "ssh", info.Host, info.Port);
        if (same is not null && Json.Str(same, "fingerprint") == info.Fingerprint) return true;
        var changed = same is not null;
        var text = (changed ? L.F("Trust_ChangedText", info.Host) : L.F("Trust_NewText", info.Host))
                   + $"\n\n{info.KeyType}\n{info.Fingerprint}";
        var ok = await Dialogs.ConfirmAsync(changed ? L.T("Trust_ChangedTitle") : L.T("Trust_NewTitle"), text, L.T("Trust_Accept"));
        if (!ok) return false;
        if (same is not null) trust.Remove(same);
        trust.Add(new JsonObject
        {
            ["kind"] = "ssh",
            ["host"] = info.Host,
            ["port"] = info.Port,
            ["fingerprint"] = info.Fingerprint,
            ["keyType"] = info.KeyType,
            ["savedAt"] = Now(),
        });
        await window.SaveTrustAsync(trust);
        return true;
    }

    public static async Task<bool> CertificateAsync(MainWindow window, CertificateInfo info)
    {
        var trust = window.GetTrust();
        var same = Find(trust, "tls", info.Host, info.Port);
        if (same is not null && Json.Str(same, "fingerprint") == info.Fingerprint) return true;
        var changed = same is not null;
        var details = L.F("Trust_CertDetails", info.Subject, info.Issuer, info.ValidTo.ToString("d", CultureInfo.CurrentCulture));
        var text = (changed ? L.F("Trust_CertChangedText", info.Host) : L.F("Trust_CertNewText", info.Host))
                   + $"\n\n{details}\n{info.Fingerprint}";
        var ok = await Dialogs.ConfirmAsync(changed ? L.T("Trust_CertChangedTitle") : L.T("Trust_CertNewTitle"), text, L.T("Trust_Accept"));
        if (!ok) return false;
        if (same is not null) trust.Remove(same);
        trust.Add(new JsonObject
        {
            ["kind"] = "tls",
            ["host"] = info.Host,
            ["port"] = info.Port,
            ["fingerprint"] = info.Fingerprint,
            ["subject"] = info.Subject,
            ["issuer"] = info.Issuer,
            ["validTo"] = info.ValidTo.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            ["savedAt"] = Now(),
        });
        await window.SaveTrustAsync(trust);
        return true;
    }
}
