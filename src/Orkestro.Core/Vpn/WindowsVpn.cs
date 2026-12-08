using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace Orkestro.Core.Vpn;

public enum VpnState
{
    Disconnected,
    Connecting,
    Connected,
}

public sealed record VpnInfo(string Name, VpnState State);

/// <summary>
/// The VPN connections of Windows (Settings → Network → VPN), straight from Windows' own
/// functions (RAS), as Orkestro Classic's helper orkestro-classic-vpn.exe does it: the list with
/// states, connecting with the sign-in Windows keeps for the entry (the password never comes back
/// as text), disconnecting, and which network interface the route to a server goes through.
/// The structures are those of ras.h, which packs them to 4 bytes (#include &lt;pshpack4.h&gt;): with
/// the usual 8-byte packing RASCONNW came out 4 bytes longer and Windows refused it (error 632).
/// </summary>
public static class WindowsVpn
{
    /// <summary>Where notes for the log go (the app sets it).</summary>
    public static Action<string>? Trace { get; set; }

    private const int ErrorInvalidSize = 632;

    private const int MaxEntryName = 256;
    private const int MaxDeviceType = 16;
    private const int MaxDeviceName = 128;
    private const int MaxPhoneNumber = 128;
    private const int MaxPath = 260;
    private const int UserNameLength = 256;
    private const int PasswordLength = 256;
    private const int DomainLength = 15;
    private const int ErrorBufferTooSmall = 603;
    private const int ErrorInvalidHandle = 6;
    private const int ConnectedState = 0x2000;
    private const int DisconnectedState = 0x2001;

