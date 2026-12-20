using System.Text.Json.Nodes;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Model;

public enum NodeKind
{
    Folder,
    Rdp,
    Ssh,
    Ftp,
}

/// <summary>
/// A folder or connection: a view over its JSON object in the file (src/shared/model.ts in
/// Orkestro Classic). Setting a property writes the JSON; other fields stay as they are.
/// </summary>
public sealed class Node(JsonObject json)
{
    public JsonObject Json { get; } = json;

    public string Id
    {
        get => Core.Json.Str(Json, "id") ?? "";
        set => Json["id"] = value;
    }

    public string KindText => Core.Json.Str(Json, "kind") ?? "";

    public NodeKind? Kind => KindText switch
    {
        "folder" => NodeKind.Folder,
        "rdp" => NodeKind.Rdp,
        "ssh" => NodeKind.Ssh,
        "ftp" => NodeKind.Ftp,
        _ => null,
    };

    public bool IsFolder => Kind == NodeKind.Folder;

    public bool IsConnection => Kind is NodeKind.Rdp or NodeKind.Ssh or NodeKind.Ftp;

    public string Name
    {
        get => Core.Json.Str(Json, "name") ?? "";
        set => Json["name"] = value;
    }

    public string? ParentId
    {
        get => Core.Json.Str(Json, "parentId");
        set => Json["parentId"] = value;
    }

    public double Order
    {
        get => Core.Json.Num(Json, "order") ?? 0;
        set => Json["order"] = Core.Json.Number(value);
    }

    public string Host
    {
        get => Core.Json.Str(Json, "host") ?? "";
        set => Json["host"] = value;
    }

    public int Port
    {
        get => Core.Json.Int(Json, "port", DefaultPort);
        set => Json["port"] = value;
    }

    /// <summary>
    /// "Copy Address" in the tree's menu (1.15, as in Orkestro X 1.1): the address alone while the port is
    /// the usual one of this kind of connection, else "address:port"; an IPv6 address with a port goes in
    /// brackets ("[2001:db8::5]:3390"), or the port could not be told from it.
    /// </summary>
    public string AddressToCopy
    {
        get
        {
            var address = Host.Trim();
            if (address.Length == 0 || IsFolder || Port == DefaultPort) return address;
            var bracketed = address.Contains(':') && !address.StartsWith('[');
            return (bracketed ? $"[{address}]" : address) + ":" + Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public int DefaultPort => Kind switch
    {
        NodeKind.Rdp => 3389,
        NodeKind.Ssh => 22,
        NodeKind.Ftp => Core.Json.Str(Json, "encryption") switch
        {
            "sftp" => 22,
            "implicit" => 990,
            _ => 21,
        },
        _ => 0,
    };

    public string Username
    {
        get => Core.Json.Str(Json, "username") ?? "";
        set => Json["username"] = value;
    }

    public string Domain
    {
        get => Core.Json.Str(Json, "domain") ?? "";
        set => Json["domain"] = value;
    }

    public Secret? Password
    {
        get => Secret.FromJson(Json["password"]);
        set => Json["password"] = value?.ToJson();
    }

    public bool Collapsed
    {
        get => Core.Json.Bool(Json, "collapsed", false);
        set
        {
            if (value) Json["collapsed"] = true;
            else Json.Remove("collapsed");
        }
    }

    /// <summary>A text field, or null when it isn't there.</summary>
    public string? Get(string key) => Core.Json.Str(Json, key);

    /// <summary>Set a text field, or remove it for null (an override back to "default").</summary>
    public void Set(string key, string? value)
    {
        if (value is null) Json.Remove(key);
        else Json[key] = value;
    }

    public bool? GetBool(string key) => Core.Json.Bool(Json, key);

    public void SetBool(string key, bool? value)
    {
        if (value is null) Json.Remove(key);
        else Json[key] = value.Value;
    }

    public int? GetInt(string key) => Core.Json.Num(Json, key) is { } d ? (int)Math.Round(d) : null;

    public void SetInt(string key, int? value)
    {
        if (value is null) Json.Remove(key);
        else Json[key] = value.Value;
    }

    public static Node NewFolder(string name, string? parentId, double order) => new(new JsonObject
    {
        ["id"] = Tree.NewId(),
        ["kind"] = "folder",
        ["name"] = name,
        ["parentId"] = parentId,
        ["order"] = Core.Json.Number(order),
    });

    public static Node NewConnection(NodeKind kind, string name, string? parentId, double order)
    {
        var o = new JsonObject
        {
            ["id"] = Tree.NewId(),
            ["kind"] = kind switch
            {
                NodeKind.Rdp => "rdp",
                NodeKind.Ssh => "ssh",
                NodeKind.Ftp => "ftp",
                _ => throw new ArgumentException("not a connection kind", nameof(kind)),
            },
            ["name"] = name,
            ["parentId"] = parentId,
            ["order"] = Core.Json.Number(order),
            ["host"] = "",
            ["port"] = kind switch { NodeKind.Rdp => 3389, NodeKind.Ssh => 22, _ => 21 },
            ["username"] = "",
        };
        if (kind == NodeKind.Rdp) o["domain"] = "";
        o["password"] = null;
        if (kind == NodeKind.Ftp) o["encryption"] = "explicit";
        return new Node(o);
    }

    public override string ToString() => $"{KindText} {Name}";
}
