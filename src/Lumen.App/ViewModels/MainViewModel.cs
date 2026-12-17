using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lumen.Core.Grading;
using Lumen.Core.Models;
using Lumen.Core.Rendering;
using Lumen.Core.Services;
using Lumen.App.Diagnostics;
using Lumen.App.Services;

namespace Lumen.App.ViewModels;

public enum PreviewPaneMode
{
    ColorChecker,
    WhitePoint,
    ImageComparison,
}

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly InjectionService _injector = new();
    private readonly SharedLutClient _client = new();
    private readonly SemaphoreSlim _engineGate = new(1, 1);
    private readonly SemaphoreSlim _workSignal = new(0, int.MaxValue);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _workerTask;
    private readonly DispatcherTimer _topologyTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly List<PresetDefinition> _customPresets = new();
    private readonly object _publishGate = new();

    private MonitorViewModel[] _monitorSnapshot = Array.Empty<MonitorViewModel>();
    private PersistedState _state;
    private MonitorViewModel? _selectedMonitor;
    private volatile bool _filterEnabled;
    private volatile bool _engineConnected;
    private volatile bool _busy;
    private volatile bool _compareActive;
    private PreviewPaneMode _previewPaneMode = PreviewPaneMode.ColorChecker;
    private volatile ImageComparisonSource? _comparisonImage;
    private ImageSource? _comparisonOriginalImage;
    private ImageSource? _comparisonFilteredImage;
    private string? _imageComparisonError;
    private bool _imagePreviewWindowActive;
    private long _lastImagePreviewRenderTicks;
    private int _imageRenderWakeupScheduled;
    private MonitorViewModel? _previewLutMonitor;
    private long _previewLutRevision = -1;
    private bool _previewLutFloatSlot;
    private float[]? _previewLutCache;
    private bool _initialized;
    private volatile bool _disposed;
    private bool _checkingEngine;
    private bool _rebuildingMonitors;
    private string _engineStatus = "滤镜未启用";
    private string? _lastError;
    private DateTime _nextReconnectAttemptUtc = DateTime.MinValue;

    public MainViewModel()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _state = SettingsStore.Load();

        foreach (var preset in _state.CustomPresets)
        {
            _customPresets.Add(preset);
        }
        PresetLibrary.SetCustomPresets(_customPresets);
        foreach (var preset in PresetLibrary.BuiltIn)
        {
            Presets.Add(new PresetViewModel(preset));
        }
        foreach (var preset in _customPresets)
        {
            Presets.Add(new PresetViewModel(preset));
        }

        var infos = SafeEnumerateDisplays();
        BuildInitialMonitors(infos);

        _workerTask = Task.Run(WorkerLoopAsync);
        _topologyTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _topologyTimer.Tick += async (_, _) => await OnTopologyTickAsync();
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveStateNow();
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<MonitorViewModel> Monitors { get; } = new();
    public ObservableCollection<PresetViewModel> Presets { get; } = new();

    public MonitorViewModel? SelectedMonitor
    {
        get => _selectedMonitor;
        set
        {
            if (_rebuildingMonitors && value is null) return;
            if (ReferenceEquals(_selectedMonitor, value)) return;
            _selectedMonitor = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(PreviewCaption));
            if (_previewPaneMode == PreviewPaneMode.ImageComparison) ScheduleWork();
            ScheduleSave();
        }
    }

    public bool HasSelection => _selectedMonitor is not null;

    public bool FilterEnabled
    {
        get => _filterEnabled;
        private set
        {
            if (_filterEnabled == value) return;
            _filterEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FilterStateText));
            UpdateEngineStatus();
        }
    }

    public bool CompareActive
    {
        get => _compareActive;
        private set
        {
            if (_compareActive == value) return;
            _compareActive = value;
            OnPropertyChanged();
            PublishCurrent();
        }
    }

    public PreviewPaneMode PreviewPaneMode => _previewPaneMode;

    public bool IsColorCheckerPreview => _previewPaneMode == PreviewPaneMode.ColorChecker;
    public bool IsWhitePointPreview => _previewPaneMode == PreviewPaneMode.WhitePoint;
    public bool IsImageComparisonPreview => _previewPaneMode == PreviewPaneMode.ImageComparison;
    public bool ShowWhitePointCardPreview => IsWhitePointPreview;
    public bool ShowColorCheckerPreview => IsColorCheckerPreview;
    public bool ShowImageComparisonPreview => IsImageComparisonPreview;
    public bool ShowChartPreview => !IsImageComparisonPreview;
    public bool ShowHoldCompareButton => !IsImageComparisonPreview;
    public bool ShowImageEmptyState => IsImageComparisonPreview && _comparisonImage is null;
    public bool HasComparisonImage => _comparisonImage is not null;
    public ImageSource? ComparisonOriginalImage => _comparisonOriginalImage;
    public ImageSource? ComparisonFilteredImage => _comparisonFilteredImage;
    public string? ImageComparisonError => _imageComparisonError;
    public bool HasImageComparisonError => !string.IsNullOrEmpty(_imageComparisonError);

    private bool ImageComparisonBypassActive =>
        _previewPaneMode == PreviewPaneMode.ImageComparison && _comparisonImage is not null &&
        _imagePreviewWindowActive;

    /// <summary>
    /// While an image is shown, the software-graded preview must not also pass
    /// through the live DWM LUT. Bypass only while the app is active; returning
    /// to other apps immediately restores the normal screen calibration.
    /// </summary>
    public void SetImagePreviewWindowActive(bool active)
    {
        if (_imagePreviewWindowActive == active) return;
        _imagePreviewWindowActive = active;
        OnPropertyChanged(nameof(FilterStateText));
        UpdateEngineStatus();
        PublishCurrent();
    }

    public string PreviewCaption => _previewPaneMode switch
    {
        PreviewPaneMode.WhitePoint => "白点目视卡 · D65 中性基准",
        PreviewPaneMode.ImageComparison when _comparisonImage is not null =>
            $"图片对比 · {_comparisonImage.FileName} · SDR 模拟",
        PreviewPaneMode.ImageComparison => "图片对比 · 本机图片不上传",
        _ => "ColorChecker 24 · sRGB 参考",
    };

    public void SetPreviewMode(PreviewPaneMode mode)
    {
        if (_previewPaneMode == mode) return;
        _previewPaneMode = mode;
        if (mode != PreviewPaneMode.ImageComparison) ClearImageComparisonError();
        OnPropertyChanged(nameof(PreviewPaneMode));
        OnPropertyChanged(nameof(IsColorCheckerPreview));
        OnPropertyChanged(nameof(IsWhitePointPreview));
        OnPropertyChanged(nameof(IsImageComparisonPreview));
        OnPropertyChanged(nameof(ShowWhitePointCardPreview));
        OnPropertyChanged(nameof(ShowColorCheckerPreview));
        OnPropertyChanged(nameof(ShowImageComparisonPreview));
        OnPropertyChanged(nameof(ShowChartPreview));
        OnPropertyChanged(nameof(ShowHoldCompareButton));
        OnPropertyChanged(nameof(ShowImageEmptyState));
        OnPropertyChanged(nameof(PreviewCaption));
        OnPropertyChanged(nameof(FilterStateText));
        UpdateEngineStatus();
        PublishCurrent();
        ScheduleWork();
    }

    public async Task<bool> LoadComparisonImageAsync(string path)
    {
        _imageComparisonError = null;
        OnPropertyChanged(nameof(ImageComparisonError));
        OnPropertyChanged(nameof(HasImageComparisonError));
        try
        {
            var source = await ImageComparisonSource.LoadAsync(path);
            if (_disposed) return false;
            SetComparisonImage(source);
            return true;
        }
        catch (Exception ex)
        {
            _imageComparisonError = "无法读取图片：" + ex.Message;
            OnPropertyChanged(nameof(ImageComparisonError));
            OnPropertyChanged(nameof(HasImageComparisonError));
            AppLog.Write("Image comparison load failed: " + ex);
            return false;
        }
    }

    /// <summary>
    /// Installs an already-decoded in-memory image. Kept separate from file I/O
    /// so diagnostics can verify the comparison view without a dialog.
    /// </summary>
    public void SetComparisonImage(ImageComparisonSource source)
    {
        if (_disposed) return;
        _comparisonImage = source;
        _comparisonOriginalImage = source.OriginalBitmap;
        _comparisonFilteredImage = source.OriginalBitmap;
        _lastImagePreviewRenderTicks = 0;
        OnPropertyChanged(nameof(ComparisonOriginalImage));
        OnPropertyChanged(nameof(ComparisonFilteredImage));
        OnPropertyChanged(nameof(HasComparisonImage));
        OnPropertyChanged(nameof(ShowImageEmptyState));
        OnPropertyChanged(nameof(PreviewCaption));
        AppLog.Write($"Image comparison loaded: {source.FileName}, {source.Width}x{source.Height}");
        SetPreviewMode(PreviewPaneMode.ImageComparison);
        if (_previewPaneMode == PreviewPaneMode.ImageComparison)
        {
            OnPropertyChanged(nameof(FilterStateText));
            UpdateEngineStatus();
            PublishCurrent();
        }
        ScheduleWork();
    }

    public void ClearComparisonImage()
    {
        if (_comparisonImage is null) return;
        _comparisonImage = null;
        _comparisonOriginalImage = null;
        _comparisonFilteredImage = null;
        _imageComparisonError = null;
        OnPropertyChanged(nameof(ComparisonOriginalImage));
        OnPropertyChanged(nameof(ComparisonFilteredImage));
        OnPropertyChanged(nameof(HasComparisonImage));
        OnPropertyChanged(nameof(ShowImageEmptyState));
        OnPropertyChanged(nameof(PreviewCaption));
        OnPropertyChanged(nameof(ImageComparisonError));
        OnPropertyChanged(nameof(HasImageComparisonError));
        OnPropertyChanged(nameof(FilterStateText));
        UpdateEngineStatus();
        PublishCurrent();
    }

    public void ClearImageComparisonError()
    {
        if (_imageComparisonError is null) return;
        _imageComparisonError = null;
        OnPropertyChanged(nameof(ImageComparisonError));
        OnPropertyChanged(nameof(HasImageComparisonError));
    }

    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (_busy == value) return;
            _busy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanToggle));
            UpdateEngineStatus();
        }
    }

    public bool CanToggle => !_busy;

    public string FilterStateText => FilterEnabled
        ? ImageComparisonBypassActive ? "对比暂挂" : "已启用"
        : "未启用";

    public string EngineStatus
    {
        get => _engineStatus;
        private set
        {
            if (_engineStatus == value) return;
            _engineStatus = value;
            OnPropertyChanged();
        }
    }

    public string? LastError
    {
        get => _lastError;
        private set
        {
            if (_lastError == value) return;
            _lastError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasError));
            UpdateEngineStatus();
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_lastError);

    public bool HotkeyRegistered { get; set; }

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        AppLog.Write($"InitializeAsync: savedFilter={_state.FilterEnabled}, hookLoaded={_injector.IsHookLoaded()}, monitors={Monitors.Count}");

        _topologyTimer.Start();
        ScheduleWork();

        if (_state.FilterEnabled || _injector.IsHookLoaded())
        {
            var wantEnabled = _state.FilterEnabled;
            SetBusy(true);
            try
            {
                await EnsureEngineLoadedAsync();
                _engineConnected = true;
                FilterEnabled = wantEnabled;
                LastError = null;
                if (!wantEnabled)
                {
                    // Hook is still installed from a previous run: publish the off flag.
                    _state.FilterEnabled = false;
                }
                ScheduleWork();
            }
            catch (Exception ex)
            {
                RecordEngineError("初始化时自动载入滤镜失败", ex);
                FilterEnabled = false;
            }
            finally
            {
                SetBusy(false);
            }
        }

        UpdateEngineStatus();
        if (_state.Version < 3)
        {
            // Persist the new per-mode calibration slots (identity defaults)
            // once on upgrade. Existing creative values are captured unchanged.
            ScheduleSave();
        }
    }

    public async Task<bool> SetFilterEnabledAsync(bool enable)
    {
        if (_disposed || _busy) return false;
        if (enable == _filterEnabled)
        {
            return true;
        }

        if (enable)
        {
            SetBusy(true);
            try
            {
                await EnsureEngineLoadedAsync();
                FilterEnabled = true;
                LastError = null;
                _state.FilterEnabled = true;
                PublishCurrent();
                ScheduleWork();
                ScheduleSave();
                return true;
            }
            catch (Exception ex)
            {
                RecordEngineError("启用屏幕滤镜失败", ex);
                FilterEnabled = false;
                return false;
            }
            finally
            {
                SetBusy(false);
            }
        }

        FilterEnabled = false;
        _state.FilterEnabled = false;
        PublishCurrent();
        ScheduleWork();
        ScheduleSave();
        return true;
    }

    public void SetCompareActive(bool active)
    {
        if (_disposed) return;
        CompareActive = active;
    }

    public void ApplyPreset(PresetViewModel preset)
    {
        SelectedMonitor?.ApplyParams(preset.Definition.Params, preset.Definition.Name);
    }

    public bool TrySaveCustomPreset(string? name, out string error)
    {
        error = "";
        name = (name ?? "").Trim();
        if (name.Length == 0)
        {
            error = "请输入预设名称。";
            return false;
        }
        if (name.Length > 24)
        {
            error = "预设名称最长 24 个字符。";
            return false;
        }
        if (_selectedMonitor is null)
        {
            error = "请先选择一块屏幕。";
            return false;
        }
        if (PresetLibrary.BuiltIn.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) ||
            _customPresets.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            error = "已有同名预设，请换一个名称。";
            return false;
        }

        var definition = new PresetDefinition
        {
            Id = "custom-" + Guid.NewGuid().ToString("N"),
            Name = name,
            Description = "自定义预设",
            SwatchStart = "#8CA7D9",
            SwatchEnd = "#3E465E",
            Params = _selectedMonitor.Params.Clone(),
            IsCustom = true,
        };
        _customPresets.Add(definition);
        PresetLibrary.SetCustomPresets(_customPresets);
        Presets.Add(new PresetViewModel(definition));
        foreach (var monitor in Monitors)
        {
            monitor.RefreshPresetName();
        }
        ScheduleSave();
        return true;
    }

    public bool TryDeleteCustomPreset(PresetViewModel? preset, out string error)
    {
        error = "";
        if (preset is null || !preset.IsCustom) return false;
        var removed = _customPresets.RemoveAll(p => p.Id == preset.Definition.Id) > 0;
        if (!removed) return false;
        Presets.Remove(preset);
        PresetLibrary.SetCustomPresets(_customPresets);
        foreach (var monitor in Monitors)
        {
            monitor.RefreshPresetName();
        }
        ScheduleSave();
        return true;
    }

    public void ResetSelected()
    {
        SelectedMonitor?.Reset();
    }

    public void ResetSelectedWhitePoint()
    {
        SelectedMonitor?.ResetWhitePoint();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _topologyTimer.Stop();
        _saveTimer.Stop();
        try
        {
            var captured = CaptureState();
            _state = captured;
            SettingsStore.Save(captured);
        }
        catch
        {
            // ignore
        }
        _disposed = true;
        _cts.Cancel();
        try { _workSignal.Release(); } catch { /* ignore */ }
        _engineConnected = false;
        try { _client.Dispose(); } catch { /* ignore */ }
        try { _injector.Uninject(); } catch { /* best effort */ }
        _cts.Dispose();
    }

    private async Task EnsureEngineLoadedAsync()
    {
        AppLog.Write($"EnsureEngineLoaded: hookLoaded={_injector.IsHookLoaded()}, clientConnected={_client.IsConnected}, dllExists={File.Exists(InjectionService.SourceDllPath)}, dll={InjectionService.SourceDllPath}");
        await _engineGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_injector.IsHookLoaded())
            {
                _injector.Inject(InjectionService.SourceDllPath);
            }
            if (!_client.IsConnected && !_client.TryConnect(TimeSpan.FromSeconds(5)))
            {
                throw new InvalidOperationException("无法连接到滤镜共享内存。");
            }
            _engineConnected = true;
            AppLog.Write("EnsureEngineLoaded: injection and shared-memory connection OK");
        }
        catch
        {
            _engineConnected = false;
            throw;
        }
        finally
        {
            _engineGate.Release();
        }
    }

    private void SetBusy(bool busy)
    {
        IsBusy = busy;
    }

    private void UpdateEngineStatus()
    {
        string text;
        if (_busy)
        {
            text = "正在接入滤镜内核…";
        }
        else if (_filterEnabled && _engineConnected && ImageComparisonBypassActive)
        {
            text = "图片对比 · 实时滤镜暂挂";
        }
        else if (_filterEnabled && _engineConnected)
        {
            text = "滤镜已启用 · DWM 已连接";
        }
        else if (_filterEnabled)
        {
            text = "滤镜未连接";
        }
        else if (_engineConnected)
        {
            text = "滤镜已暂停";
        }
        else if (_lastError != null)
        {
            text = "滤镜载入失败";
        }
        else
        {
            text = "滤镜未启用";
        }

        if (_engineStatus != text)
        {
            _engineStatus = text;
            OnPropertyChanged(nameof(EngineStatus));
        }
    }

    private void OnMonitorParamsChanged(MonitorViewModel monitor)
    {
        ScheduleWork();
        ScheduleSave();
    }

    private void OnMonitorEnabledChanged(MonitorViewModel monitor)
    {
        PublishCurrent();
        ScheduleWork();
        ScheduleSave();
    }

    private void ScheduleWork()
    {
        if (_disposed) return;
        try
        {
            _workSignal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Plenty of work is already queued.
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void ScheduleSave()
    {
        if (_disposed) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private PersistedState CaptureState()
    {
        var map = new Dictionary<string, PersistedMonitorState>();
        foreach (var old in _state.Monitors)
        {
            if (old.IdentityKey is not null)
            {
                map[old.IdentityKey] = old;
            }
        }

        foreach (var vm in Monitors)
        {
            map[vm.Info.IdentityKey] = new PersistedMonitorState
            {
                IdentityKey = vm.Info.IdentityKey,
                FriendlyName = vm.Info.FriendlyName,
                Enabled = vm.Enabled,
                Params = vm.Params.Clone(),
                SdrWhitePoint = vm.SdrWhitePoint.Clone(),
                HdrWhitePoint = vm.HdrWhitePoint.Clone(),
            };
        }

        return new PersistedState
        {
            Version = 3,
            FilterEnabled = _filterEnabled,
            SelectedMonitorKey = _selectedMonitor?.Info.IdentityKey ?? _state.SelectedMonitorKey,
            Monitors = map.Values.ToList(),
            CustomPresets = _customPresets.ToList(),
        };
    }

    private void SaveStateNow()
    {
        if (_disposed) return;
        var captured = CaptureState();
        _state = captured;
        SettingsStore.Save(captured);
    }

    private async Task WorkerLoopAsync()
    {
        AppLog.Write("Worker loop started");
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await _workSignal.WaitAsync(_cts.Token).ConfigureAwait(false);
                await Task.Delay(10, _cts.Token).ConfigureAwait(false);
                while (_workSignal.CurrentCount > 0)
                {
                    await _workSignal.WaitAsync(0).ConfigureAwait(false);
                }
                ProcessWorkAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            AppLog.Write("Worker loop error: " + ex);
            await _dispatcher.InvokeAsync(() => LastError = "显示处理线程出错: " + ex.Message);
        }
    }

    private void ProcessWorkAsync()
    {
        var monitors = Volatile.Read(ref _monitorSnapshot);
        foreach (var vm in monitors)
        {
            var revision = vm.Revision;
            if (vm.ProcessedRevision == revision && vm.SdrLut is not null && vm.HdrLut is not null)
            {
                continue;
            }

            var snapshot = vm.Params.Clone();
            var sdrWhitePoint = vm.SdrWhitePoint.Clone();
            var hdrWhitePoint = vm.HdrWhitePoint.Clone();
            var sdrLut = GradingEngine.BuildLut(snapshot, LutFlavor.Sdr, sdrWhitePoint);
            var hdrLut = GradingEngine.BuildLut(snapshot, LutFlavor.Hdr, hdrWhitePoint);

            vm.SdrLut = sdrLut;
            vm.HdrLut = hdrLut;
            vm.ProcessedRevision = revision;
        }

        RenderComparisonPreview();
        PublishCurrent();
    }

    private void RenderComparisonPreview()
    {
        var image = _comparisonImage;
        if (_previewPaneMode != PreviewPaneMode.ImageComparison || image is null) return;
        var monitor = _selectedMonitor;
        if (monitor is null) return;

        // A slider drag can produce many revisions per second. The preview is
        // illustrative and expensive, so render at most about 12 frames/s and
        // coalesce the intermediate revisions into one delayed worker wakeup.
        var now = Environment.TickCount64;
        if (now - _lastImagePreviewRenderTicks < 80)
        {
            if (Interlocked.Exchange(ref _imageRenderWakeupScheduled, 1) == 0)
            {
                _ = Task.Run(async () =>
                {
                    try { await Task.Delay(90, _cts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                    finally
                    {
                        Interlocked.Exchange(ref _imageRenderWakeupScheduled, 0);
                        if (!_disposed) ScheduleWork();
                    }
                });
            }
            return;
        }
        _lastImagePreviewRenderTicks = now;
        var revision = monitor.Revision;
        var lut = GetComparisonPreviewLut(monitor, revision);

        byte[] filtered;
        try
        {
            filtered = ImagePreviewRenderer.Render(image.Bgra, image.Width, image.Height, lut);
        }
        catch (Exception ex)
        {
            AppLog.Write("Image preview render failed: " + ex);
            return;
        }
        var bitmap = ImageComparisonSource.ToBitmapSource(filtered, image.Width, image.Height);
        _dispatcher.BeginInvoke(new Action(() =>
        {
            // Ignore a late result if the user has replaced the image or moved
            // to another monitor/revision in the meantime.
            if (!ReferenceEquals(_comparisonImage, image)) return;
            if (!ReferenceEquals(_selectedMonitor, monitor)) return;
            if (monitor.Revision != revision) return;
            _comparisonFilteredImage = bitmap;
            OnPropertyChanged(nameof(ComparisonFilteredImage));
        }));
    }

    /// <summary>
    /// Builds the software preview through the SDR flavor, but with the active
    /// monitor's white-point slot. WCG/HDR outputs keep their calibration in
    /// the FP16/floating slot, so using SdrLut alone would ignore white-point
    /// edits on those displays even though style parameters still changed.
    /// </summary>
    private float[] GetComparisonPreviewLut(MonitorViewModel monitor, long revision)
    {
        var floatSlot = monitor.Info.UsesFloatPipeline;
        if (_previewLutCache is not null && ReferenceEquals(_previewLutMonitor, monitor) &&
            _previewLutRevision == revision && _previewLutFloatSlot == floatSlot)
        {
            return _previewLutCache;
        }
        var whitePoint = (floatSlot ? monitor.HdrWhitePoint : monitor.SdrWhitePoint).Clone();
        var lut = GradingEngine.BuildLut(monitor.Params.Clone(), LutFlavor.Sdr, whitePoint);
        _previewLutMonitor = monitor;
        _previewLutRevision = revision;
        _previewLutFloatSlot = floatSlot;
        _previewLutCache = lut;
        return lut;
    }

    private void PublishCurrent()
    {
        if (!_engineConnected || _disposed) return;
        lock (_publishGate)
        {
            try
            {
                var monitors = Volatile.Read(ref _monitorSnapshot);
                if (monitors.Length == 0) return;
                var states = new List<MonitorPublishState>(monitors.Length);
                // While an uploaded image is being compared, show both sides
                // without an extra DWM pass over the preview itself. The chart
                // modes keep the normal live-filter path.
                var compare = _compareActive || ImageComparisonBypassActive;
                var identitySdr = compare ? GradingEngine.BuildIdentityLut(LutFlavor.Sdr) : null;
                var identityHdr = compare ? GradingEngine.BuildIdentityLut(LutFlavor.Hdr) : null;
                foreach (var vm in monitors)
                {
                    var sdr = vm.SdrLut;
                    var hdr = vm.HdrLut;
                    if (sdr is null || hdr is null)
                    {
                        return; // first LUTs not built yet; the worker will call us again
                    }
                    states.Add(new MonitorPublishState
                    {
                        Left = vm.Info.Left,
                        Top = vm.Info.Top,
                        Enabled = vm.Enabled,
                        // Compare keeps the compositor filter pipeline active
                        // and swaps in identity LUTs. Flipping the global
                        // filter off would release DWM's non-direct-flip path
                        // and cause flicker/layout hiccups while holding.
                        SdrLut = identitySdr ?? sdr,
                        HdrLut = identityHdr ?? hdr,
                    });
                }

                _client.Publish(states, _filterEnabled);
            }
            catch (Exception ex)
            {
                _dispatcher.BeginInvoke(new Action(() => RecordEngineError("发布 LUT 失败", ex)));
            }
        }
    }

    private static List<MonitorInfo> SafeEnumerateDisplays()
    {
        try
        {
            return DisplayService.Enumerate();
        }
        catch
        {
            return new List<MonitorInfo>();
        }
    }

    private void BuildInitialMonitors(List<MonitorInfo> infos)
    {
        foreach (var info in infos)
        {
            Monitors.Add(CreateMonitorViewModel(info));
        }
        _monitorSnapshot = Monitors.ToArray();
        var savedSelection = _state.SelectedMonitorKey;
        _selectedMonitor = Monitors.FirstOrDefault(m => m.Info.IdentityKey == savedSelection) ?? Monitors.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedMonitor));
        OnPropertyChanged(nameof(HasSelection));
    }

    private MonitorViewModel CreateMonitorViewModel(MonitorInfo info)
    {
        var saved = _state.Monitors.FirstOrDefault(m => m.IdentityKey == info.IdentityKey);
        var parameters = saved?.Params?.Clone() ?? new AdjustmentParams();
        parameters.Clamp();
        var sdrWhitePoint = saved?.SdrWhitePoint?.Clone() ?? new WhitePointCalibration();
        var hdrWhitePoint = saved?.HdrWhitePoint?.Clone() ?? new WhitePointCalibration();
        sdrWhitePoint.Clamp();
        hdrWhitePoint.Clamp();
        var enabled = saved?.Enabled ?? true;
        return new MonitorViewModel(info, parameters, sdrWhitePoint, hdrWhitePoint, enabled,
            OnMonitorParamsChanged, OnMonitorEnabledChanged);
    }

    private bool TopologyChanged(List<MonitorInfo> infos)
    {
        if (infos.Count != Monitors.Count) return true;
        for (var i = 0; i < infos.Count; i++)
        {
            var current = Monitors[i].Info;
            var next = infos[i];
            if (current.IdentityKey != next.IdentityKey ||
                current.Left != next.Left || current.Top != next.Top ||
                current.Width != next.Width || current.Height != next.Height ||
                current.RefreshRate != next.RefreshRate || current.IsHdr != next.IsHdr ||
                current.ActiveColorMode != next.ActiveColorMode ||
                current.AdvancedColorInfoVersion != next.AdvancedColorInfoVersion ||
                current.HdrSupported != next.HdrSupported ||
                current.HdrUserEnabled != next.HdrUserEnabled ||
                current.WideColorSupported != next.WideColorSupported ||
                current.WideColorUserEnabled != next.WideColorUserEnabled ||
                current.BitsPerColorChannel != next.BitsPerColorChannel ||
                current.OutputColorEncoding != next.OutputColorEncoding ||
                current.IsPrimary != next.IsPrimary ||
                current.FriendlyName != next.FriendlyName || current.GdiName != next.GdiName ||
                current.Index != next.Index)
            {
                return true;
            }
        }
        return false;
    }

    private void RebuildMonitors(List<MonitorInfo> infos)
    {
        var oldByKey = Monitors.ToDictionary(vm => vm.Info.IdentityKey);
        var selectedKey = _selectedMonitor?.Info.IdentityKey ?? _state.SelectedMonitorKey;
        var newList = new List<MonitorViewModel>();
        var structureChanged = infos.Count != Monitors.Count;

        for (var i = 0; i < infos.Count; i++)
        {
            var info = infos[i];
            if (oldByKey.TryGetValue(info.IdentityKey, out var existing))
            {
                existing.UpdateInfo(info);
                newList.Add(existing);
            }
            else
            {
                newList.Add(CreateMonitorViewModel(info));
                structureChanged = true;
            }
            if (i < Monitors.Count && !ReferenceEquals(Monitors[i], newList[i]))
            {
                structureChanged = true;
            }
        }

        if (structureChanged)
        {
            _rebuildingMonitors = true;
            try
            {
                Monitors.Clear();
                foreach (var vm in newList) Monitors.Add(vm);
            }
            finally
            {
                _rebuildingMonitors = false;
            }
            _selectedMonitor = newList.FirstOrDefault(m => m.Info.IdentityKey == selectedKey) ?? newList.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedMonitor));
            OnPropertyChanged(nameof(HasSelection));
        }
        else if (_selectedMonitor is not null && !newList.Contains(_selectedMonitor))
        {
            _selectedMonitor = newList.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedMonitor));
            OnPropertyChanged(nameof(HasSelection));
        }

        _monitorSnapshot = newList.ToArray();
        ScheduleWork();
        ScheduleSave();
    }

    private async Task OnTopologyTickAsync()
    {
        if (_disposed || !_initialized) return;

        try
        {
            var infos = await Task.Run(DisplayService.Enumerate);
            if (_disposed) return;
            if (infos.Count > 0 && TopologyChanged(infos))
            {
                RebuildMonitors(infos);
            }
        }
        catch
        {
            // Keep the last known topology if enumeration fails transiently.
        }

        if (_checkingEngine || _disposed) return;
        _checkingEngine = true;
        try
        {
            if (_engineConnected)
            {
                var loaded = await Task.Run(() => _injector.IsHookLoaded());
                if (_disposed) return;
                if (!loaded)
                {
                    _engineConnected = false;
                    UpdateEngineStatus();
                    if (_filterEnabled)
                    {
                        ScheduleWork();
                    }
                }
            }

            if (_filterEnabled && !_engineConnected && !_busy &&
                DateTime.UtcNow >= _nextReconnectAttemptUtc)
            {
                _nextReconnectAttemptUtc = DateTime.UtcNow.AddSeconds(8);
                try
                {
                    await EnsureEngineLoadedAsync();
                    LastError = null;
                    ScheduleWork();
                }
                catch (Exception ex)
                {
                    RecordEngineError("滤镜内核自动重连失败", ex);
                    UpdateEngineStatus();
                    _nextReconnectAttemptUtc = DateTime.UtcNow.AddSeconds(8);
                }
            }
        }
        catch
        {
        }
        finally
        {
            _checkingEngine = false;
        }
    }

    private void RecordEngineError(string message, Exception ex)
    {
        LastError = ex.Message;
        AppLog.Write($"{message}: {ex}");
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
