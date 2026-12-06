using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Orkestro.Host;

/// <summary>The few Windows functions the window needs: its ☰ menu, moving it, region cut-outs, a question box.</summary>
internal static partial class Win32
{
    // ---- the ☰ menu: a real Windows menu, items from the page ----

    private const uint MF_STRING = 0x0000;
    private const uint MF_GRAYED = 0x0001;
    private const uint MF_POPUP = 0x0010;
    private const uint MF_SEPARATOR = 0x0800;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_NONOTIFY = 0x0080;
    private const uint TPM_LEFTALIGN = 0x0000;
    private const uint TPM_RIGHTALIGN = 0x0008;
    private const uint TPM_TOPALIGN = 0x0000;

    [LibraryImport("user32.dll")]
    private static partial IntPtr CreatePopupMenu();

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenu(IntPtr menu, uint flags, nuint id, string? text);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyMenu(IntPtr menu);

    [LibraryImport("user32.dll")]
    private static partial int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hwnd);

    /// <summary>
    /// Show a menu at a point of the window (client pixels); the chosen item's id, or null.
    /// alignRight: the point is the menu's right edge.
    /// </summary>
    public static string? PopupMenu(IntPtr hwnd, int x, int y, JsonArray items, bool alignRight = false)
    {
        var ids = new List<string>();
        var menu = Build(items, ids);
        try
        {
            var p = new POINT { X = x, Y = y };
            ClientToScreen(hwnd, ref p);
            SetForegroundWindow(hwnd);
            var align = alignRight ? TPM_RIGHTALIGN : TPM_LEFTALIGN;
            var chosen = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_NONOTIFY | align | TPM_TOPALIGN, p.X, p.Y, hwnd, IntPtr.Zero);
            return chosen > 0 && chosen <= ids.Count ? ids[chosen - 1] : null;
        }
        finally
        {
            DestroyMenu(menu); // its submenus too
        }
    }

    private static IntPtr Build(JsonArray items, List<string> ids)
    {
        var menu = CreatePopupMenu();
        foreach (var node in items)
        {
            if (node is not JsonObject item) continue;
            if (item["separator"]?.GetValue<bool>() == true)
            {
                AppendMenu(menu, MF_SEPARATOR, 0, null);
                continue;
            }
            var label = ((string?)item["label"] ?? "").Replace("&", "&&");
            var accel = (string?)item["accel"];
            var text = accel is null ? label : label + "\t" + accel;
            var grayed = item["disabled"]?.GetValue<bool>() == true ? MF_GRAYED : 0;
            if (item["items"] is JsonArray sub)
            {
                AppendMenu(menu, MF_POPUP | MF_STRING | grayed, (nuint)Build(sub, ids), label);
            }
            else if ((string?)item["id"] is { } id)
            {
                ids.Add(id);
                AppendMenu(menu, MF_STRING | grayed, (nuint)ids.Count, text);
            }
        }
        return menu;
    }

    // ---- moving the window from the page's tab bar ----

    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 2;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReleaseCapture();

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>Start moving the window, as a press on its title bar does.</summary>
    public static void BeginDrag(IntPtr hwnd)
    {
        ReleaseCapture();
        SendMessage(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, IntPtr.Zero);
    }

    // ---- window regions (menus of the page shown over a Remote Desktop picture) ----

    private const int RGN_DIFF = 4;

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [LibraryImport("gdi32.dll")]
    private static partial int CombineRgn(IntPtr dest, IntPtr src1, IntPtr src2, int mode);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr obj);

    [LibraryImport("user32.dll")]
    private static partial int SetWindowRgn(IntPtr hwnd, IntPtr region, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    /// <summary>
    /// Cut holes in a window (rectangles in its own pixels): what lies under them shows through.
    /// No holes: the whole window again.
    /// </summary>
    public static void SetHoles(IntPtr hwnd, int width, int height, IReadOnlyList<(int X, int Y, int W, int H)> holes)
    {
        if (holes.Count == 0)
        {
            SetWindowRgn(hwnd, IntPtr.Zero, true);
            return;
        }
        var region = CreateRectRgn(0, 0, width, height);
        foreach (var h in holes)
        {
            var hole = CreateRectRgn(h.X, h.Y, h.X + h.W, h.Y + h.H);
            CombineRgn(region, region, hole, RGN_DIFF);
            DeleteObject(hole);
        }
        // The window owns the region from now on.
        if (SetWindowRgn(hwnd, region, true) == 0) DeleteObject(region);
    }

    // ---- hiding a window until its page has drawn itself ----

    private const int DWMWA_CLOAK = 13;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>
    /// A cloaked window exists and works (WinUI loads its content, WebView2 draws) but isn't seen;
    /// uncloaked, it appears drawn.
    /// </summary>
    public static void Cloak(IntPtr hwnd, bool cloak)
    {
        var v = cloak ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref v, sizeof(int));
    }

    // ---- owned windows ----

    private const int GWLP_HWNDPARENT = -8;

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    /// <summary>The window stays above its owner and goes away with it.</summary>
    public static void SetOwner(IntPtr hwnd, IntPtr owner) => SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, owner);

    // ---- a picture of what a window shows ----

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr hwnd, out RECT rect);

    /// <summary>What is on the screen where the window is, as a JPEG data URL; null if it can't be taken.</summary>
    public static string? Snapshot(IntPtr hwnd)
    {
        try
        {
            if (!GetWindowRect(hwnd, out var r)) return null;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < 2 || h < 2) return null;
            using var bmp = new System.Drawing.Bitmap(w, h);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen(r.Left, r.Top, 0, 0, new System.Drawing.Size(w, h));
            var jpeg = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
            using var quality = new System.Drawing.Imaging.EncoderParameters(1);
            quality.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
            using var ms = new MemoryStream();
            bmp.Save(ms, jpeg, quality);
            return "data:image/jpeg;base64," + Convert.ToBase64String(ms.GetBuffer(), 0, (int)ms.Length);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ---- coordinates ----

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ClientToScreen(IntPtr hwnd, ref POINT point);

    // ---- a question with buttons of our own (TaskDialog, common controls 6 from app.manifest) ----

    [DllImport("comctl32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int TaskDialogIndirect(ref TASKDIALOGCONFIG config, out int button, IntPtr radio, IntPtr verification);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    private struct TASKDIALOG_BUTTON
    {
        public int nButtonID;
        public IntPtr pszButtonText;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    private struct TASKDIALOGCONFIG
    {
        public uint cbSize;
        public IntPtr hwndParent;
        public IntPtr hInstance;
        public int dwFlags;
        public int dwCommonButtons;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pszWindowTitle;
        public IntPtr hMainIcon;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pszMainInstruction;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pszContent;
        public uint cButtons;
        public IntPtr pButtons;
        public int nDefaultButton;
        public uint cRadioButtons;
        public IntPtr pRadioButtons;
        public int nDefaultRadioButton;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pszVerificationText;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pszExpandedInformation;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pszExpandedControlText;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pszCollapsedControlText;
        public IntPtr hFooterIcon;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pszFooter;
        public IntPtr pfCallback;
        public IntPtr lpCallbackData;
        public uint cxWidth;
    }

    private const int TDF_ALLOW_DIALOG_CANCELLATION = 0x0008;
    private const int TDF_POSITION_RELATIVE_TO_WINDOW = 0x1000;
    private static readonly IntPtr TD_WARNING_ICON = new(0xFFFF); // MAKEINTRESOURCE(-1)

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(IntPtr hwnd, string text, string caption, uint type);

    /// <summary>A warning with two buttons; true for the first. Falls back to Windows' OK / Cancel box.</summary>
    public static bool Confirm(IntPtr hwnd, string title, string message, string detail, string ok, string cancel)
    {
        var okText = Marshal.StringToHGlobalUni(ok);
        var cancelText = Marshal.StringToHGlobalUni(cancel);
        var buttons = Marshal.AllocHGlobal(Marshal.SizeOf<TASKDIALOG_BUTTON>() * 2);
        try
        {
            Marshal.StructureToPtr(new TASKDIALOG_BUTTON { nButtonID = 1, pszButtonText = okText }, buttons, false);
            Marshal.StructureToPtr(new TASKDIALOG_BUTTON { nButtonID = 2, pszButtonText = cancelText }, buttons + Marshal.SizeOf<TASKDIALOG_BUTTON>(), false);
            var config = new TASKDIALOGCONFIG
            {
                cbSize = (uint)Marshal.SizeOf<TASKDIALOGCONFIG>(),
                hwndParent = hwnd,
                dwFlags = TDF_ALLOW_DIALOG_CANCELLATION | TDF_POSITION_RELATIVE_TO_WINDOW,
                pszWindowTitle = title,
                hMainIcon = TD_WARNING_ICON,
                pszMainInstruction = message,
                pszContent = detail,
                cButtons = 2,
                pButtons = buttons,
                nDefaultButton = 1,
            };
            return TaskDialogIndirect(ref config, out var button, IntPtr.Zero, IntPtr.Zero) == 0 ? button == 1 : AskOkCancel(hwnd, title, message, detail);
        }
        catch (Exception)
        {
            return AskOkCancel(hwnd, title, message, detail);
        }
        finally
        {
            Marshal.FreeHGlobal(buttons);
            Marshal.FreeHGlobal(okText);
            Marshal.FreeHGlobal(cancelText);
        }
    }

    private static bool AskOkCancel(IntPtr hwnd, string title, string message, string detail) =>
        MessageBox(hwnd, detail.Length > 0 ? message + "\n\n" + detail : message, title, 0x31 /* MB_OKCANCEL | MB_ICONWARNING */) == 1;

    /// <summary>An error before the page can show anything.</summary>
    public static void Error(IntPtr hwnd, string title, string text) => MessageBox(hwnd, text, title, 0x10 /* MB_ICONERROR */);
}
