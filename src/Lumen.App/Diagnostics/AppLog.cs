using System;
using System.IO;

namespace Lumen.App.Diagnostics;

public static class AppLog
{
    private static readonly string LogDirectory = @"C:\DWMLOG";
    private static readonly string LogPath = Path.Combine(LogDirectory, "lumen_app.log");

    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(LogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never take down the app.
        }
    }
}
