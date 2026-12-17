using System.Text.Json.Serialization;

namespace Lumen.Core.Grading;

/// <summary>
/// Per-display calibration that moves the neutral (white) axis away from D65 in
/// CIE 1976 u'v'. It is deliberately stored outside AdjustmentParams so that
/// creative presets, temperature and tint never overwrite display calibration.
/// </summary>
public sealed class WhitePointCalibration
{
    public const double MinDeltaU = -0.020;
    public const double MaxDeltaU = 0.020;
    public const double MinDeltaV = -0.020;
    public const double MaxDeltaV = 0.020;
    public const double MaxChromaProtection = 100.0;

    // CIE 1976 UCS coordinates of the D65 white defined by the sRGB/BT.709
    // primaries used by GradingEngine.
    public const double D65U = 0.19783980937881362;
    public const double D65V = 0.4683363132095571;

    public double DeltaU { get; set; }
    public double DeltaV { get; set; }

    /// <summary>
    /// 0 = the same chromatic-adaptation transform is applied to every colour.
    /// Higher values fade the correction out for increasingly saturated colours.
    /// This is a visual compromise, not a colorimetric calibration.
    /// </summary>
    public double ChromaProtection { get; set; }

    [JsonIgnore]
    public bool IsIdentity =>
        Math.Abs(DeltaU) < 1e-12 && Math.Abs(DeltaV) < 1e-12;

    public WhitePointCalibration Clone() => new()
    {
        DeltaU = DeltaU,
        DeltaV = DeltaV,
        ChromaProtection = ChromaProtection,
    };

    public void CopyFrom(WhitePointCalibration other)
    {
        DeltaU = other.DeltaU;
        DeltaV = other.DeltaV;
        ChromaProtection = other.ChromaProtection;
        Clamp();
    }

    public void Reset()
    {
        DeltaU = 0;
        DeltaV = 0;
        ChromaProtection = 0;
    }

    public void Clamp()
    {
        if (double.IsNaN(DeltaU) || double.IsInfinity(DeltaU)) DeltaU = 0;
        if (double.IsNaN(DeltaV) || double.IsInfinity(DeltaV)) DeltaV = 0;
        if (double.IsNaN(ChromaProtection) || double.IsInfinity(ChromaProtection)) ChromaProtection = 0;
        DeltaU = Math.Clamp(DeltaU, MinDeltaU, MaxDeltaU);
        DeltaV = Math.Clamp(DeltaV, MinDeltaV, MaxDeltaV);
        ChromaProtection = Math.Clamp(ChromaProtection, 0, MaxChromaProtection);
    }
}
