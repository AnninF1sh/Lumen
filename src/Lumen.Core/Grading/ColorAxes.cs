namespace Lumen.Core.Grading;

public sealed record ColorAxisDefinition(string Name, double CenterHue, string Swatch);

/// <summary>
/// The twelve hue axes exposed by the monitor-style colour controls. The
/// centres are uniformly spaced around the display-referred sRGB hue wheel,
/// starting at red. The names follow the colours used by the ColorChecker
/// reference chart (for example 品红 is the magenta patch near 330°).
/// </summary>
public static class ColorAxes
{
    public const int Count = 12;
    public const double HueSpacing = 360.0 / Count;
    public const double MaxHueShift = 30.0;

    public const int RedIndex = 0;
    public const int OrangeIndex = 1;
    public const int YellowIndex = 2;
    public const int YellowGreenIndex = 3;
    public const int GreenIndex = 4;
    public const int TealGreenIndex = 5;
    public const int CyanIndex = 6;
    public const int SkyBlueIndex = 7;
    public const int BlueIndex = 8;
    public const int VioletIndex = 9;
    public const int PurpleRedIndex = 10;
    public const int MagentaIndex = 11;

    public static IReadOnlyList<ColorAxisDefinition> All { get; } = new[]
    {
        new ColorAxisDefinition("红", 0, "#E15A5A"),
        new ColorAxisDefinition("橙", 30, "#E68A3D"),
        new ColorAxisDefinition("黄", 60, "#D9C43B"),
        new ColorAxisDefinition("黄绿", 90, "#9BCB4A"),
        new ColorAxisDefinition("绿", 120, "#4FC56D"),
        new ColorAxisDefinition("青绿", 150, "#3DC2A0"),
        new ColorAxisDefinition("青", 180, "#3AB8C9"),
        new ColorAxisDefinition("天蓝", 210, "#429FE0"),
        new ColorAxisDefinition("蓝", 240, "#5673DE"),
        new ColorAxisDefinition("紫", 270, "#7A62D6"),
        new ColorAxisDefinition("紫红", 300, "#B95FCE"),
        new ColorAxisDefinition("品红", 330, "#D65C96"),
    };
}
