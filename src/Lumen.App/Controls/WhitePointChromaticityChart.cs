using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lumen.Core.Grading;

namespace Lumen.App.Controls;

/// <summary>
/// CIE 1931 2° xy chromaticity chart used by white-point balance. The pastel
/// field is generated from chromaticities, not a decorative gradient. The
/// editable marker is the same CIE 1976 Δu′/Δv′ target shown by the sliders.
/// </summary>
public sealed class WhitePointChromaticityChart : FrameworkElement
{
    public static readonly DependencyProperty DeltaUProperty = DependencyProperty.Register(
        nameof(DeltaU), typeof(double), typeof(WhitePointChromaticityChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDeltaChanged));

    public static readonly DependencyProperty DeltaVProperty = DependencyProperty.Register(
        nameof(DeltaV), typeof(double), typeof(WhitePointChromaticityChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDeltaChanged));

    private const double SmallStep = 0.0005;
    private const double LargeStep = 0.0025;

    // The whole ±0.020 u′v′ adjustment rectangle fits inside this window.
    private const double XMin = 0.270;
    private const double XMax = 0.360;
    private const double YMin = 0.288;
    private const double YMax = 0.376;
    private const double TitleHeight = 26;
    private const double AxisLabelHeight = 22;
    private const double LegendHeight = 36;
    private const double PlotLeftInset = 42;
    private const double PlotRightInset = 6;

