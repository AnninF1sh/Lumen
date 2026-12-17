using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Lumen.App.Controls;

/// <summary>
/// Splits a source image and a software-graded preview of that same image.
/// Adapted from the LumenPeace split preview. Only the divider is draggable;
/// the image itself is never written back to disk.
/// </summary>
public partial class SplitPreview : UserControl
{
    public static readonly DependencyProperty OriginalImageProperty = DependencyProperty.Register(
        nameof(OriginalImage), typeof(ImageSource), typeof(SplitPreview),
        new PropertyMetadata(null, OnVisualChanged));

    public static readonly DependencyProperty FilteredImageProperty = DependencyProperty.Register(
        nameof(FilteredImage), typeof(ImageSource), typeof(SplitPreview),
        new PropertyMetadata(null, OnVisualChanged));

    public static readonly DependencyProperty ShowOriginalOnlyProperty = DependencyProperty.Register(
        nameof(ShowOriginalOnly), typeof(bool), typeof(SplitPreview),
        new PropertyMetadata(false, OnVisualChanged));

    public static readonly DependencyProperty SplitRatioProperty = DependencyProperty.Register(
        nameof(SplitRatio), typeof(double), typeof(SplitPreview),
        new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualChanged));

    private bool _dragging;

    public SplitPreview()
    {
        InitializeComponent();
        Host.SizeChanged += (_, _) => UpdateVisuals();
        OriginalImageElement.SizeChanged += (_, _) => UpdateVisuals();
        FilteredImageElement.SizeChanged += (_, _) => UpdateVisuals();
        Loaded += (_, _) => UpdateVisuals();
    }

    public ImageSource? OriginalImage
    {
        get => (ImageSource?)GetValue(OriginalImageProperty);
        set => SetValue(OriginalImageProperty, value);
    }

    public ImageSource? FilteredImage
    {
        get => (ImageSource?)GetValue(FilteredImageProperty);
        set => SetValue(FilteredImageProperty, value);
    }

    public bool ShowOriginalOnly
    {
        get => (bool)GetValue(ShowOriginalOnlyProperty);
        set => SetValue(ShowOriginalOnlyProperty, value);
    }

    public double SplitRatio
    {
        get => (double)GetValue(SplitRatioProperty);
        set => SetValue(SplitRatioProperty, value);
    }

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SplitPreview)d).UpdateVisuals();

    private void UpdateVisuals()
    {
        OriginalImageElement.Source = OriginalImage;
        FilteredImageElement.Source = FilteredImage;
        var width = Host.ActualWidth;
        var height = Host.ActualHeight;
        if (width <= 0 || height <= 0) return;

        var hasImage = OriginalImage is not null;
        var originalOnly = ShowOriginalOnly;
        FilteredImageElement.Visibility =
            !originalOnly && FilteredImage is not null ? Visibility.Visible : Visibility.Collapsed;
        var ratio = originalOnly ? 0 : Math.Clamp(SplitRatio, 0.02, 0.98);
        var x = width * ratio;
        // OriginalImageElement is beneath the filtered image. Reveal the
        // filtered layer only on the RIGHT of the divider so the left side is
        // genuinely untouched. A Uniform image can be letterboxed smaller than
        // Host and centred, and Clip uses the Image's own coordinates; convert
        // the divider position into that coordinate space rather than clipping
        // with raw Host coordinates.
        var origin = FilteredImageElement.TranslatePoint(new Point(0, 0), Host);
        var elementWidth = FilteredImageElement.ActualWidth;
        var elementHeight = FilteredImageElement.ActualHeight;
        var clipLeft = Math.Clamp(x - origin.X, 0, elementWidth);
        var clipWidth = Math.Max(0, elementWidth - clipLeft);
        FilteredImageElement.Clip = new RectangleGeometry(
            new Rect(clipLeft, 0, clipWidth, elementHeight));
        DividerLine.X1 = x;
        DividerLine.X2 = x;
        DividerLine.Y1 = 0;
        DividerLine.Y2 = height;
        Canvas.SetLeft(Handle, x - Handle.Width / 2);
        Canvas.SetTop(Handle, height / 2 - Handle.Height / 2);

        DividerLayer.Visibility = hasImage && !originalOnly ? Visibility.Visible : Visibility.Collapsed;
        OriginalLabel.Visibility = hasImage && !originalOnly ? Visibility.Visible : Visibility.Collapsed;
        FilteredLabel.Visibility = hasImage && FilteredImage is not null && !originalOnly
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (OriginalImage is null || FilteredImage is null || ShowOriginalOnly) return;
        _dragging = true;
        CaptureMouse();
        UpdateFromPoint(e.GetPosition(Host).X);
        e.Handled = true;
    }

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || !IsMouseCaptured) return;
        UpdateFromPoint(e.GetPosition(Host).X);
        e.Handled = true;
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    private void Root_LostMouseCapture(object sender, MouseEventArgs e) => _dragging = false;

    private void UpdateFromPoint(double x)
    {
        if (Host.ActualWidth <= 0) return;
        SplitRatio = Math.Clamp(x / Host.ActualWidth, 0.02, 0.98);
    }
}
