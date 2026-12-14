using System.Text;

namespace Orkestro.Core.Net;

/// <summary>
/// The connection file (.rdp) that "Connect with mstsc" opens in Windows' own Remote Desktop Connection window
/// (owner, 0.59): the address with its port and the user name, never a password — the owner presses Connect himself
/// and may change any setting first (`mstsc /edit file`).
/// </summary>
public static class MstscFile
{
    /// <summary>"host:port" ([ipv6]:port) for mstsc.</summary>
    public static string Target(string host, int port)
    {
        host = OneLine(host);
        return host.Contains(':') && !host.StartsWith('[') ? $"[{host}]:{port}" : $"{host}:{port}";
    }

    /// <summary>The file's text: its address and, when the connection has one, "DOMAIN\user".</summary>
    public static string Text(string host, int port, string? user, string? domain)
    {
        var text = new StringBuilder();
        text.Append("full address:s:").Append(Target(host, port)).Append("\r\n");
        var name = OneLine(user ?? "");
        if (name.Length > 0)
        {
            // The same rule as a sign-in in Orkestro: a domain in the name wins, a "\" ending the Domain box is dropped.
            text.Append("username:s:").Append(SignInName.Joined(name, OneLine(domain ?? ""))).Append("\r\n");
        }
        return text.ToString();
    }

    /// <summary>A name for the file, from the connection's: what a file name cannot hold becomes "_".</summary>
    public static string FileName(string connectionName)
    {
        var bad = new HashSet<char>(Path.GetInvalidFileNameChars().Concat(['\\', '/', ':', '*', '?', '"', '<', '>', '|']));
        var name = new string(OneLine(connectionName).Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim(' ', '.');
        if (name.Length == 0) name = "Orkestro";
        if (name.Length > 80) name = name[..80];
        return name + ".rdp";
    }

    /// <summary>A line of its own only: a value never starts a setting of its own in the file.</summary>
    private static string OneLine(string value) => value.Replace("\r", "").Replace("\n", "").Trim();
}
