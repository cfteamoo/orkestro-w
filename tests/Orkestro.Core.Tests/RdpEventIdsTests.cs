using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Orkestro.Core.Tests;

/// <summary>
/// The numbers (DISPIDs) of the Remote Desktop control's events that Orkestro.Rdp listens to, read from the
/// type library of Windows' own mstscax.dll: the event sink declares them by number, so they are checked on
/// a real Windows (the CI runner) rather than taken from memory.
/// </summary>
public class RdpEventIdsTests
{
    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern ITypeLib LoadTypeLibEx(string file, int regKind);

    private static Dictionary<string, int> EventIds()
    {
        var lib = LoadTypeLibEx(Path.Combine(Environment.SystemDirectory, "mstscax.dll"), 2); // REGKIND_NONE
        var events = new Guid("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6"); // IMsTscAxEvents
        lib.GetTypeInfoOfGuid(ref events, out var info);
        info.GetTypeAttr(out var attrPtr);
        var attr = Marshal.PtrToStructure<TYPEATTR>(attrPtr);
        info.ReleaseTypeAttr(attrPtr);
        var ids = new Dictionary<string, int>();
        for (var i = 0; i < attr.cFuncs; i++)
        {
            info.GetFuncDesc(i, out var descPtr);
            var desc = Marshal.PtrToStructure<FUNCDESC>(descPtr);
            info.GetDocumentation(desc.memid, out var name, out _, out _, out _);
            ids[name] = desc.memid;
            info.ReleaseFuncDesc(descPtr);
        }
        return ids;
    }

    [Fact]
    public void The_event_numbers_are_those_of_windows_own_control()
    {
        if (!OperatingSystem.IsWindows()) return;
        var ids = EventIds();
        var all = string.Join(", ", ids.OrderBy(p => p.Value).Select(p => $"{p.Key}={p.Value}"));
        var expected = new Dictionary<string, int>
        {
            ["OnConnecting"] = 1,
            ["OnConnected"] = 2,
            ["OnLoginComplete"] = 3,
            ["OnDisconnected"] = 4,
            ["OnAutoReconnecting"] = 17,
            ["OnAutoReconnected"] = 33,
        };
        foreach (var (name, id) in expected)
            Assert.True(ids.TryGetValue(name, out var real) && real == id, $"{name}: expected {id}; the control has {all}");
    }
}

public class RdpEndTests
{
    [Fact]
    public void Usual_reasons_get_a_sentence_of_this_app()
    {
        Assert.Equal(new Orkestro.Core.Net.RdpEnd(Orkestro.Core.Net.RdpEndKind.Ended, "RdpEnd_OtherConnection", false), Orkestro.Core.Net.RdpEnds.Describe(3, 5, true));
        Assert.Equal("RdpEnd_AdminDisconnected", Orkestro.Core.Net.RdpEnds.Describe(3, 1, true).Key);
        Assert.Equal("RdpEnd_LoggedOff", Orkestro.Core.Net.RdpEnds.Describe(3, 2, true).Key);
        Assert.Equal("RdpEnd_Idle", Orkestro.Core.Net.RdpEnds.Describe(3, 3, true).Key);
        Assert.Equal("RdpEnd_NotReachable", Orkestro.Core.Net.RdpEnds.Describe(516, 0, false).Key);
        Assert.Equal(Orkestro.Core.Net.RdpEndKind.Failed, Orkestro.Core.Net.RdpEnds.Describe(260, 0, false).Kind);
    }

    [Fact]
    public void Only_a_session_nobody_ended_is_brought_back()
    {
        Assert.True(Orkestro.Core.Net.RdpEnds.IsDropped(264, 0));
        Assert.True(Orkestro.Core.Net.RdpEnds.IsDropped(2308, 0));
        Assert.False(Orkestro.Core.Net.RdpEnds.IsDropped(1, 0)); // closed here
        Assert.False(Orkestro.Core.Net.RdpEnds.IsDropped(2, 11)); // the user, on the server
        Assert.False(Orkestro.Core.Net.RdpEnds.IsDropped(3, 5)); // another connection
        Assert.False(Orkestro.Core.Net.RdpEnds.IsDropped(2055, 0)); // the password
    }

    [Fact]
    public void A_wrong_password_offers_to_type_it()
    {
        var end = Orkestro.Core.Net.RdpEnds.Describe(2055, 0, false);
        Assert.Equal(Orkestro.Core.Net.RdpEndKind.WrongPassword, end.Kind);
        Assert.Equal("RdpEnd_WrongPassword", end.Key);
    }

    [Fact]
    public void The_users_own_sign_out_says_nothing_and_rare_reasons_keep_windows_text()
    {
        Assert.Equal(new Orkestro.Core.Net.RdpEnd(Orkestro.Core.Net.RdpEndKind.Ended, null, false), Orkestro.Core.Net.RdpEnds.Describe(3, 12, true));
        Assert.Equal(new Orkestro.Core.Net.RdpEnd(Orkestro.Core.Net.RdpEndKind.Ended, null, false), Orkestro.Core.Net.RdpEnds.Describe(2, 11, true));
        Assert.Equal(new Orkestro.Core.Net.RdpEnd(Orkestro.Core.Net.RdpEndKind.Failed, null, true), Orkestro.Core.Net.RdpEnds.Describe(1800, 0, false));
        Assert.Equal(new Orkestro.Core.Net.RdpEnd(Orkestro.Core.Net.RdpEndKind.Ended, null, true), Orkestro.Core.Net.RdpEnds.Describe(1800, 0, true));
    }

    [Fact]
    public void The_list_of_causes_keeps_one_cause_per_line()
    {
        foreach (var language in Orkestro.Core.Localization.Strings.Languages)
        {
            var lines = Orkestro.Core.Localization.Strings.Table(language)["RdpEnd_NotReachable"].Split('\n');
            Assert.Contains(lines, l => l.StartsWith("1) "));
            Assert.Contains(lines, l => l.StartsWith("2) "));
            Assert.Contains(lines, l => l.StartsWith("3) "));
        }
    }
}
