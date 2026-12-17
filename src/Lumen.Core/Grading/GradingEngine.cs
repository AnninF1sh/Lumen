namespace Lumen.Core.Grading;

public enum LutFlavor
{
    Sdr,
    Hdr,
}

/// <summary>
/// Builds the 3D LUTs applied by the DWM hook. Coordinates follow the Iridas
/// .cube convention: R varies fastest, then G, then B, and every entry has four
/// floats (RGBA).
///
/// SDR LUTs live in sRGB-encoded space. HDR LUTs live in BT.2020 + ST 2084 (PQ)
/// space, matching the HDR shader path in the filter DLL. The actual
/// grading math runs in linear scRGB / BT.709, so white balance, hue rotation
/// and saturation behave the same on both SDR and HDR outputs.
/// </summary>
public static class GradingEngine
{
    public const int LutSize = 33;
    public const int LutFloatsPerSlot = LutSize * LutSize * LutSize * 4;
    private const double Pivot = 0.18;
    private const double RefKelvin = 6500.0;
    private const double MinKelvin = 3500.0;
    private const double MaxKelvin = 10000.0;

    private static float[]? _identitySdr;
    private static float[]? _identityHdr;
    private static readonly object IdentityGate = new();

    private static readonly double[,] SrgbToXyz =
    {
        { 0.4124564, 0.3575761, 0.1804375 },
        { 0.2126729, 0.7151522, 0.0721750 },
        { 0.0193339, 0.1191920, 0.9503041 },
    };

    internal static readonly double[,] XyzToSrgb =
    {
        { 3.2404542, -1.5371385, -0.4985314 },
        { -0.9692660, 1.8760108, 0.0415560 },
        { 0.0556434, -0.2040259, 1.0572252 },
    };

    // Linear sRGB (BT.709 primaries, D65) <-> linear BT.2020. Both sides use
    // the same relative scale (1.0 = 80 nits for DWM scRGB).
    private static readonly double[,] ScrgbToBt2100 =
    {
        { 0.6274039, 0.3292830, 0.0433131 },
        { 0.0690973, 0.9195404, 0.0113623 },
        { 0.0163914, 0.0880133, 0.8955953 },
    };

    private static readonly double[,] Bt2100ToScrgb =
    {
        { 1.6604910, -0.5876411, -0.0728499 },
        { -0.1245505, 1.1328999, -0.0083494 },
        { -0.0181508, -0.1005789, 1.1187297 },
    };

    // CAT16 cone-response space (CIE 2016). A white-point change is applied as
    // a von Kries-type adaptation in this space instead of three arbitrary
    // per-channel stretches. Both matrices are on the same XYZ scale.
    private static readonly double[,] Cat16 =
    {
        { 0.401288, 0.650173, -0.051461 },
        { -0.250268, 1.204414, 0.045854 },
        { -0.002079, 0.048952, 0.953127 },
    };

    private static readonly double[,] Cat16Inverse =
    {
        { 1.862067855087, -1.011254630532, 0.149186775444 },
        { 0.387526543236, 0.621447441931, -0.008973985168 },
        { -0.015841498849, -0.034122938029, 1.049964436878 },
    };

    public static int KelvinFromTemperatureSlider(double slider)
    {
        slider = Math.Clamp(slider, -100, 100);
        var baseMired = 1e6 / RefKelvin;
        double mired;
        if (slider >= 0)
        {
            // Warmer = lower colour temperature.
            mired = baseMired + slider / 100.0 * (1e6 / MinKelvin - baseMired);
        }
        else
        {
            mired = baseMired + slider / 100.0 * (baseMired - 1e6 / MaxKelvin);
        }
        return (int)Math.Round(1e6 / mired);
    }

    public static double TemperatureSliderFromKelvin(double kelvin)
    {
        kelvin = Math.Clamp(kelvin, MinKelvin, MaxKelvin);
        var baseMired = 1e6 / RefKelvin;
        var mired = 1e6 / kelvin;
        if (mired >= baseMired)
        {
            return (mired - baseMired) / (1e6 / MinKelvin - baseMired) * 100.0;
        }
        return (mired - baseMired) / (baseMired - 1e6 / MaxKelvin) * 100.0;
    }

    /// <summary>
    /// UI-facing temperature offset in Kelvin relative to the 6500 K neutral
    /// point. Positive values are warmer (a lower physical colour temperature),
    /// matching the direction of the Lightroom temperature slider. The usable
    /// range is -3500 K (cool, 10,000 K physical) to +3000 K (warm, 3500 K).
    /// </summary>
    public static double TemperatureOffsetKelvinFromSlider(double slider) =>
        RefKelvin - KelvinFromTemperatureSlider(slider);

