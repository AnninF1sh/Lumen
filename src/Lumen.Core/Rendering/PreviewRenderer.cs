using Lumen.Core.Grading;

namespace Lumen.Core.Rendering;

/// <summary>
/// Generates the standard ColorChecker Classic 24 reference data and, for
/// diagnostic tools, rasterizes it through a 3D LUT. The live Lumen window uses
/// the fixed sRGB patch values (via the vector chart in Lumen.App) so the chart
/// itself is not pre-graded by the SDR LUT.
/// </summary>
public static class PreviewRenderer
{
    public const int Width = 720;
    public const int Height = 405;

    // Shared chart geometry. The WPF label overlay in Lumen.App reads these
    // constants so the names stay aligned with the patches at every window size.
    public const int ChartColumns = 6;
    public const int ChartRows = 4;
    public const int PatchWidth = 72;
    public const int PatchHeight = 58;
    public const int ColumnGap = 6;
    public const int RowGap = 5;
    public const int LabelHeight = 17;
    public const int MattePaddingX = 20;
    public const int MattePaddingY = 18;
    public const int ChartLeft =
        (Width - (ChartColumns * PatchWidth + (ChartColumns - 1) * ColumnGap)) / 2;
    public const int ChartTop =
        (Height - (ChartRows * (PatchHeight + LabelHeight) + (ChartRows - 1) * RowGap)) / 2;

    public static IReadOnlyList<string> ColorNames { get; } = Array.AsReadOnly(new[]
    {
        "深肤色", "浅肤色", "蓝天", "树叶", "蓝花", "蓝绿色",
        "橙色", "紫蓝色", "中度红", "紫色", "黄绿色", "橙黄色",
        "蓝色", "绿色", "红色", "黄色", "品红色", "青色",
        "白色", "中性 8", "中性 6.5", "中性 5", "中性 3.5", "黑色",
    });

    private static byte[]? _baseScene;
    private static readonly object Gate = new();

    // ColorChecker Classic 24, standard sRGB reference values. Row order is
    // the classic 6 x 4 layout: chromatic patches first, then the six neutrals
    // from white down to black.
    public static IReadOnlyList<PreviewColor> BasePatchColors { get; } = Array.AsReadOnly(new[]
    {
        new PreviewColor(115, 82, 68),    // 1  Dark Skin
        new PreviewColor(194, 150, 130),  // 2  Light Skin
        new PreviewColor(98, 122, 157),   // 3  Blue Sky
        new PreviewColor(87, 108, 67),    // 4  Foliage
        new PreviewColor(133, 128, 177),  // 5  Blue Flower
        new PreviewColor(103, 189, 170),  // 6  Bluish Green
        new PreviewColor(214, 126, 44),   // 7  Orange
        new PreviewColor(80, 91, 166),    // 8  Purplish Blue
        new PreviewColor(193, 90, 99),    // 9  Moderate Red
        new PreviewColor(94, 60, 108),    // 10 Purple
        new PreviewColor(157, 188, 64),   // 11 Yellow Green
        new PreviewColor(224, 163, 46),   // 12 Orange Yellow
        new PreviewColor(56, 61, 150),    // 13 Blue
        new PreviewColor(70, 148, 73),    // 14 Green
        new PreviewColor(175, 54, 60),    // 15 Red
        new PreviewColor(231, 199, 31),   // 16 Yellow
        new PreviewColor(187, 86, 149),   // 17 Magenta
        new PreviewColor(8, 133, 161),    // 18 Cyan
        new PreviewColor(243, 243, 242),  // 19 White
        new PreviewColor(200, 200, 200),  // 20 Neutral 8
        new PreviewColor(160, 160, 160),  // 21 Neutral 6.5
        new PreviewColor(122, 122, 121),  // 22 Neutral 5
        new PreviewColor(85, 85, 85),     // 23 Neutral 3.5
        new PreviewColor(52, 52, 52),     // 24 Black
    });

    public static byte[] GetBaseScene()
    {
        lock (Gate)
        {
            return _baseScene ??= BuildChart();
        }
    }

