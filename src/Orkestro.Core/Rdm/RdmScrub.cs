using System.Text.Json;
using System.Text.Json.Nodes;
using Orkestro.Core.Model;

namespace Orkestro.Core.Rdm;

/// <summary>
/// No Remote Desktop Manager passwords in a connections file (as Orkestro X 0.41). Orkestro Classic kept the
/// whole RDM record of an imported connection in its "foreign.rdm", RDM's own copy of the password included
/// (SafePassword, which anyone can read: RDM's key is built into RDM) and RDM's password history
/// (MetaInformation). Such a record keeps everything else: every field holding a password, a passphrase or a
/// private key goes, at any depth; an on/off setting with such a name ("AllowPasswordSaving") stays.
/// </summary>
public static class RdmScrub
{
    /// <summary>Take the passwords out of this RDM record (or a part of it). Returns whether anything went.</summary>
    public static bool Scrub(JsonNode? node)
    {
        var changed = false;
        switch (node)
        {
            case JsonObject o:
                foreach (var key in o.Select(p => p.Key).ToList())
                {
                    if (key == "MetaInformation" || (Secretive(key) && !IsFlag(o[key])))
                    {
                        o.Remove(key);
                        changed = true;
                    }
                    else if (Scrub(o[key]))
                    {
                        changed = true;
                    }
                }
                break;
            case JsonArray a:
                foreach (var item in a)
                {
                    if (Scrub(item)) changed = true;
                }
                break;
        }
        return changed;
    }

    /// <summary>The RDM record kept in a node's (or a shared entry's settings') "foreign.rdm", without its passwords.</summary>
    public static bool ScrubForeign(JsonObject node) =>
        node["foreign"] is JsonObject foreign && foreign["rdm"] is JsonObject rdm && Scrub(rdm);

    /// <summary>The same for every node. Returns whether anything went.</summary>
    public static bool ScrubNodes(IEnumerable<Node> nodes)
    {
        var changed = false;
        foreach (var n in nodes)
        {
            if (ScrubForeign(n.Json)) changed = true;
        }
        return changed;
    }

    /// <summary>
    /// The same for a connections file as text (a backup): the new text, or null when it has nothing to take
    /// out or is not a connections file. Nothing else in it changes.
    /// </summary>
    public static string? ScrubFileText(string text)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
        if (parsed is not JsonObject root || Json.Str(root, "app") != "orkestro" || root["nodes"] is not JsonArray nodes) return null;
        var changed = false;
        foreach (var n in nodes.OfType<JsonObject>())
        {
            if (ScrubForeign(n)) changed = true;
        }
        return changed ? Json.Write(root) : null;
    }

    private static bool Secretive(string key)
    {
        var name = key.ToLowerInvariant();
        return name.Contains("password") || name.Contains("passphrase") || name.Contains("privatekey");
    }

    /// <summary>true / false, as RDM writes its switches ("AllowPasswordSaving": "true").</summary>
    private static bool IsFlag(JsonNode? v) =>
        v is JsonValue j && (j.GetValueKind() is JsonValueKind.True or JsonValueKind.False
            || (j.TryGetValue<string>(out var s) && s.ToLowerInvariant() is "true" or "false"));
}
