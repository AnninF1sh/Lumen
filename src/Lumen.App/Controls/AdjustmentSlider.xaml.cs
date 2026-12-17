using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lumen.Core.Grading;

namespace Lumen.App.Controls;

public enum SliderDisplayMode
{
    Number,
    Signed,
    Percent,
    Degrees,
    Kelvin,
    KelvinOffset,
    DecimalSigned,
    WhitePointDelta,
}

public partial class AdjustmentSlider : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(AdjustmentSlider), new PropertyMetadata(""));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(AdjustmentSlider),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(AdjustmentSlider), new PropertyMetadata(-100.0));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(AdjustmentSlider), new PropertyMetadata(100.0));

    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(AdjustmentSlider), new PropertyMetadata(0.0));

    public static readonly DependencyProperty SmallChangeProperty = DependencyProperty.Register(
        nameof(SmallChange), typeof(double), typeof(AdjustmentSlider), new PropertyMetadata(1.0));

    public static readonly DependencyProperty LargeChangeProperty = DependencyProperty.Register(
        nameof(LargeChange), typeof(double), typeof(AdjustmentSlider), new PropertyMetadata(10.0));

    public static readonly DependencyProperty TickFrequencyProperty = DependencyProperty.Register(
        nameof(TickFrequency), typeof(double), typeof(AdjustmentSlider), new PropertyMetadata(1.0));

    public static readonly DependencyProperty SnapToTickProperty = DependencyProperty.Register(
        nameof(SnapToTick), typeof(bool), typeof(AdjustmentSlider), new PropertyMetadata(true));

    public static readonly DependencyProperty DisplayModeProperty = DependencyProperty.Register(
        nameof(DisplayMode), typeof(SliderDisplayMode), typeof(AdjustmentSlider),
        new PropertyMetadata(SliderDisplayMode.Number, OnDisplayModeChanged));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(AdjustmentSlider),
        new PropertyMetadata(new SolidColorBrush(Color.FromRgb(0x6D, 0xAD, 0xF5))));

    public static readonly DependencyProperty FullTrackProperty = DependencyProperty.Register(
        nameof(FullTrack), typeof(bool), typeof(AdjustmentSlider),
        new PropertyMetadata(false));

    public static readonly DependencyProperty ValueTextProperty = DependencyProperty.Register(
        nameof(ValueText), typeof(string), typeof(AdjustmentSlider), new PropertyMetadata("0"));

    public AdjustmentSlider()
    {
        InitializeComponent();
        UpdateValueText();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double DefaultValue
    {
        get => (double)GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    public double SmallChange
    {
        get => (double)GetValue(SmallChangeProperty);
        set => SetValue(SmallChangeProperty, value);
    }

    public double LargeChange
    {
        get => (double)GetValue(LargeChangeProperty);
        set => SetValue(LargeChangeProperty, value);
    }

    public double TickFrequency
    {
        get => (double)GetValue(TickFrequencyProperty);
        set => SetValue(TickFrequencyProperty, value);
    }

    public bool SnapToTick
    {
        get => (bool)GetValue(SnapToTickProperty);
        set => SetValue(SnapToTickProperty, value);
    }

    public SliderDisplayMode DisplayMode
    {
        get => (SliderDisplayMode)GetValue(DisplayModeProperty);
        set => SetValue(DisplayModeProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    /// <summary>
    /// When true the supplied brush spans the whole track and the thumb moves
    /// over it (used by the temperature and tint spectrum sliders). Otherwise
    /// the brush is the filled portion to the left of the thumb.
    /// </summary>
    public bool FullTrack
    {
        get => (bool)GetValue(FullTrackProperty);
        set => SetValue(FullTrackProperty, value);
    }

    public string ValueText
    {
        get => (string)GetValue(ValueTextProperty);
        private set => SetValue(ValueTextProperty, value);
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AdjustmentSlider)d).UpdateValueText();
    }

    private static void OnDisplayModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AdjustmentSlider)d).UpdateValueText();
    }

    private void UpdateValueText()
    {
        var culture = CultureInfo.InvariantCulture;
        var v = Value;
        ValueText = DisplayMode switch
        {
            SliderDisplayMode.Signed => v.ToString("+0;-0;0", culture),
            SliderDisplayMode.Percent => v.ToString("+0;-0;0", culture) + "%",
            SliderDisplayMode.Degrees => v.ToString("+0;-0;0", culture) + "°",
            SliderDisplayMode.DecimalSigned => v.ToString("+0.00;-0.00;0.00", culture),
            SliderDisplayMode.WhitePointDelta => v.ToString("+0.0000;-0.0000;0.0000", culture),
            SliderDisplayMode.Kelvin => GradingEngine.KelvinFromTemperatureSlider(v).ToString("0", culture) + "K",
            SliderDisplayMode.KelvinOffset => v.ToString("+0;-0;0", culture) + "K",
            _ => v.ToString("0", culture),
        };
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            SetCurrentValue(ValueProperty, Math.Clamp(DefaultValue, Minimum, Maximum));
            e.Handled = true;
        }
    }

    private void Root_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
    }

    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return;

        var large = (modifiers & ModifierKeys.Shift) != 0;
        double? target = e.Key switch
        {
            Key.Left or Key.Down => Value - (large ? LargeChange : SmallChange),
            Key.Right or Key.Up => Value + (large ? LargeChange : SmallChange),
            Key.PageDown => Value - LargeChange,
            Key.PageUp => Value + LargeChange,
            Key.Home => Minimum,
            Key.End => Maximum,
            _ => null,
        };
        if (target is null) return;

        var value = Math.Clamp(target.Value, Minimum, Maximum);
        if (SnapToTick && TickFrequency > 0)
        {
            var steps = Math.Round((value - Minimum) / TickFrequency, MidpointRounding.AwayFromZero);
            value = Math.Clamp(Minimum + steps * TickFrequency, Minimum, Maximum);
        }
        value = Math.Round(value, 6);
        SetCurrentValue(ValueProperty, value);
        e.Handled = true;
    }
}
