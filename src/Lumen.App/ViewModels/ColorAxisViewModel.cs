using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Lumen.Core.Grading;

namespace Lumen.App.ViewModels;

/// <summary>
/// One of the twelve colour axes. Values live in the owning monitor's
/// AdjustmentParams; this class exposes the selected axis's hue, saturation
/// and brightness to the UI.
/// </summary>
public sealed class ColorAxisViewModel : INotifyPropertyChanged
{
    private readonly MonitorViewModel _owner;

    public ColorAxisViewModel(MonitorViewModel owner, int index)
    {
        _owner = owner;
        Index = index;
        var definition = ColorAxes.All[index];
        Name = definition.Name;
        CenterHue = definition.CenterHue;
        var color = (Color)ColorConverter.ConvertFromString(definition.Swatch);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        SwatchBrush = brush;
    }

    public int Index { get; }
    public string Name { get; }
    public double CenterHue { get; }
    public Brush SwatchBrush { get; }
    public string HueTitle => $"色相（{Name}）";
    public string SaturationTitle => $"饱和度（{Name}）";
    public string BrightnessTitle => $"亮度（{Name}）";
    public string Tooltip => $"{Name} · 中心色相 {CenterHue:0}°\n仅影响该色相附近的颜色，中性灰不变。";

    public double Hue
    {
        get => _owner.Params.ColorAxisHue[Index];
        set => SetValue(_owner.Params.ColorAxisHue[Index], value,
            v => _owner.Params.ColorAxisHue[Index] = v, nameof(Hue));
    }

    public double Saturation
    {
        get => _owner.Params.ColorAxisSaturation[Index];
        set => SetValue(_owner.Params.ColorAxisSaturation[Index], value,
            v => _owner.Params.ColorAxisSaturation[Index] = v, nameof(Saturation));
    }

    public double Brightness
    {
        get => _owner.Params.ColorAxisBrightness[Index];
        set => SetValue(_owner.Params.ColorAxisBrightness[Index], value,
            v => _owner.Params.ColorAxisBrightness[Index] = v, nameof(Brightness));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal void Refresh()
    {
        OnPropertyChanged(nameof(Hue));
        OnPropertyChanged(nameof(Saturation));
        OnPropertyChanged(nameof(Brightness));
    }

    private void SetValue(double current, double value, Action<double> setter, string propertyName)
    {
        if (Math.Abs(current - value) < 1e-9) return;
        setter(value);
        OnPropertyChanged(propertyName);
        _owner.NotifyColorAxisChanged();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
