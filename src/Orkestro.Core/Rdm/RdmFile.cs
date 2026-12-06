using System.Text;
using System.Xml;
using System.Xml.Linq;
using Orkestro.Core.Share;

namespace Orkestro.Core.Rdm;

/// <summary>What an .rdm file gave: entries to merge into the tree, and what was left out.</summary>
public sealed record RdmImport(List<ShareEntry> Entries, List<(string Name, string Type)> Skipped, int PasswordsFailed);

/// <summary>
/// Remote Desktop Manager files (.rdm, XML; as Orkestro Classic reads and writes them,
/// src/shared/rdm/*.ts there). RDMExport › Connections › Connection: ConnectionType "Group"
/// (a folder; its Group is its own path), "RDPConfigured" / "RDPWindows" / "RDP" (Url = address
/// with an optional :port, RDP › UserName, Domain, SafePassword) and "SSHShell" / "SSH"
/// (Terminal › Host, Port, Username, SafePassword). Folder paths are '\'-separated. Other entry
/// types are not imported; password history is not read.
/// </summary>
public static class RdmFile
{
    public const string Extension = ".rdm";

    /// <summary>An .rdm exported with a file password is encrypted as a whole (Devolutions Crypto).</summary>
    public static bool IsProtected(string text)
    {
        var t = text.TrimStart();
        if (t.StartsWith('<')) return false;
        try
        {
            var head = Convert.FromBase64String(t[..Math.Min(16, t.Length)]);
            return head.Length >= 2 && head[0] == 0x0d && head[1] == 0x0c;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string? Text(XElement? e, string name)
    {
        var v = e?.Element(name)?.Value.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }

    private static List<string> Split(string? group) =>
        (group ?? "").Split('\\').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

    public static RdmImport Parse(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var doc = XDocument.Load(reader);
        var root = doc.Root ?? throw new FormatException("no XML root");
        var list = (root.Element("Connections") ?? root).Elements("Connection");

        var entries = new List<ShareEntry>();
        var skipped = new List<(string, string)>();
        var failed = 0;
        foreach (var c in list)
        {
            var type = Text(c, "ConnectionType");
            var kind = type switch
            {
                "Group" => "folder",
                "RDPConfigured" or "RDPWindows" or "RDP" => "rdp",
                "SSHShell" or "SSH" => "ssh",
                _ => null,
            };
            var name = Text(c, "Name") ?? "";
            if (kind is null)
            {
                skipped.Add((name, type ?? "—"));
                continue;
            }
            var group = Split(Text(c, "Group"));
            var e = new ShareEntry { Kind = kind, Path = kind == "folder" ? group.Take(Math.Max(0, group.Count - 1)).ToList() : group, Name = name };
            string? safe = null;
            if (kind == "rdp")
            {
                var url = Text(c, "Url");
                if (url is not null)
                {
                    var colon = url.LastIndexOf(':');
                    if (colon > 0 && int.TryParse(url[(colon + 1)..], out var port) && port is > 0 and < 65536)
                    {
                        e.Host = url[..colon];
                        e.Port = port;
                    }
                    else
                    {
                        e.Host = url;
                    }
                }
                e.Port ??= 3389;
                var rdp = c.Element("RDP");
                e.Username = Text(rdp, "UserName");
                e.Domain = Text(rdp, "Domain");
                safe = Text(rdp, "SafePassword");
            }
            else if (kind == "ssh")
            {
                var term = c.Element("Terminal");
                e.Host = Text(term, "Host");
                e.Port = int.TryParse(Text(term, "Port"), out var port) ? port : 22;
                e.Username = Text(term, "Username");
                safe = Text(term, "SafePassword");
            }
            if (e.Name.Length == 0) e.Name = e.Host ?? type ?? "";
            if (safe is not null)
            {
                e.Password = RdmPassword.Decode(safe, kind);
                if (e.Password is null) failed++;
            }
            entries.Add(e);
        }
        return new RdmImport(entries, skipped, failed);
    }

    /// <summary>
    /// Entries (with plain passwords, from <see cref="ShareTree.ToEntries"/>) as an .rdm file that
    /// Remote Desktop Manager imports without a password. FTP connections are not written (RDM
    /// keeps them in a format of its own).
    /// </summary>
    public static string Export(IEnumerable<ShareEntry> entries)
    {
        var connections = new XElement("Connections");
        foreach (var e in entries)
        {
            if (e.Kind is not ("folder" or "rdp" or "ssh")) continue;
            var c = new XElement("Connection");
            if (e.Kind == "folder")
            {
                c.Add(new XElement("ConnectionType", "Group"));
                c.Add(new XElement("Group", string.Join("\\", e.Path.Append(e.Name))));
                c.Add(new XElement("ID", Guid.NewGuid().ToString()));
                c.Add(new XElement("Name", e.Name));
            }
            else if (e.Kind == "rdp")
            {
                c.Add(new XElement("ConnectionType", "RDPConfigured"));
                c.Add(new XElement("Group", string.Join("\\", e.Path)));
                c.Add(new XElement("ID", Guid.NewGuid().ToString()));
                c.Add(new XElement("Name", e.Name));
                c.Add(new XElement("Url", e.Port is { } p && p != 3389 ? $"{e.Host}:{p}" : e.Host ?? ""));
                var rdp = new XElement("RDP");
                if (e.Domain is { Length: > 0 }) rdp.Add(new XElement("Domain", e.Domain));
                if (e.Password is { } pw) rdp.Add(new XElement("SafePassword", RdmPassword.Encode(pw, "rdp")));
                rdp.Add(new XElement("UserName", e.Username ?? ""));
                c.Add(rdp);
            }
            else
            {
                c.Add(new XElement("ConnectionType", "SSHShell"));
                c.Add(new XElement("Group", string.Join("\\", e.Path)));
                c.Add(new XElement("ID", Guid.NewGuid().ToString()));
                c.Add(new XElement("Name", e.Name));
                var term = new XElement("Terminal");
                term.Add(new XElement("Host", e.Host ?? ""));
                if (e.Port is { } p && p != 22) term.Add(new XElement("Port", p));
                if (e.Password is { } pw) term.Add(new XElement("SafePassword", RdmPassword.Encode(pw, "ssh")));
                term.Add(new XElement("Username", e.Username ?? ""));
                c.Add(term);
            }
            connections.Add(c);
        }
        var doc = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("RDMExport", connections, new XElement("DatabaseID", Guid.NewGuid().ToString()), new XElement("Version", "2")));
        var sb = new StringBuilder();
        using (var w = XmlWriter.Create(new Utf8StringWriter(sb), new XmlWriterSettings { Indent = true, IndentChars = "  " }))
            doc.Save(w);
        return sb.ToString();
    }

    private sealed class Utf8StringWriter(StringBuilder sb) : StringWriter(sb)
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }
}
