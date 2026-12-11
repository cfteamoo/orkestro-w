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
