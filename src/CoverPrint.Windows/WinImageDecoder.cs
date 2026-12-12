using CoverPrint.Core;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace CoverPrint.WinUI;

/// <summary>Image decoding through the built-in Windows Imaging Component.</summary>
internal sealed class WinImageDecoder : IImageDecoder
{
    public static WinImageDecoder Instance { get; } = new();

    public RasterImage Decode(string path) => DecodeAsync(path).GetAwaiter().GetResult();

    private static async Task<RasterImage> DecodeAsync(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using IRandomAccessStream stream = file.AsRandomAccessStream();
        BitmapDecoder decoder = await OpenAsync(stream);
        PixelDataProvider data = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight, new BitmapTransform(),
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        byte[] pixels = data.DetachPixelData();
        int width = (int)decoder.OrientedPixelWidth;
        int height = (int)decoder.OrientedPixelHeight;
        byte[] rgb = PixelOps.Flatten(pixels, width, height, width * 4, orientation: 1,
            premultiplied: false, outputChannels: 3, out int w, out int h);
        return new RasterImage(w, h, rgb);
    }

    /// <summary>
    /// Decodes a reduced, upright copy for the preview and reports the full-resolution upright size.
    /// </summary>
    public static async Task<(SoftwareBitmap Preview, int Width, int Height)> LoadPreviewAsync(string path, int maxSide)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using IRandomAccessStream stream = file.AsRandomAccessStream();
        BitmapDecoder decoder = await OpenAsync(stream);
        double scale = Math.Min(1.0, maxSide / (double)Math.Max(decoder.PixelWidth, decoder.PixelHeight));
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        SoftwareBitmap preview = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        return (preview, (int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight);
    }

    private static async Task<BitmapDecoder> OpenAsync(IRandomAccessStream stream)
    {
        BitmapDecoder decoder;
        try
        {
            decoder = await BitmapDecoder.CreateAsync(stream);
        }
        catch (Exception ex)
        {
            throw new InvalidDataException("Unsupported or damaged image file.", ex);
        }
        Guid codec = decoder.DecoderInformation.CodecId;
        if (codec != BitmapDecoder.PngDecoderId && codec != BitmapDecoder.JpegDecoderId)
        {
            throw new InvalidDataException("Only PNG and JPEG images are supported.");
        }
        return decoder;
    }
}
