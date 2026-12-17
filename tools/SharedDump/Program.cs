using System.Runtime.InteropServices;
using Lumen.Core.Grading;

internal static unsafe class Program
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenFileMappingW(uint access, bool inherit, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(IntPtr mapping, uint access, uint offsetHigh, uint offsetLow, UIntPtr bytes);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UnmapViewOfFile(IntPtr address);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    private static int Main()
    {
        // Read-only is enough for diagnostics and also works when the caller's
        // token cannot request FILE_MAP_ALL_ACCESS on the session section.
        var mapping = OpenFileMappingW(0x0004, false, @"Local\LumenFilterShared");
        if (mapping == IntPtr.Zero)
        {
            Console.WriteLine("OpenFileMapping failed: " + Marshal.GetLastWin32Error());
            return 1;
        }
        var view = MapViewOfFile(mapping, 0x0004, 0, 0, UIntPtr.Zero);
        if (view == IntPtr.Zero)
        {
            Console.WriteLine("MapViewOfFile failed");
            CloseHandle(mapping);
            return 1;
        }
        try
        {
            var b = (byte*)view;
            var seq = Volatile.Read(ref *(long*)b);
            var magic = *(uint*)(b + 8);
            var version = *(uint*)(b + 12);
            var lutSize = *(uint*)(b + 16);
            var flags = *(uint*)(b + 20);
            var count = *(uint*)(b + 24);
            Console.WriteLine($"seq={seq} magic=0x{magic:X} version={version} lutSize={lutSize} flags={flags} monitorCount={count}");
            for (var m = 0; m < count; m++)
            {
                var p = b + 32 + m * 16;
                Console.WriteLine($"monitor{m}: left={*(int*)p} top={*(int*)(p + 4)} flags={*(uint*)(p + 8)}");
            }
            for (var s = 0; s < 8; s++) Console.WriteLine($"stamp[{s}]={*(uint*)(b + 96 + s * 4)}");

            var settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Lumen", "settings.json");
            var expected = new float[8][];
            if (File.Exists(settingsPath))
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settingsPath));
                var monitors = doc.RootElement.GetProperty("Monitors");
                var mi = 0;
                foreach (var m in monitors.EnumerateArray())
                {
                    if (mi >= 4) break;
                    var pp = m.GetProperty("Params");
                    double D(string name) => pp.TryGetProperty(name, out var v) ? v.GetDouble() : 0;
                    var p = new AdjustmentParams
                    {
                        Temperature = D("Temperature"), Tint = D("Tint"), Exposure = D("Exposure"),
                        Contrast = D("Contrast"), Hue = D("Hue"), Saturation = D("Saturation"),
                    };
                    static double[] A(System.Text.Json.JsonElement paramsElement, string name, int count)
                    {
                        var result = new double[count];
                        if (!paramsElement.TryGetProperty(name, out var array) ||
                            array.ValueKind != System.Text.Json.JsonValueKind.Array)
                        {
                            return result;
                        }
                        var i = 0;
                        foreach (var item in array.EnumerateArray())
                        {
                            if (i >= count) break;
                            result[i++] = item.GetDouble();
                        }
                        return result;
                    }
                    p.ColorAxisHue = A(pp, "ColorAxisHue", ColorAxes.Count);
                    p.ColorAxisSaturation = A(pp, "ColorAxisSaturation", ColorAxes.Count);
                    p.ColorAxisBrightness = A(pp, "ColorAxisBrightness", ColorAxes.Count);
                    p.LegacyRedSaturation = D("RedSaturation");
                    p.LegacyGreenSaturation = D("GreenSaturation");
                    p.LegacyBlueSaturation = D("BlueSaturation");
                    p.MigrateLegacyColorAxes();
                    var sdrWhite = ReadWhitePoint(m, "SdrWhitePoint");
                    var hdrWhite = ReadWhitePoint(m, "HdrWhitePoint");
                    expected[mi * 2] = GradingEngine.BuildLut(p, LutFlavor.Sdr, sdrWhite);
                    expected[mi * 2 + 1] = GradingEngine.BuildLut(p, LutFlavor.Hdr, hdrWhite);
                    Console.WriteLine($"settings monitor{mi}: {m.GetProperty("FriendlyName").GetString()} temp={p.Temperature} contrast={p.Contrast} " +
                                      $"SDR wp=({sdrWhite.DeltaU:+0.0000;-0.0000},{sdrWhite.DeltaV:+0.0000;-0.0000},protect {sdrWhite.ChromaProtection}) " +
                                      $"HDR wp=({hdrWhite.DeltaU:+0.0000;-0.0000},{hdrWhite.DeltaV:+0.0000;-0.0000},protect {hdrWhite.ChromaProtection})");
                    mi++;
                }
            }
            const int floats = GradingEngine.LutFloatsPerSlot;
            var data = (float*)(b + 128);
            for (var slot = 0; slot < 4; slot++)
            {
                if (expected[slot] is null)
                {
                    Console.WriteLine($"slot{slot}: no expected LUT (no settings entry)");
                    continue;
                }
                var maxDiff = 0f;
                var maxAt = -1;
                for (var i = 0; i < floats; i++)
                {
                    var d = Math.Abs(data[slot * floats + i] - expected[slot][i]);
                    if (d > maxDiff) { maxDiff = d; maxAt = i; }
                }
                Console.WriteLine($"slot{slot}: maxDiff={maxDiff:F6} at={maxAt}" + (maxDiff < 1e-5f ? "  MATCH" : "  MISMATCH"));
                if (slot == 1)
                {
                    Console.WriteLine($"  slot1[nearest idx?] first values: {data[floats]}, {data[floats + 1]}, {data[floats + 2]}, {data[floats + 3]}");
                }
            }
        }
        finally
        {
            UnmapViewOfFile(view);
            CloseHandle(mapping);
        }
        return 0;
    }

    private static WhitePointCalibration ReadWhitePoint(System.Text.Json.JsonElement monitor, string property)
    {
        var result = new WhitePointCalibration();
        if (!monitor.TryGetProperty(property, out var element) ||
            element.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            return result;
        }
        double D(string name) => element.TryGetProperty(name, out var value) && value.TryGetDouble(out var d) ? d : 0;
        result.DeltaU = D("DeltaU");
        result.DeltaV = D("DeltaV");
        result.ChromaProtection = D("ChromaProtection");
        result.Clamp();
        return result;
    }
}
