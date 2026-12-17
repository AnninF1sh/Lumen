using System.Windows;
using System.Windows.Media;
using Lumen.Core.Grading;

namespace Lumen.App.Controls;

/// <summary>
/// Dedicated white-balance visual reference: equal-channel white and grey
/// patches plus a smooth neutral ramp and five daylight-temperature reference
/// chips (D55/D60/D65/D70/D75). Every swatch is a fixed sRGB value and is
/// affected only by the real display filter, so it can be used to judge
/// whether neutrals still carry a cast and to compare warm/cool directions.
/// </summary>
public sealed class WhitePointChart : ReferenceChartBase
{
    protected override void DrawChart(DrawingContext dc)
    {
        dc.PushClip(new RectangleGeometry(Rect(0, 0, BaseWidth, BaseHeight), 14 * Scale, 14 * Scale));
        Fill(dc, 0, 0, BaseWidth, BaseHeight, 14, 15, 18);
        Fill(dc, 22, 20, 676, 365, 29, 31, 36, 12);
        Outline(dc, 22, 20, 676, 365, 52, 56, 64, 1, 12);

        // Large equal-channel white field with a dark caption so it remains
        // readable after any tint is applied to the screen.
        Fill(dc, 42, 42, 262, 132, 240, 240, 240, 8);
        Outline(dc, 42, 42, 262, 132, 61, 65, 73, 1, 8);
        DrawText(dc, "白场基准", 58, 55, 19.5, 20, 22, 27, FontWeights.Bold);
        DrawText(dc, "D65 目标 · R = G = B = 240", 58, 86, 11.8, 63, 68, 77, FontWeights.SemiBold);
        DrawText(dc, "观察白色是否仍偏绿、偏洋红或冷暖不均", 58, 143, 11.5, 67, 72, 81, FontWeights.Medium);
        DrawText(dc, "白场目标 · sRGB 240", 44, 184, 12.0, 203, 207, 216, FontWeights.SemiBold);
        DrawText(dc, "中性白由三通道等量构成", 44, 204, 11.3, 134, 140, 151, FontWeights.Normal);

        // Six equal-channel grey steps. Values are encoded sRGB levels, not
        // linear-light percentages.
        var levels = new byte[] { 240, 200, 160, 120, 80, 40 };
        for (var i = 0; i < levels.Length; i++)
        {
            var left = 324 + i * 60.0;
            var value = levels[i];
            Fill(dc, left, 42, 54, 132, value, value, value, 3);
            Outline(dc, left, 42, 54, 132, 71, 76, 85, 0.8, 3);
            DrawCenteredText(dc, value.ToString(), left, 181, 54, 16,
                11.5, 203, 207, 216, FontWeights.SemiBold);
        }
        DrawText(dc, "中性灰阶 · 等量 RGB", 324, 203, 11.8, 160, 165, 176, FontWeights.SemiBold);
        DrawText(dc, "从高光到暗部检查偏色", 324, 221, 10.8, 121, 127, 138, FontWeights.Normal);

        // Continuous neutral ramp; only the lightness changes.
        var ramp = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            GradientStops = new GradientStopCollection
            {
                new GradientStop(Color.FromRgb(248, 248, 248), 0),
                new GradientStop(Color.FromRgb(128, 128, 128), 0.5),
                new GradientStop(Color.FromRgb(8, 8, 8), 1),
            },
        };
        ramp.Freeze();
        var rampPen = new Pen(Brush(79, 84, 93), 0.8 * Scale);
        rampPen.Freeze();
        dc.DrawRoundedRectangle(ramp, rampPen, Rect(42, 240, 280, 50), 6 * Scale, 6 * Scale);
        DrawText(dc, "连续灰阶", 42, 298, 12.0, 203, 207, 216, FontWeights.SemiBold);
        DrawText(dc, "248 → 8 · 观察整条中性轴是否一致", 42, 317, 10.8, 134, 140, 151, FontWeights.Normal);

        // Five daylight references at the same linear luminance. They are
        // nominal pre-filter sRGB values: the real screen filter acts on them
        // just like on the large white field above. D60/D70 are synthesized
        // from the CIE daylight locus at their nominal CCT.
        var references = WhitePointReferenceLibrary.Daylight;
        const double temperatureLeft = 336;
        const double temperatureRight = 678;
        const double chipGap = 6;
        var chipWidth = (temperatureRight - temperatureLeft - (references.Count - 1) * chipGap) /
                        references.Count;
        for (var i = 0; i < references.Count; i++)
        {
            var reference = references[i];
            var left = temperatureLeft + i * (chipWidth + chipGap);
            Fill(dc, left, 240, chipWidth, 50, reference.Red, reference.Green, reference.Blue, 4);
            if (reference.Kelvin == 6500)
            {
                Outline(dc, left, 240, chipWidth, 50, 109, 173, 245, 1.5, 4);
            }
            else
            {
                Outline(dc, left, 240, chipWidth, 50, 73, 78, 87, 0.8, 4);
            }
            DrawCenteredText(dc, reference.Name, left, 294, chipWidth, 15,
                11.8, 216, 220, 228, FontWeights.SemiBold);
            DrawCenteredText(dc, reference.KelvinLabel, left, 309, chipWidth, 12,
                9.4, 133, 140, 152, FontWeights.Medium);
        }
        DrawText(dc, "日光色温参照 · 等线性亮度 · 滤镜前名义值", 336, 326, 10.5, 134, 140, 151,
            FontWeights.Normal);

        DrawText(dc, "固定 sRGB 参考 · 只受真实屏幕滤镜作用 · D60/D70 为日光轨迹近似 · 目视不等同于仪器测量", 42, 349,
            10.9, 126, 132, 143, FontWeights.Normal);
        dc.Pop();
    }
}
