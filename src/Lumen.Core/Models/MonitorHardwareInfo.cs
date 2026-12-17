namespace Lumen.Core.Models;

/// <summary>
/// Read-only panel metadata decoded from the display's EDID block. Every
/// display is free not to provide optional fields; the *Text helpers return
/// a readable placeholder in that case.
/// </summary>
public sealed class MonitorHardwareInfo
{
    public bool IsAvailable { get; init; }
    public string Error { get; init; } = "";
    public string ManufacturerCode { get; init; } = "";
    public string ManufacturerName { get; init; } = "";
    public string ModelName { get; init; } = "";
    public int ProductCode { get; init; }
    public string SerialNumber { get; init; } = "";
    public int? ManufactureYear { get; init; }
    public int? ManufactureWeek { get; init; }
    public int WidthCm { get; init; }
    public int HeightCm { get; init; }
    public double? DiagonalInches { get; init; }
    public bool IsDigital { get; init; }
    public string Connector { get; init; } = "";
    public string BitDepth { get; init; } = "";
    public string EdidVersion { get; init; } = "";

    public string ManufacturerText => !IsAvailable
        ? "不可用"
        : string.IsNullOrEmpty(ManufacturerName)
            ? ManufacturerCode
            : $"{ManufacturerName}（{ManufacturerCode}）";

    public string ModelText
    {
        get
        {
            if (!IsAvailable) return "不可用";
            var model = string.IsNullOrWhiteSpace(ModelName) ? "型号未报告" : ModelName;
            return $"{model} · 产品代码 0x{ProductCode:X4}";
        }
    }

    public string SerialText => !IsAvailable
        ? "不可用"
        : string.IsNullOrWhiteSpace(SerialNumber) ? "未报告" : SerialNumber;

    public string ManufactureDateText
    {
        get
        {
            if (!IsAvailable || ManufactureYear is null) return !IsAvailable ? "不可用" : "未报告";
            if (ManufactureWeek == 0xFF) return $"{ManufactureYear} 年（型号年份）";
            if (ManufactureWeek is >= 1 and <= 53) return $"{ManufactureYear} 年 · 第 {ManufactureWeek} 周";
            return $"{ManufactureYear} 年";
        }
    }

    public string SizeText => !IsAvailable
        ? "不可用"
        : DiagonalInches is null
            ? "未报告"
            : $"约 {DiagonalInches:0.0} 英寸（{WidthCm} × {HeightCm} cm）";

    public string EdidVersionText => !IsAvailable || string.IsNullOrEmpty(EdidVersion) ? "不可用" : EdidVersion;

    public string InterfaceText
    {
        get
        {
            if (!IsAvailable) return "不可用";
            if (!IsDigital) return string.IsNullOrEmpty(Connector) ? "模拟接口" : Connector;
            var connector = string.IsNullOrEmpty(Connector) ? "数字接口" : Connector;
            return string.IsNullOrEmpty(BitDepth) ? connector : $"{connector} · {BitDepth}";
        }
    }
}
