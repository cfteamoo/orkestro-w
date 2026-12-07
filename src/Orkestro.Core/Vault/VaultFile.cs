using System.Text.Json;
using System.Text.Json.Nodes;
using Orkestro.Core.Model;

namespace Orkestro.Core.Vault;

/// <summary>Why a file can't be read; <see cref="Key"/> names the interface string.</summary>
public sealed class VaultFormatException(string key, params object[] args) : Exception(key)
{
    public string Key { get; } = key;
    public object[] Args { get; } = args;
}

/// <summary>
/// The connections file (Connections.orkestro), as Orkestro Classic writes it:
/// <c>{ app: "orkestro", schema: 2, kdf, sentinel, nodes, settings, trust }</c>.
/// The whole JSON tree is kept, so fields this app doesn't use are written back unchanged.
/// </summary>
public sealed class VaultFile
{
    public const int SchemaVersion = 2;

    private VaultFile(JsonObject root) => Root = root;

    public JsonObject Root { get; }

    public KdfParams? Kdf
    {
        get => KdfParams.FromJson(Root["kdf"]);
        set => Root["kdf"] = value?.ToJson();
    }

    public Secret Sentinel
    {
        get => Secret.FromJson(Root["sentinel"]) ?? throw new VaultFormatException("Vault_Damaged");
        set => Root["sentinel"] = value.ToJson();
    }

    /// <summary>Remembered server certificates and keys (encrypted JSON list), or null.</summary>
    public Secret? Trust
    {
        get => Secret.FromJson(Root["trust"]);
        set => Root["trust"] = value?.ToJson();
    }

    public JsonArray NodesJson => (JsonArray)Root["nodes"]!;

    public AppSettings Settings => new((JsonObject)Root["settings"]!);

    /// <summary>The tree's nodes, in file order. Changing a node changes the file.</summary>
    public List<Node> Nodes => NodesJson.OfType<JsonObject>().Select(o => new Node(o)).ToList();

    public Node? Find(string id) => Nodes.FirstOrDefault(n => n.Id == id);

    public void AddNode(Node node) => NodesJson.Add(node.Json);

    /// <summary>Remove these nodes (and nothing else).</summary>
    public void RemoveNodes(IReadOnlySet<string> ids)
    {
        for (var i = NodesJson.Count - 1; i >= 0; i--)
        {
            if (NodesJson[i] is JsonObject o && Json.Str(o, "id") is { } id && ids.Contains(id)) NodesJson.RemoveAt(i);
        }
    }

    public static VaultFile CreateNew(byte[] key)
    {
        var root = new JsonObject
        {
            ["app"] = "orkestro",
            ["schema"] = SchemaVersion,
            ["kdf"] = null,
            ["sentinel"] = VaultCrypto.MakeSentinel(key).ToJson(),
            ["nodes"] = new JsonArray(),
            ["settings"] = new JsonObject(),
            ["trust"] = null,
        };
        return new VaultFile(root);
    }

    public static VaultFile Parse(string text)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            throw new VaultFormatException("Vault_DamagedJson");
        }
        if (node is not JsonObject root) throw new VaultFormatException("Vault_Damaged");
        if (Json.Str(root, "app") != "orkestro") throw new VaultFormatException("Vault_NotOrkestro");
        if (Json.Num(root, "schema") is not { } schema) throw new VaultFormatException("Vault_Damaged");
        if (schema > SchemaVersion) throw new VaultFormatException("Vault_NewerSchema", (int)schema);
        if (Secret.FromJson(root["sentinel"]) is null) throw new VaultFormatException("Vault_Damaged");
        if (root["nodes"] is not JsonArray) root["nodes"] = new JsonArray();
        if (root["settings"] is not JsonObject) root["settings"] = new JsonObject();
        if (!root.ContainsKey("kdf")) root["kdf"] = null;
        if (!root.ContainsKey("trust")) root["trust"] = null;
        root["schema"] = SchemaVersion;
        return new VaultFile(root);
    }

    /// <summary>The interface language saved in a file, read before it is unlocked (settings are not encrypted).</summary>
    public static string? TryReadLanguage(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return Parse(File.ReadAllText(path)).Settings.Language;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The settings of a file, read before it is unlocked (they are not encrypted), or null.</summary>
    public static AppSettings? TryReadSettings(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return Parse(File.ReadAllText(path)).Settings;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public string Serialize() => Json.Write(Root);

    public VaultFile Clone() => new((JsonObject)Root.DeepClone());
}