    public static double TemperatureSliderFromOffsetKelvin(double offsetKelvin) =>
        TemperatureSliderFromKelvin(RefKelvin - offsetKelvin);

    public static float[] BuildLut(AdjustmentParams p, LutFlavor flavor, WhitePointCalibration? whitePoint = null)
    {
        if (p.IsNeutral && (whitePoint is null || whitePoint.IsIdentity))
        {
            return BuildIdentityLut(flavor);
        }

        var compiled = CompiledParams.Create(p, flavor, whitePoint);
        var lut = new float[LutFloatsPerSlot];
        var size = LutSize;
        var scale = 1.0f / (size - 1);
        var total = size * size * size;

        Parallel.For(0, total, index =>
        {
            var rIndex = index % size;
            var gIndex = (index / size) % size;
            var bIndex = index / (size * size);
            var r = rIndex * scale;
            var g = gIndex * scale;
            var b = bIndex * scale;

            float outR, outG, outB;
            if (flavor == LutFlavor.Sdr)
            {
                var lr = SrgbToLinear(r);
                var lg = SrgbToLinear(g);
                var lb = SrgbToLinear(b);
                compiled.Transform(ref lr, ref lg, ref lb);
                outR = LinearToSrgb(lr);
                outG = LinearToSrgb(lg);
                outB = LinearToSrgb(lb);
            }
            else
            {
                // PQ signal -> linear BT.2020 (normalized to 10,000 nits) ->
                // linear scRGB (1.0 = 80 nits).
                var yR = PqToLinear(r) * (PqPeak / ScrgbWhiteNits);
                var yG = PqToLinear(g) * (PqPeak / ScrgbWhiteNits);
                var yB = PqToLinear(b) * (PqPeak / ScrgbWhiteNits);
                var lr = (float)(Bt2100ToScrgb[0, 0] * yR + Bt2100ToScrgb[0, 1] * yG + Bt2100ToScrgb[0, 2] * yB);
                var lg = (float)(Bt2100ToScrgb[1, 0] * yR + Bt2100ToScrgb[1, 1] * yG + Bt2100ToScrgb[1, 2] * yB);
                var lb = (float)(Bt2100ToScrgb[2, 0] * yR + Bt2100ToScrgb[2, 1] * yG + Bt2100ToScrgb[2, 2] * yB);
                compiled.Transform(ref lr, ref lg, ref lb);
                // scRGB -> linear BT.2020 (80-nit scale) -> 10,000-nit scale ->
                // PQ signal.
                var br = ScrgbToBt2100[0, 0] * lr + ScrgbToBt2100[0, 1] * lg + ScrgbToBt2100[0, 2] * lb;
                var bg = ScrgbToBt2100[1, 0] * lr + ScrgbToBt2100[1, 1] * lg + ScrgbToBt2100[1, 2] * lb;
                var bb = ScrgbToBt2100[2, 0] * lr + ScrgbToBt2100[2, 1] * lg + ScrgbToBt2100[2, 2] * lb;
                outR = (float)LinearToPq(Math.Clamp(br * (ScrgbWhiteNits / PqPeak), 0.0, 1.0));
                outG = (float)LinearToPq(Math.Clamp(bg * (ScrgbWhiteNits / PqPeak), 0.0, 1.0));
                outB = (float)LinearToPq(Math.Clamp(bb * (ScrgbWhiteNits / PqPeak), 0.0, 1.0));
            }

            var o = index * 4;
            lut[o] = Math.Clamp(outR, 0f, 1f);
            lut[o + 1] = Math.Clamp(outG, 0f, 1f);
            lut[o + 2] = Math.Clamp(outB, 0f, 1f);
            lut[o + 3] = 1f;
        });

        return lut;
    }

    /// <summary>
    /// Applies the same linear-light transform that BuildLut bakes into the LUT.
    /// Useful for diagnostics and tests. Input and output are linear scRGB
    /// values (1.0 = 80 nits) for both SDR and HDR grading.
    /// </summary>
    public static void ApplyLinear(AdjustmentParams p, ref float r, ref float g, ref float b,
        WhitePointCalibration? whitePoint = null, LutFlavor flavor = LutFlavor.Sdr)
    {
        var compiled = CompiledParams.Create(p, flavor, whitePoint);
        compiled.Transform(ref r, ref g, ref b);
    }

