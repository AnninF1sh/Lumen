using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lumen.App.Controls;
using Lumen.App.ViewModels;
using Lumen.Core.Grading;
using Lumen.Core.Models;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var output = args.Length > 0 ? args[0] : "reports/chart-check";
        Directory.CreateDirectory(output);
        var app = new Lumen.App.App();
        app.InitializeComponent();

        Render(new ColorCheckerChart(), 720, 405, Path.Combine(output, "colorchecker-720.png"));
        Render(new ColorCheckerChart(), 1440, 810, Path.Combine(output, "colorchecker-1440.png"));
        Render(new WhitePointChart(), 720, 405, Path.Combine(output, "whitepoint-720.png"));
        Render(new WhitePointChart(), 1440, 810, Path.Combine(output, "whitepoint-1440.png"));

        var chart = new WhitePointChromaticityChart { DeltaU = 0.006, DeltaV = -0.004 };
        Render(chart, 296, 302, Path.Combine(output, "whitepoint-chromaticity.png"));
        var defaultChart = new WhitePointChromaticityChart();
        Render(defaultChart, 296, 302, Path.Combine(output, "whitepoint-chromaticity-d65.png"));
        var limitChart = new WhitePointChromaticityChart { DeltaU = 0.02, DeltaV = 0.02 };
        Render(limitChart, 296, 302, Path.Combine(output, "whitepoint-chromaticity-limit.png"));

        if (args.Contains("main"))
        {
            RenderMainWindow(Path.Combine(output, "main-1380.png"), 1380, 880);
            RenderMainWindow(Path.Combine(output, "main-1900.png"), 1900, 1180);
            RenderMainWindow(Path.Combine(output, "main-whitepoint-1380.png"), 1380, 880, showWhitePointCard: true);
        }
        if (args.Contains("card"))
        {
            var info = new MonitorInfo
            {
                FriendlyName = "Demo Display", Width = 3840, Height = 2160, RefreshRate = 160, IsHdr = false,
            };
            var monitor = new MonitorViewModel(info, new AdjustmentParams(), new WhitePointCalibration(),
                new WhitePointCalibration(), true, _ => { }, _ => { });
            var card = new Lumen.App.WhitePointCardWindow(monitor);
            var content = (FrameworkElement)card.Content;
            content.Width = 1920;
            content.Height = 1080;
            content.Measure(new Size(1920, 1080));
            content.Arrange(new Rect(0, 0, 1920, 1080));
            content.UpdateLayout();
            var bitmap = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, "whitepoint-window-1080.png"));
            encoder.Save(stream);
        }
        if (args.Contains("info"))
        {
            var main = new Lumen.App.MainWindow();
            var vm = (MainViewModel)main.DataContext;
            var infoWindow = new Lumen.App.MonitorInfoWindow(vm);
            var content = (FrameworkElement)infoWindow.Content;
            content.Width = 940;
            content.Height = 700;
            content.Measure(new Size(940, 700));
            content.Arrange(new Rect(0, 0, 940, 700));
            content.UpdateLayout();
            var bitmap = new RenderTargetBitmap(940, 700, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, "monitor-info.png"));
            encoder.Save(stream);
            content.Height = 1180;
            content.Measure(new Size(940, 1180));
            content.Arrange(new Rect(0, 0, 940, 1180));
            content.UpdateLayout();
            var tall = new RenderTargetBitmap(940, 1180, 96, 96, PixelFormats.Pbgra32);
            tall.Render(content);
            var tallEncoder = new PngBitmapEncoder();
            tallEncoder.Frames.Add(BitmapFrame.Create(tall));
            using var tallStream = File.Create(Path.Combine(output, "monitor-info-full.png"));
            tallEncoder.Save(tallStream);

            var wcg = vm.Monitors.FirstOrDefault(m => m.IsWcg);
            if (wcg is not null)
            {
                vm.SelectedMonitor = wcg;
                infoWindow = new Lumen.App.MonitorInfoWindow(vm);
                content = (FrameworkElement)infoWindow.Content;
                content.Width = 940;
                content.Height = 1180;
                content.Measure(new Size(940, 1180));
                content.Arrange(new Rect(0, 0, 940, 1180));
                content.UpdateLayout();
                tall = new RenderTargetBitmap(940, 1180, 96, 96, PixelFormats.Pbgra32);
                tall.Render(content);
                tallEncoder = new PngBitmapEncoder();
                tallEncoder.Frames.Add(BitmapFrame.Create(tall));
                using var wcgStream = File.Create(Path.Combine(output, "monitor-info-wcg-full.png"));
                tallEncoder.Save(wcgStream);

                var wcgMain = new Lumen.App.MainWindow();
                var wcgVm = (MainViewModel)wcgMain.DataContext;
                wcgVm.SelectedMonitor = wcgVm.Monitors.FirstOrDefault(m => m.IsWcg);
                var mainContent = (FrameworkElement)wcgMain.Content;
                mainContent.Width = 1380;
                mainContent.Height = 880;
                mainContent.Measure(new Size(1380, 880));
                mainContent.Arrange(new Rect(0, 0, 1380, 880));
                mainContent.UpdateLayout();
                var wcgBitmap = new RenderTargetBitmap(1380, 880, 96, 96, PixelFormats.Pbgra32);
                wcgBitmap.Render(mainContent);
                var wcgMainEncoder = new PngBitmapEncoder();
                wcgMainEncoder.Frames.Add(BitmapFrame.Create(wcgBitmap));
                using var wcgMainStream = File.Create(Path.Combine(output, "main-wcg-1380.png"));
                wcgMainEncoder.Save(wcgMainStream);
            }
        }

        Console.WriteLine("Rendered chart check images to " + Path.GetFullPath(output));
        return 0;
    }

    private static void RenderMainWindow(string path, int width, int height, bool showWhitePointCard = false)
    {
        var window = new Lumen.App.MainWindow();
        if (showWhitePointCard && window.DataContext is Lumen.App.ViewModels.MainViewModel vm)
        {
            vm.TogglePreviewChart();
        }
        window.Width = width;
        window.Height = height;
        var content = (FrameworkElement)window.Content;
        content.Width = width;
        content.Height = height;
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        // This is an off-screen rendering harness, not the live tray app. Do
        // not call ShutdownServices here: that would unload a hook belonging
        // to a separately running Lumen instance. Process exit cleans up this
        // in-process test model.
    }

    private static void Render(FrameworkElement element, int width, int height, string path)
    {
        var root = new Grid
        {
            Width = width,
            Height = height,
            Background = new SolidColorBrush(Color.FromRgb(11, 13, 16)),
            UseLayoutRounding = true,
        };
        root.Children.Add(element);
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
