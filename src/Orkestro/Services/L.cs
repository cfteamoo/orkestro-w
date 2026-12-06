using Orkestro.Core.Localization;

namespace Orkestro;

/// <summary>Interface strings (Orkestro.Core\Strings\*.resw), short to write.</summary>
public static class L
{
    public static string T(string key) => Strings.Get(key);

    public static string F(string key, params object?[] args) => Strings.Format(key, args);

    public static string P(string key, long n) => Strings.Plural(key, n);
}