    private static readonly Brush TitleBrush = Frozen(0xCF, 0xD5, 0xDF);
    private static readonly Brush AxisBrush = Frozen(0x8D, 0x96, 0xA5);
    private static readonly Brush LegendBrush = Frozen(0xB5, 0xBC, 0xC9);
    private static readonly Brush InkBrush = Frozen(0xF3, 0xF4, 0xF5);
    private static readonly Brush TargetFill = Frozen(0xFF, 0xD4, 0x3B);
    private static readonly Brush D70Brush = Frozen(0x24, 0x88, 0xC8);
    private static readonly Brush AccentBrush = Frozen(0x6D, 0xAD, 0xF5);
    private static readonly Lazy<BitmapSource> Background = new(CreateBackground);
    private static readonly Typeface UiTypeface = new(
        new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface StrongTypeface = new(
        new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private Rect _plotRect;
    private bool _dragging;

    public WhitePointChromaticityChart()
    {
        Focusable = true;
        KeyboardNavigation.SetIsTabStop(this, true);
        Cursor = Cursors.Cross;
        AutomationProperties.SetName(this, "白点色度坐标图");
        AutomationProperties.SetHelpText(this,
            "CIE 1931 二度色度图，显示 D65、D70、D55–D75 日光轨迹、当前白点目标和可调范围；拖动或用方向键调整 Δu′、Δv′，Shift 加速，双击或 Home 重置");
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
        ((WhitePointChromaticityChart)d).InvalidateVisual();

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 296 : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? 302 : availableSize.Height;
        return new Size(width, height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 160 || height < 220) return;

        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // The aspect ratio follows the coordinate range so the chart is not stretched.
        var availableWidth = width - PlotLeftInset - PlotRightInset;
        var availableHeight = height - TitleHeight - AxisLabelHeight - LegendHeight - 2;
        var dataAspect = (XMax - XMin) / (YMax - YMin);
        var plotHeight = Math.Max(80, Math.Min(availableHeight, availableWidth / dataAspect));
        var plotWidth = plotHeight * dataAspect;
        var plotLeft = PlotLeftInset + Math.Max(0, availableWidth - plotWidth) / 2;
        _plotRect = new Rect(plotLeft, TitleHeight, plotWidth, plotHeight);

        DrawHeading(dc, width, pixelsPerDip);

        // Pastel chromaticity field, clipped to the plot's rounded outline.
        dc.PushClip(new RectangleGeometry(_plotRect, 7, 7));
        dc.DrawImage(Background.Value, _plotRect);
        DrawGrid(dc);
        DrawAdjustmentRange(dc);
        DrawDaylightReferences(dc);
        DrawMarkerConnector(dc);
        DrawMarkers(dc);
        dc.Pop();

        var borderPen = new Pen(Frozen((byte)(IsKeyboardFocused ? 0x6D : 0x4B),
            (byte)(IsKeyboardFocused ? 0xAD : 0x54), (byte)(IsKeyboardFocused ? 0xF5 : 0x63)),
            IsKeyboardFocused ? 1.5 : 1.0);
        dc.DrawRoundedRectangle(null, borderPen, _plotRect, 7, 7);

        if (IsKeyboardFocused)
        {
            var focusPen = new Pen(new SolidColorBrush(Color.FromArgb(110, 0x6D, 0xAD, 0xF5)), 1.2);
            dc.DrawRoundedRectangle(null, focusPen, new Rect(0.8, 0.8, width - 1.6, height - 1.6), 11, 11);
        }

        DrawAxes(dc, pixelsPerDip);
        DrawLegend(dc, pixelsPerDip);
    }

    private void DrawHeading(DrawingContext dc, double width, double pixelsPerDip)
    {
        var title = Text("CIE 1931 2° · 白点色度坐标", StrongTypeface, 10.4, TitleBrush, pixelsPerDip);
        dc.DrawText(title, new Point(_plotRect.Left, 7));

        var deltaU = Math.Clamp(DeltaU, WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU);
        var deltaV = Math.Clamp(DeltaV, WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV);
        var (x, y) = WhitePointCalibration.UvToXy(
            WhitePointCalibration.D65U + deltaU, WhitePointCalibration.D65V + deltaV);
        var readout = Text($"x {x:F4}   y {y:F4}", UiTypeface, 9.3, AxisBrush, pixelsPerDip);
        dc.DrawText(readout, new Point(Math.Max(_plotRect.Left, width - 6 - readout.Width), 8));
    }

    private void DrawGrid(DrawingContext dc)
    {
        var minor = new Pen(FrozenArgb(21, 0x2E, 0x3B, 0x46), 0.7);
        var major = new Pen(FrozenArgb(36, 0x2E, 0x3B, 0x46), 0.8);

        for (var value = 0.280; value <= XMax + 1e-9; value += 0.005)
        {
            var x = XToScreen(value);
            dc.DrawLine(IsMultipleOfHundredth(value) ? major : minor,
                new Point(x, _plotRect.Top), new Point(x, _plotRect.Bottom));
        }
        for (var value = 0.290; value <= YMax + 1e-9; value += 0.005)
        {
            var y = YToScreen(value);
            dc.DrawLine(IsMultipleOfHundredth(value) ? major : minor,
                new Point(_plotRect.Left, y), new Point(_plotRect.Right, y));
        }
    }

    private static bool IsMultipleOfHundredth(double value) =>
        Math.Abs(value * 100.0 - Math.Round(value * 100.0)) < 1e-7;

    private void DrawAdjustmentRange(DrawingContext dc)
    {
        // Image of the u′/v′ adjustment rectangle under the non-linear xy map.
        var points = new List<Point>(4 * 24 + 1);
        const int steps = 24;
        for (var i = 0; i <= steps; i++)
            AddUv(points, MinU + (MaxU - MinU) * i / steps, MaxV);
        for (var i = 1; i <= steps; i++)
            AddUv(points, MaxU, MaxV + (MinV - MaxV) * i / steps);
        for (var i = 1; i <= steps; i++)
            AddUv(points, MaxU + (MinU - MaxU) * i / steps, MinV);
        for (var i = 1; i < steps; i++)
            AddUv(points, MinU, MinV + (MaxV - MinV) * i / steps);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], false, true);
            context.PolyLineTo(points.GetRange(1, points.Count - 1), true, true);
        }
        geometry.Freeze();

        var rangePen = new Pen(new SolidColorBrush(Color.FromArgb(128, 0x3B, 0x46, 0x52)), 0.9)
        {
            DashStyle = new DashStyle(new[] { 2.0, 2.5 }, 0),
        };
        dc.DrawGeometry(null, rangePen, geometry);