    /// <summary>
    /// Fraction of SDR peak white left after reserving headroom for the
    /// white-point matrix. A tint that needs a channel above 1 is implemented
    /// by lowering the other channels, never by clipping at full white.
    /// </summary>
    public static double WhitePointPeakScale(WhitePointCalibration balance)
    {
        return BuildWhitePointSolution(balance).PeakScale;
    }

    public static double TargetWhiteU(WhitePointCalibration balance) =>
        WhitePointCalibration.D65U + Math.Clamp(balance.DeltaU,
            WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU);

    public static double TargetWhiteV(WhitePointCalibration balance) =>
        WhitePointCalibration.D65V + Math.Clamp(balance.DeltaV,
            WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV);

    private static double[] XyzFromUv(double u, double v)
    {
        // CIE 1976 u'v', normalized to Y = 1.
        var denominator = 9.0 / Math.Max(v, 1e-9);
        var x = 0.25 * u * denominator;
        var z = (denominator - 15.0 - x) / 3.0;
        return new[] { x, 1.0, Math.Max(0.0, z) };
    }

    private static double[] MultiplyVector(double[,] m, double[] v) => new[]
    {
        m[0, 0] * v[0] + m[0, 1] * v[1] + m[0, 2] * v[2],
        m[1, 0] * v[0] + m[1, 1] * v[1] + m[1, 2] * v[2],
        m[2, 0] * v[0] + m[2, 1] * v[1] + m[2, 2] * v[2],
    };

    private sealed class WhitePointSolution
    {
        public double[,] Matrix { get; init; } = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        public double PeakScale { get; init; } = 1.0;
    }

