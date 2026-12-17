using System;
using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Lumen.App.ViewModels;

namespace Lumen.App;

/// <summary>
/// Read-only hardware/info viewer. It shares the main view model so its list
/// selection matches the display currently being adjusted in Lumen.
/// </summary>
public partial class MonitorInfoWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _copyResetTimer;

    public MonitorInfoWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        _copyResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
        _copyResetTimer.Tick += (_, _) =>
        {
            _copyResetTimer.Stop();
            CopyButton.Content = "复制信息";
        };
        vm.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        MonitorList.Focus();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _copyResetTimer.Stop();
        _vm.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedMonitor))
        {
            _copyResetTimer.Stop();
            CopyButton.Content = "复制信息";
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void CopyInfo_Click(object sender, RoutedEventArgs e)
    {
        var monitor = _vm.SelectedMonitor;
        if (monitor is null) return;
        try
        {
            Clipboard.SetText(BuildReport(monitor));
            CopyButton.Content = "已复制";
        }
        catch
        {
            CopyButton.Content = "复制失败";
        }
        _copyResetTimer.Stop();
        _copyResetTimer.Start();
    }

    private static string BuildReport(MonitorViewModel m)
    {
        var h = m.Hardware;
        var text = new StringBuilder();
        text.AppendLine("Lumen 显示器信息");
        text.AppendLine($"显示器：{m.DisplayName}（{m.IndexText}）");
        text.AppendLine($"分辨率：{m.ResolutionText} · {m.RefreshRateText}");
        text.AppendLine($"主显示器：{m.PrimaryText}");
        text.AppendLine($"高级颜色模式：{m.AdvancedColorModeText}");
        text.AppendLine($"HDR 支持：{m.HdrSupportText} · HDR 状态：{m.HdrStateText}");
        text.AppendLine($"WCG 广色域：{m.WideColorStateText}");
        text.AppendLine($"活动输出模式：{m.OutputLabel}");
        text.AppendLine($"桌面位置：{m.DesktopPositionText}");
        text.AppendLine($"GDI 设备名：{m.GdiNameText}");
        text.AppendLine($"设备接口路径：{m.DevicePathText}");
        text.AppendLine();
        text.AppendLine("面板与接口（EDID）");
        text.AppendLine($"制造商：{h.ManufacturerText}");
        text.AppendLine($"型号 / 产品代码：{h.ModelText}");
        text.AppendLine($"序列号：{h.SerialText}");
        text.AppendLine($"生产日期：{h.ManufactureDateText}");
        text.AppendLine($"物理尺寸：{h.SizeText}");
        text.AppendLine($"接口 / 色深：{h.InterfaceText}");
        text.AppendLine($"EDID 版本：{h.EdidVersionText}");
        text.AppendLine();
        text.AppendLine("Lumen 输出与校准");
        text.AppendLine($"本屏滤镜：{m.FilterStateText}");
        text.AppendLine($"当前预设：{m.ActivePresetName}");
        text.AppendLine($"风格色温 / 色调：{m.TempTintText}");
        text.AppendLine($"白点目标：{m.WhitePointTargetText}");
        text.AppendLine($"白点校准状态：{m.WhitePointStatus}");
        text.AppendLine($"保护彩色：{m.WhitePointProtectionText}");
        text.AppendLine($"峰值余量：{m.WhitePointPeakText}");
        return text.ToString();
    }
}