    public enum DialResult
    {
        Ok,
        NoPassword,
        Error,
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct RasEntryName
    {
        public int dwSize;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxEntryName + 1)] public string szEntryName;
        public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath + 1)] public string szPhonebookPath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct RasConn
    {
        public int dwSize;
        public IntPtr hrasconn;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxEntryName + 1)] public string szEntryName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxDeviceType + 1)] public string szDeviceType;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxDeviceName + 1)] public string szDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string szPhonebook;
        public int dwSubEntry;
        public Guid guidEntry;
        public int dwFlags;
        public int luidLow;
        public int luidHigh;
        public Guid guidCorrelationId;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct RasConnStatus
    {
        public int dwSize;
        public int rasconnstate;
        public int dwError;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxDeviceType + 1)] public string szDeviceType;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxDeviceName + 1)] public string szDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPhoneNumber + 1)] public string szPhoneNumber;
        // RASTUNNELENDPOINT ×2: a DWORD type (it keeps the native 4-byte alignment) and 16 bytes of address.
        public int localType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] localAddress;
        public int remoteType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] remoteAddress;
        public int rasconnsubstate;
    }

    /// <summary>RASDIALPARAMSW as of Windows 7 (Windows takes the older sizes too).</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct RasDialParams
    {
        public int dwSize;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxEntryName + 1)] public string szEntryName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPhoneNumber + 1)] public string szPhoneNumber;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPhoneNumber + 1)] public string szCallbackNumber;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = UserNameLength + 1)] public string szUserName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PasswordLength + 1)] public string szPassword;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = DomainLength + 1)] public string szDomain;
        public int dwSubEntry;
        public UIntPtr dwCallbackId;
        public int dwIfIndex;
    }

    [DllImport("rasapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RasEnumEntriesW(IntPtr reserved, string? phonebook, IntPtr entries, ref int size, out int count);

    [DllImport("rasapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RasEnumConnectionsW(IntPtr conns, ref int size, out int count);

    [DllImport("rasapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RasGetConnectStatusW(IntPtr conn, ref RasConnStatus status);

    [DllImport("rasapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RasGetEntryDialParamsW(string? phonebook, ref RasDialParams p, [MarshalAs(UnmanagedType.Bool)] out bool passwordSaved);

    [DllImport("rasapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RasDialW(IntPtr extensions, string? phonebook, ref RasDialParams p, int notifierType, IntPtr notifier, out IntPtr conn);

    [DllImport("rasapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RasHangUpW(IntPtr conn);

    [DllImport("rasapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RasGetErrorStringW(int error, StringBuilder text, int size);

    /// <summary>The VPN entries of the phonebooks of the user and of all users, with their states.</summary>
    public static List<VpnInfo> List()
    {
        var result = new List<VpnInfo>();
        try
        {
            var conns = Connections();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var types = PhonebookTypes();
            foreach (var name in EntryNames())
            {
                if (!seen.Add(name)) continue;
                // VPN entries only: a phonebook says Type=2 for a VPN (dial-up and broadband have others).
                if (types.TryGetValue(name, out var type) && type != 2) continue;
                result.Add(new VpnInfo(name, StateOf(name, conns)));
            }
            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        }
        catch (Exception e)
        {
            Trace?.Invoke($"list: {e.Message}");
        }
        return result;
    }

    public static VpnState State(string name) => StateOf(name, Connections());

    /// <summary>
    /// Connect with the sign-in Windows keeps for the entry (only Windows' own dialog would use it
    /// otherwise: "rasdial name" gets error 691 for a VPN made in Settings). Waits until it is up or
    /// failed. NoPassword: no sign-in saved — Windows' own dialog has to ask for it.
    /// </summary>
    public static (DialResult Result, int Code) Dial(string name)
    {
        foreach (var book in Phonebooks())
        {
            var p = new RasDialParams { dwSize = Marshal.SizeOf<RasDialParams>(), szEntryName = name };
            var r = RasGetEntryDialParamsW(book, ref p, out var saved);
            if (r != 0) continue;
            if (!saved || string.IsNullOrEmpty(p.szUserName)) return (DialResult.NoPassword, 0);
            r = RasDialW(IntPtr.Zero, book, ref p, 0, IntPtr.Zero, out var conn);
            p.szPassword = "";
            if (r != 0)
            {
                if (conn != IntPtr.Zero) RasHangUpW(conn);
                return (DialResult.Error, r);
            }
            return (DialResult.Ok, 0);
        }
        return (DialResult.Error, 623); // ERROR_CANNOT_FIND_PHONEBOOK_ENTRY
    }

    /// <summary>Windows' own dialog for the entry (asks for the sign-in and connects); null if it did not start.</summary>
    public static System.Diagnostics.Process? OpenDialog(string name)
    {
        try
        {
            return System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("rasphone.exe")
            {
                ArgumentList = { "-d", name },
                UseShellExecute = false,
            });
        }
        catch (Exception e)
        {
            Trace?.Invoke($"rasphone: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Does the computer have a network: a route out (a default route), as Orkestro X asks macOS.
    /// Wi-Fi off, cable out, no address: there is none. A network whose way to the internet is
    /// down still counts as one. No packet is sent.
    /// </summary>
    public static bool Online()
    {
        foreach (var address in new[] { IPAddress.Parse("192.0.2.1"), IPAddress.Parse("2001:db8::1") })
        {
            try
            {
                using var socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect(new IPEndPoint(address, 9)); // only the route is chosen
                if (socket.LocalEndPoint is IPEndPoint local && !IPAddress.IsLoopback(local.Address) && !local.Address.Equals(IPAddress.Any)) return true;
            }
            catch (SocketException)
            {
                // no route for this kind of address
            }
        }
        return false;
    }

    /// <summary>
    /// Disconnect and make sure Windows has let the connection go: asked again (three times at
    /// most) while it is still there after 3 seconds — a connection can be held more than once.
    /// False: still connected.
    /// </summary>
    public static bool HangUp(string name)
    {
        var allGone = true;
        foreach (var c in Connections().Where(c => string.Equals(c.szEntryName, name, StringComparison.OrdinalIgnoreCase)))
        {
            var gone = false;
            for (var round = 1; round <= 3 && !gone; round++)
            {
                var r = RasHangUpW(c.hrasconn);
                Trace?.Invoke($"hang up ({r})");
                for (var i = 0; i < 30 && !gone; i++)
                {
                    var st = NewStatus();
                    if (RasGetConnectStatusW(c.hrasconn, ref st) == ErrorInvalidHandle) gone = true;
                    else Thread.Sleep(100);
                }
            }
            Trace?.Invoke(gone ? "hang up: gone" : "hang up: still connected after three tries");
            allGone &= gone;
        }
        return allGone;
    }

    public static string ErrorText(int code)
    {
        var sb = new StringBuilder(512);
        return RasGetErrorStringW(code, sb, sb.Capacity) == 0 ? sb.ToString() : "";
    }

    /// <summary>The name of the network interface the route to an address goes through (a VPN's interface has its name).</summary>
    public static string? RouteInterface(IPAddress address)
    {
        try
        {
            using var socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(new IPEndPoint(address, 9)); // no packet is sent: only the route is chosen
            if (socket.LocalEndPoint is not IPEndPoint local) return null;
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.GetIPProperties().UnicastAddresses.Any(u => u.Address.Equals(local.Address))) return ni.Name;
            }
        }
        catch (Exception)
        {
            // no route
        }
        return null;
    }

    // ---- inside ----

    private static RasConnStatus NewStatus() => new()
    {
        dwSize = Marshal.SizeOf<RasConnStatus>(),
        localAddress = new byte[16],
        remoteAddress = new byte[16],
    };

    private static VpnState StateOf(string name, List<RasConn> conns)
    {
        foreach (var c in conns)
        {
            if (!string.Equals(c.szEntryName, name, StringComparison.OrdinalIgnoreCase)) continue;
            var st = NewStatus();
            var r = RasGetConnectStatusW(c.hrasconn, ref st);
            if (r != 0)
            {
                // A size this Windows does not know: a listed connection counts as up.
                return r == ErrorInvalidSize ? VpnState.Connected : VpnState.Connecting;
            }
            return st.rasconnstate switch
            {
                ConnectedState => VpnState.Connected,
                DisconnectedState => VpnState.Disconnected,
                _ => VpnState.Connecting,
            };
        }
        return VpnState.Disconnected;
    }

    private static List<string> EntryNames()
    {
        var names = new List<string>();
        var item = Marshal.SizeOf<RasEntryName>();
        var size = item;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.WriteInt32(buffer, item);
            var r = RasEnumEntriesW(IntPtr.Zero, null, buffer, ref size, out var count);
            if (r == ErrorBufferTooSmall)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = Marshal.AllocHGlobal(size);
                Marshal.WriteInt32(buffer, item);
                r = RasEnumEntriesW(IntPtr.Zero, null, buffer, ref size, out count);
            }
            if (r != 0) return names; // no phonebook yet: no VPN
            for (var i = 0; i < count; i++)
            {
                var e = Marshal.PtrToStructure<RasEntryName>(buffer + i * item);
                if (!string.IsNullOrEmpty(e.szEntryName)) names.Add(e.szEntryName);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return names;
    }

    private static int _lastConnectionsError;

    /// <summary>
    /// For the tests on Windows: what Windows answers to the calls that check a structure's size
    /// (632 = wrong size). <paramref name="connectionSize"/>: a size to try instead of ours.
    /// </summary>
    public static (int Connections, int Entries, int DialParams) Probe(int? connectionSize = null)
    {
        var item = Marshal.SizeOf<RasConn>();
        var size = connectionSize ?? item;
        var buffer = Marshal.AllocHGlobal(Math.Max(size, item) + 16);
        int connections;
        try
        {
            Marshal.WriteInt32(buffer, size);
            connections = RasEnumConnectionsW(buffer, ref size, out _);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        var entry = Marshal.SizeOf<RasEntryName>();
        var esize = entry;
        var ebuffer = Marshal.AllocHGlobal(entry);
        int entries;
        try
        {
            Marshal.WriteInt32(ebuffer, entry);
            entries = RasEnumEntriesW(IntPtr.Zero, null, ebuffer, ref esize, out _);
        }
        finally
        {
            Marshal.FreeHGlobal(ebuffer);
        }
        var p = new RasDialParams { dwSize = Marshal.SizeOf<RasDialParams>(), szEntryName = "Orkestro test (no such entry)" };
        var dial = RasGetEntryDialParamsW(null, ref p, out _);
        return (connections, entries, dial);
    }

    /// <summary>Sizes of the structures as this program passes them (ras.h on 64-bit Windows: 1388, 1048, 2112, 608).</summary>
    public static (int Conn, int EntryName, int DialParams, int Status) Sizes =>
        (Marshal.SizeOf<RasConn>(), Marshal.SizeOf<RasEntryName>(), Marshal.SizeOf<RasDialParams>(), Marshal.SizeOf<RasConnStatus>());

    private static List<RasConn> Connections()
    {
        var list = new List<RasConn>();
        var item = Marshal.SizeOf<RasConn>();
        var size = item;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.WriteInt32(buffer, item);
            var r = RasEnumConnectionsW(buffer, ref size, out var count);
            if (r == ErrorBufferTooSmall)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = Marshal.AllocHGlobal(size);
                Marshal.WriteInt32(buffer, item);
                r = RasEnumConnectionsW(buffer, ref size, out count);
            }
            if (r != 0)
            {
                if (r != _lastConnectionsError) Trace?.Invoke($"connections ({r})");
                _lastConnectionsError = r;
                return list;
            }
            for (var i = 0; i < count; i++) list.Add(Marshal.PtrToStructure<RasConn>(buffer + i * item));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return list;
    }

    /// <summary>The phonebooks to look in: Windows' default, then the user's and the all-users files.</summary>
    private static IEnumerable<string?> Phonebooks()
    {
        yield return null;
        foreach (var path in PhonebookFiles()) yield return path;
    }

    private static IEnumerable<string> PhonebookFiles()
    {
        foreach (var root in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData })
        {
            var path = Path.Combine(Environment.GetFolderPath(root), "Microsoft", "Network", "Connections", "Pbk", "rasphone.pbk");
            if (File.Exists(path)) yield return path;
        }
    }

    /// <summary>"Type=" of every entry of the phonebook files ([name] sections).</summary>
    private static Dictionary<string, int> PhonebookTypes()
    {
        var types = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in PhonebookFiles())
        {
            try
            {
                string? section = null;
                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw.Trim();
                    if (line.StartsWith('[') && line.EndsWith(']')) section = line[1..^1];
                    else if (section is not null && line.StartsWith("Type=", StringComparison.OrdinalIgnoreCase) && int.TryParse(line[5..], out var t)) types.TryAdd(section, t);
                }
            }
            catch (Exception)
            {
                // unreadable: every entry counts as a VPN
            }
        }
        return types;
    }
}
