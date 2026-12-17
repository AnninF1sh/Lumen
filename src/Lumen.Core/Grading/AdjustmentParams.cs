using System.Text.Json.Serialization;

namespace Lumen.Core.Grading;

/// <summary>
/// Lightroom-style grading parameters. The ranges are also used by the UI
/// sliders; values are relative and the neutral value is always zero.
/// </summary>
public sealed class AdjustmentParams
{
    // Temperature is the internal relative slider value (-100..+100). The UI
    // presents it as a signed Kelvin offset from 6500 K (+warmer, -cooler) via
    // GradingEngine.TemperatureOffsetKelvinFromSlider.
    public double Temperature { get; set; }          // -100 cool, +100 warm
    public double Tint { get; set; }                 // -100 green, +100 magenta
    public double Exposure { get; set; }             // EV, -2..+2
    public double Contrast { get; set; }             // -100..+100
    public double Highlights { get; set; }           // -100..+100
    public double Shadows { get; set; }              // -100..+100
    public double Whites { get; set; }               // -100..+100
    public double Blacks { get; set; }               // -100..+100
    public double Hue { get; set; }                  // -180..+180 degrees
    public double Saturation { get; set; }           // -100..+100

    // Per-hue axes, ordered as ColorAxes.All. Hue shift is in degrees
    // (-30..+30); saturation and brightness are relative (-100..+100).
    public double[] ColorAxisHue { get; set; } = new double[ColorAxes.Count];
    public double[] ColorAxisSaturation { get; set; } = new double[ColorAxes.Count];
    public double[] ColorAxisBrightness { get; set; } = new double[ColorAxes.Count];

