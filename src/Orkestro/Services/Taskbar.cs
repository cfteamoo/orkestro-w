using System.Runtime.InteropServices;

namespace Orkestro.Services;

/// <summary>
/// Progress on the app's taskbar button (0.63, as Orkestro X shows it on its Dock icon): file transfers fill it
/// as Explorer's copying does. Windows' ITaskbarList3; anything failing only leaves the button as it is.
/// </summary>
public static class Taskbar
{
    private enum State
    {
        None = 0,
        Indeterminate = 0x1,
        Normal = 0x2,
    }

    [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        // ITaskbarList
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);

        // ITaskbarList2
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);

        // ITaskbarList3 (only what is used; the rest of its methods come after these two)
        void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
        void SetProgressState(IntPtr hwnd, State state);
    }

    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
    private class TaskbarList
    {
    }

    private static ITaskbarList3? _list;
    private static bool _failed;
    private static State _state = State.None;
    private static int _permille = -1;

    /// <summary>Done of total bytes; total 0 or less: under way, how much not known yet; not active: nothing under way.</summary>
    public static void Show(IntPtr hwnd, long done, long total, bool active)
    {
        if (!active)
        {
            Set(hwnd, State.None, -1);
            return;
        }
        if (total <= 0)
        {
            Set(hwnd, State.Indeterminate, -1);
            return;
        }
        Set(hwnd, State.Normal, (int)Math.Clamp(1000.0 * done / total, 0, 1000));
    }

    private static void Set(IntPtr hwnd, State state, int permille)
    {
        if (_failed || (state == _state && permille == _permille)) return;
        try
        {
            if (_list is null)
            {
                var list = (ITaskbarList3)new TaskbarList();
                list.HrInit();
                _list = list;
            }
            if (state != _state) _list.SetProgressState(hwnd, state);
            if (state == State.Normal) _list.SetProgressValue(hwnd, (ulong)permille, 1000);
            _state = state;
            _permille = permille;
        }
        catch (Exception e)
        {
            _failed = true;
            Log.Error("taskbar progress", e);
        }
    }
}
