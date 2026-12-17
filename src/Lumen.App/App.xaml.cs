using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Lumen.App.Diagnostics;
using Lumen.App.Interop;

namespace Lumen.App;

public partial class App : Application
{
    private const string InstanceMutexName = @"Local\LumenScreenFilterApp";
    private Mutex? _instanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppLog.Write($"App startup; baseDir={AppContext.BaseDirectory}; localAppData={Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)}");

        _instanceMutex = new Mutex(true, InstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("Lumen 已经在运行。\n请在屏幕右下角的系统托盘中双击 Lumen 图标打开窗口。", "Lumen",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        if (!ElevationNative.IsElevated())
        {
            MessageBox.Show(
                "Lumen 需要以管理员权限（High 完整性）运行，才能把滤镜载入桌面合成器。\n\n" +
                "如果你已经选择“以管理员身份运行”仍然看到此提示，通常是因为 Lumen.exe 位于带有“低完整性”标记的目录（例如受限工作区/沙箱目录）。\n" +
                "请改用已安装的 C:\\Program Files\\Lumen\\Lumen.exe，或把整个 Lumen 文件夹复制到 C:\\Program Files\\Lumen 后再运行。",
                "Lumen", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => WriteErrorLog(args.ExceptionObject?.ToString() ?? "unknown");

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            (MainWindow as MainWindow)?.ShutdownServices();
        }
        catch
        {
            // ignore during shutdown
        }

        try
        {
            _instanceMutex?.ReleaseMutex();
        }
        catch
        {
            // The mutex may not be owned if startup exited early.
        }
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteErrorLog(e.Exception.ToString());
        e.Handled = true;
        MessageBox.Show("Lumen 遇到一个错误：\n" + e.Exception.Message + "\n\n详细信息已写入 %LocalAppData%\\Lumen\\error.log。",
            "Lumen", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static void WriteErrorLog(string text)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumen");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}{Environment.NewLine}");
        }
        catch
        {
            // ignore
        }
    }
}
