using System.Windows.Media;
using Lumen.Core.Grading;

namespace Lumen.App.ViewModels;

public sealed class PresetViewModel
{
    public PresetViewModel(PresetDefinition definition)
    {
        Definition = definition;
        var start = ParseColor(definition.SwatchStart, Color.FromRgb(0x7C, 0x8A, 0x99));
        var end = ParseColor(definition.SwatchEnd, Color.FromRgb(0x2C, 0x32, 0x38));
        var brush = new LinearGradientBrush(start, end, new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
        brush.Freeze();
        SwatchBrush = brush;
    }

    public PresetDefinition Definition { get; }
    public string Name => Definition.Name;
    public string Description => Definition.Description;
    public Brush SwatchBrush { get; }
    public bool IsCustom => Definition.IsCustom;

    public override string ToString() => Name;

    private static Color ParseColor(string hex, Color fallback)
    {
        try
        {
            var converted = ColorConverter.ConvertFromString(hex);
            return converted is Color color ? color : fallback;
        }
        catch
        {
            return fallback;
        }
    }
}
