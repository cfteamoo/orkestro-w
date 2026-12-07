using Orkestro.Core.Model;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Vpn;

/// <summary>
/// Which VPN a connection needs (the fields of Orkestro Classic): a folder's "vpn" is for the
/// connections inside it and in its folders; a connection's "vpnMode" is "folder" (the default:
/// the nearest folder above it that has one), "none" or "custom" (its own "vpn").
/// </summary>
public static class VpnPlan
{
    public static string? Resolve(VaultFile file, Node node)
    {
        if (!node.IsConnection) return null;
        var mode = node.Get("vpnMode") ?? "folder";
        if (mode == "none") return null;
        if (mode == "custom") return NonEmpty(node.Get("vpn"));
        return FolderVpn(file, node.ParentId);
    }

    /// <summary>The VPN of the nearest folder from <paramref name="folderId"/> up that has one.</summary>
    public static string? FolderVpn(VaultFile file, string? folderId)
    {
        var seen = new HashSet<string>();
        for (var id = folderId; id is not null && seen.Add(id);)
        {
            var folder = file.Find(id);
            if (folder is null) break;
            if (folder.IsFolder && NonEmpty(folder.Get("vpn")) is { } vpn) return vpn;
            id = folder.ParentId;
        }
        return null;
    }

    /// <summary>
    /// The companies' VPNs: every VPN chosen for a folder or a connection. Opening a server of one
    /// company disconnects another company's VPN; a VPN chosen nowhere (a personal one) stays.
    /// </summary>
    public static HashSet<string> CompanyVpns(IEnumerable<Node> nodes)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in nodes)
        {
            var vpn = n.IsFolder ? n.Get("vpn") : n.Get("vpnMode") == "custom" ? n.Get("vpn") : null;
            if (NonEmpty(vpn) is { } v) names.Add(v);
        }
        return names;
    }

    private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
