using System.Windows;
using System.Windows.Media;

namespace Lumen.App.Controls;

/// <summary>Clips an element (including its bitmap children) to a rounded rectangle.</summary>
public static class RoundedClip
{
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.RegisterAttached(
        "CornerRadius", typeof(double), typeof(RoundedClip),
        new PropertyMetadata(0.0, OnCornerRadiusChanged));

    public static double GetCornerRadius(DependencyObject obj) =>
        (double)obj.GetValue(CornerRadiusProperty);

    public static void SetCornerRadius(DependencyObject obj, double value) =>
        obj.SetValue(CornerRadiusProperty, value);

    private static void OnCornerRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        element.SizeChanged -= OnSizeChanged;
        element.SizeChanged += OnSizeChanged;
        UpdateClip(element);
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e) => UpdateClip((FrameworkElement)sender);

    private static void UpdateClip(FrameworkElement element)
    {
        var radius = GetCornerRadius(element);
        if (radius <= 0 || element.ActualWidth <= 0 || element.ActualHeight <= 0)
        {
            element.Clip = null;
            return;
        }
        element.Clip = new RectangleGeometry(
            new Rect(0, 0, element.ActualWidth, element.ActualHeight), radius, radius);
    }
}
