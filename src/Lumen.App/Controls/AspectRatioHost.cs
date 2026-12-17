using System;
using System.Windows;
using System.Windows.Controls;

namespace Lumen.App.Controls;

/// <summary>
/// Lays out its child at the largest 16:9 rectangle that fits, using real
/// layout size rather than a Viewbox scale transform. Text drawn by the chart
/// controls is therefore rasterized at its final size and stays sharp when the
/// window grows.
/// </summary>
public sealed class AspectRatioHost : Decorator
{
    public static readonly DependencyProperty AspectRatioProperty = DependencyProperty.Register(
        nameof(AspectRatio), typeof(double), typeof(AspectRatioHost),
        new FrameworkPropertyMetadata(16.0 / 9.0, FrameworkPropertyMetadataOptions.AffectsMeasure |
                                                         FrameworkPropertyMetadataOptions.AffectsArrange));

    public double AspectRatio
    {
        get => (double)GetValue(AspectRatioProperty);
        set => SetValue(AspectRatioProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is null) return new Size();
        var ratio = AspectRatio > 0 ? AspectRatio : 16.0 / 9.0;
        var width = constraint.Width;
        var height = constraint.Height;
        if (double.IsInfinity(width) && double.IsInfinity(height))
        {
            width = 720;
            height = width / ratio;
        }
        else if (double.IsInfinity(width))
        {
            width = height * ratio;
        }
        else if (double.IsInfinity(height))
        {
            height = width / ratio;
        }
        var w = Math.Max(0, Math.Min(width, height * ratio));
        var h = w / ratio;
        Child.Measure(new Size(w, h));
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is null) return finalSize;
        var ratio = AspectRatio > 0 ? AspectRatio : 16.0 / 9.0;
        var w = Math.Min(finalSize.Width, finalSize.Height * ratio);
        var h = w / ratio;
        var x = (finalSize.Width - w) / 2;
        var y = (finalSize.Height - h) / 2;
        Child.Arrange(new Rect(Math.Max(0, x), Math.Max(0, y), Math.Max(0, w), Math.Max(0, h)));
        return finalSize;
    }
}
