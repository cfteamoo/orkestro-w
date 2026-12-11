using System.Globalization;
using System.Text.Json.Nodes;

namespace Orkestro.Core.Updates;

/// <summary>A release of this app on GitHub: its version, page, installer and the installer's size in bytes (0: unknown).</summary>
public sealed record ReleaseInfo(string Version, string Url, string? Download, long DownloadSize = 0);

/// <summary>Versions of this app ("v0.6", "0.6", "1.10") and the newest of a list of GitHub releases.</summary>
public static class Releases
{
    public static int[] Parse(string version) =>
        version.Trim().TrimStart('v', 'V').Split('.')
            .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .ToArray();

    /// <summary>&gt; 0 when a is newer than b; 1.10 is newer than 1.9.</summary>
    public static int Compare(string a, string b)
    {
        var pa = Parse(a);
        var pb = Parse(b);
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            var d = (i < pa.Length ? pa[i] : 0) - (i < pb.Length ? pb[i] : 0);
            if (d != 0) return d;
        }
        return 0;
    }

    /// <summary>The newest published release (tag v0.N or v1.N) in GitHub's list, with its installer (.exe).</summary>
    public static ReleaseInfo? Newest(JsonArray list)
    {
        ReleaseInfo? best = null;
        foreach (var r in list.OfType<JsonObject>())
        {
            if (r["draft"]?.GetValue<bool>() == true) continue;
            var tag = (string?)r["tag_name"] ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(tag, @"^v\d+\.\d+$")) continue;
            var version = tag[1..];
            if (best is not null && Compare(version, best.Version) <= 0) continue;
            var exe = (r["assets"] as JsonArray)?.OfType<JsonObject>()
                .Select(a => (Name: (string?)a["name"] ?? "", Url: (string?)a["browser_download_url"], Size: a["size"] is JsonValue v && v.TryGetValue<long>(out var n) ? n : 0))
                .FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && a.Url is not null);
            best = new ReleaseInfo(version, (string?)r["html_url"] ?? "", exe?.Url, exe?.Size ?? 0);
        }
        return best;
    }
}
