namespace Orkestro.Core.Net;

/// <summary>A user name, its domain and its password.</summary>
public sealed record RdpSignIn(string User, string Domain, string Password)
{
    /// <summary>Never the password: a record would print it.</summary>
    public override string ToString() => nameof(RdpSignIn);
}

/// <summary>
/// The sign-in a Remote Desktop tab connects with: the connection's saved one as it is now, or one typed for this tab
/// (after a wrong password, or when none is saved), kept in memory. Until 1.15 the saved one was read once, when the
/// tab opened: a password changed in the connection did not count for "Reconnect" in an open tab.
/// </summary>
public sealed class TabSignIn
{
    private RdpSignIn? _saved;

    /// <summary>What to connect with; null: to be asked for.</summary>
    public RdpSignIn? Current { get; private set; }

    /// <summary>
    /// Before connecting: the connection's saved sign-in (null: no password saved). One that was changed counts again,
    /// also over one typed for this tab; unchanged, the typed one stays.
    /// </summary>
    public void Read(RdpSignIn? saved)
    {
        if (saved == _saved) return;
        if (saved is not null || Current == _saved) Current = saved;
        _saved = saved;
    }

    /// <summary>Has the saved sign-in been changed since it was read?</summary>
    public bool IsChanged(RdpSignIn? saved) => saved is not null && saved != _saved;

    /// <summary>Typed for this tab, over the saved one as it is now.</summary>
    public void Type(RdpSignIn typed, RdpSignIn? saved)
    {
        _saved = saved;
        Current = typed;
    }
}
