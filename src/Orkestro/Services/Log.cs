using System.Globalization;

namespace Orkestro.Services;

/// <summary>
/// A short log in %LOCALAPPDATA%\Orkestro\WinUI\orkestro.log, for bug reports. Never gets
/// passwords; the file is cut when it grows past 1 MB.
/// </summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(AppPaths.OwnLocalData, "orkestro.log");

    public static void Info(string message) => Write("info", message);

    public static void Error(string message, Exception? e = null) =>
        Write("error", e is null ? message : $"{message}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.OwnLocalData);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 1024 * 1024) File.Delete(FilePath);
                File.AppendAllText(
                    FilePath,
                    $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch (Exception)
        {
            // logging must never break the app
        }
    }
}
