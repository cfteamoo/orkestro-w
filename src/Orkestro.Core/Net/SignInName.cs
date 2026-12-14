namespace Orkestro.Core.Net;

/// <summary>
/// The user name and domain a Remote Desktop sign-in sends to Windows. A domain written in the
/// user name wins over the Domain box, as in Orkestro Classic: "DOMAIN\user" is sent as the user
/// "user" of the domain "DOMAIN", so ".\user" (an account of the server itself) is the user "user"
/// of the domain "." — Windows does not take ".\user" whole, nor the name with the domain given
/// twice (owner, 1.8). "user@domain" names its domain itself: sent without the Domain box.
/// </summary>
public static class SignInName
{
    public static (string User, string Domain) ForRdp(string? user, string? domain)
    {
        var name = (user ?? "").Trim();
        var i = name.IndexOf('\\');
        if (i >= 0) return (name[(i + 1)..], name[..i]);
        if (name.Contains('@')) return (name, "");
        return (name, (domain ?? "").Trim());
    }

    /// <summary>Whether the user name already names its domain ("DOMAIN\user", "user@domain").</summary>
    public static bool HasDomain(string? user) => (user ?? "").Contains('\\') || (user ?? "").Contains('@');
}
