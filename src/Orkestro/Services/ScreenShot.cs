using System.Runtime.InteropServices;

namespace Orkestro.Services;

/// <summary>
/// A picture of a window (the Remote Desktop picture), as JPEG: the window's own content, so a menu
/// or tooltip over it is not in it (a menu fading out was, when the screen was copied). If Windows
/// does not give the window's picture, the screen where it is.
/// </summary>
internal static class ScreenShot
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    /// <summary>PW_RENDERFULLCONTENT: what the window shows on the screen, drawn by DirectX too.</summary>
    private const uint RenderFullContent = 2;

    private static bool WindowPicture(IntPtr hwnd, System.Drawing.Bitmap bmp)
    {
        bool ok;
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            var hdc = g.GetHdc();
            try
            {
                ok = PrintWindow(hwnd, hdc, RenderFullContent);
            }
            finally
            {
                g.ReleaseHdc(hdc);
            }
        }
        if (!ok) return false;
        // A window that does not draw this way gives an all-black picture: then the screen.
        for (var y = 0; y < bmp.Height; y += Math.Max(1, bmp.Height / 12))
        {
            for (var x = 0; x < bmp.Width; x += Math.Max(1, bmp.Width / 12))
            {
                var c = bmp.GetPixel(x, y);
                if (c.R != 0 || c.G != 0 || c.B != 0) return true;
            }
        }
        return false;
    }

    public static byte[]? Jpeg(IntPtr hwnd)
    {
        try
        {
            if (!GetWindowRect(hwnd, out var r)) return null;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < 2 || h < 2) return null;
            using var bmp = new System.Drawing.Bitmap(w, h);
            if (!WindowPicture(hwnd, bmp))
            {
                using var g = System.Drawing.Graphics.FromImage(bmp);
                g.CopyFromScreen(r.Left, r.Top, 0, 0, new System.Drawing.Size(w, h));
            }
            var jpeg = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
            using var quality = new System.Drawing.Imaging.EncoderParameters(1);
            quality.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
            using var ms = new MemoryStream();
            bmp.Save(ms, jpeg, quality);
            return ms.ToArray();
        }
        catch (Exception e)
        {
            Log.Error("snapshot", e);
            return null;
        }
    }
}
