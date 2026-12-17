using System.Globalization;
using System.Text.Json;
using Lumen.Core.Grading;
using Lumen.Core.Rendering;
using Lumen.Core.Services;

var failures = new List<string>();

void Check(bool condition, string message)
{
    if (!condition)
    {
        failures.Add(message);
        Console.WriteLine("FAIL: " + message);
    }
}

static (double X, double Y, double Z) RgbToXyz(double r, double g, double b) => (
    0.4124564 * r + 0.3575761 * g + 0.1804375 * b,
    0.2126729 * r + 0.7151522 * g + 0.0721750 * b,
    0.0193339 * r + 0.1191920 * g + 0.9503041 * b);

static (double U, double V) XyzToUv((double X, double Y, double Z) xyz)
{
    var d = xyz.X + 15 * xyz.Y + 3 * xyz.Z;
    return (4 * xyz.X / d, 9 * xyz.Y / d);
}

static double Distance((double U, double V) a, (double U, double V) b) =>
    Math.Sqrt((a.U - b.U) * (a.U - b.U) + (a.V - b.V) * (a.V - b.V));

var whiteBalance = new WhitePointCalibration();
Check(whiteBalance.IsIdentity, "new calibration is identity");
Check(Math.Abs(GradingEngine.WhitePointPeakScale(whiteBalance) - 1) < 1e-12, "identity retains 100% peak");
var d65 = RgbToXyz(1, 1, 1);
var d65Uv = XyzToUv(d65);
Check(Distance(d65Uv, (WhitePointCalibration.D65U, WhitePointCalibration.D65V)) < 1e-8,
    $"D65 constants agree with sRGB matrix: {d65Uv}");

// Chromaticity chart coordinates. The chart is labelled in CIE 1931 xy while
// the calibration controls stay in CIE 1976 u'v'; both must denote one target.
{
    var d65Xy = WhitePointCalibration.UvToXy(WhitePointCalibration.D65U, WhitePointCalibration.D65V);
    Check(Math.Abs(d65Xy.X - 0.3127266) < 2e-7 && Math.Abs(d65Xy.Y - 0.3290232) < 2e-7,
        $"D65 xy is the standard sRGB white point: ({d65Xy.X:F7}, {d65Xy.Y:F7})");
    var backUv = WhitePointCalibration.XyToUv(d65Xy.X, d65Xy.Y);
    Check(Distance(backUv, (WhitePointCalibration.D65U, WhitePointCalibration.D65V)) < 1e-12,
        "D65 xy → u′v′ round-trip is exact to floating-point precision");
    foreach (var (du, dv) in new[] { (-0.02, -0.02), (-0.02, 0.02), (0.02, -0.02), (0.02, 0.02), (0.006, -0.004) })
    {
        var (x, y) = WhitePointCalibration.UvToXy(WhitePointCalibration.D65U + du,
            WhitePointCalibration.D65V + dv);
        var (u, v) = WhitePointCalibration.XyToUv(x, y);
        Check(Math.Abs(u - (WhitePointCalibration.D65U + du)) < 1e-12 &&
              Math.Abs(v - (WhitePointCalibration.D65V + dv)) < 1e-12,
            $"chart round-trip for Δu′={du}, Δv′={dv}");
    }
    foreach (var daylight in WhitePointReferenceLibrary.Daylight)
    {
        var converted = WhitePointCalibration.XyToUv(daylight.X, daylight.Y);
        Check(Distance(converted, (daylight.U, daylight.V)) < 1e-12,
            $"{daylight.Name} lies on the same xy/u′v′ daylight locus");
        Check(daylight.X is > 0.27 and < 0.36 && daylight.Y is > 0.288 and < 0.376,
            $"{daylight.Name} is inside the chromaticity chart window");
    }
}

