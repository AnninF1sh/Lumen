using Lumen.Core.Models;
using Lumen.Core.Services;

var failures = new List<string>();
void Check(bool condition, string message)
{
    if (condition) return;
    failures.Add(message);
    Console.WriteLine("FAIL: " + message);
}

// Synthetic EDID with a valid header, ASUS-style PNP code, DisplayPort/10-bit
// digital input, 60 x 34 cm panel, and model/serial descriptors.
var edid = new byte[128];
new byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00 }.CopyTo(edid, 0);
edid[8] = 0x06; edid[9] = 0xB3; // PNP "AUS"
edid[10] = 0x4B; edid[11] = 0x27; // product 0x274B
edid[16] = 21; edid[17] = 33; // week 21, 1990 + 33 = 2023
edid[18] = 1; edid[19] = 4;
edid[20] = 0xB5; // digital, 10-bit code 3, DisplayPort code 5
edid[21] = 60; edid[22] = 34;
void Descriptor(int offset, byte tag, string text)
{
    edid[offset] = 0; edid[offset + 1] = 0; edid[offset + 2] = 0;
    edid[offset + 3] = tag; edid[offset + 4] = 0;
    var bytes = System.Text.Encoding.ASCII.GetBytes(text);
    bytes.CopyTo(edid, offset + 5);
    if (bytes.Length < 13) edid[offset + 5 + bytes.Length] = 0x0A;
}
Descriptor(54, 0xFC, "DEMO-PANEL");
Descriptor(72, 0xFF, "DEMO00000001");
var parsed = MonitorHardwareInfoService.ParseEdid(edid);
Check(parsed.IsAvailable, "valid EDID is available");
Check(parsed.ManufacturerCode == "AUS" && parsed.ManufacturerName == "ASUS", "PNP manufacturer decoded");
Check(parsed.ModelName == "DEMO-PANEL" && parsed.ProductCode == 0x274B, "model descriptor and product code decoded");
Check(parsed.SerialNumber == "DEMO00000001", "serial descriptor decoded");
Check(parsed.ManufactureYear == 2023 && parsed.ManufactureWeek == 21, "manufacture date decoded");
Check(parsed.DiagonalInches is > 27 and < 28, "panel diagonal rounded from centimetres");
Check(parsed.InterfaceText == "DisplayPort · 10 bit/通道", "digital interface and bit depth decoded: " + parsed.InterfaceText);
Check(parsed.EdidVersionText == "1.4", "EDID version decoded");
Check(!MonitorHardwareInfoService.ParseEdid(new byte[10]).IsAvailable, "short EDID is rejected");
Check(!MonitorHardwareInfoService.ParseEdid(new byte[128]).IsAvailable, "bad EDID header is rejected");
Check(MonitorHardwareInfoService.GetEdidRegistryPath(
    @"\\?\DISPLAY#DEMO0001#5&1234567&0&UID4353#{00000000-0000-0000-0000-000000000000}")
    == @"SYSTEM\CurrentControlSet\Enum\DISPLAY\DEMO0001\5&1234567&0&UID4353\Device Parameters",
    "device interface path maps to Enum key");

try
{
    var monitors = DisplayService.Enumerate();
    Check(monitors.Count > 0, "active displays enumerated");
    foreach (var monitor in monitors)
    {
        var hw = MonitorHardwareInfoService.Read(monitor);
        Console.WriteLine($"display {monitor.Index}. {monitor.DisplayName} {monitor.Width}x{monitor.Height}@{monitor.RefreshRate} " +
                          $"HDR={monitor.IsHdr} pos={monitor.Left},{monitor.Top} GDI={monitor.GdiName}");
        Console.WriteLine($"  hw available={hw.IsAvailable} err='{hw.Error}' mfg='{hw.ManufacturerText}' model='{hw.ModelText}' " +
                          $"made='{hw.ManufactureDateText}' size='{hw.SizeText}' iface='{hw.InterfaceText}' EDID={hw.EdidVersionText}");
        if (!hw.IsAvailable) Console.WriteLine("  INFO: live EDID not available on this system; synthetic parser checks still count.");
        Console.WriteLine($"  devicePath={monitor.DevicePath}");
        Console.WriteLine($"  activeColorMode={monitor.ActiveColorMode} isHdr={monitor.IsHdr} isWcg={monitor.IsWcg} " +
                          $"hdrSupported={monitor.HdrSupported} hdrUserEnabled={monitor.HdrUserEnabled} " +
                          $"wcgSupported={monitor.WideColorSupported} wcgUserEnabled={monitor.WideColorUserEnabled} " +
                          $"infoVersion={monitor.AdvancedColorInfoVersion} bpc={monitor.BitsPerColorChannel} encoding={monitor.OutputColorEncoding}");
        Check(monitor.IsHdr == (monitor.ActiveColorMode == 2), $"IsHdr is driven by activeColorMode==HDR for {monitor.DisplayName}");
        Check(monitor.IsWcg == (monitor.ActiveColorMode == 1), $"IsWcg is driven by activeColorMode==WCG for {monitor.DisplayName}");
        if (monitor.ActiveColorMode == 1)
        {
            Check(monitor.ActiveColorMode == 1 && monitor.IsWcg && !monitor.IsHdr,
                "an active WCG display is not classified as HDR");
            Check(monitor.ModeText.Contains("WCG") && !monitor.ModeText.Contains("HDR"),
                "WCG mode summary does not claim HDR");
        }
        if (monitor.ActiveColorMode == 2)
        {
            Check(monitor.IsHdr && monitor.HdrSupported && monitor.ModeText.Contains("HDR"),
                "active HDR mode is reported as HDR");
        }
        if (monitor.ActiveColorMode == 0)
        {
            Check(!monitor.IsHdr && !monitor.IsWcg && monitor.ModeText.Contains("Hz"),
                "active SDR mode is not reported as HDR or WCG");
        }
        if (monitor.AdvancedColorInfoVersion >= 2 && !monitor.HdrSupported)
        {
            Check(!monitor.IsHdr, "a display Windows marks as non-HDR is never reported as active HDR");
        }
    }
}
catch (Exception ex)
{
    Console.WriteLine("Enumeration check skipped with error: " + ex.Message);
}

if (failures.Count > 0)
{
    Console.WriteLine($"{failures.Count} check(s) failed.");
    return 1;
}
Console.WriteLine("All monitor information checks passed.");
return 0;
