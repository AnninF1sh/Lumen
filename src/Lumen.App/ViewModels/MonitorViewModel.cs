using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using Lumen.Core.Grading;
using Lumen.Core.Models;
using Lumen.Core.Services;

namespace Lumen.App.ViewModels;

public sealed class MonitorViewModel : INotifyPropertyChanged
{
    private static readonly string[] ParameterPropertyNames =
    {
        nameof(Temperature), nameof(TemperatureOffsetK), nameof(Tint), nameof(Exposure), nameof(Contrast),
        nameof(Highlights), nameof(Shadows), nameof(Whites), nameof(Blacks), nameof(Hue),
        nameof(Saturation), nameof(TempTintText),
    };

    private readonly Action<MonitorViewModel> _paramsChanged;
    private readonly Action<MonitorViewModel> _enabledChanged;
    private readonly WhitePointCalibration _sdrWhitePoint;
    private readonly WhitePointCalibration _hdrWhitePoint;
    private MonitorInfo _info;
    private MonitorHardwareInfo? _hardware;
    private bool _enabled;
    private ColorAxisViewModel _selectedColorAxis = null!;
    private string _activePresetName = "原始";
    private long _revision;

    // Written by the background LUT worker, read by publish/topology handling.
    public float[]? SdrLut;
    public float[]? HdrLut;
    public long ProcessedRevision = -1;