// Daylight reference chips on the white-point visual card.
{
    var refs = WhitePointReferenceLibrary.Daylight;
    Check(refs.Count == 5, "five daylight references are available");
    Check(string.Join(",", refs.Select(r => r.Name)) == "D55,D60,D65,D70,D75", "daylight names are D55..D75");
    var expectedBytes = new (int R, int G, int B)[] { (251, 239, 220), (245, 239, 231), (240, 240, 240), (236, 240, 248), (232, 241, 255) };
    var commonY = (double)GradingEngine.SrgbToLinear(240 / 255f);
    for (var i = 0; i < refs.Count; i++)
    {
        var r = refs[i];
        Check(r.Red == expectedBytes[i].R && r.Green == expectedBytes[i].G && r.Blue == expectedBytes[i].B,
            $"{r.Name} nominal sRGB is ({r.Red},{r.Green},{r.Blue})");
        Check(r.Kelvin == 5500 + i * 500 && r.KelvinLabel == $"{r.Kelvin} K", $"{r.Name} Kelvin label");
        var y = 0.2126729 * GradingEngine.SrgbToLinear(r.Red / 255f) +
                0.7151522 * GradingEngine.SrgbToLinear(r.Green / 255f) +
                0.0721750 * GradingEngine.SrgbToLinear(r.Blue / 255f);
        // 8-bit sRGB rounding moves each swatch's luminance by at most a few
        // tenths of one percent while preserving its chromaticity.
        Check(Math.Abs(y - commonY) < 0.004, $"{r.Name} fits the common-luminance comparison ({y:F4} vs {commonY:F4})");
        if (i > 0)
        {
            Check(r.Red <= refs[i - 1].Red && r.Green >= refs[i - 1].Green && r.Blue >= refs[i - 1].Blue,
                $"{r.Name} is no warmer than {refs[i - 1].Name}");
        }
        var balance = new WhitePointCalibration { DeltaU = r.DeltaU, DeltaV = r.DeltaV };
        balance.Clamp();
        Check(Math.Abs(balance.DeltaU - r.DeltaU) < 1e-12 && Math.Abs(balance.DeltaV - r.DeltaV) < 1e-12,
            $"{r.Name} target fits calibration range");
        float rr = 1, gg = 1, bb = 1;
        GradingEngine.ApplyLinear(new AdjustmentParams(), ref rr, ref gg, ref bb, balance);
        var error = Distance(XyzToUv(RgbToXyz(rr, gg, bb)), (r.U, r.V));
        Check(error < 2e-6, $"{r.Name} target reaches its daylight chromaticity (error {error:E2})");
        Console.WriteLine($"{r.Name}: xy=({r.X:F5},{r.Y:F5}) uv=({r.U:F5},{r.V:F5}) sRGB=({r.Red},{r.Green},{r.Blue}) Y={y:F5}");
    }
}

var cases = new (double U, double V)[]
{
    (0.0053, -0.0049),   // close to the saved Tint +30 compensation
    (0.006, 0.0),
    (0.0, -0.006),
    (-0.006, 0.0),
    (0.0, 0.006),
    (0.010, 0.004),
    (-0.010, -0.005),
    (0.020, -0.020),
    (-0.020, 0.020),
};

