using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Orkestro.Core.Updates;

/// <summary>
/// A release of this app on GitHub: its version, page, installer, the installer's size in bytes (0: unknown), whether it
/// is a beta, and the installer's SHA-256 as the release's text gives it (null: none given).
/// </summary>
public sealed record ReleaseInfo(string Version, string Url, string? Download, long DownloadSize = 0, bool Beta = false, string? Sha256 = null);

/// <summary>
/// Versions of this app and the newest of GitHub's releases (as Orkestro X, 0.58). Releases for everyone are X.Y; the
/// builds between them are betas: every 0.N, and X.Y-betaN (the betas of 1.1 come before 1.1, beta 2 before beta 10).
/// </summary>
public static partial class Releases
{
    [GeneratedRegex(@"^v\d+\.\d+(-beta\d+)?$")]
    private static partial Regex Tag();

    /// <summary>"`&lt;64 hex&gt;`  Orkestro-1.1-x64-setup.exe" in a release's text (the workflow writes it so).</summary>
    [GeneratedRegex(@"`?(?<hash>[0-9a-fA-F]{64})`?[ \t]+`?(?<name>[^\s`]+\.exe)", RegexOptions.IgnoreCase)]
    private static partial Regex ShaLine();

    /// <summary>"v1.1-beta2" → ([1, 1], 2); "0.54" → ([0, 54], null).</summary>
    public static (int[] Numbers, int? Beta) Parts(string version)
    {
        var text = version.Trim().TrimStart('v', 'V').ToLowerInvariant();
        int? beta = null;
        var dash = text.IndexOf('-');
        if (dash >= 0)
        {
            var rest = text[(dash + 1)..];
            beta = rest.StartsWith("beta", StringComparison.Ordinal) && int.TryParse(rest[4..], NumberStyles.None, CultureInfo.InvariantCulture, out var b) ? b : 0;
            text = text[..dash];
        }
        var numbers = text.Split('.')
            .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .ToArray();
        return (numbers, beta);
    }

    /// <summary>&gt; 0 when a is newer than b: 1.10 after 1.9, 1.1-beta2 after 1.0 and before 1.1, beta 10 after beta 2.</summary>
    public static int Compare(string a, string b)
    {
        var (pa, ba) = Parts(a);
        var (pb, bb) = Parts(b);
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            var d = (i < pa.Length ? pa[i] : 0) - (i < pb.Length ? pb[i] : 0);
            if (d != 0) return d;
        }
        return (ba ?? int.MaxValue).CompareTo(bb ?? int.MaxValue);
    }

    /// <summary>A beta: X.Y-betaN, and every 0.N (before 1.0 there are no releases for everyone).</summary>
    public static bool IsBeta(string version)
    {
        var (numbers, beta) = Parts(version);
        return beta is not null || numbers.Length == 0 || numbers[0] == 0;
    }

    /// <summary>"1.1-beta2" → "1.1 beta 2"; "1.1" → "1.1".</summary>
    public static string Display(string version)
    {
        var (numbers, beta) = Parts(version);
        var main = string.Join('.', numbers);
        return beta is { } b && b > 0 ? $"{main} beta {b}" : main;
    }

    /// <summary>
    /// The newest published release this computer may be offered, with its installer (.exe): betas (marked pre-release
    /// on GitHub, or named so) only when <paramref name="betas"/>.
    /// </summary>
    public static ReleaseInfo? Newest(JsonArray list, bool betas = true)
    {
        ReleaseInfo? best = null;
        foreach (var r in list.OfType<JsonObject>())
        {
            if (r["draft"]?.GetValue<bool>() == true) continue;
            var tag = (string?)r["tag_name"] ?? "";
            if (!Tag().IsMatch(tag)) continue;
            var version = tag[1..];
            var beta = r["prerelease"]?.GetValue<bool>() == true || Parts(version).Beta is not null;
            if (beta && !betas) continue;
            if (best is not null && Compare(version, best.Version) <= 0) continue;
            var exe = (r["assets"] as JsonArray)?.OfType<JsonObject>()
                .Select(a => (Name: (string?)a["name"] ?? "", Url: (string?)a["browser_download_url"], Size: a["size"] is JsonValue v && v.TryGetValue<long>(out var n) ? n : 0))
                .FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && a.Url is not null);
            best = new ReleaseInfo(version, (string?)r["html_url"] ?? "", exe?.Url, exe?.Size ?? 0, beta,
                exe is { } e ? Sha256Of((string?)r["body"] ?? "", e.Name) : null);
        }
        return best;
    }

    /// <summary>The SHA-256 the release's text gives for this file, lower case; null when it gives none.</summary>
    public static string? Sha256Of(string body, string fileName) =>
        ShaLine().Matches(body)
            .Where(m => string.Equals(m.Groups["name"].Value, fileName, StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Groups["hash"].Value.ToLowerInvariant())
            .FirstOrDefault();
}
