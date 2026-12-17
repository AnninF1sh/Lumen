using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Lumen.App.Interop;
using Lumen.App.Diagnostics;
using Lumen.App.Services;
using Lumen.App.ViewModels;
using Lumen.Core.Grading;
using WinForms = System.Windows.Forms;

namespace Lumen.App;

public partial class MainWindow : Window
{
    private const int HotkeyId = 0x4C55;
    private readonly MainViewModel _vm;
    private WinForms.NotifyIcon? _trayIcon;
    private WinForms.ToolStripMenuItem? _trayToggleItem;
    private Icon? _trayIconImage;
    private HwndSource? _hwndSource;
    private bool _hotkeyRegistered;
    private bool _reallyExit;
    private bool _servicesDisposed;
    private bool _trayHintShown;
    private bool _compareHeld;
    private bool _syncingFilterToggle;
    private bool _syncingAutoStart;
    private bool _autoStartBusy;
    private WhitePointCardWindow? _whitePointCard;
    private MonitorInfoWindow? _monitorInfoWindow;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;

        // Center on the primary monitor's work area rather than whichever
        // display happens to contain the mouse cursor.
        WindowStartupLocation = WindowStartupLocation.Manual;
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + Math.Max(0, (workArea.Width - Width) / 2);
        Top = workArea.Top + Math.Max(0, (workArea.Height - Height) / 2);

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            WindowNative.ApplyModernWindowAttributes(hwnd);
            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(WndProc);
        };
        StateChanged += (_, _) => UpdateWindowStateVisuals();
        Activated += (_, _) => _vm.SetImagePreviewWindowActive(true);
        Deactivated += (_, _) =>
        {
            EndCompare();
            _vm.SetImagePreviewWindowActive(false);
        };
    }

    public void ShutdownServices()
    {
        if (_servicesDisposed) return;
        _servicesDisposed = true;
        EndCompare();
        UnregisterHotkey();
        try
        {
            _whitePointCard?.Close();
        }
        catch
        {
            // The calibration window is optional during shutdown.
        }
        _whitePointCard = null;
        try
        {
            _monitorInfoWindow?.Close();
        }
        catch
        {
            // The information window is optional during shutdown.
        }
        _monitorInfoWindow = null;
        try
        {
            _trayIcon?.Dispose();
        }
        catch
        {
            // ignore
        }
        _trayIcon = null;
        _trayIconImage?.Dispose();
        _trayIconImage = null;
        _vm.Dispose();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        AppLog.Write("MainWindow loaded");
        UpdateWindowStateVisuals();
        SetupTrayIcon();
        RegisterHotkey();
        try
        {
            await _vm.InitializeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "初始化滤镜时出错：\n" + ex.Message, "Lumen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SyncFilterToggle();
        await SyncAutoStartAsync();
        if (_vm.HasError)
        {
            ShowEngineError();
        }
    }

    private async Task ToggleFilterAsync()
    {
        AppLog.Write($"ToggleFilterAsync: vmEnabled={_vm.FilterEnabled}, busy={_vm.IsBusy}");
        if (_vm.IsBusy) return;
        var want = !_vm.FilterEnabled;
        var ok = await _vm.SetFilterEnabledAsync(want);
        SyncFilterToggle();
        if (!ok)
        {
            ShowEngineError();
        }
        UpdateTrayMenuText();
    }

    private async void FilterToggle_Changed(object sender, RoutedEventArgs e)
    {
        AppLog.Write($"FilterToggle_Changed: checked={FilterToggle.IsChecked}, vmEnabled={_vm.FilterEnabled}, busy={_vm.IsBusy}, syncing={_syncingFilterToggle}");
        if (_syncingFilterToggle) return;
        var want = FilterToggle.IsChecked == true;
        if (want == _vm.FilterEnabled) return;
        if (_vm.IsBusy)
        {
            SyncFilterToggle();
            return;
        }

        var ok = await _vm.SetFilterEnabledAsync(want);
        SyncFilterToggle();
        if (!ok)
        {
            ShowEngineError();
        }
        UpdateTrayMenuText();
    }

    private void SyncFilterToggle()
    {
        _syncingFilterToggle = true;
        try
        {
            FilterToggle.SetCurrentValue(
                System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, _vm.FilterEnabled);
        }
        finally
        {
            _syncingFilterToggle = false;
        }
    }

    private void ShowEngineError()
    {
        var message = _vm.LastError;
        if (string.IsNullOrWhiteSpace(message)) message = "滤镜内核载入失败。";
        MessageBox.Show(this,
            "屏幕滤镜暂时无法启用：\n\n" + message +
            "\n\n请确认本程序以管理员身份运行，并且系统版本受支持。",
            "Lumen", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void ResetSelected_Click(object sender, RoutedEventArgs e)
    {
        _vm.ResetSelected();
    }

    private void ResetWhitePoint_Click(object sender, RoutedEventArgs e)
    {
        _vm.ResetSelectedWhitePoint();
    }

    private void PreviewTab_Click(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, ColorCheckerTab))
            _vm.SetPreviewMode(PreviewPaneMode.ColorChecker);
        else if (ReferenceEquals(sender, WhitePointPreviewTab))
            _vm.SetPreviewMode(PreviewPaneMode.WhitePoint);
        else if (ReferenceEquals(sender, ImageComparisonTab))
            _vm.SetPreviewMode(PreviewPaneMode.ImageComparison);
    }

    private async void ChooseComparisonImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择图片进行对比",
            Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|所有文件|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true) return;
        await _vm.LoadComparisonImageAsync(dialog.FileName);
    }

    private void ClearComparisonImage_Click(object sender, RoutedEventArgs e) => _vm.ClearComparisonImage();

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = TryGetDroppedImage(e.Data, out _) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (!TryGetDroppedImage(e.Data, out var path)) return;
        e.Handled = true;
        await _vm.LoadComparisonImageAsync(path);
    }

    private static bool TryGetDroppedImage(IDataObject data, out string path)
    {
        path = "";
        if (!data.GetDataPresent(DataFormats.FileDrop)) return false;
        if (data.GetData(DataFormats.FileDrop) is not string[] files) return false;
        foreach (var file in files)
        {
            if (!ImageComparisonSource.IsSupported(file)) continue;
            path = file;
            return true;
        }
        return false;
    }

    private void OpenWhitePointCard_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedMonitor is null) return;
        if (_whitePointCard is not null)
        {
            _whitePointCard.Activate();
            return;
        }
        var card = new WhitePointCardWindow(_vm.SelectedMonitor);
        _whitePointCard = card;
        card.Closed += (_, _) =>
        {
            if (ReferenceEquals(_whitePointCard, card)) _whitePointCard = null;
        };
        card.Show();
    }

    private void OpenMonitorInfo_Click(object sender, RoutedEventArgs e)
    {
        if (_monitorInfoWindow is not null)
        {
            _monitorInfoWindow.Activate();
            return;
        }
        var window = new MonitorInfoWindow(_vm) { Owner = this };
        _monitorInfoWindow = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_monitorInfoWindow, window)) _monitorInfoWindow = null;
        };
        window.Show();
    }

    private void MonitorEnabled_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MonitorViewModel monitor })
        {
            _vm.SelectedMonitor = monitor;
        }
    }

    private async Task SyncAutoStartAsync()
    {
        var enabled = false;
        try
        {
            enabled = await Task.Run(AutoStartService.IsEnabled);
        }
        catch
        {
            // If the task scheduler cannot be queried, show the option as off.
        }
        _syncingAutoStart = true;
        try
        {
            AutoStartToggle.IsChecked = enabled;
            AutoStartStatusText.Text = enabled ? "已开启" : "已关闭";
        }
        finally
        {
            _syncingAutoStart = false;
        }
    }

    private async void AutoStartToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingAutoStart || _autoStartBusy) return;
        var want = AutoStartToggle.IsChecked == true;
        _autoStartBusy = true;
        AutoStartToggle.IsEnabled = false;
        AutoStartStatusText.Text = "设置中…";
        try
        {
            await Task.Run(() => AutoStartService.SetEnabled(want));
            AutoStartStatusText.Text = want ? "已开启" : "已关闭";
        }
        catch (Exception ex)
        {
            _syncingAutoStart = true;
            try
            {
                AutoStartToggle.IsChecked = !want;
            }
            finally
            {
                _syncingAutoStart = false;
            }
            AutoStartStatusText.Text = !want ? "已开启" : "已关闭";
            MessageBox.Show(this, "设置开机启动失败：\n" + ex.Message, "Lumen",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _autoStartBusy = false;
            AutoStartToggle.IsEnabled = true;
        }
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        PresetSaveError.Visibility = Visibility.Collapsed;
        PresetSavePanel.Visibility = Visibility.Visible;
        PresetNameBox.Text = "";
        PresetNameBox.Dispatcher.BeginInvoke(new Action(() =>
        {
            PresetNameBox.Focus();
            PresetNameBox.SelectAll();
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void CancelPresetSave_Click(object sender, RoutedEventArgs e)
    {
        PresetSavePanel.Visibility = Visibility.Collapsed;
        PresetSaveError.Visibility = Visibility.Collapsed;
    }

    private void PresetNameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ConfirmPresetSave();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            PresetSavePanel.Visibility = Visibility.Collapsed;
            PresetSaveError.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }
    }

    private void ConfirmPresetSave_Click(object sender, RoutedEventArgs e)
    {
        ConfirmPresetSave();
    }

    private void ConfirmPresetSave()
    {
        if (_vm.TrySaveCustomPreset(PresetNameBox.Text, out var error))
        {
            PresetSavePanel.Visibility = Visibility.Collapsed;
            PresetSaveError.Visibility = Visibility.Collapsed;
            return;
        }
        PresetSaveError.Text = error;
        PresetSaveError.Visibility = Visibility.Visible;
    }

    private void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PresetViewModel preset } || !preset.IsCustom) return;
        var result = MessageBox.Show(this, "删除自定义预设“" + preset.Name + "”？", "Lumen",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;
        if (!_vm.TryDeleteCustomPreset(preset, out var error) && !string.IsNullOrEmpty(error))
        {
            MessageBox.Show(this, error, "Lumen", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PresetViewModel preset })
        {
            _vm.ApplyPreset(preset);
        }
    }

    private void CompareButton_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        BeginCompare();
        if (!CompareButton.CaptureMouse())
        {
            EndCompare();
            return;
        }
        e.Handled = true;
    }

    private void CompareButton_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_compareHeld) return;
        EndCompare();
        e.Handled = true;
    }

    private void CompareButton_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_compareHeld && !CompareButton.IsMouseCaptured)
        {
            EndCompare();
        }
    }

    private void CompareButton_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_compareHeld) EndCompare();
    }

    private void CompareButton_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || e.IsRepeat) return;
        BeginCompare();
        e.Handled = true;
    }

    private void CompareButton_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || !_compareHeld) return;
        EndCompare();
        e.Handled = true;
    }

    private void CompareButton_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_compareHeld && !CompareButton.IsMouseCaptured) EndCompare();
    }

    private void BeginCompare()
    {
        if (_compareHeld) return;
        _compareHeld = true;
        AppLog.Write("Compare hold: begin");
        _vm.SetCompareActive(true);
    }

    private void EndCompare()
    {
        if (!_compareHeld) return;
        _compareHeld = false;
        if (CompareButton.IsMouseCaptured) CompareButton.ReleaseMouseCapture();
        _vm.SetCompareActive(false);
        AppLog.Write("Compare hold: end");
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_reallyExit)
        {
            ShutdownServices();
            return;
        }

        e.Cancel = true;
        Hide();
        if (!_trayHintShown && _trayIcon is not null)
        {
            _trayHintShown = true;
            try
            {
                _trayIcon.ShowBalloonTip(2600, "Lumen 仍在后台运行",
                    "滤镜会继续保持启用。双击托盘图标可以重新打开窗口，右键托盘图标可退出并关闭滤镜。",
                    WinForms.ToolTipIcon.Info);
            }
            catch
            {
                // Balloon tips may be disabled by the system.
            }
        }
    }

    private void UpdateWindowStateVisuals()
    {
        if (MaxButton is null) return;
        if (WindowState == WindowState.Maximized)
        {
            MaxGlyph.Data = Geometry.Parse("M0,3 H7 V10 H0 Z M3,0 H10 V7 H3 Z");
            MaxButton.ToolTip = "还原";
            System.Windows.Automation.AutomationProperties.SetName(MaxButton, "还原");
        }
        else
        {
            MaxGlyph.Data = Geometry.Parse("M0.5,0.5 H9.5 V9.5 H0.5 Z");
            MaxButton.ToolTip = "最大化";
            System.Windows.Automation.AutomationProperties.SetName(MaxButton, "最大化");
        }
    }

    private void RegisterHotkey()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        _hotkeyRegistered = WindowNative.RegisterHotKey(hwnd, HotkeyId,
            WindowNative.ModControl | WindowNative.ModAlt | WindowNative.ModNoRepeat, WindowNative.VkF);
        _vm.HotkeyRegistered = _hotkeyRegistered;
    }

    private void UnregisterHotkey()
    {
        if (!_hotkeyRegistered) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            WindowNative.UnregisterHotKey(hwnd, HotkeyId);
        }
        _hotkeyRegistered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WindowNative.WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(async () => await ToggleFilterAsync()));
        }
        return IntPtr.Zero;
    }

    private void SetupTrayIcon()
    {
        if (_trayIcon is not null) return;
        try
        {
            var processPath = Environment.ProcessPath;
            _trayIconImage = !string.IsNullOrEmpty(processPath) && File.Exists(processPath)
                ? System.Drawing.Icon.ExtractAssociatedIcon(processPath)
                : null;
            _trayIconImage ??= SystemIcons.Application;

            var menu = new WinForms.ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f);
            var showItem = new WinForms.ToolStripMenuItem("显示 Lumen 主界面");
            showItem.Click += (_, _) => ShowFromTray();
            showItem.Font = new Font(menu.Font, System.Drawing.FontStyle.Bold);
            _trayToggleItem = new WinForms.ToolStripMenuItem("启用滤镜");
            _trayToggleItem.Click += async (_, _) => await ToggleFilterAsync();
            var exitItem = new WinForms.ToolStripMenuItem("退出并关闭滤镜");
            exitItem.Click += (_, _) => ExitFromTray();
            menu.Items.Add(showItem);
            menu.Items.Add(_trayToggleItem);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(exitItem);
            menu.Opening += (_, _) => UpdateTrayMenuText();

            _trayIcon = new WinForms.NotifyIcon
            {
                Icon = _trayIconImage,
                Text = "Lumen 屏幕调色台",
                Visible = true,
                ContextMenuStrip = menu,
            };
            _trayIcon.DoubleClick += (_, _) => ShowFromTray();
            UpdateTrayMenuText();
        }
        catch
        {
            // Tray icon is a convenience; the app still works without it.
        }
    }

    private void UpdateTrayMenuText()
    {
        if (_trayToggleItem is null) return;
        _trayToggleItem.Text = _vm.FilterEnabled ? "暂停屏幕滤镜" : "启用屏幕滤镜";
        _trayToggleItem.Enabled = !_vm.IsBusy;
    }

    private void ShowFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void ExitFromTray()
    {
        if (_reallyExit) return;
        _reallyExit = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            ShutdownServices();
            Close();
            Application.Current.Shutdown();
        }));
    }
}
