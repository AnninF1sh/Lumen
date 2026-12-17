using Lumen.App.ViewModels;
using Lumen.Core.Grading;
using Lumen.Core.Models;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var failures = new List<string>();
        void Check(bool condition, string message)
        {
            if (condition) return;
            failures.Add(message);
            Console.WriteLine("FAIL: " + message);
        }

        var info = new MonitorInfo
        {
            IdentityKey = "view-model-test",
            FriendlyName = "Test Display",
            Width = 3840,
            Height = 2160,
            RefreshRate = 120,
            IsHdr = false,
        };
        var parameters = new AdjustmentParams { Exposure = 0.12, Saturation = 8 };
        Check(typeof(AdjustmentParams).GetProperty("Temperature") == null &&
              typeof(AdjustmentParams).GetProperty("Tint") == null,
            "creative temperature/tint parameters are removed from the grading model");
        var sdr = new WhitePointCalibration();
        var hdr = new WhitePointCalibration();
        var changes = 0;
        var vm = new MonitorViewModel(info, parameters, sdr, hdr, true, _ => changes++, _ => { });

        Check(vm.WhitePointStatus.Contains("D65") && vm.WhitePointStatus.Contains("未调整"), "initial status says D65 and unadjusted");
        Check(vm.WhitePointPeakText.Contains("不改变"), "identity explains no visual change");

        var originalExposure = vm.Exposure;
        var originalSaturation = vm.Saturation;
        vm.WhitePointDeltaU = 0.006;
        vm.WhitePointDeltaV = -0.0045;
        vm.ChromaProtection = 40;
        Check(changes == 3, "each white point property notifies the LUT worker");
        Check(Math.Abs(sdr.DeltaU - 0.006) < 1e-12 && Math.Abs(sdr.DeltaV + 0.0045) < 1e-12 && sdr.ChromaProtection == 40,
            "SDR calibration values assigned");
        Check(hdr.IsIdentity && hdr.ChromaProtection == 0, "HDR calibration is independent");
        Check(vm.Exposure == originalExposure && vm.Saturation == originalSaturation,
            "white point does not mutate creative parameters");
        Check(vm.WhitePointStatus.Contains("目视微调") && vm.WhitePointStatus.Contains("未测量"), "modified status is honestly labelled");
        Check(vm.WhitePointPeakText.Contains("满白峰值保留") && vm.WhitePointPeakText.Contains("%"), "peak retention is reported");

        vm.ApplyParams(new AdjustmentParams { Saturation = -20, Exposure = 0.5 }, "test preset");
        Check(Math.Abs(vm.WhitePointDeltaU - 0.006) < 1e-12 && vm.ChromaProtection == 40,
            "applying a creative preset leaves white point calibration untouched");
        vm.Reset();
        Check(Math.Abs(vm.WhitePointDeltaU - 0.006) < 1e-12, "reset screen grade leaves white point calibration untouched");

        info.IsHdr = true;
        info.ActiveColorMode = 2;
        info.AdvancedColorInfoVersion = 2;
        info.HdrSupported = true;
        info.HdrUserEnabled = true;
        vm.UpdateInfo(info);
        Check(vm.WhitePointDeltaU == 0 && vm.ChromaProtection == 0, "HDR mode shows HDR slot rather than SDR slot");
        Check(vm.WhitePointStatus.Contains("HDR"), "mode label follows HDR state");
        vm.WhitePointDeltaU = -0.003;
        vm.ChromaProtection = 75;
        Check(Math.Abs(hdr.DeltaU + 0.003) < 1e-12 && hdr.ChromaProtection == 75, "HDR edits write HDR slot");
        Check(Math.Abs(sdr.DeltaU - 0.006) < 1e-12 && sdr.ChromaProtection == 40, "HDR edits do not overwrite SDR slot");
        vm.NudgeWhitePoint(0.0005, -0.0025);
        Check(Math.Abs(hdr.DeltaU + 0.0025) < 1e-12 && Math.Abs(hdr.DeltaV + 0.0025) < 1e-12,
            "nudge uses 0.0005 steps and clamps to range");
        vm.ResetWhitePoint();
        Check(hdr.IsIdentity && hdr.ChromaProtection == 0 && Math.Abs(sdr.DeltaU - 0.006) < 1e-12,
            "reset only resets the current output mode");

        // Windows WCG is advanced color but not HDR. It shares the FP16 LUT
        // calibration slot while labels must say WCG, never HDR.
        info.IsHdr = false;
        info.ActiveColorMode = 1;
        info.HdrSupported = false;
        info.HdrUserEnabled = false;
        info.WideColorSupported = true;
        info.WideColorUserEnabled = true;
        vm.UpdateInfo(info);
        Check(!vm.IsHdr && vm.IsWcg, "WCG is not classified as HDR");
        Check(vm.OutputLabel == "WCG · FP16 scRGB", "WCG output label is accurate: " + vm.OutputLabel);
        Check(vm.AdvancedColorModeText.Contains("WCG") && !vm.AdvancedColorModeText.Contains("HDR"), "WCG mode text is explicit");
        Check(vm.HdrSupportText == "不支持" && vm.HdrStateText.Contains("不是 HDR") && !vm.HdrStateText.StartsWith("已开启"),
            "HDR capability and state are both negative for WCG-only panel: " + vm.HdrStateText);
        Check(vm.WideColorStateText.Contains("已启用"), "WCG enabled state is reported");
        Check(vm.WhitePointStatus.Contains("WCG") && !vm.WhitePointStatus.Contains("HDR"), "white-point UI labels WCG correctly");
        Check(vm.WhitePointDeltaU == 0, "WCG uses the float-pipeline calibration slot matching the native LUT path");
        vm.WhitePointDeltaU = 0.002;
        Check(Math.Abs(hdr.DeltaU - 0.002) < 1e-12, "WCG edits write the float-pipeline slot");
        Check(vm.HdrStateText.Contains("WCG") && !vm.HdrStateText.Contains("已开启（HDR）"), "WCG state never says HDR is active");

        info.IsHdr = false;
        info.ActiveColorMode = 0;
        info.AdvancedColorInfoVersion = 2;
        info.HdrSupported = true;
        info.HdrUserEnabled = false;
        info.WideColorUserEnabled = false;
        vm.UpdateInfo(info);
        Check(Math.Abs(vm.WhitePointDeltaU - 0.006) < 1e-12 && vm.ChromaProtection == 40,
            "returning to SDR shows saved SDR calibration");
        vm.WhitePointDeltaU = 10;
        vm.WhitePointDeltaV = double.NaN;
        vm.ChromaProtection = 500;
        Check(vm.WhitePointDeltaU == WhitePointCalibration.MaxDeltaU && vm.WhitePointDeltaV == 0 &&
              vm.ChromaProtection == 100, "invalid or excessive UI values are clamped");

        if (failures.Count > 0)
        {
            Console.WriteLine($"{failures.Count} check(s) failed.");
            return 1;
        }
        Console.WriteLine("All per-monitor/per-mode white-point view-model checks passed.");
        return 0;
    }
}
