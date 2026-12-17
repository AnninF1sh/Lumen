namespace Lumen.Core.Grading;

public sealed class PresetDefinition
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string SwatchStart { get; init; } = "#7C8A99";
    public string SwatchEnd { get; init; } = "#2C3238";
    public AdjustmentParams Params { get; init; } = new();
    public bool IsCustom { get; init; }
}

public static class PresetLibrary
{
    private static IReadOnlyList<PresetDefinition> _customPresets = Array.Empty<PresetDefinition>();

    public static IReadOnlyList<PresetDefinition> CustomPresets => _customPresets;

    public static void SetCustomPresets(IEnumerable<PresetDefinition> presets)
    {
        _customPresets = presets.ToArray();
    }

    public static IReadOnlyList<PresetDefinition> BuiltIn { get; } = new List<PresetDefinition>
    {
        new()
        {
            Id = "original",
            Name = "原始",
            Description = "不做任何调整",
            SwatchStart = "#89939E",
            SwatchEnd = "#2A2F35",
            Params = new AdjustmentParams(),
        },
        new()
        {
            Id = "warm-sun",
            Name = "暖阳",
            Description = "橙黄更饱满；中性白不移动",
            SwatchStart = "#F7C47C",
            SwatchEnd = "#C95F30",
            Params = new AdjustmentParams
            {
                Exposure = 0.08, Contrast = 8, Saturation = 6,
                ColorAxisSaturation = AxisValues((ColorAxes.RedIndex, 8), (ColorAxes.OrangeIndex, 12),
                    (ColorAxes.YellowIndex, 10), (ColorAxes.BlueIndex, -5)),
                ColorAxisBrightness = AxisValues((ColorAxes.OrangeIndex, 6), (ColorAxes.YellowIndex, 4)),
            },
        },
        new()
        {
            Id = "cool",
            Name = "冷调",
            Description = "青蓝更清透，暖色收敛；中性白保持不动",
            SwatchStart = "#8FD0FF",
            SwatchEnd = "#2C578F",
            Params = new AdjustmentParams
            {
                Exposure = 0.04, Contrast = 10, Saturation = -4,
                ColorAxisSaturation = AxisValues((ColorAxes.CyanIndex, 10), (ColorAxes.SkyBlueIndex, 14),
                    (ColorAxes.BlueIndex, 12), (ColorAxes.OrangeIndex, -8), (ColorAxes.YellowIndex, -6)),
                ColorAxisBrightness = AxisValues((ColorAxes.CyanIndex, 3), (ColorAxes.SkyBlueIndex, 3),
                    (ColorAxes.BlueIndex, 2)),
            },
        },
        new()
        {
            Id = "cinema",
            Name = "电影",
            Description = "高反差、收敛的青蓝电影感",
            SwatchStart = "#4CB4B0",
            SwatchEnd = "#D87B3F",
            Params = new AdjustmentParams
            {
                Exposure = -0.05, Contrast = 22, Saturation = -12, Hue = -5,
                ColorAxisSaturation = ChannelSaturation(red: -6, blue: 10),
            },
        },
        new()
        {
            Id = "film",
            Name = "复古胶片",
            Description = "低饱和暖棕与柔和层次",
            SwatchStart = "#D8C19A",
            SwatchEnd = "#6F5140",
            Params = new AdjustmentParams
            {
                Exposure = 0.04, Contrast = 10, Saturation = -14, Hue = 2,
                ColorAxisSaturation = AxisValues((ColorAxes.RedIndex, 8), (ColorAxes.OrangeIndex, 10),
                    (ColorAxes.YellowIndex, 3), (ColorAxes.BlueIndex, -8)),
                ColorAxisBrightness = AxisValues((ColorAxes.OrangeIndex, 5), (ColorAxes.YellowIndex, 4)),
            },
        },
        new()
        {
            Id = "vivid",
            Name = "鲜艳",
            Description = "更浓郁的色彩与对比",
            SwatchStart = "#FF5E7C",
            SwatchEnd = "#FFB13E",
            Params = new AdjustmentParams
            {
                Exposure = 0.05, Contrast = 12, Saturation = 28,
            },
        },
        new()
        {
            Id = "airy",
            Name = "清透",
            Description = "提亮暗部、干净通透",
            SwatchStart = "#CFEFFF",
            SwatchEnd = "#6BA7CC",
            Params = new AdjustmentParams
            {
                Exposure = 0.25, Contrast = -8, Saturation = 8,
                ColorAxisSaturation = ChannelSaturation(blue: 4),
            },
        },
        new()
        {
            Id = "night",
            Name = "夜间柔光",
            Description = "压低亮度与对比，降低刺眼感",
            SwatchStart = "#B7B1D8",
            SwatchEnd = "#4D476B",
            Params = new AdjustmentParams
            {
                Exposure = -0.18, Contrast = -4, Saturation = -10,
            },
        },
        new()
        {
            Id = "mono",
            Name = "黑白",
            Description = "经典单色与稳重反差",
            SwatchStart = "#ECECEC",
            SwatchEnd = "#3B3B3B",
            Params = new AdjustmentParams
            {
                Saturation = -100, Exposure = 0.05, Contrast = 14,
            },
        },
    };

    private static double[] ChannelSaturation(double red = 0, double green = 0, double blue = 0)
    {
        var values = new double[ColorAxes.Count];
        values[ColorAxes.RedIndex] = red;
        values[ColorAxes.GreenIndex] = green;
        values[ColorAxes.BlueIndex] = blue;
        return values;
    }

    private static double[] AxisValues(params (int Index, double Value)[] entries)
    {
        var values = new double[ColorAxes.Count];
        foreach (var (index, value) in entries) values[index] = value;
        return values;
    }
}