    // Only used to migrate the old per-channel saturation controls from
    // previously saved settings. They are ignored by the grading engine and
    // are never written back once migrated.
    [JsonPropertyName("RedSaturation")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LegacyRedSaturation { get; set; }

    [JsonPropertyName("GreenSaturation")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LegacyGreenSaturation { get; set; }

    [JsonPropertyName("BlueSaturation")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LegacyBlueSaturation { get; set; }

    [JsonIgnore]
    public bool IsNeutral =>
        Math.Abs(Temperature) < 1e-9 &&
        Math.Abs(Tint) < 1e-9 &&
        Math.Abs(Exposure) < 1e-9 &&
        Math.Abs(Contrast) < 1e-9 &&
        Math.Abs(Highlights) < 1e-9 &&
        Math.Abs(Shadows) < 1e-9 &&
        Math.Abs(Whites) < 1e-9 &&
        Math.Abs(Blacks) < 1e-9 &&
        Math.Abs(Hue) < 1e-9 &&
        Math.Abs(Saturation) < 1e-9 &&
        !HasAnyColorAxisData();

    public AdjustmentParams Clone()
    {
        var copy = (AdjustmentParams)MemberwiseClone();
        copy.ColorAxisHue = (double[])(ColorAxisHue ?? new double[ColorAxes.Count]).Clone();
        copy.ColorAxisSaturation = (double[])(ColorAxisSaturation ?? new double[ColorAxes.Count]).Clone();
        copy.ColorAxisBrightness = (double[])(ColorAxisBrightness ?? new double[ColorAxes.Count]).Clone();
        return copy;
    }

    public void Reset()
    {
        Temperature = 0;
        Tint = 0;
        Exposure = 0;
        Contrast = 0;
        Highlights = 0;
        Shadows = 0;
        Whites = 0;
        Blacks = 0;
        Hue = 0;
        Saturation = 0;
        ColorAxisHue = new double[ColorAxes.Count];
        ColorAxisSaturation = new double[ColorAxes.Count];
        ColorAxisBrightness = new double[ColorAxes.Count];
        LegacyRedSaturation = 0;
        LegacyGreenSaturation = 0;
        LegacyBlueSaturation = 0;
    }

    public void CopyFrom(AdjustmentParams other)
    {
        Temperature = other.Temperature;
        Tint = other.Tint;
        Exposure = other.Exposure;
        Contrast = other.Contrast;
        Highlights = other.Highlights;
        Shadows = other.Shadows;
        Whites = other.Whites;
        Blacks = other.Blacks;
        Hue = other.Hue;
        Saturation = other.Saturation;
        ColorAxisHue = NormalizeArray(other.ColorAxisHue, -ColorAxes.MaxHueShift, ColorAxes.MaxHueShift);
        ColorAxisSaturation = NormalizeArray(other.ColorAxisSaturation, -100, 100);
        ColorAxisBrightness = NormalizeArray(other.ColorAxisBrightness, -100, 100);
        LegacyRedSaturation = 0;
        LegacyGreenSaturation = 0;
        LegacyBlueSaturation = 0;
    }

    public void Clamp()
    {
        Temperature = Math.Clamp(Temperature, -100, 100);
        Tint = Math.Clamp(Tint, -100, 100);
        Exposure = Math.Clamp(Exposure, -2, 2);
        Contrast = Math.Clamp(Contrast, -100, 100);
        Highlights = Math.Clamp(Highlights, -100, 100);
        Shadows = Math.Clamp(Shadows, -100, 100);
        Whites = Math.Clamp(Whites, -100, 100);
        Blacks = Math.Clamp(Blacks, -100, 100);
        Hue = Math.Clamp(Hue, -180, 180);
        Saturation = Math.Clamp(Saturation, -100, 100);
        ColorAxisHue = NormalizeArray(ColorAxisHue, -ColorAxes.MaxHueShift, ColorAxes.MaxHueShift);
        ColorAxisSaturation = NormalizeArray(ColorAxisSaturation, -100, 100);
        ColorAxisBrightness = NormalizeArray(ColorAxisBrightness, -100, 100);
    }

    /// <summary>
    /// Moves the legacy RGB-channel saturation values (old settings files)
    /// onto the nearest hue axes. This is an approximation: the previous
    /// controls desaturated RGB channels globally, whereas the new controls
    /// act on colours in a hue range.
    /// </summary>
    public void MigrateLegacyColorAxes()
    {
        if (LegacyRedSaturation == 0 && LegacyGreenSaturation == 0 && LegacyBlueSaturation == 0) return;
        if (!HasAnyColorAxisData())
        {
            ColorAxisHue = EnsureLength(ColorAxisHue);
            ColorAxisSaturation = EnsureLength(ColorAxisSaturation);
            ColorAxisBrightness = EnsureLength(ColorAxisBrightness);
            ColorAxisSaturation[ColorAxes.RedIndex] =
                Math.Clamp(LegacyRedSaturation, -100, 100);
            ColorAxisSaturation[ColorAxes.GreenIndex] =
                Math.Clamp(LegacyGreenSaturation, -100, 100);
            ColorAxisSaturation[ColorAxes.BlueIndex] =
                Math.Clamp(LegacyBlueSaturation, -100, 100);
        }
        LegacyRedSaturation = 0;
        LegacyGreenSaturation = 0;
        LegacyBlueSaturation = 0;
    }

    private bool HasAnyColorAxisData()
    {
        if (HasNonZero(ColorAxisHue) || HasNonZero(ColorAxisSaturation) || HasNonZero(ColorAxisBrightness))
        {
            return true;
        }
        return false;
    }

    private static bool HasNonZero(double[]? values)
    {
        if (values is null) return false;
        foreach (var value in values)
        {
            if (Math.Abs(value) > 1e-9) return true;
        }
        return false;
    }

    private static double[] EnsureLength(double[]? values)
    {
        if (values is not null && values.Length == ColorAxes.Count) return values;
        var normalized = new double[ColorAxes.Count];
        if (values is not null)
        {
            Array.Copy(values, normalized, Math.Min(values.Length, normalized.Length));
        }
        return normalized;
    }

    private static double[] NormalizeArray(double[]? values, double min, double max)
    {
        var normalized = new double[ColorAxes.Count];
        if (values is not null)
        {
            Array.Copy(values, normalized, Math.Min(values.Length, normalized.Length));
        }
        for (var i = 0; i < normalized.Length; i++)
        {
            normalized[i] = Math.Clamp(normalized[i], min, max);
        }
        return normalized;
    }
}
