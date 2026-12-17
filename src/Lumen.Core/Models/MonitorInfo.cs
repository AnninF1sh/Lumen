using System.Text.Json.Serialization;

namespace Lumen.Core.Models;

public sealed class MonitorInfo
{
    public int Index { get; set; }
    public string IdentityKey { get; set; } = "";
    public string DevicePath { get; set; } = "";
    public string FriendlyName { get; set; } = "";
    public string GdiName { get; set; } = "";
    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int RefreshRate { get; set; }
    public bool IsHdr { get; set; }
    public bool IsPrimary { get; set; }
    public bool HdrSupported { get; set; }
    public bool HdrUserEnabled { get; set; }
    public bool WideColorSupported { get; set; }
    public bool WideColorUserEnabled { get; set; }
    public bool AdvancedColorSupported { get; set; }
    public bool AdvancedColorActive { get; set; }
    /// <summary>-1 unknown (legacy query), 0 SDR, 1 WCG, 2 HDR.</summary>
    public int ActiveColorMode { get; set; } = -1;
    public int OutputColorEncoding { get; set; } = -1;
    public int BitsPerColorChannel { get; set; }
    /// <summary>2 = GET_ADVANCED_COLOR_INFO_2, 1 = legacy info, 0 = unavailable.</summary>
    public int AdvancedColorInfoVersion { get; set; }

    [JsonIgnore]
    public string DisplayName =>
        string.IsNullOrWhiteSpace(FriendlyName) ? $"显示器 {Index + 1}" : FriendlyName;

    [JsonIgnore]
    public string ResolutionText => $"{Width} × {Height}";

    [JsonIgnore]
    public bool IsWcg => ActiveColorMode == 1;

    /// <summary>
    /// Windows composes both HDR and WCG desktops in FP16 scRGB, so Lumen's
    /// floating-point LUT path applies to either active mode. This is a
    /// pipeline property, not a claim that the display is HDR capable.
    /// </summary>
    [JsonIgnore]
    public bool UsesFloatPipeline => IsHdr || IsWcg;

    [JsonIgnore]
    public string ModeText => $"{Width} × {Height} · {RefreshRate} Hz" +
                              (IsHdr ? " · HDR" : IsWcg ? " · WCG" : "");

    [JsonIgnore]
    public string PositionText => $"({Left}, {Top})";

    public bool MatchesTopology(MonitorInfo other) =>
        IdentityKey == other.IdentityKey && Left == other.Left && Top == other.Top &&
        Width == other.Width && Height == other.Height && IsHdr == other.IsHdr &&
        ActiveColorMode == other.ActiveColorMode && HdrSupported == other.HdrSupported &&
        WideColorSupported == other.WideColorSupported &&
        WideColorUserEnabled == other.WideColorUserEnabled &&
        HdrUserEnabled == other.HdrUserEnabled;
}