    public MonitorViewModel(MonitorInfo info, AdjustmentParams parameters,
        WhitePointCalibration sdrWhitePoint, WhitePointCalibration hdrWhitePoint, bool enabled,
        Action<MonitorViewModel> paramsChanged, Action<MonitorViewModel> enabledChanged)
    {
        _info = info;
        Params = parameters;
        _sdrWhitePoint = sdrWhitePoint;
        _hdrWhitePoint = hdrWhitePoint;
        _enabled = enabled;
        _paramsChanged = paramsChanged;
        _enabledChanged = enabledChanged;
        for (var i = 0; i < ColorAxes.Count; i++)
        {
            ColorAxisItems.Add(new ColorAxisViewModel(this, i));
        }
        _selectedColorAxis = ColorAxisItems[0];
        _activePresetName = MatchPresetName(parameters);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public MonitorInfo Info => _info;
    public MonitorHardwareInfo Hardware => _hardware ??= MonitorHardwareInfoService.Read(_info);
    public AdjustmentParams Params { get; }
    public WhitePointCalibration SdrWhitePoint => _sdrWhitePoint;
    public WhitePointCalibration HdrWhitePoint => _hdrWhitePoint;
    public long Revision => Volatile.Read(ref _revision);
    public ObservableCollection<ColorAxisViewModel> ColorAxisItems { get; } = new();

    public ColorAxisViewModel SelectedColorAxis
    {
        get => _selectedColorAxis;
        set
        {
            value ??= ColorAxisItems[0];
            if (ReferenceEquals(_selectedColorAxis, value)) return;
            _selectedColorAxis = value;
            OnPropertyChanged();
        }
    }

    public string DisplayName => _info.DisplayName;
    public string ModeSummary => _info.ModeText;
    public string ListModeSummary
    {
        get
        {
            var resolution = _info.Width == 3840 && _info.Height == 2160 ? "4K" :
                _info.Width == 2560 && _info.Height == 1440 ? "2K" :
                _info.Width == 1920 && _info.Height == 1080 ? "1080p" :
                $"{_info.Width}×{_info.Height}";
            var refresh = _info.RefreshRate > 0 ? $" · {_info.RefreshRate}Hz" : "";
            var colorMode = _info.IsHdr ? " · HDR" : _info.IsWcg ? " · WCG" : "";
            return resolution + refresh + colorMode;
        }
    }
    public bool IsHdr => _info.IsHdr;
    public bool IsWcg => _info.IsWcg;
    public bool IsPrimary => _info.IsPrimary;
    public string OutputLabel => _info.IsHdr
        ? "HDR · BT.2020 PQ"
        : _info.IsWcg ? "WCG · FP16 scRGB" : "SDR · sRGB";
    public string MonitorBadge => (_info.Index + 1).ToString("00");
    public string IndexText => $"显示器 {MonitorBadge}";
    public string ResolutionText => $"{_info.Width} × {_info.Height}";
    public string RefreshRateText => _info.RefreshRate > 0 ? $"{_info.RefreshRate} Hz" : "未报告";
    public string DesktopPositionText => $"X {_info.Left} · Y {_info.Top}";
    public string PrimaryText => _info.IsPrimary ? "是" : "否";
    public string HdrStateText
    {
        get
        {
            if (_info.IsHdr) return "已开启（HDR）";
            if (_info.AdvancedColorInfoVersion < 2) return "未知（旧版系统接口无法区分 WCG 与 HDR）";
            if (_info.IsWcg) return "未开启（当前为 WCG，不是 HDR）";
            if (!_info.HdrSupported) return "未开启（此显示器不支持 HDR）";
            if (_info.HdrUserEnabled) return "已请求开启，但当前未激活";
            return "未开启（此显示器支持 HDR）";
        }
    }
    public string HdrSupportText => _info.AdvancedColorInfoVersion < 2
        ? "未知"
        : _info.HdrSupported ? "支持" : "不支持";
    public string WideColorStateText => _info.AdvancedColorInfoVersion < 2
        ? "未知"
        : _info.IsWcg
            ? "已启用（WCG）"
            : !_info.WideColorSupported ? "不支持"
                : _info.WideColorUserEnabled ? "已请求，但当前未激活" : "可用，未启用";
    public string AdvancedColorModeText => _info.ActiveColorMode switch
    {
        2 => "HDR（高动态范围）",
        1 => "WCG（广色域，SDR 亮度）",
        0 => "SDR（标准动态范围）",
        _ => "未知",
    };
    public string FilterStateText => Enabled ? "已启用" : "已暂停";
    public string GdiNameText => string.IsNullOrWhiteSpace(_info.GdiName) ? "未报告" : _info.GdiName;
    public string DevicePathText => string.IsNullOrWhiteSpace(_info.DevicePath) ? "未报告" : _info.DevicePath;
    public string TempTintText =>
        $"色温 {GradingEngine.TemperatureOffsetKelvinFromSlider(Params.Temperature):+0;-0;0} K · 色调 {Params.Tint:+0;-0;0}";
    public string WhitePointTargetText =>
        $"Δu′ {CurrentWhitePoint.DeltaU:+0.0000;-0.0000;0.0000} · Δv′ {CurrentWhitePoint.DeltaV:+0.0000;-0.0000;0.0000}";
    public string WhitePointProtectionText => $"{CurrentWhitePoint.ChromaProtection:0}%";

    private string ActiveModeShort => _info.IsHdr ? "HDR" : _info.IsWcg ? "WCG" : "SDR";

    // Both HDR and WCG use Windows' FP16 scRGB composition path, so they share
    // the floating-point LUT calibration slot. IsHdr itself remains strictly
    // the real HDR active state from DisplayConfig INFO_2.
    private WhitePointCalibration CurrentWhitePoint => _info.UsesFloatPipeline ? _hdrWhitePoint : _sdrWhitePoint;

    public string WhitePointModeLabel => $"{ActiveModeShort} · D65";

    public string WhitePointStatus
    {
        get
        {
            var mode = ActiveModeShort;
            return CurrentWhitePoint.IsIdentity
                ? $"{mode} · D65 基准 · 未调整"
                : $"{mode} · 目视微调 · 未测量";
        }
    }

    public string WhitePointPeakText
    {
        get
        {
            var balance = CurrentWhitePoint;
            if (balance.IsIdentity)
            {
                return balance.ChromaProtection > 0
                    ? "白点未移动；保护彩色暂不影响画面。"
                    : "D65 原始白场 · 不改变当前画面";
            }
            var retained = GradingEngine.WhitePointPeakScale(balance) * 100.0;
            return $"满白峰值保留 {retained:0.0}% · 已预留高光余量";
        }
    }

    public double WhitePointDeltaU
    {
        get => CurrentWhitePoint.DeltaU;
        set
        {
            var next = double.IsFinite(value)
                ? Math.Clamp(value, WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU)
                : 0.0;
            if (Math.Abs(CurrentWhitePoint.DeltaU - next) < 1e-10) return;
            CurrentWhitePoint.DeltaU = next;
            NotifyWhitePointChanged();
        }
    }

    public double WhitePointDeltaV
    {
        get => CurrentWhitePoint.DeltaV;
        set
        {
            var next = double.IsFinite(value)
                ? Math.Clamp(value, WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV)
                : 0.0;
            if (Math.Abs(CurrentWhitePoint.DeltaV - next) < 1e-10) return;
            CurrentWhitePoint.DeltaV = next;
            NotifyWhitePointChanged();
        }
    }

    public double ChromaProtection
    {
        get => CurrentWhitePoint.ChromaProtection;
        set
        {
            var next = double.IsFinite(value)
                ? Math.Clamp(value, 0.0, WhitePointCalibration.MaxChromaProtection)
                : 0.0;
            if (Math.Abs(CurrentWhitePoint.ChromaProtection - next) < 1e-10) return;
            CurrentWhitePoint.ChromaProtection = next;
            NotifyWhitePointChanged();
        }
    }

    public void NudgeWhitePoint(double deltaU, double deltaV)
    {
        var balance = CurrentWhitePoint;
        var u = Math.Round(Math.Clamp(balance.DeltaU + deltaU,
            WhitePointCalibration.MinDeltaU, WhitePointCalibration.MaxDeltaU), 4, MidpointRounding.AwayFromZero);
        var v = Math.Round(Math.Clamp(balance.DeltaV + deltaV,
            WhitePointCalibration.MinDeltaV, WhitePointCalibration.MaxDeltaV), 4, MidpointRounding.AwayFromZero);
        if (Math.Abs(u - balance.DeltaU) < 1e-10 && Math.Abs(v - balance.DeltaV) < 1e-10) return;
        balance.DeltaU = u;
        balance.DeltaV = v;
        NotifyWhitePointChanged();
    }

    public void ResetWhitePoint()
    {
        var balance = CurrentWhitePoint;
        if (balance.IsIdentity && Math.Abs(balance.ChromaProtection) < 1e-10) return;
        balance.Reset();
        NotifyWhitePointChanged();
    }

    public string ActivePresetName
    {
        get => _activePresetName;
        private set
        {
            if (_activePresetName == value) return;
            _activePresetName = value;
            OnPropertyChanged();
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FilterStateText));
            _enabledChanged(this);
        }
    }

    public override string ToString() => DisplayName;

    public double Temperature
    {
        get => Params.Temperature;
        set
        {
            SetParam(Params.Temperature, value, v => Params.Temperature = v);
            OnPropertyChanged(nameof(TemperatureOffsetK));
            OnPropertyChanged(nameof(TempTintText));
        }
    }

    /// <summary>
    /// Temperature as a signed Kelvin offset from the 6500 K neutral point:
    /// positive is warmer, negative is cooler, and 0 K means no temperature
    /// adjustment at all.
    /// </summary>
    public double TemperatureOffsetK
    {
        get => Math.Round(GradingEngine.TemperatureOffsetKelvinFromSlider(Params.Temperature),
            MidpointRounding.AwayFromZero);
        set
        {
            var internalValue = GradingEngine.TemperatureSliderFromOffsetKelvin(value);
            if (Math.Abs(Params.Temperature - internalValue) < 1e-9) return;
            Params.Temperature = internalValue;
            Interlocked.Increment(ref _revision);
            OnPropertyChanged();
            OnPropertyChanged(nameof(Temperature));
            OnPropertyChanged(nameof(TempTintText));
            ActivePresetName = MatchPresetName(Params);
            _paramsChanged(this);
        }
    }

    public double Tint
    {
        get => Params.Tint;
        set
        {
            SetParam(Params.Tint, value, v => Params.Tint = v);
            OnPropertyChanged(nameof(TempTintText));
        }
    }

    public double Exposure
    {
        get => Params.Exposure;
        set => SetParam(Params.Exposure, value, v => Params.Exposure = v);
    }

    public double Contrast
    {
        get => Params.Contrast;
        set => SetParam(Params.Contrast, value, v => Params.Contrast = v);
    }

    public double Highlights
    {
        get => Params.Highlights;
        set => SetParam(Params.Highlights, value, v => Params.Highlights = v);
    }

    public double Shadows
    {
        get => Params.Shadows;
        set => SetParam(Params.Shadows, value, v => Params.Shadows = v);
    }

    public double Whites
    {
        get => Params.Whites;
        set => SetParam(Params.Whites, value, v => Params.Whites = v);
    }

    public double Blacks
    {
        get => Params.Blacks;
        set => SetParam(Params.Blacks, value, v => Params.Blacks = v);
    }

    public double Hue
    {
        get => Params.Hue;
        set => SetParam(Params.Hue, value, v => Params.Hue = v);
    }

    public double Saturation
    {
        get => Params.Saturation;
        set => SetParam(Params.Saturation, value, v => Params.Saturation = v);
    }

    public void UpdateInfo(MonitorInfo info)
    {
        _info = info;
        OnPropertyChanged(nameof(Info));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(ModeSummary));
        OnPropertyChanged(nameof(ListModeSummary));
        OnPropertyChanged(nameof(IsHdr));
        OnPropertyChanged(nameof(IsWcg));
        OnPropertyChanged(nameof(IsPrimary));
        OnPropertyChanged(nameof(OutputLabel));
        OnPropertyChanged(nameof(MonitorBadge));
        OnPropertyChanged(nameof(IndexText));
        OnPropertyChanged(nameof(ResolutionText));
        OnPropertyChanged(nameof(RefreshRateText));
        OnPropertyChanged(nameof(DesktopPositionText));
        OnPropertyChanged(nameof(PrimaryText));
        OnPropertyChanged(nameof(HdrStateText));
        OnPropertyChanged(nameof(HdrSupportText));
        OnPropertyChanged(nameof(WideColorStateText));
        OnPropertyChanged(nameof(AdvancedColorModeText));
        OnPropertyChanged(nameof(FilterStateText));
        OnPropertyChanged(nameof(GdiNameText));
        OnPropertyChanged(nameof(DevicePathText));
        OnPropertyChanged(nameof(WhitePointModeLabel));
        OnPropertyChanged(nameof(WhitePointStatus));
        OnPropertyChanged(nameof(WhitePointPeakText));
        OnPropertyChanged(nameof(WhitePointDeltaU));
        OnPropertyChanged(nameof(WhitePointDeltaV));
        OnPropertyChanged(nameof(ChromaProtection));
    }

    public void ApplyParams(AdjustmentParams source, string? presetName = null)
    {
        Params.CopyFrom(source);
        Params.Clamp();
        Interlocked.Increment(ref _revision);
        foreach (var name in ParameterPropertyNames)
        {
            OnPropertyChanged(name);
        }
        foreach (var axis in ColorAxisItems)
        {
            axis.Refresh();
        }
        ActivePresetName = presetName ?? MatchPresetName(Params);
        _paramsChanged(this);
    }

    public void Reset()
    {
        ApplyParams(new AdjustmentParams(), "原始");
    }

    private void SetParam(double current, double value, Action<double> setter, [CallerMemberName] string? name = null)
    {
        if (Math.Abs(current - value) < 1e-9) return;
        setter(value);
        Interlocked.Increment(ref _revision);
        OnPropertyChanged(name);
        ActivePresetName = MatchPresetName(Params);
        _paramsChanged(this);
    }

    internal void NotifyColorAxisChanged()
    {
        Interlocked.Increment(ref _revision);
        ActivePresetName = MatchPresetName(Params);
        _paramsChanged(this);
    }

    private void NotifyWhitePointChanged()
    {
        Interlocked.Increment(ref _revision);
        OnPropertyChanged(nameof(WhitePointDeltaU));
        OnPropertyChanged(nameof(WhitePointDeltaV));
        OnPropertyChanged(nameof(ChromaProtection));
        OnPropertyChanged(nameof(WhitePointStatus));
        OnPropertyChanged(nameof(WhitePointPeakText));
        OnPropertyChanged(nameof(WhitePointTargetText));
        OnPropertyChanged(nameof(WhitePointProtectionText));
        _paramsChanged(this);
    }

    private static string MatchPresetName(AdjustmentParams p)
    {
        foreach (var preset in PresetLibrary.CustomPresets)
        {
            if (ParamsEqual(p, preset.Params)) return preset.Name;
        }
        foreach (var preset in PresetLibrary.BuiltIn)
        {
            if (ParamsEqual(p, preset.Params)) return preset.Name;
        }
        return "自定义";
    }

    public void RefreshPresetName()
    {
        ActivePresetName = MatchPresetName(Params);
    }

    private static bool ParamsEqual(AdjustmentParams a, AdjustmentParams b)
    {
        const double eps = 1e-6;
        return Math.Abs(a.Temperature - b.Temperature) < eps &&
               Math.Abs(a.Tint - b.Tint) < eps &&
               Math.Abs(a.Exposure - b.Exposure) < eps &&
               Math.Abs(a.Contrast - b.Contrast) < eps &&
               Math.Abs(a.Highlights - b.Highlights) < eps &&
               Math.Abs(a.Shadows - b.Shadows) < eps &&
               Math.Abs(a.Whites - b.Whites) < eps &&
               Math.Abs(a.Blacks - b.Blacks) < eps &&
               Math.Abs(a.Hue - b.Hue) < eps &&
               Math.Abs(a.Saturation - b.Saturation) < eps &&
               AxisArraysEqual(a.ColorAxisHue, b.ColorAxisHue) &&
               AxisArraysEqual(a.ColorAxisSaturation, b.ColorAxisSaturation) &&
               AxisArraysEqual(a.ColorAxisBrightness, b.ColorAxisBrightness);
    }

    private static bool AxisArraysEqual(double[]? a, double[]? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            if (Math.Abs(a[i] - b[i]) >= 1e-6) return false;
        }
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
