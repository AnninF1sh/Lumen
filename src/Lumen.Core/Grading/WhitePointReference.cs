namespace Lumen.Core.Grading;

/// <summary>
/// A daylight white point for visual comparison. RGB is the sRGB encoding that
/// represents this chromaticity at a common linear luminance on an ideal D65
/// sRGB display, before Lumen's screen LUT is applied.
/// </summary>
public sealed record WhitePointReference(
    string Name,
    int Kelvin,
    double X,
    double Y,
    double U,
    double V,
    double DeltaU,
    double DeltaV,
    byte Red,
    byte Green,
    byte Blue)
{
    public string KelvinLabel => $"{Kelvin} K";
}

public static class WhitePointReferenceLibrary
{
    // Same display luminance as the sRGB-encoded 240 neutral used on the white
    // point card. D75's linear blue is 0.9967, so every reference fits in the
    // sRGB gamut without clipping and no swatch is made brighter than another.
    private const byte CommonEncodedLevel = 240;

    public static IReadOnlyList<WhitePointReference> Daylight { get; } = Build();

    private static IReadOnlyList<WhitePointReference> Build()
    {
        var luminance = (double)GradingEngine.SrgbToLinear(CommonEncodedLevel / 255f);
        var result = new List<WhitePointReference>(5);
        foreach (var kelvin in new[] { 5500, 6000, 6500, 7000, 7500 })
        {
            double x, y;
            if (kelvin == 6500)
            {
                // Use the exact D65 center from the same sRGB primaries as the
                // calibration transform, rather than the daylight polynomial's
                // slightly different rounded 6500 K point.
                var uSource = WhitePointCalibration.D65U;
                var vSource = WhitePointCalibration.D65V;
                var inverse = 6.0 * uSource - 16.0 * vSource + 12.0;
                x = 9.0 * uSource / inverse;
                y = 4.0 * vSource / inverse;
            }
            else
            {
                (x, y) = GradingEngine.DaylightXy(kelvin);
            }

            var denominator = -2.0 * x + 12.0 * y + 3.0;
            var u = 4.0 * x / denominator;
            var v = 9.0 * y / denominator;
            var xyz = (X: x / y * luminance, Y: luminance, Z: (1.0 - x - y) / y * luminance);
            var r = GradingEngine.XyzToSrgb[0, 0] * xyz.X + GradingEngine.XyzToSrgb[0, 1] * xyz.Y +
                    GradingEngine.XyzToSrgb[0, 2] * xyz.Z;
            var g = GradingEngine.XyzToSrgb[1, 0] * xyz.X + GradingEngine.XyzToSrgb[1, 1] * xyz.Y +
                    GradingEngine.XyzToSrgb[1, 2] * xyz.Z;
            var b = GradingEngine.XyzToSrgb[2, 0] * xyz.X + GradingEngine.XyzToSrgb[2, 1] * xyz.Y +
                    GradingEngine.XyzToSrgb[2, 2] * xyz.Z;

            static byte Encode(double linear)
            {
                linear = Math.Clamp(linear, 0.0, 1.0);
                var encoded = linear <= 0.0031308
                    ? 12.92 * linear
                    : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
                return (byte)Math.Clamp((int)Math.Round(encoded * 255.0), 0, 255);
            }

            result.Add(new WhitePointReference(
                "D" + (kelvin / 100),
                kelvin,
                x, y, u, v,
                kelvin == 6500 ? 0 : u - WhitePointCalibration.D65U,
                kelvin == 6500 ? 0 : v - WhitePointCalibration.D65V,
                Encode(r), Encode(g), Encode(b)));
        }
        return result.AsReadOnly();
    }
}
