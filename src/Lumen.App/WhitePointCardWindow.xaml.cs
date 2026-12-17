using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Lumen.App.Interop;
using Lumen.App.ViewModels;
using Lumen.Core.Grading;

namespace Lumen.App;

/// <summary>
/// Large, borderless white-point reference on the selected display. Arrow
/// keys nudge the current SDR/HDR calibration live so the user can compare
/// the neutral patches while adjusting, without returning to the main window.
/// </summary>
public partial class WhitePointCardWindow : Window
{
    private readonly MonitorViewModel _monitor;

    public WhitePointCardWindow(MonitorViewModel monitor)
    {
        InitializeComponent();
        _monitor = monitor;
        DataContext = monitor;
        Left = monitor.Info.Left;
        Top = monitor.Info.Top;
        Width = monitor.Info.Width;
        Height = monitor.Info.Height;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            WindowNative.SetWindowPos(hwnd, IntPtr.Zero,
                monitor.Info.Left, monitor.Info.Top, monitor.Info.Width, monitor.Info.Height,
                WindowNative.SwpNoZOrder | WindowNative.SwpNoActivate);
        };
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Activate();
        Focus();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        var step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 0.0025 : 0.0005;
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
            case Key.Left:
                _monitor.NudgeWhitePoint(-step, 0);
                e.Handled = true;
                break;
            case Key.Right:
                _monitor.NudgeWhitePoint(step, 0);
                e.Handled = true;
                break;
            case Key.Up:
                _monitor.NudgeWhitePoint(0, step);
                e.Handled = true;
                break;
            case Key.Down:
                _monitor.NudgeWhitePoint(0, -step);
                e.Handled = true;
                break;
            case Key.R when Keyboard.Modifiers == ModifierKeys.None:
                _monitor.ResetWhitePoint();
                e.Handled = true;
                break;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
