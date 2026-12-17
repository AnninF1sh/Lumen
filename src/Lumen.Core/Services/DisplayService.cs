using System.Runtime.InteropServices;
using Lumen.Core.Interop;
using Lumen.Core.Models;

namespace Lumen.Core.Services;

/// <summary>
/// Enumerates active displays, their desktop positions, refresh rate and HDR state.
/// Display names and HDR flags come from a tiny native bridge because
/// DisplayConfigGetDeviceInfo behaves inconsistently when called directly via
/// P/Invoke from this .NET process on Windows 11 25H2. The bridge uses the same
/// DisplayConfig API and returns plain data.
/// </summary>
public static class DisplayService
{
    /// <summary>Last error, useful for diagnostics when the GDI fallback is used.</summary>
    public static Exception? LastError { get; private set; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct BridgeMonitor
    {
        public int Left;
        public int Top;
        public int Width;
        public int Height;
        public int Refresh;
        public int Hdr;
        public int Primary;
        public int HdrSupported;
        public int HdrUserEnabled;
        public int WideColorSupported;
        public int WideColorUserEnabled;
        public int AdvancedColorSupported;
        public int AdvancedColorActive;
        public int ActiveColorMode;
        public int ColorEncoding;
        public int BitsPerColorChannel;
        public int AdvancedInfoVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Path;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Gdi;
    }

    [DllImport("LumenDisplayBridge.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private static extern int LumenEnumerateMonitors([Out] BridgeMonitor[] monitors, int maxCount);

    public static List<MonitorInfo> Enumerate()
    {
        LastError = null;
        try
        {
            var monitors = EnumerateWithBridge();
            if (monitors.Count > 0)
            {
                return Normalize(monitors);
            }
        }
        catch (Exception ex)
        {
            LastError = ex;
        }

        // Fallback: GDI gives correct positions/resolutions, though no friendly
        // names or HDR state.
        return Normalize(EnumerateWithGdi());
    }

    private static List<MonitorInfo> Normalize(List<MonitorInfo> monitors)
    {
        var ordered = monitors
            .OrderByDescending(m => m.IsPrimary)
            .ThenBy(m => m.Left)
            .ThenBy(m => m.Top)
            .ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Index = i;
        }
        return ordered;
    }

    private static List<MonitorInfo> EnumerateWithBridge()
    {
        var buffer = new BridgeMonitor[16];
        var count = LumenEnumerateMonitors(buffer, buffer.Length);
        if (count < 0)
        {
            throw new InvalidOperationException($"Display bridge returned error {-count}.");
        }

        var result = new List<MonitorInfo>();
        for (var i = 0; i < Math.Min(count, buffer.Length); i++)
        {
            var b = buffer[i];
            if (b.Width <= 0 || b.Height <= 0) continue;
            var devicePath = (b.Path ?? "").Trim();
            var gdi = (b.Gdi ?? "").Trim();
            var name = (b.Name ?? "").Trim();
            var key = !string.IsNullOrEmpty(devicePath)
                ? devicePath
                : (!string.IsNullOrEmpty(gdi) ? gdi : $"display-{b.Left}-{b.Top}");

            result.Add(new MonitorInfo
            {
                IdentityKey = key,
                DevicePath = devicePath,
                FriendlyName = name,
                GdiName = gdi,
                Left = b.Left,
                Top = b.Top,
                Width = b.Width,
                Height = b.Height,
                RefreshRate = b.Refresh,
                IsHdr = b.Hdr != 0,
                IsPrimary = b.Primary != 0,
                HdrSupported = b.HdrSupported != 0,
                HdrUserEnabled = b.HdrUserEnabled != 0,
                WideColorSupported = b.WideColorSupported != 0,
                WideColorUserEnabled = b.WideColorUserEnabled != 0,
                AdvancedColorSupported = b.AdvancedColorSupported != 0,
                AdvancedColorActive = b.AdvancedColorActive != 0,
                ActiveColorMode = b.ActiveColorMode,
                OutputColorEncoding = b.ColorEncoding,
                BitsPerColorChannel = b.BitsPerColorChannel,
                AdvancedColorInfoVersion = b.AdvancedInfoVersion,
            });
        }
        return result;
    }

    private static List<MonitorInfo> EnumerateWithGdi()
    {
        var found = new List<MonitorInfo>();
        DisplayConfigNative.MonitorEnumProc callback = (IntPtr hMonitor, IntPtr hdc, ref DisplayConfigNative.Rect rect,
            IntPtr data) =>
        {
            var info = new DisplayConfigNative.MonitorInfoEx();
            info.CbSize = Marshal.SizeOf<DisplayConfigNative.MonitorInfoEx>();
            if (!DisplayConfigNative.GetMonitorInfoW(hMonitor, ref info))
            {
                return true;
            }

            var name = (info.DeviceName ?? "").Trim();
            found.Add(new MonitorInfo
            {
                IdentityKey = name,
                FriendlyName = "显示器",
                GdiName = name,
                Left = info.Monitor.Left,
                Top = info.Monitor.Top,
                Width = info.Monitor.Right - info.Monitor.Left,
                Height = info.Monitor.Bottom - info.Monitor.Top,
                RefreshRate = 0,
                IsHdr = false,
                IsPrimary = (info.Flags & 1) != 0,
            });
            return true;
        };
        DisplayConfigNative.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        return found;
    }
}
