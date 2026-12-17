using System.Text;
using Microsoft.Win32;
using Lumen.Core.Models;

namespace Lumen.Core.Services;

/// <summary>
/// Reads optional monitor identity fields from the EDID value Windows keeps
/// under the display device's Enum key. This needs no WMI service and never
/// changes the display configuration.
/// </summary>
public static class MonitorHardwareInfoService
{
    private static readonly Dictionary<string, string> ManufacturerNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["AUS"] = "ASUS",
            ["PHL"] = "Philips",
            ["DEL"] = "Dell",
            ["HWP"] = "HP",
            ["SEC"] = "Samsung",
            ["SAM"] = "Samsung",
            ["GSM"] = "LG",
            ["LGD"] = "LG Display",
            ["ACR"] = "Acer",
            ["BNQ"] = "BenQ",
            ["MSI"] = "MSI",
            ["IVM"] = "Iiyama",
            ["ENC"] = "EIZO",
            ["LEN"] = "Lenovo",
            ["AUO"] = "AU Optronics",
            ["BOE"] = "BOE",
        };

    public static MonitorHardwareInfo Read(MonitorInfo monitor)
    {
        try
        {
            var subKey = GetEdidRegistryPath(monitor.DevicePath);
            if (subKey is null)
            {
                return Unavailable("没有可用的显示设备 EDID 路径");
            }
            using var key = Registry.LocalMachine.OpenSubKey(subKey);
            if (key?.GetValue("EDID") is not byte[] edid)
            {
                return Unavailable("系统未提供该显示器的 EDID");
            }
            var info = ParseEdid(edid, monitor.DisplayName);
            return info.IsAvailable ? info : Unavailable(info.Error, monitor.DisplayName);
        }
        catch (Exception ex)
        {
            return Unavailable("读取 EDID 失败：" + ex.Message);
        }
    }

    public static string? GetEdidRegistryPath(string devicePath)
    {
        if (string.IsNullOrWhiteSpace(devicePath)) return null;
        var normalized = devicePath.Replace(@"\\?\", "").TrimStart('\\');
        var parts = normalized.Split('#', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || !string.Equals(parts[0], "DISPLAY", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters";
    }

    public static MonitorHardwareInfo ParseEdid(byte[]? edid, string? fallbackModel = null)
    {
        if (edid is null || edid.Length < 128)
        {
            return Unavailable("EDID 数据为空或长度不足");
        }
        ReadOnlySpan<byte> header = stackalloc byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00 };
        if (!edid.AsSpan(0, 8).SequenceEqual(header))
        {
            return Unavailable("EDID 标头无效");
        }

        var code = new[]
        {
            (char)(((edid[8] >> 2) & 0x1F) + 64),
            (char)((((edid[8] & 0x03) << 3) | (edid[9] >> 5)) + 64),
            (char)((edid[9] & 0x1F) + 64),
        };
        var manufacturerCode = new string(code);
        var manufacturerName = ManufacturerNames.TryGetValue(manufacturerCode, out var name) ? name : "";
        var productCode = edid[10] | (edid[11] << 8);
        var serialNumeric = edid[12] | (edid[13] << 8) | (edid[14] << 16) | (edid[15] << 24);

        string? model = null;
        string? serial = null;
        for (var offset = 54; offset <= 108; offset += 18)
        {
            if (edid[offset] != 0 || edid[offset + 1] != 0 || edid[offset + 2] != 0) continue;
            var tag = edid[offset + 3];
            if (tag is not (0xFC or 0xFF)) continue;
            var text = DecodeDescriptor(edid, offset + 5, 13);
            if (tag == 0xFC && string.IsNullOrWhiteSpace(model)) model = text;
            if (tag == 0xFF && string.IsNullOrWhiteSpace(serial)) serial = text;
        }
        if (string.IsNullOrWhiteSpace(model)) model = fallbackModel ?? "";
        if (string.IsNullOrWhiteSpace(serial) && serialNumeric != 0 && serialNumeric != 0x01010101)
        {
            serial = serialNumeric.ToString();
        }

        var year = edid[17] == 0 ? (int?)null : 1990 + edid[17];
        var week = year is null ? (int?)null : (int)edid[16];
        var widthCm = edid[21];
        var heightCm = edid[22];
        double? diagonal = widthCm > 0 && heightCm > 0
            ? Math.Sqrt(widthCm * widthCm + heightCm * heightCm) / 2.54
            : null;

        var input = edid[20];
        var digital = (input & 0x80) != 0;
        var connector = digital ? DecodeConnector(input & 0x0F) : "模拟接口";
        var bitDepth = digital ? DecodeBitDepth((input >> 4) & 0x07) : "";

        return new MonitorHardwareInfo
        {
            IsAvailable = true,
            ManufacturerCode = manufacturerCode,
            ManufacturerName = manufacturerName,
            ModelName = model ?? "",
            ProductCode = productCode,
            SerialNumber = serial ?? "",
            ManufactureYear = year,
            ManufactureWeek = week,
            WidthCm = widthCm,
            HeightCm = heightCm,
            DiagonalInches = diagonal,
            IsDigital = digital,
            Connector = connector,
            BitDepth = bitDepth,
            EdidVersion = $"{edid[18]}.{edid[19]}",
        };
    }

    private static string DecodeDescriptor(byte[] edid, int offset, int count)
    {
        var end = offset;
        var limit = offset + count;
        while (end < limit && edid[end] != 0x00 && edid[end] != 0x0A && edid[end] != 0x0D) end++;
        return Encoding.ASCII.GetString(edid, offset, end - offset).Trim();
    }

    private static string DecodeConnector(int code) => code switch
    {
        1 => "DVI",
        2 => "HDMI-A",
        3 => "HDMI-B",
        4 => "MDDI",
        5 => "DisplayPort",
        _ => "数字接口（类型未报告）",
    };

    private static string DecodeBitDepth(int code) => code switch
    {
        1 => "6 bit/通道",
        2 => "8 bit/通道",
        3 => "10 bit/通道",
        4 => "12 bit/通道",
        5 => "14 bit/通道",
        6 => "16 bit/通道",
        _ => "位深未报告",
    };

    private static MonitorHardwareInfo Unavailable(string reason, string? fallbackModel = null) => new()
    {
        IsAvailable = false,
        Error = reason,
        ModelName = fallbackModel ?? "",
    };
}
