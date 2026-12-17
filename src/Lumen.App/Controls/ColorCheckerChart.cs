using System.Windows;
using System.Windows.Media;
using Lumen.Core.Rendering;

namespace Lumen.App.Controls;

/// <summary>
/// Standard ColorChecker Classic 24 rendered as a vector chart. Patches use the
/// fixed standard sRGB values and are not pre-graded by Lumen. Labels are drawn
/// at the current layout size by ReferenceChartBase, so they remain sharp at
/// every window size; the old fixed-size Canvas + Viewbox approach blurred
/// their glyphs when enlarged.
/// </summary>
public sealed class ColorCheckerChart : ReferenceChartBase
{
    protected override void DrawChart(DrawingContext dc)
    {
        dc.PushClip(new RectangleGeometry(Rect(0, 0, BaseWidth, BaseHeight), 14 * Scale, 14 * Scale));
        Fill(dc, 0, 0, BaseWidth, BaseHeight, 19, 21, 25);

        var gridWidth = PreviewRenderer.ChartColumns * PreviewRenderer.PatchWidth +
                        (PreviewRenderer.ChartColumns - 1) * PreviewRenderer.ColumnGap;
        var gridHeight = PreviewRenderer.ChartRows *
                             (PreviewRenderer.PatchHeight + PreviewRenderer.LabelHeight) +
                         (PreviewRenderer.ChartRows - 1) * PreviewRenderer.RowGap;

        Fill(dc,
            PreviewRenderer.ChartLeft - PreviewRenderer.MattePaddingX,
            PreviewRenderer.ChartTop - PreviewRenderer.MattePaddingY,
            gridWidth + PreviewRenderer.MattePaddingX * 2,
            gridHeight + PreviewRenderer.MattePaddingY * 2,
            33, 35, 40, 2);
        Outline(dc,
            PreviewRenderer.ChartLeft - PreviewRenderer.MattePaddingX,
            PreviewRenderer.ChartTop - PreviewRenderer.MattePaddingY,
            gridWidth + PreviewRenderer.MattePaddingX * 2,
            gridHeight + PreviewRenderer.MattePaddingY * 2,
            49, 52, 58, 1, 2);

        for (var i = 0; i < PreviewRenderer.BasePatchColors.Count; i++)
        {
            var row = i / PreviewRenderer.ChartColumns;
            var column = i % PreviewRenderer.ChartColumns;
            var color = PreviewRenderer.BasePatchColors[i];
            var left = PreviewRenderer.ChartLeft +
                       column * (PreviewRenderer.PatchWidth + PreviewRenderer.ColumnGap);
            var top = PreviewRenderer.ChartTop +
                      row * (PreviewRenderer.PatchHeight + PreviewRenderer.LabelHeight + PreviewRenderer.RowGap);
            Fill(dc, left, top, PreviewRenderer.PatchWidth, PreviewRenderer.PatchHeight, color.R, color.G, color.B);
            DrawCenteredText(dc, PreviewRenderer.ColorNames[i],
                left, top + PreviewRenderer.PatchHeight, PreviewRenderer.PatchWidth, PreviewRenderer.LabelHeight,
                12.0, 210, 214, 222, FontWeights.SemiBold);
        }
        dc.Pop();
    }
}
