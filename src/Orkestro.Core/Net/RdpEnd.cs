namespace Orkestro.Core.Net;

/// <summary>How a Remote Desktop session ended (or did not start), as the tab says it.</summary>
public enum RdpEndKind
{
    /// <summary>"Session ended".</summary>
    Ended,

    /// <summary>"Could not connect".</summary>
    Failed,

    /// <summary>"Could not connect" with the wrong user name or password: the tab offers to type the password.</summary>
    WrongPassword,
}

/// <summary>
/// What the tab says under its title: a text of this app (Key, in English and Russian: Microsoft's own wording, word
/// for word, from Windows in each language — owner, 0.55; "another connection" in Russian as mstsc's own window has
/// it), Windows' own text (WindowsText: for the rarer reasons, in Windows' language), or nothing.
/// </summary>
public sealed record RdpEnd(RdpEndKind Kind, string? Key, bool WindowsText);

public static class RdpEnds
{
    /// <summary>
    /// The disconnect reason (OnDisconnected) and the extended one (ExtendedDisconnectReason). Windows' texts were
    /// read on the owner's computer (0.53): in Windows' language, none for a wrong password (2055), and for the
    /// user's own sign-out or disconnect an "internal error" or a list of possible causes: own sentences there.
    /// </summary>
    public static RdpEnd Describe(int reason, int extended, bool wasConnected)
    {
        switch (extended)
        {
            case 1: return new(RdpEndKind.Ended, "RdpEnd_AdminDisconnected", false); // exDiscReasonAPIInitiatedDisconnect
            case 2: return new(RdpEndKind.Ended, "RdpEnd_LoggedOff", false); // exDiscReasonAPIInitiatedLogoff
            case 3: return new(RdpEndKind.Ended, "RdpEnd_Idle", false); // exDiscReasonServerIdleTimeout
            case 5: return new(RdpEndKind.Ended, "RdpEnd_OtherConnection", false); // exDiscReasonReplacedByOtherConnection
            case 11 or 12: return new(RdpEndKind.Ended, null, false); // the user disconnected or signed out on the server
        }
        switch (reason)
        {
            case 1 or 2 or 3: return new(RdpEndKind.Ended, null, false); // closed here, by the user there, by the server
            case 2055: return new(RdpEndKind.WrongPassword, "RdpEnd_WrongPassword", false);
            case 2567: return new(RdpEndKind.Failed, "RdpEnd_NoSuchUser", false);
            case 260: return new(RdpEndKind.Failed, "RdpEnd_NotFound", false);
            case 516: return new(RdpEndKind.Failed, "RdpEnd_NotReachable", false);
            case 264: return new(RdpEndKind.Failed, "RdpEnd_Timeout", false);
        }
        return new(wasConnected ? RdpEndKind.Ended : RdpEndKind.Failed, null, true);
    }

    /// <summary>
    /// A session that was up and went without anyone ending it (the network, a VPN turned off): the tab brings it
    /// back. Not one closed here, by the user or the server, nor a sign-in refused.
    /// </summary>
    public static bool IsDropped(int reason, int extended) =>
        extended == 0 && reason is not (1 or 2 or 3 or 2055 or 2567);

    /// <summary>
    /// While a session is brought back: an answer after which no attempt follows (1.17). The server refused the
    /// sign-in (wrong password, no such user, the account disabled, restricted, locked out or expired, its password
    /// expired or to be changed, a wrong PIN): the same password again and again would lock the account. Or somebody
    /// ended the session on purpose: an administrator, the idle limit, a sign-in from another computer.
    /// </summary>
    public static bool IsFinal(int reason, int extended) =>
        extended is 1 or 2 or 3 or 5
        || reason is 2055 or 2567 or 2823 or 3079 or 3335 or 3591 or 3847 or 4615 or 7175;
}
