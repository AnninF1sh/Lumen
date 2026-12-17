using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lumen.Core.Rendering;

namespace Lumen.App.Services;

/// <summary>An in-memory, downscaled source for the split image comparison.</summary>
public sealed class ImageComparisonSource
{
    public static readonly string[] SupportedExtensions =
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

    private ImageComparisonSource(string fileName, byte[] bgra, int width, int height)
    {
        FileName = fileName;
        Bgra = bgra;
        Width = width;
        Height = height;
        OriginalBitmap = ToBitmapSource(bgra, width, height);
    }

    public string FileName { get; }
    public byte[] Bgra { get; }
    public int Width { get; }
    public int Height { get; }
    public BitmapSource OriginalBitmap { get; }

    public static bool IsSupported(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return Array.Exists(SupportedExtensions,
            extension => string.Equals(extension, Path.GetExtension(path), StringComparison.OrdinalIgnoreCase));
    }

    public static Task<ImageComparisonSource> LoadAsync(string path) =>
        Task.Run(() => Load(path));

    public static ImageComparisonSource Load(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("找不到所选图片。", path);
        if (!IsSupported(path))
            throw new NotSupportedException("请选择 PNG、JPEG、BMP、GIF 或 TIFF 图片。");

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count == 0) throw new InvalidDataException("图片中没有可读取的帧。");
        var frame = decoder.Frames[0];
        var sourceWidth = frame.PixelWidth;
        var sourceHeight = frame.PixelHeight;
        if (sourceWidth <= 0 || sourceHeight <= 0) throw new InvalidDataException("图片尺寸无效。");

        var scale = Math.Min(1.0, Math.Min(
            ImagePreviewRenderer.MaxPreviewWidth / (double)sourceWidth,
            ImagePreviewRenderer.MaxPreviewHeight / (double)sourceHeight));
        var targetWidth = Math.Max(1, (int)Math.Round(sourceWidth * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(sourceHeight * scale));

        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        if (targetWidth < sourceWidth && targetWidth <= targetHeight)
            image.DecodePixelWidth = targetWidth;
        else if (targetHeight < sourceHeight)
            image.DecodePixelHeight = targetHeight;
        image.EndInit();
        image.Freeze();

        BitmapSource converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        converted.Freeze();
        var width = converted.PixelWidth;
        var height = converted.PixelHeight;
        var pixels = new byte[width * height * 4];
        converted.CopyPixels(pixels, width * 4, 0);
        return new ImageComparisonSource(Path.GetFileName(path), pixels, width, height);
    }

    public static BitmapSource ToBitmapSource(byte[] bgra, int width, int height)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
