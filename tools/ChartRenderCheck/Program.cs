using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        if (!VerifySplitOrientation(output))
        {
            Console.Error.WriteLine("FAIL: split preview must show the original on the left and the filtered image on the right.");
            return 2;
        }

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
        if (args.Contains("image"))
        {
            RenderImageComparison(output);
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
            vm.SetPreviewMode(Lumen.App.ViewModels.PreviewPaneMode.WhitePoint);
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

    private static void RenderImageComparison(string output)
    {
        Console.WriteLine("image-compare: creating empty window");
        var emptyWindow = new Lumen.App.MainWindow();
        var emptyVm = (MainViewModel)emptyWindow.DataContext;
        emptyVm.SetPreviewMode(PreviewPaneMode.ImageComparison);
        RenderContent(emptyWindow, Path.Combine(output, "main-image-empty-1380.png"), 1380, 880);
        Console.WriteLine("image-compare: empty window rendered");

        var probe = Path.Combine(output, "image-comparison-probe.png");
        CreateImageProbe(probe, 1280, 720);
        var window = new Lumen.App.MainWindow();
        var vm = (MainViewModel)window.DataContext;
        Console.WriteLine("image-compare: loading probe");
        var source = Lumen.App.Services.ImageComparisonSource.Load(probe);
        vm.SetComparisonImage(source);
        Console.WriteLine("image-compare: probe loaded; waiting for worker");
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (ReferenceEquals(vm.ComparisonOriginalImage, vm.ComparisonFilteredImage) && DateTime.UtcNow < until)
        {
            PumpOnce();
            Thread.Sleep(15);
        }
        if (ReferenceEquals(vm.ComparisonOriginalImage, vm.ComparisonFilteredImage))
            throw new InvalidOperationException("Image comparison preview was not rendered by the worker.");
        Console.WriteLine("image-compare: filtered preview is ready");
        RenderContent(window, Path.Combine(output, "main-image-compare-1380.png"), 1380, 880);
        Console.WriteLine("Image comparison screenshots rendered.");
    }

    private static bool VerifySplitOrientation(string output)
    {
        // Solid red original and solid blue filtered image make a swap obvious
        // at both the pixel and screenshot level.
        var original = Lumen.App.Services.ImageComparisonSource.ToBitmapSource(
            new byte[] { 0, 0, 255, 255 }, 1, 1);
        var filtered = Lumen.App.Services.ImageComparisonSource.ToBitmapSource(
            new byte[] { 255, 0, 0, 255 }, 1, 1);
        var split = new SplitPreview
        {
            OriginalImage = original,
            FilteredImage = filtered,
            SplitRatio = 0.5,
        };
        var root = new Grid { Width = 400, Height = 200, Background = Brushes.Black };
        root.Children.Add(split);
        root.Measure(new Size(400, 200));
        root.Arrange(new Rect(0, 0, 400, 200));
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(400, 200, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var left = new byte[4];
        var right = new byte[4];
        // Stretch=Uniform centres the square 1×1 test sources in the 400×200
        // host, so sample well inside that centred square on each side of x=200.
        bitmap.CopyPixels(new Int32Rect(140, 60, 1, 1), left, 4, 0);
        bitmap.CopyPixels(new Int32Rect(260, 60, 1, 1), right, 4, 0);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(output, "split-orientation-red-left-blue-right.png")))
            encoder.Save(stream);
        var ok = left[2] > 200 && left[0] < 40 && right[0] > 200 && right[2] < 40;
        Console.WriteLine($"split orientation: left BGRA=({left[0]},{left[1]},{left[2]},{left[3]}) " +
                          $"right BGRA=({right[0]},{right[1]},{right[2]},{right[3]}) -> {(ok ? "PASS" : "FAIL")}");
        return ok;
    }

    private static void RenderContent(Window window, string path, int width, int height)
    {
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
    }

    private static void PumpOnce()
    {
        var frame = new DispatcherFrame();
        var dispatcher = Dispatcher.CurrentDispatcher;
        var timer = new DispatcherTimer(DispatcherPriority.Send, dispatcher) { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { frame.Continue = false; }));
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void CreateImageProbe(string path, int width, int height)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var sky = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromRgb(35, 68, 127), 0),
                    new GradientStop(Color.FromRgb(245, 174, 116), 1),
                }, new Point(0, 0), new Point(0.8, 1));
            dc.DrawRectangle(sky, null, new Rect(0, 0, width, height));
            var sun = new RadialGradientBrush(Color.FromRgb(255, 247, 194), Color.FromRgb(255, 157, 69));
            dc.DrawEllipse(sun, null, new Point(width * 0.74, height * 0.29), width * 0.09, width * 0.09);

            var rear = new SolidColorBrush(Color.FromRgb(43, 93, 105));
            var rearGeo = new StreamGeometry();
            using (var g = rearGeo.Open())
            {
                g.BeginFigure(new Point(0, height * 0.65), true, true);
                g.LineTo(new Point(width * 0.19, height * 0.37), true, false);
                g.LineTo(new Point(width * 0.33, height * 0.57), true, false);
                g.LineTo(new Point(width * 0.50, height * 0.32), true, false);
                g.LineTo(new Point(width * 0.73, height * 0.64), true, false);
                g.LineTo(new Point(width, height * 0.43), true, false);
                g.LineTo(new Point(width, height), true, false);
                g.LineTo(new Point(0, height), true, false);
            }
            dc.DrawGeometry(rear, null, rearGeo);
            var front = new StreamGeometry();
            using (var g = front.Open())
            {
                g.BeginFigure(new Point(0, height * 0.76), true, true);
                g.LineTo(new Point(width * 0.27, height * 0.52), true, false);
                g.LineTo(new Point(width * 0.57, height * 0.79), true, false);
                g.LineTo(new Point(width * 0.83, height * 0.56), true, false);
                g.LineTo(new Point(width, height * 0.76), true, false);
                g.LineTo(new Point(width, height), true, false);
                g.LineTo(new Point(0, height), true, false);
            }
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(26, 72, 67)), null, front);

            var colors = new[]
            {
                Color.FromRgb(218, 77, 76), Color.FromRgb(238, 168, 61), Color.FromRgb(229, 212, 102),
                Color.FromRgb(77, 178, 117), Color.FromRgb(72, 164, 210), Color.FromRgb(112, 98, 195),
                Color.FromRgb(204, 113, 173), Color.FromRgb(238, 238, 238), Color.FromRgb(128, 128, 128),
                Color.FromRgb(35, 35, 38),
            };
            for (var i = 0; i < colors.Length; i++)
            {
                var rect = new Rect(40 + i * 91, height - 82, 68, 50);
                dc.DrawRoundedRectangle(new SolidColorBrush(colors[i]), null, rect, 7, 7);
            }
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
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
