using System.Runtime.InteropServices;

namespace Orkestro.Services;

/// <summary>Seconds since Windows started, without the time it slept.</summary>
public static class AwakeClock
{
    public static double Now => QueryUnbiasedInterruptTime(out var t) ? t / 1e7 : Environment.TickCount64 / 1000.0;

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryUnbiasedInterruptTime(out ulong time);
}
