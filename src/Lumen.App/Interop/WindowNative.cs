using System;
using System.Runtime.InteropServices;

namespace Lumen.App.Interop;

internal static class WindowNative
{
    public const int WmHotkey = 0x0312;
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModNoRepeat = 0x4000;
    public const uint VkF = 0x46;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public const uint SwpNoZOrder = 0x0004;
    public const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint flags);

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyModernWindowAttributes(IntPtr hwnd)
    {
        try
        {
            // Windows 11: rounded corners and a dark border matching the app.
            var round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref round, Marshal.SizeOf<int>());

            var dark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, Marshal.SizeOf<int>());

            var border = 0x00322C2A; // COLORREF 0x00BBGGRR (#2A2C32)
            DwmSetWindowAttribute(hwnd, 34, ref border, Marshal.SizeOf<int>());
        }
        catch
        {
            // Older Windows builds simply ignore these attributes.
        }
    }
}
