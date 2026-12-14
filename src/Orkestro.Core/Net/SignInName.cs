namespace Orkestro.Core.Net;

/// <summary>
/// The user name and domain a Remote Desktop sign-in sends to Windows. A domain written in the
/// user name wins over the Domain box, as in Orkestro Classic: "DOMAIN\user" is sent as the user
/// "user" of the domain "DOMAIN", so ".\user" (an account of the server itself) is the user "user"
/// of the domain "." — Windows does not take ".\user" whole, nor the name with the domain given
/// twice (owner, 1.8). "user@domain" names its domain itself: sent without the Domain box.
/// A "\" at the end of the Domain box is the separator, not part of the domain: ".\" is ".",
/// "CORP\" is "CORP" (1.10; RDCMan files have ".\" there).
/// </summary>
public static class SignInName
{
    public static (string User, string Domain) ForRdp(string? user, string? domain)
    {
        var name = (user ?? "").Trim();
        var i = name.IndexOf('\\');
        if (i >= 0) return (name[(i + 1)..], name[..i]);
        if (name.Contains('@')) return (name, "");
        return (name, Domain(domain));
    }

    /// <summary>The Domain box as Windows takes it: without spaces and without a "\" at its end.</summary>
    public static string Domain(string? domain) => (domain ?? "").Trim().TrimEnd('\\').TrimEnd();

    /// <summary>"DOMAIN\user" for one line (mstsc's user name box): the user name with its domain, as <see cref="ForRdp"/> sends it.</summary>
    public static string Joined(string? user, string? domain)
    {
        var name = (user ?? "").Trim();
        if (HasDomain(name)) return name;
        var dom = Domain(domain);
        return dom.Length > 0 && name.Length > 0 ? $"{dom}\\{name}" : name;
    }

    /// <summary>Whether the user name already names its domain ("DOMAIN\user", "user@domain").</summary>
    public static bool HasDomain(string? user) => (user ?? "").Contains('\\') || (user ?? "").Contains('@');
}
