using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orkestro.Core;

/// <summary>
/// Small helpers over System.Text.Json.Nodes. The files are kept as JSON trees, so every field the
/// other Orkestro apps write survives a save here, even ones this app doesn't know.
/// </summary>
public static class Json
{
    /// <summary>Written like Orkestro Classic writes (JSON.stringify(x, null, 2)): two spaces, letters as they are.</summary>
    public static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static readonly JsonSerializerOptions CompactOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Write(JsonNode node) => node.ToJsonString(WriteOptions);

    public static string WriteCompact(JsonNode node) => node.ToJsonString(CompactOptions);

    public static string? Str(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static string Str(JsonObject o, string key, string fallback) => Str(o, key) ?? fallback;

    public static double? Num(JsonObject o, string key)
    {
        if (o[key] is not JsonValue v) return null;
        if (v.TryGetValue<double>(out var d)) return d;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<long>(out var l)) return l;
        return null;
    }

    public static int Int(JsonObject o, string key, int fallback)
    {
        var n = Num(o, key);
        return n is { } d && !double.IsNaN(d) ? (int)Math.Round(d) : fallback;
    }

    public static bool? Bool(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    public static bool Bool(JsonObject o, string key, bool fallback) => Bool(o, key) ?? fallback;

    /// <summary>A number written as an integer when it is one (JavaScript doesn't tell them apart).</summary>
    public static JsonNode Number(double d) =>
        d == Math.Floor(d) && Math.Abs(d) < 1e15 ? JsonValue.Create((long)d) : JsonValue.Create(d);
}
