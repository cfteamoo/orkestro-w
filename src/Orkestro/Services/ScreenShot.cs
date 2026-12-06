using System.Runtime.InteropServices;

namespace Orkestro.Services;

/// <summary>A picture of what is on the screen where a window is (the Remote Desktop picture), as JPEG.</summary>
internal static class ScreenShot
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    public static byte[]? Jpeg(IntPtr hwnd)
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
            return ms.ToArray();
        }
        catch (Exception e)
        {
            Log.Error("snapshot", e);
            return null;
        }
    }
}
