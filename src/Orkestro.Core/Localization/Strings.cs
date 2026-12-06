using System.Globalization;
using System.Reflection;
using System.Xml.Linq;

namespace Orkestro.Core.Localization;

/// <summary>
/// Interface strings: English (default) and Russian, from Strings\en-US and Strings\ru-RU
/// (.resw). No interface text lives in code. Plurals use keys with _one / _few / _many (Russian)
/// and _one / _other (English).
/// </summary>
public static class Strings
{
    public static readonly string[] Languages = ["en", "ru"];

    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new()
    {
        ["en"] = Load("Strings.en-US.resw"),
        ["ru"] = Load("Strings.ru-RU.resw"),
    };

    private static string _language = "en";

    /// <summary>"en" or "ru".</summary>
    public static string Language
    {
        get => _language;
        set => _language = value == "ru" ? "ru" : "en";
    }

    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Language == "ru" ? "ru-RU" : "en-US");

    public static IReadOnlyDictionary<string, string> Table(string language) => Tables[language];

    /// <summary>The string for this key; a missing one shows its key, so it is easy to notice.</summary>
    public static string Get(string key) =>
        Tables[Language].TryGetValue(key, out var s) ? s : Tables["en"].TryGetValue(key, out var en) ? en : key;

    public static string Format(string key, params object?[] args) => string.Format(Culture, Get(key), args);

    /// <summary>The plural form for n, with n put in place of {0}.</summary>
    public static string Plural(string key, long n)
    {
        var form = PluralForm(Language, n);
        var table = Tables[Language];
        var text = table.TryGetValue($"{key}_{form}", out var s) ? s
            : table.TryGetValue($"{key}_other", out var o) ? o
            : table.TryGetValue($"{key}_many", out var m) ? m
            : Get(key);
        return string.Format(Culture, text, n);
    }

    public static string PluralForm(string language, long n)
    {
        if (language != "ru") return n == 1 ? "one" : "other";
        var m10 = n % 10;
        var m100 = n % 100;
        if (m10 == 1 && m100 != 11) return "one";
        if (m10 is >= 2 and <= 4 && (m100 < 12 || m100 > 14)) return "few";
        return "many";
    }

    private static Dictionary<string, string> Load(string resource)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"missing resource {resource}");
        var doc = XDocument.Load(stream);
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var data in doc.Root!.Elements("data"))
        {
            var name = (string?)data.Attribute("name");
            var value = (string?)data.Element("value");
            if (name is not null && value is not null) table[name] = value;
        }
        return table;
    }
}