        void AddUv(List<Point> list, double u, double v)
        {
            var (x, y) = WhitePointCalibration.UvToXy(u, v);
            list.Add(new Point(XToScreen(x), YToScreen(y)));
        }
    }

    private void DrawDaylightReferences(DrawingContext dc)
    {
        var points = new List<Point>();
        foreach (var reference in WhitePointReferenceLibrary.Daylight)
            points.Add(new Point(XToScreen(reference.X), YToScreen(reference.Y)));

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], false, false);
            context.PolyLineTo(points.GetRange(1, points.Count - 1), true, true);
        }
        geometry.Freeze();

        var halo = new Pen(new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), 2.5)
        {
            DashStyle = new DashStyle(new[] { 2.3, 2.3 }, 0),
        };
        var gold = new Pen(Frozen(0xA8, 0x79, 0x1E), 1.15)
        {
            DashStyle = new DashStyle(new[] { 2.3, 2.3 }, 0),
        };
        dc.DrawGeometry(null, halo, geometry);
        dc.DrawGeometry(null, gold, geometry);

        foreach (var point in points)
        {
            dc.DrawEllipse(TextBrush, new Pen(Frozen(0x9B, 0x70, 0x21), 1.0), point, 2.05, 2.05);
        }
    }

    private static readonly Brush TextBrush = Frozen(0xFF, 0xFB, 0xE8);

    private void DrawMarkerConnector(DrawingContext dc)
    {
        var target = TargetPoint();
        var (d65X, d65Y) = WhitePointCalibration.UvToXy(WhitePointCalibration.D65U, WhitePointCalibration.D65V);
        var d65 = new Point(XToScreen(d65X), YToScreen(d65Y));
        if ((target - d65).Length < 1.5) return;
        var connector = new Pen(new SolidColorBrush(Color.FromArgb(200, 0x20, 0x62, 0xA8)), 1.15)
        {
            DashStyle = new DashStyle(new[] { 2.5, 2.2 }, 0),
        };
        dc.DrawLine(connector, d65, target);
    }

    private void DrawMarkers(DrawingContext dc)
    {
        var d70 = WhitePointReferenceLibrary.Daylight.First(reference => reference.Kelvin == 7000);
        DrawReferenceRing(dc, new Point(XToScreen(d70.X), YToScreen(d70.Y)), D70Brush, 4.2, true);

        DrawTargetTriangle(dc, TargetPoint(), _dragging ? 1.08 : 1.0);

        var (d65X, d65Y) = WhitePointCalibration.UvToXy(WhitePointCalibration.D65U, WhitePointCalibration.D65V);
        // Keep the reference ring outside the editable triangle so both remain
        // readable when the target is still exactly D65 (the default state).
        DrawD65Ring(dc, new Point(XToScreen(d65X), YToScreen(d65Y)), 8.8, true);
    }

    private Point TargetPoint()
    {
        var deltaU = Math.Clamp(DeltaU, WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU);
        var deltaV = Math.Clamp(DeltaV, WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV);
        var (x, y) = WhitePointCalibration.UvToXy(
            WhitePointCalibration.D65U + deltaU, WhitePointCalibration.D65V + deltaV);
        return new Point(XToScreen(x), YToScreen(y));
    }

    private void DrawAxes(DrawingContext dc, double pixelsPerDip)
    {
        var tickPen = new Pen(AxisBrush, 0.8);
        for (var value = 0.28; value <= 0.3600001; value += 0.01)
        {
            var x = XToScreen(value);
            dc.DrawLine(tickPen, new Point(x, _plotRect.Bottom), new Point(x, _plotRect.Bottom + 3));
            var label = Text(value.ToString("0.000", CultureInfo.InvariantCulture), UiTypeface, 8.1, AxisBrush,
                pixelsPerDip);
            dc.DrawText(label, new Point(x - label.Width / 2, _plotRect.Bottom + 4));
        }
        for (var value = 0.30; value <= 0.3700001; value += 0.01)
        {
            var y = YToScreen(value);
            dc.DrawLine(tickPen, new Point(_plotRect.Left - 3, y), new Point(_plotRect.Left, y));
            var label = Text(value.ToString("0.000", CultureInfo.InvariantCulture), UiTypeface, 8.1, AxisBrush,
                pixelsPerDip);
            dc.DrawText(label, new Point(_plotRect.Left - 5 - label.Width, y - label.Height / 2));
        }
    }

    private void DrawLegend(DrawingContext dc, double pixelsPerDip)
    {
        var y = _plotRect.Bottom + 25;
        var x = _plotRect.Left + 1;

        DrawD65Ring(dc, new Point(x + 6, y + 6), 3.4, false);
        x = DrawLegendLabel(dc, "D65 基准", x + 15, y, pixelsPerDip);
        DrawReferenceRing(dc, new Point(x + 6, y + 6), D70Brush, 3.5, true, 1.0);
        x = DrawLegendLabel(dc, "D70 日光", x + 15, y, pixelsPerDip);
        DrawTargetTriangle(dc, new Point(x + 6, y + 6), 0.76);
        _ = DrawLegendLabel(dc, "当前目标", x + 15, y, pixelsPerDip);

        y += 14;
        x = _plotRect.Left + 1;
        var gold = new Pen(Frozen(0xA8, 0x79, 0x1E), 1.2)
        {
            DashStyle = new DashStyle(new[] { 2.0, 2.0 }, 0),
        };
        dc.DrawLine(gold, new Point(x, y + 6), new Point(x + 18, y + 6));
        x = DrawLegendLabel(dc, "D55–D75 日光轨迹", x + 23, y, pixelsPerDip);

        var rangePen = new Pen(new SolidColorBrush(Color.FromArgb(180, 0x5B, 0x67, 0x74)), 0.9)
        {
            DashStyle = new DashStyle(new[] { 2.0, 2.2 }, 0),
        };
        dc.DrawRectangle(null, rangePen, new Rect(x + 8, y + 1, 15, 10));
        _ = DrawLegendLabel(dc, "可调范围", x + 28, y, pixelsPerDip);
    }

    private static double DrawLegendLabel(DrawingContext dc, string value, double x, double y,
        double pixelsPerDip)
    {
        var text = Text(value, UiTypeface, 9.0, LegendBrush, pixelsPerDip);
        dc.DrawText(text, new Point(x, y));
        return x + text.Width + 13;
    }

    private static void DrawReferenceRing(DrawingContext dc, Point center, Brush brush, double radius,
        bool haloOnLight, double scale = 1.0)
    {
        radius *= scale;
        var whiteHalo = new Pen(new SolidColorBrush(Color.FromArgb(haloOnLight ? (byte)205 : (byte)80,
            255, 255, 255)), (haloOnLight ? 3.1 : 2.6) * scale);
        dc.DrawEllipse(null, whiteHalo, center, radius, radius);
        var ring = new Pen(brush, 1.45 * scale);
        dc.DrawEllipse(null, ring, center, radius, radius);
        dc.DrawEllipse(brush, null, center, 1.35 * scale, 1.35 * scale);
    }

    private static void DrawD65Ring(DrawingContext dc, Point center, double radius, bool onPastel)
    {
        if (onPastel)
        {
            var darkHalo = new Pen(new SolidColorBrush(Color.FromArgb(185, 0x30, 0x37, 0x41)), 3.1);
            dc.DrawEllipse(null, darkHalo, center, radius, radius);
        }
        var whiteRing = new Pen(InkBrush, 1.45);
        dc.DrawEllipse(null, whiteRing, center, radius, radius);
        dc.DrawEllipse(InkBrush, null, center, 1.35, 1.35);
    }

    private static void DrawTargetTriangle(DrawingContext dc, Point center, double scale)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(center.X, center.Y - 7.2 * scale), true, true);
            context.LineTo(new Point(center.X + 6.6 * scale, center.Y + 5.0 * scale), true, false);
            context.LineTo(new Point(center.X - 6.6 * scale, center.Y + 5.0 * scale), true, false);
        }
        geometry.Freeze();

        var halo = new Pen(new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)), 3.0 * scale)
        {
            LineJoin = PenLineJoin.Round,
        };
        var outline = new Pen(Frozen(0x1A, 0x1D, 0x24), 1.25 * scale)
        {
            LineJoin = PenLineJoin.Round,
        };
        dc.DrawGeometry(TargetFill, halo, geometry);
        dc.DrawGeometry(null, outline, geometry);
    }

    private double XToScreen(double x) => _plotRect.Left + (x - XMin) / (XMax - XMin) * _plotRect.Width;

    private double YToScreen(double y) => _plotRect.Top + (YMax - y) / (YMax - YMin) * _plotRect.Height;

    private void UpdateFromPoint(Point point)
    {
        if (_plotRect.Width <= 0 || _plotRect.Height <= 0) return;
        var nx = Math.Clamp((point.X - _plotRect.Left) / _plotRect.Width, 0.0, 1.0);
        var ny = Math.Clamp((point.Y - _plotRect.Top) / _plotRect.Height, 0.0, 1.0);
        var x = XMin + nx * (XMax - XMin);
        var y = YMax - ny * (YMax - YMin);
        var (u, v) = WhitePointCalibration.XyToUv(x, y);
        SetCurrentValue(DeltaUProperty, Math.Round(Math.Clamp(u - WhitePointCalibration.D65U,
            WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU), 4, MidpointRounding.AwayFromZero));
        SetCurrentValue(DeltaVProperty, Math.Round(Math.Clamp(v - WhitePointCalibration.D65V,
            WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV), 4, MidpointRounding.AwayFromZero));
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
        var point = e.GetPosition(this);
        if (!_plotRect.Contains(point)) return;
        _dragging = true;
        CaptureMouse();
        UpdateFromPoint(point);
        InvalidateVisual();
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
        InvalidateVisual();
        e.Handled = true;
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

    private static double MinU => WhitePointCalibration.D65U + WhitePointCalibration.MinDeltaU;
    private static double MaxU => WhitePointCalibration.D65U + WhitePointCalibration.MaxDeltaU;
    private static double MinV => WhitePointCalibration.D65V + WhitePointCalibration.MinDeltaV;
    private static double MaxV => WhitePointCalibration.D65V + WhitePointCalibration.MaxDeltaV;

    private static FormattedText Text(string value, Typeface typeface, double fontSize, Brush brush,
        double pixelsPerDip) =>
        new(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, fontSize, brush, pixelsPerDip);

    private static Brush Frozen(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Brush FrozenArgb(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static BitmapSource CreateBackground()
    {
        const int size = 320;
        const double pastelStrength = 0.82;
        const double paperWhite = 242.0 / 255.0;
        var pixels = new byte[size * size * 4];
        for (var row = 0; row < size; row++)
        {
            var y = YMax - (YMax - YMin) * row / (size - 1);
            for (var column = 0; column < size; column++)
            {
                var x = XMin + (XMax - XMin) * column / (size - 1);
                var (red, green, blue) = ChromaticityToPastel(x, y, pastelStrength, paperWhite);
                var offset = (row * size + column) * 4;
                pixels[offset] = blue;
                pixels[offset + 1] = green;
                pixels[offset + 2] = red;
                pixels[offset + 3] = 255;
            }
        }
        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgr32, null, pixels, size * 4);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// Approximates the sRGB colour of an xy chromaticity for an illustrative
    /// background on an sRGB display. Out-of-gamut chromaticities are gently
    /// desaturated toward D65 before normalisation, then mixed toward paper
    /// white. This is a legibility aid, not a calibrated colour appearance model.
    /// </summary>
    private static (byte R, byte G, byte B) ChromaticityToPastel(double x, double y,
        double strength, double paperWhite)
    {
        var bigX = x / y;
        var bigZ = (1.0 - x - y) / y;
        var red = 3.2404542 * bigX - 1.5371385 - 0.4985314 * bigZ;
        var green = -0.9692660 * bigX + 1.8760108 + 0.0415560 * bigZ;
        var blue = 0.0556434 * bigX - 0.2040259 + 1.0572252 * bigZ;

        if (red < 0 || green < 0 || blue < 0)
        {
            var factor = 1.0;
            if (red < 0) factor = Math.Min(factor, -1.0 / (red - 1.0));
            if (green < 0) factor = Math.Min(factor, -1.0 / (green - 1.0));
            if (blue < 0) factor = Math.Min(factor, -1.0 / (blue - 1.0));
            red = 1.0 + factor * (red - 1.0);
            green = 1.0 + factor * (green - 1.0);
            blue = 1.0 + factor * (blue - 1.0);
        }

        var maximum = Math.Max(1e-6, Math.Max(red, Math.Max(green, blue)));
        red /= maximum;
        green /= maximum;
        blue /= maximum;
        return (Encode(red), Encode(green), Encode(blue));

        byte Encode(double linear)
        {
            var encoded = linear <= 0.0031308
                ? 12.92 * linear
                : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
            var mixed = strength * encoded + (1.0 - strength) * paperWhite;
            return (byte)Math.Clamp((int)Math.Round(mixed * 255.0), 0, 255);
        }
    }
}