    public static byte[] Render(byte[] baseBgra, float[] lut)
    {
        if (baseBgra.Length != Width * Height * 4)
        {
            throw new ArgumentException("Unexpected preview buffer size.", nameof(baseBgra));
        }

        var result = new byte[baseBgra.Length];
        var size = GradingEngine.LutSize;
        var scale = size - 1f;

        Parallel.For(0, Height, y =>
        {
            for (var x = 0; x < Width; x++)
            {
                var offset = (y * Width + x) * 4;
                var b = baseBgra[offset] / 255f;
                var g = baseBgra[offset + 1] / 255f;
                var r = baseBgra[offset + 2] / 255f;

                var fr = Math.Clamp(r * scale, 0f, size - 1.0001f);
                var fg = Math.Clamp(g * scale, 0f, size - 1.0001f);
                var fb = Math.Clamp(b * scale, 0f, size - 1.0001f);
                var r0 = (int)fr;
                var g0 = (int)fg;
                var b0 = (int)fb;
                var tr = fr - r0;
                var tg = fg - g0;
                var tb = fb - b0;

                var idx000 = ((b0 * size + g0) * size + r0) * 4;
                var idx100 = idx000 + 4;
                var idx010 = idx000 + size * 4;
                var idx110 = idx010 + 4;
                var idx001 = idx000 + size * size * 4;
                var idx101 = idx001 + 4;
                var idx011 = idx001 + size * 4;
                var idx111 = idx011 + 4;

                var outR = Tri(lut, idx000, idx100, idx010, idx110, idx001, idx101, idx011, idx111, 0, tr, tg, tb);
                var outG = Tri(lut, idx000, idx100, idx010, idx110, idx001, idx101, idx011, idx111, 1, tr, tg, tb);
                var outB = Tri(lut, idx000, idx100, idx010, idx110, idx001, idx101, idx011, idx111, 2, tr, tg, tb);

                result[offset] = ToByte(outB);
                result[offset + 1] = ToByte(outG);
                result[offset + 2] = ToByte(outR);
                result[offset + 3] = 255;
            }
        });

        return result;
    }

    private static float Tri(float[] lut, int i000, int i100, int i010, int i110, int i001, int i101,
        int i011, int i111, int channel, float tr, float tg, float tb)
    {
        var c00 = lerp(lut[i000 + channel], lut[i100 + channel], tr);
        var c10 = lerp(lut[i010 + channel], lut[i110 + channel], tr);
        var c01 = lerp(lut[i001 + channel], lut[i101 + channel], tr);
        var c11 = lerp(lut[i011 + channel], lut[i111 + channel], tr);
        var c0 = lerp(c00, c10, tg);
        var c1 = lerp(c01, c11, tg);
        return lerp(c0, c1, tb);
    }

    private static float lerp(float a, float b, float t) => a + (b - a) * t;

    private static byte ToByte(float value)
    {
        var v = (int)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
        return (byte)Math.Clamp(v, 0, 255);
    }

    // ---- standard ColorChecker chart -------------------------------------

    private static byte[] BuildChart()
    {
        var bytes = new byte[Width * Height * 4];
        Fill(bytes, 0, 0, Width, Height, 19, 21, 25); // neutral dark surround

        var gridWidth = ChartColumns * PatchWidth + (ChartColumns - 1) * ColumnGap;
        var gridHeight = ChartRows * (PatchHeight + LabelHeight) + (ChartRows - 1) * RowGap;

        var matteLeft = ChartLeft - MattePaddingX;
        var matteTop = ChartTop - MattePaddingY;
        var matteWidth = gridWidth + MattePaddingX * 2;
        var matteHeight = gridHeight + MattePaddingY * 2;
        Fill(bytes, matteLeft, matteTop, matteWidth, matteHeight, 33, 35, 40);
        DrawBorder(bytes, matteLeft, matteTop, matteWidth, matteHeight, 49, 52, 58);

        for (var row = 0; row < ChartRows; row++)
        {
            for (var column = 0; column < ChartColumns; column++)
            {
                var color = BasePatchColors[row * ChartColumns + column];
                Fill(bytes,
                    ChartLeft + column * (PatchWidth + ColumnGap),
                    ChartTop + row * (PatchHeight + LabelHeight + RowGap),
                    PatchWidth, PatchHeight, color.R, color.G, color.B);
            }
        }

        return bytes;
    }

    private static void Fill(byte[] bytes, int left, int top, int width, int height, byte r, byte g, byte b)
    {
        var x0 = Math.Max(0, left);
        var y0 = Math.Max(0, top);
        var x1 = Math.Min(Width, left + width);
        var y1 = Math.Min(Height, top + height);
        for (var y = y0; y < y1; y++)
        {
            var offset = (y * Width + x0) * 4;
            for (var x = x0; x < x1; x++)
            {
                bytes[offset] = b;
                bytes[offset + 1] = g;
                bytes[offset + 2] = r;
                bytes[offset + 3] = 255;
                offset += 4;
            }
        }
    }

    private static void DrawBorder(byte[] bytes, int left, int top, int width, int height, byte r, byte g, byte b)
    {
        Fill(bytes, left, top, width, 1, r, g, b);
        Fill(bytes, left, top + height - 1, width, 1, r, g, b);
        Fill(bytes, left, top, 1, height, r, g, b);
        Fill(bytes, left + width - 1, top, 1, height, r, g, b);
    }
}
