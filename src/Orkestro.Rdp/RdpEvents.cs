using System.Runtime.InteropServices;

namespace Orkestro.Rdp;

/// <summary>
/// The events of the Remote Desktop control (IMsTscAxEvents, a dispatch interface). Only the
/// events used here are listed: the control calls the others by number and they are ignored.
/// The numbers are checked against Windows' own mstscax.dll by a test (RdpEventIdsTests).
/// </summary>
[ComImport]
[Guid("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6")]
[InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
public interface IRdpEvents
{
    [DispId(1)]
    void OnConnecting();

    [DispId(2)]
    void OnConnected();

    [DispId(3)]
    void OnLoginComplete();

    [DispId(4)]
    void OnDisconnected(int discReason);

    /// <summary>The control is about to bring a dropped session back; pArcContinueStatus: 0 automatic, 1 stop, 2 manual.</summary>
    [DispId(17)]
    void OnAutoReconnecting(int disconnectReason, int attemptCount, ref int pArcContinueStatus);

    [DispId(33)]
    void OnAutoReconnected();
}

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class RdpEventSink(RdpClient owner) : IRdpEvents
{
    public void OnConnecting() => owner.RaiseConnecting();

    public void OnConnected() => owner.RaiseConnected();

    public void OnLoginComplete() => owner.RaiseLoginComplete();

    public void OnDisconnected(int discReason) => owner.RaiseDisconnected(discReason);

    public void OnAutoReconnecting(int disconnectReason, int attemptCount, ref int pArcContinueStatus) =>
        pArcContinueStatus = owner.RaiseAutoReconnecting(disconnectReason, attemptCount);

    public void OnAutoReconnected() => owner.RaiseAutoReconnected();
}

/// <summary>The ActiveX control, created by its class id, with its events hooked up.</summary>
internal sealed class RdpAxControl(string clsid, RdpClient owner) : AxHost(clsid)
{
    private ConnectionPointCookie? _cookie;

    public object Ocx => GetOcx() ?? throw new InvalidOperationException("the Remote Desktop control was not created");

    protected override void CreateSink()
    {
        try
        {
            _cookie = new ConnectionPointCookie(GetOcx()!, new RdpEventSink(owner), typeof(IRdpEvents));
        }
        catch (Exception)
        {
            _cookie = null;
        }
    }

    protected override void DetachSink()
    {
        _cookie?.Disconnect();
        _cookie = null;
    }
}
