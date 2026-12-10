namespace Orkestro.Views;

/// <summary>
/// "Connect as…" (owner, 0.45): a tab that signs in with what is typed for it, never with the saved sign-in.
/// Its window asks once, with the user name and password empty (Remote Desktop's domain only from its own
/// field); Reconnect, copying the sign-in, Open SFTP and Open in terminal then use what was typed. Kept in
/// memory only, for as long as the tab is open.
/// </summary>
public sealed class TypedSignIn
{
    public string User { get; private set; } = "";

    public string Domain { get; private set; } = "";

    public string Password { get; private set; } = "";

    /// <summary>False until the window is answered.</summary>
    public bool IsTyped { get; private set; }

    public void Set(string user, string domain, string password)
    {
        User = user;
        Domain = domain;
        Password = password;
        IsTyped = true;
    }

    /// <summary>The same sign-in for another tab of the same server (its own copy).</summary>
    public TypedSignIn Copy()
    {
        var copy = new TypedSignIn();
        if (IsTyped) copy.Set(User, Domain, Password);
        return copy;
    }
}
