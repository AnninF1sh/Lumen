using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using Lumen.Core.Grading;

namespace Lumen.App.Controls;

/// <summary>
/// Two-dimensional touch/mouse/keyboard pad for the residual white point in
/// CIE 1976 u'v'. The centre is D65 and represents no calibration offset.
/// </summary>
public sealed class WhitePointPad : FrameworkElement
{
    public static readonly DependencyProperty DeltaUProperty = DependencyProperty.Register(
        nameof(DeltaU), typeof(double), typeof(WhitePointPad),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDeltaChanged));

    public static readonly DependencyProperty DeltaVProperty = DependencyProperty.Register(
        nameof(DeltaV), typeof(double), typeof(WhitePointPad),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDeltaChanged));

    private const double SmallStep = 0.0005;
    private const double LargeStep = 0.0025;
    private bool _dragging;

    public WhitePointPad()
    {
        Focusable = true;
        KeyboardNavigation.SetIsTabStop(this, true);
        Cursor = Cursors.Cross;
        AutomationProperties.SetName(this, "白点平衡二维微调");
        AutomationProperties.SetHelpText(this, "中心为 D65；拖动或用方向键调整 Δu′、Δv′；Shift 加速；双击或 Home 重置");
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        LostMouseCapture += (_, _) => { _dragging = false; InvalidateVisual(); };
        GotKeyboardFocus += (_, _) => InvalidateVisual();
        LostKeyboardFocus += (_, _) => InvalidateVisual();
        SizeChanged += (_, _) => InvalidateVisual();
    }

    public double DeltaU
    {
        get => (double)GetValue(DeltaUProperty);
        set => SetValue(DeltaUProperty, value);
    }

    public double DeltaV
    {
        get => (double)GetValue(DeltaVProperty);
        set => SetValue(DeltaVProperty, value);
    }

    private static void OnDeltaChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((WhitePointPad)d).InvalidateVisual();

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 128 : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? 128 : availableSize.Height;
        return new Size(width, height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        var rect = new Rect(1, 1, w - 2, h - 2);
        var background = new SolidColorBrush(Color.FromRgb(20, 22, 27));
        background.Freeze();
        var border = new Pen(new SolidColorBrush(IsKeyboardFocused
            ? Color.FromRgb(0x6D, 0xAD, 0xF5)
            : Color.FromRgb(0x34, 0x39, 0x44)), IsKeyboardFocused ? 1.3 : 1.0);
        border.Freeze();
        dc.DrawRoundedRectangle(background, border, rect, 10, 10);

        var center = new Point(w / 2, h / 2);
        var radius = Math.Max(10, Math.Min(w, h) / 2 - 19);
        var outerRadius = radius + 8;
        var guidePen = new Pen(new SolidColorBrush(Color.FromRgb(49, 54, 64)), 1);
        guidePen.Freeze();
        var faintPen = new Pen(new SolidColorBrush(Color.FromArgb(110, 49, 54, 64)), 1);
        faintPen.Freeze();
        dc.DrawLine(guidePen, new Point(center.X - outerRadius, center.Y), new Point(center.X + outerRadius, center.Y));
        dc.DrawLine(guidePen, new Point(center.X, center.Y - outerRadius), new Point(center.X, center.Y + outerRadius));
        dc.DrawEllipse(null, faintPen, center, outerRadius, outerRadius);
        dc.DrawEllipse(null, guidePen, center, radius * 0.5, radius * 0.5);

        // Centre crosshair = D65 target.
        var accent = new SolidColorBrush(Color.FromRgb(0x6D, 0xAD, 0xF5));
        accent.Freeze();
        var thinAccent = new Pen(new SolidColorBrush(Color.FromArgb(160, 0x6D, 0xAD, 0xF5)), 1.1);
        thinAccent.Freeze();
        dc.DrawLine(thinAccent, new Point(center.X - 6, center.Y), new Point(center.X + 6, center.Y));
        dc.DrawLine(thinAccent, new Point(center.X, center.Y - 6), new Point(center.X, center.Y + 6));
        dc.DrawEllipse(null, thinAccent, center, 4.5, 4.5);

        var u = Math.Clamp(DeltaU, WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU);
        var v = Math.Clamp(DeltaV, WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV);
        var marker = new Point(
            center.X + u / WhitePointCalibration.MaxDeltaU * radius,
            center.Y - v / WhitePointCalibration.MaxDeltaV * radius);
        if ((marker - center).Length > 1.5)
        {
            dc.DrawLine(thinAccent, center, marker);
        }

        var markerPen = new Pen(accent, 2.0);
        markerPen.Freeze();
        var markerFill = new SolidColorBrush(Color.FromRgb(0xF1, 0xF4, 0xFA));
        markerFill.Freeze();
        dc.DrawEllipse(markerFill, markerPen, marker, _dragging ? 5.5 : 4.8, _dragging ? 5.5 : 4.8);

        var caption = new SolidColorBrush(Color.FromRgb(117, 124, 137));
        caption.Freeze();
        var typeface = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        DrawLabel("+v′", center.X - 3, 7, typeface, caption, pixelsPerDip, w);
        DrawLabel("+u′", w - 34, h - 18, typeface, caption, pixelsPerDip, w);
        DrawLabel("-u′", 6, h - 18, typeface, caption, pixelsPerDip, w);

        void DrawLabel(string text, double x, double y, Typeface typeface, Brush brush,
            double pixelsPerDip, double width)
        {
            var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, 9.5, brush, pixelsPerDip);
            x = Math.Clamp(x, 5, Math.Max(5, width - 5 - formatted.Width));
            y = Math.Clamp(y, 3, Math.Max(3, 150));
            dc.DrawText(formatted, new Point(x, y));
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        Focus();
        if (e.ClickCount >= 2)
        {
            SetCurrentValue(DeltaUProperty, 0.0);
            SetCurrentValue(DeltaVProperty, 0.0);
            e.Handled = true;
            return;
        }
        _dragging = true;
        CaptureMouse();
        UpdateFromPoint(e.GetPosition(this));
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || !IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
        UpdateFromPoint(e.GetPosition(this));
        e.Handled = true;
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    private void UpdateFromPoint(Point point)
    {
        var radius = Math.Max(10, Math.Min(ActualWidth, ActualHeight) / 2 - 19);
        var u = (point.X - ActualWidth / 2) / radius * WhitePointCalibration.MaxDeltaU;
        var v = -(point.Y - ActualHeight / 2) / radius * WhitePointCalibration.MaxDeltaV;
        SetCurrentValue(DeltaUProperty, Math.Round(Math.Clamp(u,
            WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU), 4, MidpointRounding.AwayFromZero));
        SetCurrentValue(DeltaVProperty, Math.Round(Math.Clamp(v,
            WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV), 4, MidpointRounding.AwayFromZero));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? LargeStep : SmallStep;
        var du = 0.0;
        var dv = 0.0;
        switch (e.Key)
        {
            case Key.Left: du = -step; break;
            case Key.Right: du = step; break;
            case Key.Up: dv = step; break;
            case Key.Down: dv = -step; break;
            case Key.Home:
                SetCurrentValue(DeltaUProperty, 0.0);
                SetCurrentValue(DeltaVProperty, 0.0);
                e.Handled = true;
                return;
            default:
                return;
        }
        var nextU = Math.Round(Math.Clamp(DeltaU + du,
            WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU), 4, MidpointRounding.AwayFromZero);
        var nextV = Math.Round(Math.Clamp(DeltaV + dv,
            WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV), 4, MidpointRounding.AwayFromZero);
        SetCurrentValue(DeltaUProperty, nextU);
        SetCurrentValue(DeltaVProperty, nextV);
        e.Handled = true;
    }
}
