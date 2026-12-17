using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Lumen.App.Controls;

/// <summary>
/// Vector reference charts drawn directly in device-independent pixels at the
/// current layout size. Unlike a fixed-size Canvas inside a Viewbox, glyphs are
/// laid out and rasterized again whenever the window changes size, so enlarged
/// labels stay crisp.
/// </summary>
public abstract class ReferenceChartBase : FrameworkElement
{
    protected const double BaseWidth = 720;
    protected const double BaseHeight = 405;
    private static readonly FontFamily UiFont =
        new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");

    private double _scale = 1;
    private double _offsetX;
    private double _offsetY;
    private double _pixelsPerDip = 1;

    protected double Scale => _scale;

    protected ReferenceChartBase()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        SizeChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        _scale = Math.Min(width / BaseWidth, height / BaseHeight);
        _offsetX = (width - BaseWidth * _scale) / 2;
        _offsetY = (height - BaseHeight * _scale) / 2;
        _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height)));
        DrawChart(dc);
        dc.Pop();
    }

    protected abstract void DrawChart(DrawingContext dc);

    protected static SolidColorBrush Brush(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    protected void Fill(DrawingContext dc, double x, double y, double width, double height,
        byte r, byte g, byte b, double radius = 0)
    {
        var brush = Brush(r, g, b);
        if (radius > 0)
        {
            dc.DrawRoundedRectangle(brush, null, Rect(x, y, width, height), radius * _scale, radius * _scale);
        }
        else
        {
            dc.DrawRectangle(brush, null, Rect(x, y, width, height));
        }
    }

    protected void Outline(DrawingContext dc, double x, double y, double width, double height,
        byte r, byte g, byte b, double thickness = 1, double radius = 0)
    {
        var pen = new Pen(Brush(r, g, b), thickness * _scale);
        pen.Freeze();
        if (radius > 0)
        {
            dc.DrawRoundedRectangle(null, pen, Rect(x, y, width, height), radius * _scale, radius * _scale);
        }
        else
        {
            dc.DrawRectangle(null, pen, Rect(x, y, width, height));
        }
    }

    protected void DrawText(DrawingContext dc, string text, double x, double y, double fontSize,
        byte r, byte g, byte b, FontWeight weight, double width = 0,
        TextAlignment alignment = TextAlignment.Left)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(UiFont, FontStyles.Normal, weight, FontStretches.Normal),
            fontSize * _scale,
            Brush(r, g, b),
            _pixelsPerDip);
        formatted.TextAlignment = alignment;
        if (width > 0)
        {
            formatted.MaxTextWidth = width * _scale;
        }
        dc.DrawText(formatted, new Point(Px(x), Py(y)));
    }

    protected void DrawCenteredText(DrawingContext dc, string text, double left, double top,
        double width, double height, double fontSize, byte r, byte g, byte b, FontWeight weight)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(UiFont, FontStyles.Normal, weight, FontStretches.Normal),
            fontSize * _scale,
            Brush(r, g, b),
            _pixelsPerDip);
        formatted.TextAlignment = TextAlignment.Center;
        formatted.MaxTextWidth = Math.Max(0.01, width * _scale);
        var y = Py(top) + Math.Max(0, (height * _scale - formatted.Height) / 2);
        dc.DrawText(formatted, new Point(Px(left), y));
    }

    protected Rect Rect(double x, double y, double width, double height) =>
        new(Px(x), Py(y), Math.Max(0, width * _scale), Math.Max(0, height * _scale));

    protected double Px(double x) => _offsetX + x * _scale;
    protected double Py(double y) => _offsetY + y * _scale;
}