foreach (var (du, dv) in cases)
{
    var balance = new WhitePointCalibration { DeltaU = du, DeltaV = dv };
    var target = (U: WhitePointCalibration.D65U + du, V: WhitePointCalibration.D65V + dv);
    var peak = GradingEngine.WhitePointPeakScale(balance);
    Check(peak > 0.5 && peak <= 1.0 + 1e-12, $"peak scale {peak} in (0.5,1] for {du},{dv}");

    foreach (var flavor in new[] { LutFlavor.Sdr, LutFlavor.Hdr })
    {
        for (var level = 1; level <= 16; level++)
        {
            var gray = level / 16f;
            var r = gray; var g = gray; var b = gray;
            GradingEngine.ApplyLinear(new AdjustmentParams(), ref r, ref g, ref b, balance, flavor);
            var uv = XyzToUv(RgbToXyz(r, g, b));
            var error = Distance(uv, target);
            Check(error < 2e-6, $"{flavor} neutral {gray:0.000} reaches target {target}: error {error:E2}, uv {uv}");
            Check(Math.Abs(RgbToXyz(r, g, b).Y - gray * peak) < 2e-5,
                $"{flavor} neutral {gray:0.000} luminance equals peak-scaled input");
            if (flavor == LutFlavor.Sdr)
            {
                Check(r >= 0 && r <= 1.00001 && g >= 0 && g <= 1.00001 && b >= 0 && b <= 1.00001,
                    $"SDR neutral {gray:0.000} stays in gamut: ({r},{g},{b})");
            }
        }
    }

    // Full SDR cube: the bounded transform must not hard-clip and must keep
    // luminance when it has to roll a negative channel toward neutral.
    var max = 0f;
    var min = 1f;
    var worstY = 0.0;
    for (var ir = 0; ir <= 8; ir++)
    for (var ig = 0; ig <= 8; ig++)
    for (var ib = 0; ib <= 8; ib++)
    {
        var r = ir / 8f; var g = ig / 8f; var b = ib / 8f;
        // HDR uses the same matrix without SDR gamut compression, so it gives
        // us the unclipped reference luminance for this check.
        var hr = r; var hg = g; var hb = b;
        GradingEngine.ApplyLinear(new AdjustmentParams(), ref hr, ref hg, ref hb, balance, LutFlavor.Hdr);
        var beforeY = RgbToXyz(hr, hg, hb).Y;
        GradingEngine.ApplyLinear(new AdjustmentParams(), ref r, ref g, ref b, balance, LutFlavor.Sdr);
        max = Math.Max(max, Math.Max(r, Math.Max(g, b)));
        min = Math.Min(min, Math.Min(r, Math.Min(g, b)));
        worstY = Math.Max(worstY, Math.Abs(RgbToXyz(r, g, b).Y - beforeY));
    }
    Check(max <= 1.00002 && min >= -1e-6, $"SDR cube in gamut for {du},{dv}: [{min},{max}]");
    Check(worstY < 2e-4, $"SDR gamut rolloff preserves luminance for {du},{dv}: max error {worstY:E2}");

    // Check the actual LUT endpoint (RGB 255) in the SDR encoded path.
    var lut = GradingEngine.BuildLut(new AdjustmentParams(), LutFlavor.Sdr, balance);
    const int n = GradingEngine.LutSize;
    var lastIndex = (((n - 1) * n + (n - 1)) * n + (n - 1)) * 4;
    var er = GradingEngine.SrgbToLinear(lut[lastIndex]);
    var eg = GradingEngine.SrgbToLinear(lut[lastIndex + 1]);
    var eb = GradingEngine.SrgbToLinear(lut[lastIndex + 2]);
    var endpointError = Distance(XyzToUv(RgbToXyz(er, eg, eb)), target);
    Check(endpointError < 5e-5, $"SDR LUT endpoint {du},{dv} reaches target: error {endpointError:E2}");
    Check(Math.Abs(Math.Max(er, Math.Max(eg, eb)) - 1.0) < 2e-4,
        $"SDR endpoint uses full available peak rather than clipping: ({er},{eg},{eb})");

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"delta=({du:+0.0000;-0.0000},{dv:+0.0000;-0.0000}) peak={peak * 100:0.00}% endpointUVerr={endpointError:E2} cubeYerr={worstY:E2}"));
}

// Chroma protection: neutrals get the full correction, saturated primaries
// remain untouched at 100. This mode is deliberately not called calibration.
{
    var full = new WhitePointCalibration { DeltaU = 0.006, DeltaV = -0.005, ChromaProtection = 0 };
    var protectedMode = full.Clone();
    protectedMode.ChromaProtection = 100;
    var sr0 = 1f; var sg0 = 1f; var sb0 = 1f;
    GradingEngine.ApplyLinear(new AdjustmentParams(), ref sr0, ref sg0, ref sb0, protectedMode);
    var suv = XyzToUv(RgbToXyz(sr0, sg0, sb0));
    Check(Distance(suv, (full.DeltaU + WhitePointCalibration.D65U, full.DeltaV + WhitePointCalibration.D65V)) < 1e-5,
        "protected mode still applies full correction to neutral white");
    foreach (var primary in new[] { (1f, 0f, 0f), (0f, 1f, 0f), (0f, 0f, 1f) })
    {
        var r = primary.Item1; var g = primary.Item2; var b = primary.Item3;
        GradingEngine.ApplyLinear(new AdjustmentParams(), ref r, ref g, ref b, protectedMode);
        Check(Math.Abs(r - primary.Item1) < 2e-5 && Math.Abs(g - primary.Item2) < 2e-5 && Math.Abs(b - primary.Item3) < 2e-5,
            $"protected mode keeps primary {primary}: got ({r},{g},{b})");
    }
}

