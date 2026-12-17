using Lumen.Core.Grading;

namespace Lumen.Core.Rendering;

/// <summary>
/// Rasterizes an arbitrary BGRA image through the same SDR LUT fed to the DWM
/// filter. This is a preview aid: it does not capture the screen and is not a
/// replacement for measuring the monitor output.
/// </summary>
public static class ImagePreviewRenderer
{
    public const int MaxPreviewWidth = 1280;
    public const int MaxPreviewHeight = 720;

    public static byte[] Render(byte[] sourceBgra, int width, int height, float[] lut)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        if (sourceBgra.Length != width * height * 4)
            throw new ArgumentException("Unexpected BGRA preview buffer size.", nameof(sourceBgra));
        if (lut.Length != GradingEngine.LutFloatsPerSlot)
            throw new ArgumentException("Unexpected LUT size.", nameof(lut));

        var result = new byte[sourceBgra.Length];
        var size = GradingEngine.LutSize;
        var scale = size - 1f;
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                var b = sourceBgra[offset] / 255f;
                var g = sourceBgra[offset + 1] / 255f;
                var r = sourceBgra[offset + 2] / 255f;

                var fr = Math.Clamp(r * scale, 0f, size - 1.0001f);
                var fg = Math.Clamp(g * scale, 0f, size - 1.0001f);
                var fb = Math.Clamp(b * scale, 0f, size - 1.0001f);
                var r0 = (int)fr;
                var g0 = (int)fg;
                var b0 = (int)fb;
                var tr = fr - r0;
                var tg = fg - g0;
                var tb = fb - b0;

                var i000 = ((b0 * size + g0) * size + r0) * 4;
                var i100 = i000 + 4;
                var i010 = i000 + size * 4;
                var i110 = i010 + 4;
                var i001 = i000 + size * size * 4;
                var i101 = i001 + 4;
                var i011 = i001 + size * 4;
                var i111 = i011 + 4;

                var outR = Tri(lut, i000, i100, i010, i110, i001, i101, i011, i111, 0, tr, tg, tb);
                var outG = Tri(lut, i000, i100, i010, i110, i001, i101, i011, i111, 1, tr, tg, tb);
                var outB = Tri(lut, i000, i100, i010, i110, i001, i101, i011, i111, 2, tr, tg, tb);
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
        var c00 = Lerp(lut[i000 + channel], lut[i100 + channel], tr);
        var c10 = Lerp(lut[i010 + channel], lut[i110 + channel], tr);
        var c01 = Lerp(lut[i001 + channel], lut[i101 + channel], tr);
        var c11 = Lerp(lut[i011 + channel], lut[i111 + channel], tr);
        var c0 = Lerp(c00, c10, tg);
        var c1 = Lerp(c01, c11, tg);
        return Lerp(c0, c1, tb);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static byte ToByte(float value) =>
        (byte)Math.Clamp((int)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f), 0, 255);
}
