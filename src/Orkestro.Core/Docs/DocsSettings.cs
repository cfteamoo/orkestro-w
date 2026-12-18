using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orkestro.Core.Docs;

/// <summary>
/// Settings → General → Documentation, kept on this computer only (owner, 1.14): the folders are paths of
/// this computer, so they stay out of the connections file and a backup restored from another computer
/// doesn't bring its folders (as the backup folder, 0.43). The fields are named as in Orkestro X's
/// settings: docsEnabled, docsFolders, docsTypes. Fields this version doesn't know are kept.
/// </summary>
public sealed class DocsSettings
{
    private readonly JsonObject _json;

    public DocsSettings(JsonObject? json = null) => _json = json ?? new JsonObject();

    /// <summary>"Open server documentation": off out of the box.</summary>
    public bool Enabled
    {
        get => _json["docsEnabled"] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
        set => _json["docsEnabled"] = value;
    }

    /// <summary>The folders, full paths, in the order added.</summary>
    public IReadOnlyList<string> Folders
    {
        get => _json["docsFolders"] is JsonArray a
            ? a.Select(x => x is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().Where(s => s.Length > 0).ToList()
            : [];
        set => _json["docsFolders"] = new JsonArray(value.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
    }

    /// <summary>The file types as kept and shown, "txt, md" out of the box; empty: every text file.</summary>
    public string Types
    {
        get => _json["docsTypes"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : DocSearch.DefaultTypes;
        set => _json["docsTypes"] = DocSearch.FormatTypes(DocSearch.ParseTypes(value));
    }

    /// <summary>A folder at the end of the list, unless it is there already.</summary>
    public bool AddFolder(string path)
    {
        path = path.Trim();
        var folders = Folders.ToList();
        if (path.Length == 0 || folders.Any(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase))) return false;
        folders.Add(path);
        Folders = folders;
        return true;
    }

    public void RemoveFolder(string path) => Folders = Folders.Where(f => !string.Equals(f, path, StringComparison.Ordinal)).ToList();

    /// <summary>The settings in a file; none or unreadable: out of the box.</summary>
    public static DocsSettings Load(string file)
    {
        try
        {
            if (File.Exists(file) && JsonNode.Parse(File.ReadAllText(file)) is JsonObject o) return new DocsSettings(o);
        }
        catch (Exception)
        {
            // A damaged file: out of the box (it is written anew on the next change).
        }
        return new DocsSettings();
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + ".tmp";
        File.WriteAllText(temp, _json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, file, overwrite: true);
    }
}