    private static WhitePointSolution BuildWhitePointSolution(WhitePointCalibration source)
    {
        var balance = source.Clone();
        balance.Clamp();
        if (balance.IsIdentity)
        {
            return new WhitePointSolution();
        }

        var sourceXyz = XyzFromUv(WhitePointCalibration.D65U, WhitePointCalibration.D65V);
        var targetXyz = XyzFromUv(TargetWhiteU(balance), TargetWhiteV(balance));
        var sourceLms = MultiplyVector(Cat16, sourceXyz);
        var targetLms = MultiplyVector(Cat16, targetXyz);
        var adaptation = new double[3, 3];

        // adaptation = CAT16^-1 * diag(targetLms/sourceLms) * CAT16.
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                var sum = 0.0;
                for (var k = 0; k < 3; k++)
                {
                    sum += Cat16Inverse[i, k] * (targetLms[k] / sourceLms[k]) * Cat16[k, j];
                }
                adaptation[i, j] = sum;
            }
        }

        var rgbMatrix = Multiply(XyzToSrgb, Multiply(adaptation, SrgbToXyz));

        // Trim tiny numerical drift so that the target white has Y = 1 before
        // peak headroom is reserved.
        var whiteR = rgbMatrix[0, 0] + rgbMatrix[0, 1] + rgbMatrix[0, 2];
        var whiteG = rgbMatrix[1, 0] + rgbMatrix[1, 1] + rgbMatrix[1, 2];
        var whiteB = rgbMatrix[2, 0] + rgbMatrix[2, 1] + rgbMatrix[2, 2];
        var whiteY = 0.2126729 * whiteR + 0.7151522 * whiteG + 0.0721750 * whiteB;
        if (Math.Abs(whiteY) < 1e-12)
        {
            return new WhitePointSolution();
        }
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                rgbMatrix[i, j] /= whiteY;
            }
        }

        // Maximum possible SDR channel value over the whole RGB cube. Scaling
        // by this value leaves every channel in [0,1] before the soft gamut
        // compression; pure white then lies exactly on its target chromaticity.
        var peak = 0.0;
        for (var i = 0; i < 3; i++)
        {
            var positiveSum = 0.0;
            for (var j = 0; j < 3; j++)
            {
                positiveSum += Math.Max(0.0, rgbMatrix[i, j]);
            }
            peak = Math.Max(peak, positiveSum);
        }
        var peakScale = 1.0 / Math.Max(1.0, peak);
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                rgbMatrix[i, j] *= peakScale;
            }
        }
        return new WhitePointSolution { Matrix = rgbMatrix, PeakScale = peakScale };
    }

    public static float[] BuildIdentityLut(LutFlavor flavor)
    {
        lock (IdentityGate)
        {
            if (flavor == LutFlavor.Sdr)
            {
                return _identitySdr ??= BuildRawIdentity();
            }
            return _identityHdr ??= BuildRawIdentity();
        }
    }

    private static float[] BuildRawIdentity()
    {
        var lut = new float[LutFloatsPerSlot];
        var size = LutSize;
        var scale = 1.0f / (size - 1);
        var index = 0;
        for (var b = 0; b < size; b++)
        {
            for (var g = 0; g < size; g++)
            {
                for (var r = 0; r < size; r++)
                {
                    lut[index++] = r * scale;
                    lut[index++] = g * scale;
                    lut[index++] = b * scale;
                    lut[index++] = 1f;
                }
            }
        }
        return lut;
    }

    public static float SrgbToLinear(float value)
    {
        if (value <= 0.04045f) return value / 12.92f;
        return MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
    }

    public static float LinearToSrgb(float value)
    {
        if (value <= 0f) return 0f;
        if (value <= 0.0031308f) return value * 12.92f;
        return 1.055f * MathF.Pow(value, 1f / 2.4f) - 0.055f;
    }

    // ---- ST 2084 (PQ) ----------------------------------------------------

    private const double PqM1 = 2610.0 / 16384.0;
    private const double PqM2 = 2523.0 / 4096.0 * 128.0;
    private const double PqC1 = 3424.0 / 4096.0;
    private const double PqC2 = 2413.0 / 4096.0 * 32.0;
    private const double PqC3 = 2392.0 / 4096.0 * 32.0;
    private const double PqPeak = 10000.0;
    private const double ScrgbWhiteNits = 80.0;

    public static double PqToLinear(double signal)
    {
        signal = Math.Clamp(signal, 0.0, 1.0);
        var p = Math.Pow(signal, 1.0 / PqM2);
        var numerator = Math.Max(p - PqC1, 0.0);
        var denominator = PqC2 - PqC3 * p;
        if (denominator <= 0) return 0;
        return Math.Pow(numerator / denominator, 1.0 / PqM1);
    }

    public static double LinearToPq(double linear)
    {
        linear = Math.Clamp(linear, 0.0, 1.0);
        var p = Math.Pow(linear, PqM1);
        var value = (PqC1 + PqC2 * p) / (1.0 + PqC3 * p);
        return Math.Pow(value, PqM2);
    }

    private static (double X, double Y) CctToXy(double kelvin)
    {
        // Blend the Planckian locus (below 4000 K) into the CIE daylight locus
        // to avoid a visible jump at the hand-off.
        var blend = SmoothStep((kelvin - 3700.0) / (4500.0 - 3700.0));
        var (px, py) = PlanckianXy(kelvin);
        var (dx, dy) = DaylightXy(kelvin);
        return (px + (dx - px) * blend, py + (dy - py) * blend);
    }

    private static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private static (double X, double Y) PlanckianXy(double kelvin)
    {
        var t = Math.Clamp(kelvin, 1667.0, 10000.0);
        var t2 = t * t;
        var t3 = t2 * t;
        var x = -0.2661239e9 / t3 - 0.2343580e6 / t2 + 0.8776956e3 / t + 0.179910;
        double y;
        if (t <= 2222.0)
        {
            y = -0.9549476 * x * x * x - 1.37418593 * x * x + 2.09137015 * x - 0.16748867;
        }
        else
        {
            y = 3.0817580 * x * x * x - 5.87338670 * x * x + 3.75112997 * x - 0.37001483;
        }
        return (x, y);
    }

    internal static (double X, double Y) DaylightXy(double kelvin)
    {
        var t = Math.Clamp(kelvin, 4000.0, 25000.0);
        var t2 = t * t;
        var t3 = t2 * t;
        double x;
        if (t <= 7000.0)
        {
            x = -4.6070e9 / t3 + 2.9678e6 / t2 + 0.09911e3 / t + 0.244063;
        }
        else
        {
            x = -2.0064e9 / t3 + 1.9018e6 / t2 + 0.24748e3 / t + 0.237040;
        }
        var y = -3.000 * x * x + 2.870 * x - 0.275;
        return (x, y);
    }

    private static (double R, double G, double B) WhitePointRgb(double kelvin)
    {
        var (x, y) = CctToXy(kelvin);
        var invY = 1.0 / Math.Max(y, 1e-6);
        var xyzX = x * invY;
        var xyzY = 1.0;
        var xyzZ = (1.0 - x - y) * invY;
        var r = XyzToSrgb[0, 0] * xyzX + XyzToSrgb[0, 1] * xyzY + XyzToSrgb[0, 2] * xyzZ;
        var g = XyzToSrgb[1, 0] * xyzX + XyzToSrgb[1, 1] * xyzY + XyzToSrgb[1, 2] * xyzZ;
        var b = XyzToSrgb[2, 0] * xyzX + XyzToSrgb[2, 1] * xyzY + XyzToSrgb[2, 2] * xyzZ;
        return (r, g, b);
    }

    private static (double R, double G, double B) WhiteBalanceGains(AdjustmentParams p)
    {
        var kelvin = KelvinFromTemperatureSlider(p.Temperature);
        var rgb = WhitePointRgb(kelvin);
        var reference = WhitePointRgb(RefKelvin);
        var r = rgb.R / reference.R;
        var g = rgb.G / reference.G;
        var b = rgb.B / reference.B;

        var tint = Math.Clamp(p.Tint, -100, 100) / 100.0;
        r *= 1.0 + 0.10 * tint;
        g *= 1.0 - 0.25 * tint;
        b *= 1.0 + 0.10 * tint;

        // Keep neutral luminance constant while tinting.
        var luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
        if (luma > 1e-6)
        {
            r /= luma;
            g /= luma;
            b /= luma;
        }
        return (r, g, b);
    }

    private static double[,] BuildSaturationMatrix(double globalSat)
    {
        double[] l = { 0.2126, 0.7152, 0.0722 };
        var m = new double[3, 3];
        for (var row = 0; row < 3; row++)
        {
            for (var col = 0; col < 3; col++)
            {
                m[row, col] = (row == col ? globalSat : 0.0) + (1.0 - globalSat) * l[col];
            }
        }
        return m;
    }

    private static double[,] BuildHueMatrix(double degrees)
    {
        var radians = degrees * Math.PI / 180.0;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var kcb = 1.8556;
        var kcr = 1.5748;
        // RGB -> YCbCr (BT.709 luma)
        var fwd = new double[3, 3];
        fwd[0, 0] = 0.2126; fwd[0, 1] = 0.7152; fwd[0, 2] = 0.0722;
        fwd[1, 0] = -0.2126 / kcb; fwd[1, 1] = -0.7152 / kcb; fwd[1, 2] = (1.0 - 0.0722) / kcb;
        fwd[2, 0] = (1.0 - 0.2126) / kcr; fwd[2, 1] = -0.7152 / kcr; fwd[2, 2] = -0.0722 / kcr;
        // YCbCr -> RGB
        var inv = new double[3, 3];
        inv[0, 0] = 1.0; inv[0, 1] = 0.0; inv[0, 2] = kcr;
        inv[1, 0] = 1.0; inv[1, 1] = -0.187324; inv[1, 2] = -0.468124;
        inv[2, 0] = 1.0; inv[2, 1] = kcb; inv[2, 2] = 0.0;
        var rot = new double[3, 3];
        rot[0, 0] = 1; rot[1, 1] = cos; rot[1, 2] = -sin; rot[2, 1] = sin; rot[2, 2] = cos;
        return Multiply(inv, Multiply(rot, fwd));
    }

    private static double[,] Identity() => new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };

    private static double[,] Multiply(double[,] a, double[,] b)
    {
        var result = new double[3, 3];
        for (var i = 0; i < 3; i++)
        for (var j = 0; j < 3; j++)
        for (var k = 0; k < 3; k++)
            result[i, j] += a[i, k] * b[k, j];
        return result;
    }

    private sealed class CompiledParams
    {
        private float _gainR, _gainG, _gainB;
        private float _contrastExp;
        private bool _hasContrast;
        private bool _hasTone;
        private float _highlights, _shadows, _whites, _blacks;
        private bool _hasMatrix;
        private float _m00, _m01, _m02, _m10, _m11, _m12, _m20, _m21, _m22;
        private bool _hasColorAxes;
        private bool _hasWhitePoint;
        private bool _whitePointSoftGamut;
        private double _wp00, _wp01, _wp02, _wp10, _wp11, _wp12, _wp20, _wp21, _wp22;
        private double _chromaProtection;
        private readonly float[] _axisHue = new float[ColorAxes.Count];
        private readonly float[] _axisSaturation = new float[ColorAxes.Count];
        private readonly float[] _axisBrightness = new float[ColorAxes.Count];

        public static CompiledParams Create(AdjustmentParams p, LutFlavor flavor,
            WhitePointCalibration? whitePoint)
        {
            var c = new CompiledParams();
            if (whitePoint is not null && !whitePoint.IsIdentity)
            {
                var balance = whitePoint.Clone();
                balance.Clamp();
                var solution = BuildWhitePointSolution(balance);
                c._hasWhitePoint = true;
                c._whitePointSoftGamut = flavor == LutFlavor.Sdr;
                c._wp00 = solution.Matrix[0, 0]; c._wp01 = solution.Matrix[0, 1]; c._wp02 = solution.Matrix[0, 2];
                c._wp10 = solution.Matrix[1, 0]; c._wp11 = solution.Matrix[1, 1]; c._wp12 = solution.Matrix[1, 2];
                c._wp20 = solution.Matrix[2, 0]; c._wp21 = solution.Matrix[2, 1]; c._wp22 = solution.Matrix[2, 2];
                c._chromaProtection = balance.ChromaProtection / WhitePointCalibration.MaxChromaProtection;
            }

            var (wr, wg, wb) = WhiteBalanceGains(p);
            var exposure = Math.Pow(2.0, Math.Clamp(p.Exposure, -2, 2));
            c._gainR = (float)(wr * exposure);
            c._gainG = (float)(wg * exposure);
            c._gainB = (float)(wb * exposure);

            var contrast = Math.Clamp(p.Contrast, -100, 100) / 100.0;
            c._contrastExp = (float)(1.0 + contrast * 0.7);
            c._hasContrast = Math.Abs(contrast) > 1e-9;

            c._highlights = (float)(Math.Clamp(p.Highlights, -100, 100) / 100.0);
            c._shadows = (float)(Math.Clamp(p.Shadows, -100, 100) / 100.0);
            c._whites = (float)(Math.Clamp(p.Whites, -100, 100) / 100.0);
            c._blacks = (float)(Math.Clamp(p.Blacks, -100, 100) / 100.0);
            c._hasTone = Math.Abs(c._highlights) > 1e-9f || Math.Abs(c._shadows) > 1e-9f ||
                         Math.Abs(c._whites) > 1e-9f || Math.Abs(c._blacks) > 1e-9f;

            var globalSat = 1.0 + Math.Clamp(p.Saturation, -100, 100) / 100.0;

            var satMatrix = BuildSaturationMatrix(globalSat);
            var hueMatrix = Math.Abs(p.Hue) > 1e-9 ? BuildHueMatrix(Math.Clamp(p.Hue, -180, 180)) : Identity();
            var color = Multiply(hueMatrix, satMatrix);
            c._hasMatrix = Math.Abs(p.Hue) > 1e-9 || Math.Abs(globalSat - 1.0) > 1e-9;
            c._m00 = (float)color[0, 0]; c._m01 = (float)color[0, 1]; c._m02 = (float)color[0, 2];
            c._m10 = (float)color[1, 0]; c._m11 = (float)color[1, 1]; c._m12 = (float)color[1, 2];
            c._m20 = (float)color[2, 0]; c._m21 = (float)color[2, 1]; c._m22 = (float)color[2, 2];

            for (var i = 0; i < ColorAxes.Count; i++)
            {
                c._axisHue[i] = (float)Math.Clamp(AxisValue(p.ColorAxisHue, i),
                    -ColorAxes.MaxHueShift, ColorAxes.MaxHueShift);
                c._axisSaturation[i] = (float)(Math.Clamp(AxisValue(p.ColorAxisSaturation, i), -100, 100) / 100.0);
                c._axisBrightness[i] = (float)(Math.Clamp(AxisValue(p.ColorAxisBrightness, i), -100, 100) / 100.0);
                if (MathF.Abs(c._axisHue[i]) > 1e-9f ||
                    MathF.Abs(c._axisSaturation[i]) > 1e-9f ||
                    MathF.Abs(c._axisBrightness[i]) > 1e-9f)
                {
                    c._hasColorAxes = true;
                }
            }
            return c;
        }

        public void Transform(ref float r, ref float g, ref float b)
        {
            if (_hasWhitePoint)
            {
                ApplyWhitePoint(ref r, ref g, ref b);
            }

            r *= _gainR;
            g *= _gainG;
            b *= _gainB;

            if (_hasContrast)
            {
                r = Contrast(r, _contrastExp);
                g = Contrast(g, _contrastExp);
                b = Contrast(b, _contrastExp);
            }

            if (_hasTone)
            {
                ApplyTone(ref r, ref g, ref b);
            }

            if (_hasMatrix)
            {
                var nr = _m00 * r + _m01 * g + _m02 * b;
                var ng = _m10 * r + _m11 * g + _m12 * b;
                var nb = _m20 * r + _m21 * g + _m22 * b;
                r = nr; g = ng; b = nb;
            }

            if (_hasColorAxes)
            {
                ApplyColorAxes(ref r, ref g, ref b);
            }
        }

        // The white point is a calibration transform, not a creative grade:
        // run it first in linear light. CAT16 is anchored on D65 and maps the
        // signal white to the target u'v' at constant reference luminance
        // before the explicit peak-headroom scale embedded in the matrix.
        private void ApplyWhitePoint(ref float r, ref float g, ref float b)
        {
            var originalR = (double)r;
            var originalG = (double)g;
            var originalB = (double)b;
            var nr = _wp00 * originalR + _wp01 * originalG + _wp02 * originalB;
            var ng = _wp10 * originalR + _wp11 * originalG + _wp12 * originalB;
            var nb = _wp20 * originalR + _wp21 * originalG + _wp22 * originalB;

            if (_chromaProtection > 0)
            {
                var weight = 1.0 - _chromaProtection *
                    SmoothStep((OkLabChroma(originalR, originalG, originalB) - 0.03) / 0.09);
                nr = originalR + (nr - originalR) * weight;
                ng = originalG + (ng - originalG) * weight;
                nb = originalB + (nb - originalB) * weight;
            }

            if (_whitePointSoftGamut)
            {
                CompressToGamut(ref nr, ref ng, ref nb);
                r = (float)Math.Clamp(nr, 0.0, 1.0);
                g = (float)Math.Clamp(ng, 0.0, 1.0);
                b = (float)Math.Clamp(nb, 0.0, 1.0);
            }
            else
            {
                r = (float)nr;
                g = (float)ng;
                b = (float)nb;
            }
        }

        private static double SmoothStep(double value)
        {
            var t = Math.Clamp(value, 0.0, 1.0);
            return t * t * (3.0 - 2.0 * t);
        }

        private static double OkLabChroma(double r, double g, double b)
        {
            var l = 0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b;
            var m = 0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b;
            var s = 0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b;
            l = Math.Cbrt(l);
            m = Math.Cbrt(m);
            s = Math.Cbrt(s);
            var a = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s;
            var bb = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
            return Math.Sqrt(a * a + bb * bb);
        }

        // Bring an out-of-gamut colour toward neutral along constant
        // luminance. This avoids hue shifts from simply clamping negative
        // channels to zero. Used only for the bounded SDR transform; HDR keeps
        // its extended range and is bounded by the output PQ encoding.
        private static void CompressToGamut(ref double r, ref double g, ref double b)
        {
            var y = 0.2126729 * r + 0.7151522 * g + 0.0721750 * b;
            if (y <= 0.0)
            {
                r = g = b = 0.0;
                return;
            }

            var alpha = 1.0;
            CompressChannel(r, y);
            CompressChannel(g, y);
            CompressChannel(b, y);

            void CompressChannel(double c, double luminance)
            {
                if (c < 0.0)
                {
                    alpha = Math.Min(alpha, luminance / (luminance - c));
                }
                else if (c > 1.0)
                {
                    alpha = Math.Min(alpha, (1.0 - luminance) / (c - luminance));
                }
            }

            alpha = Math.Clamp(alpha, 0.0, 1.0);
            if (alpha < 1.0)
            {
                r = y + (r - y) * alpha;
                g = y + (g - y) * alpha;
                b = y + (b - y) * alpha;
            }
        }

        private static double AxisValue(double[]? values, int index) =>
            values is not null && index < values.Length ? values[index] : 0.0;

        // Monitor-style 12-axis colour controls. The hue masks are a smooth
        // partition of unity around the twelve hue centres; each pixel gets a
        // blend of its two neighbouring axes. Saturation scales Cb/Cr around
        // luma, so hue and luminance are preserved. Brightness scales luma and
        // chroma together. The saturation gate keeps neutral greys untouched.
        private void ApplyColorAxes(ref float r, ref float g, ref float b)
        {
            var max = MathF.Max(r, MathF.Max(g, b));
            if (max <= 1e-7f) return;
            var min = MathF.Min(r, MathF.Min(g, b));
            var delta = max - min;
            if (delta <= 1e-7f) return;

            var saturation = delta / max;
            // Keep neutral greys (and the interpolation grid around them)
            // essentially untouched; fully saturated colours get the full
            // correction once linear-light HSV saturation reaches 0.25.
            var gate = SmoothStep01((saturation - 0.05f) / 0.20f);
            if (gate <= 0f) return;

            // Axis names describe the colours seen on screen, so evaluate the
            // hue mask in display-referred sRGB. Linear-light hue makes warm
            // colours drift towards orange and blues towards sky blue, which
            // leaves some axes (e.g. 品红) almost no coverage in real content.
            var sr = LinearToSrgb(r);
            var sg = LinearToSrgb(g);
            var sb = LinearToSrgb(b);
            var srMax = MathF.Max(sr, MathF.Max(sg, sb));
            var srMin = MathF.Min(sr, MathF.Min(sg, sb));
            var srDelta = srMax - srMin;
            if (srDelta <= 1e-7f) return;

            float hue;
            if (srMax == sr)
            {
                hue = 60f * ((sg - sb) / srDelta);
                if (hue < 0f) hue += 360f;
            }
            else if (srMax == sg)
            {
                hue = 60f * ((sb - sr) / srDelta + 2f);
            }
            else
            {
                hue = 60f * ((sr - sg) / srDelta + 4f);
            }
            if (hue >= 360f) hue -= 360f;

            var position = hue / (float)ColorAxes.HueSpacing;
            var index0 = (int)MathF.Floor(position) % ColorAxes.Count;
            if (index0 < 0) index0 += ColorAxes.Count;
            var index1 = (index0 + 1) % ColorAxes.Count;
            var fraction = position - MathF.Floor(position);
            var weight0 = MathF.Cos(fraction * MathF.PI * 0.5f);
            weight0 *= weight0;
            var weight1 = 1f - weight0;

            var hueShift = (weight0 * _axisHue[index0] + weight1 * _axisHue[index1]) * gate;
            var saturationFactor = 1f +
                                   (weight0 * _axisSaturation[index0] + weight1 * _axisSaturation[index1]) * gate;
            var brightnessFactor = 1f +
                                   (weight0 * _axisBrightness[index0] + weight1 * _axisBrightness[index1]) * gate * 0.5f;
            if (MathF.Abs(hueShift) < 1e-5f &&
                MathF.Abs(saturationFactor - 1f) < 1e-5f &&
                MathF.Abs(brightnessFactor - 1f) < 1e-5f)
            {
                return;
            }

            var y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            var cb = (b - y) / 1.8556f;
            var cr = (r - y) / 1.5748f;
            if (MathF.Abs(hueShift) > 1e-5f)
            {
                var radians = hueShift * MathF.PI / 180f;
                var cos = MathF.Cos(radians);
                var sin = MathF.Sin(radians);
                var rotatedCb = cos * cb - sin * cr;
                var rotatedCr = sin * cb + cos * cr;
                cb = rotatedCb;
                cr = rotatedCr;
            }

            var chromaScale = saturationFactor * brightnessFactor;
            cb *= chromaScale;
            cr *= chromaScale;
            y *= brightnessFactor;
            r = y + 1.5748f * cr;
            g = y - 0.187324f * cb - 0.468124f * cr;
            b = y + 1.8556f * cb;
        }

        private static float Contrast(float x, float exp)
        {
            if (x <= 0f) return 0f;
            return (float)Pivot * MathF.Pow(x / (float)Pivot, exp);
        }

        // Lightroom-style tonal controls. The masks are evaluated in an
        // sRGB-like perceptual lightness derived from linear scRGB luminance.
        // The luminance ratio is applied to all three channels, so hue and
        // relative chroma are preserved while the output tone is pulled up or
        // down. Linear scRGB (1.0 = SDR white / 80 nits) is shared by the SDR
        // and HDR LUT paths, so the four controls behave the same way on both;
        // values above 1.0 (HDR highlights) simply continue past SDR white.
        private void ApplyTone(ref float r, ref float g, ref float b)
        {
            var luminance = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            if (luminance < 0f) luminance = 0f;

            var v = LinearToSrgb(luminance);
            var blackMask = 1f - SmoothStep01(v / 0.30f);
            var shadowMask = SmoothStep01(v / 0.18f) * (1f - SmoothStep01((v - 0.35f) / 0.30f));
            var highlightMask = SmoothStep01((v - 0.40f) / 0.30f) *
                                (1f - SmoothStep01((v - 1.15f) / 0.65f));
            var whiteMask = SmoothStep01((v - 0.65f) / 0.35f);

            const float blackAmount = 0.10f;
            const float shadowAmount = 0.16f;
            const float highlightAmount = 0.16f;
            const float whiteAmount = 0.16f;
            var shifted = v + blackAmount * _blacks * blackMask +
                          shadowAmount * _shadows * shadowMask +
                          highlightAmount * _highlights * highlightMask +
                          whiteAmount * _whites * whiteMask;
            if (shifted < 0f) shifted = 0f;
            var newLuminance = SrgbToLinear(shifted);

            if (luminance <= 1e-7f)
            {
                // Pure black has no ratios to preserve. A positive Blacks /
                // Whites value still lifts it to a neutral shadow value.
                if (newLuminance > 0f)
                {
                    r = newLuminance;
                    g = newLuminance;
                    b = newLuminance;
                }
                return;
            }

            var gain = newLuminance / luminance;
            r *= gain;
            g *= gain;
            b *= gain;
        }

        private static float SmoothStep01(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }
}