// Existing creative parameters must still behave as before when no
// calibration is supplied, and the calibration is independent of the preset
// snapshot type.
{
    var old = new AdjustmentParams { Exposure = 0.2, Saturation = 8, Contrast = 10 };
    var without = GradingEngine.BuildLut(old, LutFlavor.Sdr);
    var withIdentity = GradingEngine.BuildLut(old, LutFlavor.Sdr, new WhitePointCalibration());
    Check(without.SequenceEqual(withIdentity), "identity calibration leaves the old LUT bit-identical");
    var snapshot = old.Clone();
    snapshot.Exposure = 0;
    Check(Math.Abs(old.Exposure - 0.2) < 1e-12, "cloning a preset snapshot does not share mutable calibration state");
}

// Image comparison preview: the generic rasterizer shares the SDR LUT math
// with the live pipeline and works for arbitrary dimensions.
{
    var source = new byte[] { 10, 80, 200, 255, 240, 200, 80, 255, 120, 120, 120, 255 };
    var identity = GradingEngine.BuildIdentityLut(LutFlavor.Sdr);
    var same = ImagePreviewRenderer.Render(source, 3, 1, identity);
    Check(same.SequenceEqual(source), "image preview with identity LUT preserves BGRA pixels");
    var exposed = ImagePreviewRenderer.Render(source, 3, 1, GradingEngine.BuildLut(new AdjustmentParams { Exposure = 0.5 }, LutFlavor.Sdr));
    Check(!exposed.SequenceEqual(source) && exposed[2] > source[2],
        "image preview applies the grading LUT and preserves channel order");
    Check(exposed[3] == 255 && exposed[7] == 255 && exposed[11] == 255, "rendered comparison pixels are opaque");
    var valid = true;
    try { ImagePreviewRenderer.Render(source, 4, 1, identity); valid = false; } catch (ArgumentException) { }
    Check(valid, "image preview rejects mismatched buffer dimensions");
}

// Persistence defaults and round-trip of both SDR/HDR slots.
{
    var state = new PersistedState
    {
        Version = 3,
        Monitors =
        {
            new PersistedMonitorState
            {
                IdentityKey = "test",
                SdrWhitePoint = new WhitePointCalibration { DeltaU = 0.0012, DeltaV = -0.0006, ChromaProtection = 35 },
                HdrWhitePoint = new WhitePointCalibration { DeltaU = -0.002, DeltaV = 0.001, ChromaProtection = 10 },
            },
        },
    };
    var json = JsonSerializer.Serialize(state);
    var back = JsonSerializer.Deserialize<PersistedState>(json)!;
    Check(back.Monitors[0].SdrWhitePoint.DeltaU == 0.0012 && back.Monitors[0].SdrWhitePoint.ChromaProtection == 35,
        "SDR white point persists");
    Check(back.Monitors[0].HdrWhitePoint.DeltaU == -0.002 && back.Monitors[0].HdrWhitePoint.DeltaV == 0.001,
        "HDR white point persists separately");
    var legacy = JsonSerializer.Deserialize<PersistedState>("{\"Version\":2,\"Monitors\":[{\"IdentityKey\":\"old\",\"Params\":{}}]}")!;
    Check(legacy.Monitors[0].SdrWhitePoint is not null && legacy.Monitors[0].SdrWhitePoint.IsIdentity &&
          legacy.Monitors[0].HdrWhitePoint is not null && legacy.Monitors[0].HdrWhitePoint.IsIdentity,
        "legacy JSON receives identity white-point defaults for both modes");
}

if (failures.Count > 0)
{
    Console.WriteLine($"\n{failures.Count} check(s) failed.");
    return 1;
}
Console.WriteLine("\nAll white-point checks passed.");
return 0;
